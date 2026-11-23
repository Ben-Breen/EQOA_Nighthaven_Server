using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nighthaven.World.Configuration;
using Nighthaven.World.Persistence;
using Nighthaven.World.WorldDirectory;

namespace Nighthaven.World.Hosting;

internal sealed class DevelopmentHostException(string message) : Exception(message);

internal static class DevelopmentWorldHost
{
    private const string HealthScope = "development_host";
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    public static async Task RunAsync(
        WorldConfiguration settings, int healthPort, bool requireMySql, int? directoryPort)
    {
        if (settings.Profile != "development")
        {
            throw new DevelopmentHostException("The development host requires the development profile.");
        }

        if (!IPAddress.IsLoopback(settings.Listener.Address))
        {
            throw new DevelopmentHostException("The development host requires a loopback listener address.");
        }

        MySqlReadinessProbe? mysql = null;
        if (requireMySql)
        {
            if (!MySqlReadinessProbe.TryGetLoopbackAddress(settings.Database.Host, out var address))
            {
                throw new DevelopmentHostException("Development MySQL readiness requires a loopback database host.");
            }

            mysql = new MySqlReadinessProbe(settings, address);
        }

        if (directoryPort is not null && settings.Listener.Address.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new DevelopmentHostException("Development directory registration requires an IPv4 loopback listener.");
        }

        using var registration = directoryPort is { } port
            ? new DevelopmentDirectoryRegistration(settings.WorldId, port,
                new IPEndPoint(settings.Listener.Address, settings.Listener.Port))
            : null;
        var readiness = new DevelopmentReadiness(mysql, registration);

        try
        {
            using var lease = WorldHostLog.AcquireDirectory(settings.Logging.Directory, settings.WorldId);
            using var log = new WorldHostLog(settings.Logging.Directory, settings.WorldId);
            log.Write("starting");
            try
            {
                await RunHostAsync(settings, healthPort, readiness, log);
            }
            catch (DevelopmentHostException error)
            {
                log.Write("startup_failed", error.Message);
                throw;
            }

            log.Write("stopped");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DevelopmentHostException("The world log directory is unavailable, unwritable, or already in use.");
        }
    }

    private static async Task RunHostAsync(
        WorldConfiguration settings, int healthPort, DevelopmentReadiness readiness, WorldHostLog log)
    {
        using var udp = BindUdp(settings.Listener);
        await using var app = BuildHealthHost(settings, healthPort, readiness);
        var lifetime = app.Lifetime;
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = lifetime.ApplicationStopping.Register(stopping.SetResult);

        Task? monitoring = null;
        try
        {
            await app.StartAsync(lifetime.ApplicationStopping);
        }
        catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            log.Write("stopping");
            return;
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            throw new DevelopmentHostException("The HTTP health listener could not bind.");
        }

        try
        {
            if (!lifetime.ApplicationStopping.IsCancellationRequested)
            {
                var checkingDependencies = readiness.Current.MySql is not null;
                log.Write(checkingDependencies ? "started" : "ready");
                Console.WriteLine(checkingDependencies
                    ? $"Development host started for {settings.WorldId}. Checking dependencies."
                    : $"Development host ready for {settings.WorldId}.");
                if (Console.IsInputRedirected)
                {
                    _ = Task.Run(() => WaitForStopCommand(lifetime));
                }

                if (checkingDependencies)
                {
                    monitoring = readiness.MonitorAsync(lifetime.ApplicationStopping, log);
                }
            }

            if (monitoring is null)
            {
                await stopping.Task;
            }
            else
            {
                await Task.WhenAny(stopping.Task, monitoring);
            }
        }
        finally
        {
            lifetime.StopApplication();
            try
            {
                if (monitoring is not null)
                {
                    await monitoring;
                }
            }
            finally
            {
                log.Write("stopping");
                await app.StopAsync();
            }
        }
    }

    private static WebApplication BuildHealthHost(
        WorldConfiguration settings, int healthPort, DevelopmentReadiness readiness)
    {
        // The empty builder keeps appsettings and ASPNETCORE/Kestrel environment endpoints
        // out of the development listener configuration.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);
        builder.Services.AddRouting();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            options.Listen(settings.Listener.Address, healthPort, endpoint => endpoint.Protocols = HttpProtocols.Http1);
        });

        var app = builder.Build();
        app.MapGet("/health/live", (HttpContext context) =>
            Health(context, settings.WorldId, "live", StatusCodes.Status200OK));
        app.MapGet("/health/ready", (HttpContext context) =>
        {
            var dependencies = readiness.Current;
            var ready = app.Lifetime.ApplicationStarted.IsCancellationRequested &&
                !app.Lifetime.ApplicationStopping.IsCancellationRequested && dependencies.IsReady;
            return ready
                ? Health(context, settings.WorldId, "ready", StatusCodes.Status200OK, dependencies)
                : Health(context, settings.WorldId, "not_ready", StatusCodes.Status503ServiceUnavailable, dependencies);
        });
        return app;
    }

    private static IResult Health(
        HttpContext context, string worldId, string status, int statusCode, DependencyState? dependencies = null)
    {
        context.Response.Headers.CacheControl = "no-store";
        object report = dependencies?.MySql is { } mysql
            ? new { world_id = worldId, scope = HealthScope, status, mysql_status = mysql, directory_status = dependencies.Directory }
            : new { world_id = worldId, scope = HealthScope, status };
        return Results.Json(report, statusCode: statusCode);
    }

    private static Socket BindUdp(ListenerSettings listener)
    {
        Socket? socket = null;
        try
        {
            socket = new Socket(listener.Address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(listener.Address, listener.Port));
            return socket;
        }
        catch (SocketException error)
        {
            socket?.Dispose();
            throw new DevelopmentHostException($"The UDP listener could not bind ({error.SocketErrorCode}).");
        }
    }

    private static void WaitForStopCommand(IHostApplicationLifetime lifetime)
    {
        try
        {
            // Console.In can block synchronously. Keep this reader off the shutdown path.
            while (!lifetime.ApplicationStopping.IsCancellationRequested && Console.ReadLine() is { } command)
            {
                if (command == "stop")
                {
                    lifetime.StopApplication();
                    return;
                }
            }
        }
        catch (IOException)
        {
            // Closed input leaves the normal host lifetime in control.
        }
    }
}
