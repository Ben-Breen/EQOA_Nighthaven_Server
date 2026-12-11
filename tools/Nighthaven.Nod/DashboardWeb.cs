using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Nighthaven.Nod;

internal static class DashboardWeb
{
    public static async Task<int> RunAsync(int port, DashboardMonitor monitor)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
            options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(15);
            options.Limits.MaxConcurrentConnections = 32;
            options.Listen(IPAddress.Loopback, port, endpoint => endpoint.Protocols = HttpProtocols.Http1);
        });

        await using var app = builder.Build();
        var current = monitor.Initial();
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        app.Use(async (context, next) =>
        {
            // An untrusted hostname must not resolve to this loopback-only dashboard.
            var host = context.Request.Host;
            if (host.Host != "127.0.0.1" || host.Port.GetValueOrDefault(80) != port)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            await next(context);
        });
        MapPage(app, "/", "index.html", "text/html; charset=utf-8");
        MapPage(app, "/dashboard.css", "dashboard.css", "text/css; charset=utf-8");
        MapPage(app, "/dashboard.js", "dashboard.js", "text/javascript; charset=utf-8");
        app.MapGet("/api/status", () => Results.Json(Volatile.Read(ref current), json));

        try
        {
            await app.StartAsync();
        }
        catch (IOException)
        {
            Console.Error.WriteLine("NOD could not open the requested loopback dashboard port.");
            return 1;
        }

        Console.WriteLine($"NOD dashboard http://127.0.0.1:{port}");
        var collecting = CollectAsync(app.Lifetime.ApplicationStopping);
        try
        {
            await app.WaitForShutdownAsync();
        }
        finally
        {
            app.Lifetime.StopApplication();
            await collecting;
        }
        return 0;

        async Task CollectAsync(CancellationToken stopping)
        {
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
                do
                {
                    Volatile.Write(ref current, await monitor.CollectAsync(stopping));
                } while (await timer.WaitForNextTickAsync(stopping));
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
            }
        }
    }

    private static void MapPage(WebApplication app, string route, string name, string mediaType)
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Nighthaven.Nod.Dashboard.{name}")!;
        using var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        var content = bytes.ToArray();
        app.MapGet(route, () => Results.Bytes(content, mediaType));
    }
}
