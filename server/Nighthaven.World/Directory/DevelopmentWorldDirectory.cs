using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nighthaven.World.Configuration;
using Nighthaven.World.Hosting;

namespace Nighthaven.World.WorldDirectory;

internal static class DevelopmentWorldDirectory
{
    private const string WorldsRoute = "/internal/worlds";
    public const string InstanceHeader = "X-Nighthaven-Instance";
    public const string ListenerHeader = "X-Nighthaven-Listener";

    public static string GetTokenVariable(string worldId) =>
        $"NIGHTHAVEN_DIRECTORY_TOKEN_{worldId.ToUpperInvariant()}";

    public static bool IsValidToken(string? token) =>
        token is { Length: > 0 and <= 256 } &&
        token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/' or '=');

    public static async Task RunAsync(string worldsDirectory, int port, string? environmentLogLevel)
    {
        var worlds = WorldInventory.Load(worldsDirectory, environmentLogLevel);
        var registrations = new Dictionary<string, Registration>(StringComparer.Ordinal);
        var tokenHashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var world in worlds)
        {
            if (world.Profile != "development" ||
                world.Listener.Address.AddressFamily != AddressFamily.InterNetwork ||
                !IPAddress.IsLoopback(world.Listener.Address))
            {
                throw new DevelopmentHostException("The directory requires development worlds with IPv4 loopback listeners.");
            }

            var tokenVariable = GetTokenVariable(world.WorldId);
            var token = Environment.GetEnvironmentVariable(tokenVariable);
            if (!IsValidToken(token))
            {
                throw new DevelopmentHostException($"A valid directory token is required in {tokenVariable}.");
            }

            var hash = HashToken(token!);
            if (!tokenHashes.Add(Convert.ToHexString(hash)))
            {
                throw new DevelopmentHostException("Directory tokens must be distinct for each world.");
            }

            registrations.Add(world.WorldId, new Registration(world, hash));
        }

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));
        builder.Services.AddRouting();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            options.Listen(IPAddress.Loopback, port, endpoint => endpoint.Protocols = HttpProtocols.Http1);
        });

        var leases = new WorldLeases();
        await using var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            await next(context);
        });

        app.MapGet(WorldsRoute, () =>
        {
            var activeIds = leases.ReadyWorldIds();
            return Results.Json(activeIds.Select(worldId => ToEntry(registrations[worldId].World)));
        });
        app.MapGet($"{WorldsRoute}/{{worldId}}", (string worldId) =>
            registrations.TryGetValue(worldId, out var registration) && leases.IsReady(worldId)
                ? Results.Json(ToEntry(registration.World))
                : Results.NotFound());
        app.MapMethods($"{WorldsRoute}/{{worldId}}", ["POST", "DELETE"], (HttpContext context, string worldId) =>
            UpdateLease(context, worldId, registrations, leases));

        try
        {
            await app.StartAsync(app.Lifetime.ApplicationStopping);
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            throw new DevelopmentHostException("The world directory listener could not bind.");
        }

        Console.WriteLine("Development world directory ready.");
        await app.WaitForShutdownAsync();
    }

    private static IResult UpdateLease(
        HttpContext context, string worldId, IReadOnlyDictionary<string, Registration> registrations, WorldLeases leases)
    {
        if (!registrations.TryGetValue(worldId, out var registration))
        {
            return Results.NotFound();
        }

        var request = context.Request;
        var auth = request.Headers.Authorization;
        const string scheme = "Bearer ";
        if (auth.Count != 1 || auth[0] is not { } header || !header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ||
            !IsValidToken(header[scheme.Length..]) ||
            !CryptographicOperations.FixedTimeEquals(registration.TokenHash, HashToken(header[scheme.Length..])))
        {
            return Results.Unauthorized();
        }

        var instance = request.Headers[InstanceHeader];
        if (instance.Count != 1 || !Guid.TryParseExact(instance[0], "D", out var instanceId) || instanceId == Guid.Empty ||
            request.ContentLength > 0 || request.Headers.ContainsKey("Transfer-Encoding"))
        {
            return Results.BadRequest();
        }

        var withdraw = HttpMethods.IsDelete(request.Method);
        if (!withdraw)
        {
            var declared = request.Headers[ListenerHeader];
            var listener = registration.World.Listener;
            var expected = new IPEndPoint(listener.Address, listener.Port).ToString();
            if (declared.Count != 1 || !string.Equals(declared[0], expected, StringComparison.Ordinal))
            {
                return Results.BadRequest();
            }
        }

        return leases.Update(worldId, instanceId, withdraw) ? Results.NoContent() : Results.Conflict();
    }

    private static byte[] HashToken(string token) => SHA256.HashData(Encoding.ASCII.GetBytes(token));

    private static WorldEntry ToEntry(WorldConfiguration world) => new(
        world.WorldId, world.AdvertisedName, new WorldEndpoint(world.Listener.Address.ToString(), world.Listener.Port));

    private sealed record Registration(WorldConfiguration World, byte[] TokenHash);

    private sealed record WorldEntry(string world_id, string advertised_name, WorldEndpoint listener);

    private sealed record WorldEndpoint(string address, int port);
}
