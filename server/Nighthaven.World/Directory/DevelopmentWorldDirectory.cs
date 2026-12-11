using System.Buffers.Text;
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
    private const string LoginTokenVariable = "NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN";
    private const string AccountHeader = "X-Nighthaven-Account";
    private const string BinaryAccountHeader = "X-Nighthaven-Account-Binary";
    private const string HandoffHeader = "X-Nighthaven-Handoff";
    public const string InstanceHeader = "X-Nighthaven-Instance";
    public const string ListenerHeader = "X-Nighthaven-Listener";

    public static string GetTokenVariable(string worldId) =>
        $"NIGHTHAVEN_DIRECTORY_TOKEN_{worldId.ToUpperInvariant()}";

    public static bool IsValidToken(string? token) =>
        token is { Length: > 0 and <= 256 } &&
        token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/' or '=');

    public static async Task RunAsync(string worldsDirectory, int port, string? environmentLogLevel, bool release)
    {
        var worlds = WorldInventory.Load(worldsDirectory, environmentLogLevel);
        var registrations = new Dictionary<string, Registration>(StringComparer.Ordinal);
        var tokenHashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var world in worlds)
        {
            if (!(release ? world.Profile is "production" or "testing" : world.Profile == "development") ||
                world.Listener.Address.AddressFamily != AddressFamily.InterNetwork ||
                !IPAddress.IsLoopback(world.Listener.Address))
            {
                throw new DevelopmentHostException(release
                    ? "The Release directory requires testing or production worlds with IPv4 loopback listeners."
                    : "The directory requires development worlds with IPv4 loopback listeners.");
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

        var loginTokenHash = ReadLoginTokenHash(tokenHashes);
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
        if (loginTokenHash is not null)
        {
            var handoffRoute = $"{WorldsRoute}/{{worldId}}/handoffs";
            app.MapPost(handoffRoute, (HttpRequest request, string worldId) =>
                IssueHandoff(request, worldId, loginTokenHash, registrations, leases));
            app.MapPost($"{handoffRoute}/redeem", (HttpRequest request, string worldId) =>
                RedeemHandoff(request, worldId, registrations, leases));
        }

        try
        {
            await app.StartAsync(app.Lifetime.ApplicationStopping);
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            throw new DevelopmentHostException("The world directory listener could not bind.");
        }

        Console.WriteLine(release ? "Release world directory ready." : "Development world directory ready.");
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
        if (!HasBearerToken(request, registration.TokenHash))
        {
            return Results.Unauthorized();
        }

        if (!HasNoBody(request) || !TryReadInstance(request, out var instanceId))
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

    private static IResult IssueHandoff(
        HttpRequest request, string worldId, byte[] loginTokenHash,
        IReadOnlyDictionary<string, Registration> registrations, WorldLeases leases)
    {
        if (!HasBearerToken(request, loginTokenHash))
        {
            return Results.Unauthorized();
        }

        if (!registrations.ContainsKey(worldId))
        {
            return Results.NotFound();
        }

        var account = ReadHandoffAccount(request);
        if (!HasNoBody(request) || account is null)
        {
            return Results.BadRequest();
        }

        var (token, ready) = leases.IssueHandoff(worldId, account);
        if (!ready)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return token is null
            ? Results.StatusCode(StatusCodes.Status429TooManyRequests)
            : Results.Json(new { handoff_token = token, expires_in_seconds = WorldLeases.HandoffLifetimeSeconds },
                statusCode: StatusCodes.Status201Created);
    }

    private static IResult RedeemHandoff(
        HttpRequest request, string worldId, IReadOnlyDictionary<string, Registration> registrations, WorldLeases leases)
    {
        if (!registrations.TryGetValue(worldId, out var registration))
        {
            return Results.NotFound();
        }

        if (!HasBearerToken(request, registration.TokenHash))
        {
            return Results.Unauthorized();
        }

        var tokens = request.Headers[HandoffHeader];
        if (!HasNoBody(request) || !TryReadInstance(request, out var instanceId) ||
            tokens.Count != 1 || tokens[0] is not { Length: 64 } token || !token.All(char.IsAsciiHexDigitUpper))
        {
            return Results.BadRequest();
        }

        return leases.RedeemHandoff(worldId, instanceId, token) switch
        {
            { IsBinary: true } account => Results.Json(new { account_ref_base64url = account.Reference }),
            { } account => Results.Json(new { account_id = account.Reference }),
            _ => Results.NotFound()
        };
    }

    private static WorldLeases.HandoffAccount? ReadHandoffAccount(HttpRequest request)
    {
        var text = request.Headers[AccountHeader];
        var binary = request.Headers[BinaryAccountHeader];
        if (!request.Headers.ContainsKey(BinaryAccountHeader) && text.Count == 1 &&
            text[0] is { Length: > 0 and <= 128 } accountId &&
            accountId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return new(accountId, IsBinary: false);
        }

        if (request.Headers.ContainsKey(AccountHeader) || binary.Count != 1 ||
            binary[0] is not { Length: >= 2 and <= 171 } encoded ||
            !encoded.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return null;
        }

        return Base64Url.IsValid(encoded, out var size) && size is >= 1 and <= 128 &&
            Base64Url.EncodeToString(Base64Url.DecodeFromChars(encoded)) == encoded
                ? new(encoded, IsBinary: true)
                : null;
    }

    private static byte[]? ReadLoginTokenHash(HashSet<string> worldHashes)
    {
        var token = Environment.GetEnvironmentVariable(LoginTokenVariable);
        if (token is null)
        {
            return null;
        }

        if (token.Length < 32 || !IsValidToken(token))
        {
            throw new DevelopmentHostException($"A valid login token of at least 32 characters is required in {LoginTokenVariable}.");
        }

        var hash = HashToken(token);
        if (worldHashes.Contains(Convert.ToHexString(hash)))
        {
            throw new DevelopmentHostException("The login token must be distinct from the world directory tokens.");
        }

        return hash;
    }

    private static bool HasBearerToken(HttpRequest request, byte[] expectedHash)
    {
        const string scheme = "Bearer ";
        var authorization = request.Headers.Authorization;
        if (authorization.Count != 1 || authorization[0] is not { } header ||
            !header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = header[scheme.Length..];
        return IsValidToken(token) && CryptographicOperations.FixedTimeEquals(expectedHash, HashToken(token));
    }

    private static bool TryReadInstance(HttpRequest request, out Guid instanceId)
    {
        instanceId = default;
        var instance = request.Headers[InstanceHeader];
        return instance.Count == 1 && Guid.TryParseExact(instance[0], "D", out instanceId) && instanceId != Guid.Empty;
    }

    private static bool HasNoBody(HttpRequest request) =>
        request.ContentLength is null or 0 && !request.Headers.ContainsKey("Transfer-Encoding");

    private static byte[] HashToken(string token) => SHA256.HashData(Encoding.ASCII.GetBytes(token));

    private static WorldEntry ToEntry(WorldConfiguration world) => new(
        world.WorldId, world.AdvertisedName, new WorldEndpoint(world.Listener.Address.ToString(), world.Listener.Port));

    private sealed record Registration(WorldConfiguration World, byte[] TokenHash);

    private sealed record WorldEntry(string world_id, string advertised_name, WorldEndpoint listener);

    private sealed record WorldEndpoint(string address, int port);
}
