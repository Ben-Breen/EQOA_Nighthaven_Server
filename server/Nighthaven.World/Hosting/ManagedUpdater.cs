using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Nighthaven.World.Hosting;

internal static class ManagedUpdater
{
    public static async Task RunAsync(string manifest, int port, IPAddress clientAddress)
    {
        var health = ManagedChildHealth.Load(port);
        var responses = LoadResponses(manifest);
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            options.Listen(clientAddress, port, endpoint => endpoint.Protocols = HttpProtocols.Http1);
            options.Listen(IPAddress.Loopback, health.Port, endpoint => endpoint.Protocols = HttpProtocols.Http1);
        });

        await using var app = builder.Build();
        app.Run(async context =>
        {
            var request = context.Request;
            context.Response.Headers.CacheControl = "no-store";
            if (context.Connection.LocalPort == health.Port)
            {
                if (HttpMethods.IsGet(request.Method) && request.Path == "/health/ready")
                {
                    await health.Report(context, !app.Lifetime.ApplicationStopping.IsCancellationRequested).ExecuteAsync(context);
                    return;
                }
            }
            else if (context.Connection.LocalPort == port &&
                     ClientEndpoint.IsLocalPeer(clientAddress, context.Connection.RemoteIpAddress) &&
                     HttpMethods.IsGet(request.Method) && !request.QueryString.HasValue &&
                     responses.TryGetValue(request.Path.Value ?? "", out var response))
            {
                context.Response.ContentLength = response.Body.Length;
                context.Response.ContentType = response.ContentType;
                if (response.ContentEncoding is not null)
                {
                    context.Response.Headers.ContentEncoding = response.ContentEncoding;
                }
                await context.Response.Body.WriteAsync(response.Body, context.RequestAborted);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status404NotFound;
        });

        try
        {
            await app.StartAsync();
        }
        catch (IOException)
        {
            throw new DevelopmentHostException("The updater could not bind its client or loopback health listener.");
        }
        ManagedChildHealth.WatchInput(app.Lifetime);
        await app.WaitForShutdownAsync();
    }

    private static Dictionary<string, Response> LoadResponses(string manifest)
    {
        var responses = new Dictionary<string, Response>(StringComparer.Ordinal);
        try
        {
            var routes = JsonSerializer.Deserialize<Route[]>(ReadBounded(manifest, 16 * 1024), new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            });
            if (routes is not { Length: > 0 and <= 64 })
            {
                throw new DevelopmentHostException("The updater manifest requires at least one route and allows at most 64.");
            }

            var available = 64 * 1024 * 1024;
            foreach (var route in routes)
            {
                if (route?.Path is not { Length: > 1 and <= 256 } path || path[0] != '/' || path.Contains("..", StringComparison.Ordinal) ||
                    !path.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '-' or '_') ||
                    string.IsNullOrEmpty(route.File) || route.ContentType is not { Length: > 0 and <= 100 } ||
                    route.ContentType.Any(c => !char.IsAscii(c) || char.IsControl(c)) || route.ContentEncoding is not (null or "gzip"))
                {
                    throw new DevelopmentHostException("The updater manifest contains an invalid route.");
                }
                var body = ReadBounded(Path.GetFullPath(route.File, Path.GetDirectoryName(manifest)!), available);
                available -= body.Length;
                if (!responses.TryAdd(path, new Response(body, route.ContentType, route.ContentEncoding)))
                {
                    throw new DevelopmentHostException("The updater manifest repeats a route.");
                }
            }
            return responses;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new DevelopmentHostException("An updater manifest or payload is unreadable or exceeds its size limit.");
        }
    }

    private static byte[] ReadBounded(string path, int maximum)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > maximum)
        {
            throw new IOException();
        }
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
        {
            throw new IOException();
        }
        return bytes;
    }

    private sealed record Route(string Path, string File, string ContentType, string? ContentEncoding);
    private sealed record Response(byte[] Body, string ContentType, string? ContentEncoding);
}
