using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nighthaven.World.Configuration;
using Nighthaven.World.Discovery;
using Nighthaven.World.Persistence;
using Nighthaven.World.WorldDirectory;
using Nighthaven.Diagnostics;
using MySqlConnector;

namespace Nighthaven.World.Hosting;

internal sealed class DevelopmentHostException(string message) : Exception(message);

internal static class WorldHost
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    public static async Task RunAsync(
        WorldConfiguration settings, int healthPort, bool development, bool requireMySql, int? directoryPort,
        ServicePlan? plan, OperatorAuthentication? operators, bool stopOnInputClose)
    {
        if (development && settings.Profile != "development")
        {
            throw new DevelopmentHostException("The development host requires the development profile.");
        }

        if (!development && settings.Profile is not ("testing" or "production"))
        {
            throw new DevelopmentHostException("--run-world requires the testing or production profile.");
        }

        var hostName = development ? "Development host" : "World host";
        if (plan?.ClientAddress is { } clientAddress)
        {
            settings = settings with { Listener = settings.Listener with { Address = ClientEndpoint.Parse(clientAddress) } };
        }
        if (plan?.Discovery is { } discoveryPlan)
        {
            if (directoryPort is not null)
            {
                throw new DevelopmentHostException("Native discovery uses its own world list. Start it without --directory-port.");
            }
            settings = settings with { Listener = settings.Listener with { Port = discoveryPlan.SelectedWorldPort } };
        }
        if (!IPAddress.IsLoopback(settings.Listener.Address))
        {
            if (settings is not { WorldId: "grease_monkey", Profile: "testing" })
            {
                throw new DevelopmentHostException($"{hostName} requires a loopback listener address outside Grease-Monkey testing.");
            }
            ClientEndpoint.Validate(settings.Listener.Address);
        }

        MySqlReadinessProbe? mysql = null;
        if (!development || requireMySql)
        {
            if (!MySqlReadinessProbe.TryGetLoopbackAddress(settings.Database.Host, out var address))
            {
                throw new DevelopmentHostException($"{hostName} MySQL readiness requires a loopback database host.");
            }

            mysql = new MySqlReadinessProbe(settings, address);
        }

        if (directoryPort is not null && (settings.Listener.Address.AddressFamily != AddressFamily.InterNetwork ||
            !IPAddress.IsLoopback(settings.Listener.Address)))
        {
            throw new DevelopmentHostException("Directory registration requires an IPv4 loopback listener.");
        }

        using var registration = directoryPort is { } port
            ? new DevelopmentDirectoryRegistration(settings.WorldId, port,
                new IPEndPoint(settings.Listener.Address, settings.Listener.Port))
            : null;
        var readiness = new DevelopmentReadiness(mysql, registration);

        try
        {
            using var lease = WorldHostLog.AcquireDirectory(settings.Logging.Directory, settings.WorldId);
            await using var log = new WorldHostLog(settings.Logging.Directory, settings.WorldId, !development);
            log.Write("starting");
            try
            {
                var workerAddress = ClientEndpoint.IsPrivateAddress(settings.Listener.Address) ? settings.Listener.Address : IPAddress.Loopback;
                await using var services = plan is not null ? new ManagedServices(plan, log, workerAddress) : null;
                await RunHostAsync(settings, healthPort, readiness, log, services, operators, hostName,
                    development ? "development_host" : "world_host", stopOnInputClose, plan?.Discovery);
            }
            catch (DevelopmentHostException)
            {
                log.Write("startup_failed", "startup_error");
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
        WorldConfiguration settings, int healthPort, DevelopmentReadiness readiness, WorldHostLog log,
        ManagedServices? services, OperatorAuthentication? operators, string hostName, string healthScope, bool stopOnInputClose,
        DiscoveryPlan? discoveryPlan)
    {
        var native = settings.NativeCommands;
        var gm = operators?.GmAuthority is null ? null : new GmDutyCommands(settings.WorldId,
            new GmCommandAudit(settings.Logging.Directory, native?.AuditRetentionDays ?? 0), TimeProvider.System, native?.Duty);
        NativeSlashCommands? commands = null;
        if (native is { Enabled: true } or { ObserveChat: true })
        {
            if (discoveryPlan is null) throw new DevelopmentHostException("Native command rehearsal requires managed UDP discovery.");
            if (native.GmEnabled && gm is null)
                throw new DevelopmentHostException("Native GM commands require the pinned operator HTTPS endpoint and GM authority.");
            commands = new NativeSlashCommands(settings.WorldId, native,
                new CityStaffRuntime(settings.Logging.Directory, ReportEntry, settings.CoachTravel?.Placements), gm,
                operators?.GmAuthority is { } authority ? authority.ReadActiveAsync : null,
                operators is null ? null : operators.HasAccountReference, TimeProvider.System,
                (status, reason) => log.Write(status, reason, subsystem: "native_commands"));
        }
        using var discovery = discoveryPlan is { } plan
            ? DiscoveryHost.Open(settings, plan.LobbyPort, ReportEntry, commands, operators?.GmAuthority,
                (status, reason) => log.Write(status, reason, subsystem: "character_creation")) : null;
        using var udp = discovery is null ? BindUdp(settings.Listener) : null;
        if (healthScope == "world_host")
        {
            log.Write("bound", subsystem: "world_listener");
        }
        if (services is not null)
        {
            readiness.WaitForServices(discovery is not null);
        }
        await using var app = BuildHealthHost(settings, healthPort, readiness, healthScope, operators, log.Diagnostics, gm, commands);
        void ReportEntry(string status, string reason) => log.Write(status, reason, subsystem: "world_entry");
        var lifetime = app.Lifetime;
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = lifetime.ApplicationStopping.Register(stopping.SetResult);

        Task? monitoring = null;
        Task? discoveryServer = null;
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
                    ? $"{hostName} started for {settings.WorldId}. Checking dependencies."
                    : $"{hostName} ready for {settings.WorldId}.");
                if (Console.IsInputRedirected)
                {
                    _ = Task.Run(() => WaitForStopCommand(lifetime, stopOnInputClose));
                }

                if (checkingDependencies)
                {
                    if (services is not null)
                    {
                        await services.StartAsync(lifetime.ApplicationStopping);
                    }
                    if (discovery is not null)
                    {
                        log.Write("starting", subsystem: "discovery");
                        try
                        {
                            await discovery.CheckAsync(lifetime.ApplicationStopping);
                        }
                        catch (DevelopmentHostException)
                        {
                            log.Write("startup_failed", "database_unavailable", subsystem: "discovery");
                            throw;
                        }
                        discoveryServer = discovery.RunAsync(lifetime.ApplicationStopping);
                        log.Write("ready", subsystem: "discovery");
                    }
                    monitoring = readiness.MonitorAsync(lifetime.ApplicationStopping, log, services, discovery);
                }
            }

            if (discoveryServer is not null && monitoring is not null)
            {
                if (await Task.WhenAny(stopping.Task, monitoring, discoveryServer) == discoveryServer &&
                    !lifetime.ApplicationStopping.IsCancellationRequested)
                {
                    log.Write("exited", subsystem: "discovery");
                    throw new DevelopmentHostException("Discovery stopped accepting UDP traffic.");
                }
            }
            else if (monitoring is null)
            {
                await stopping.Task;
            }
            else
            {
                await Task.WhenAny(stopping.Task, monitoring);
            }
        }
        catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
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
                if (discoveryServer is not null)
                {
                    try { await discoveryServer; }
                    catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested) { }
                    log.Write("stopped", subsystem: "discovery");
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
        WorldConfiguration settings, int healthPort, DevelopmentReadiness readiness, string healthScope,
        OperatorAuthentication? operators, DiagnosticSession diagnostics, GmDutyCommands? gm, NativeSlashCommands? commands)
    {
        // The empty builder keeps appsettings and ASPNETCORE/Kestrel environment endpoints
        // out of the health listener configuration.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);
        builder.Services.AddRouting();
        if (operators is { WebAuthnEnabled: true })
        {
            OperatorPasskeyEndpoints.Configure(builder, operators, settings.Logging.Directory);
        }
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            var healthAddress = IPAddress.IsLoopback(settings.Listener.Address) ? settings.Listener.Address : IPAddress.Loopback;
            options.Listen(healthAddress, healthPort, endpoint => endpoint.Protocols = HttpProtocols.Http1);
            if (operators is not null)
            {
                options.Listen(IPAddress.Loopback, operators.Port, endpoint =>
                {
                    endpoint.Protocols = HttpProtocols.Http1;
                    endpoint.UseHttps(https =>
                    {
                        https.ServerCertificate = operators.ServerCertificate;
                        https.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
                        https.ClientCertificateValidation = (certificate, _, _) => operators.FindOperator(certificate) is not null;
                    });
                });
            }
        });

        var app = builder.Build();
        if (operators is not null)
        {
            NodConsole.Map(app, operators, webAuthnEnabled: operators.WebAuthnEnabled, nativeDutyEnabled: commands?.GmEnabled == true);
            if (operators.WebAuthnEnabled)
            {
                OperatorPasskeyEndpoints.Map(app, operators);
            }
            app.MapGet(OperatorApiPaths.WorldStatus, (HttpContext context) =>
            {
                if (context.Connection.LocalPort != operators.Port ||
                    operators.FindOperator(context.Connection.ClientCertificate) is not { } identity)
                {
                    return Results.NotFound();
                }
                context.Response.Headers.CacheControl = "no-store";
                var dependencies = readiness.Current;
                return Results.Json(new { schema_version = 1, world_id = settings.WorldId, operator_id = identity.Id,
                    status = dependencies.IsReady && !app.Lifetime.ApplicationStopping.IsCancellationRequested ? "ready" : "not_ready",
                    process_id = Environment.ProcessId,
                    mysql_status = dependencies.MySql, directory_status = dependencies.Directory,
                    updater_status = dependencies.Updater, authentication_status = dependencies.Authentication,
                    discovery_status = dependencies.Discovery });
            });
            if (operators.GmAuthority is { } authority)
            {
                GmCommandEndpoints.Map(app, operators, settings.WorldId, gm!, commands,
                    operators.WebAuthnEnabled ? OperatorPasskeyEndpoints.TryConsumeProof : null);
                app.MapGet(OperatorApiPaths.GmAuthorization, async (HttpContext context) =>
                {
                    if (context.Connection.LocalPort != operators.Port ||
                        operators.FindOperator(context.Connection.ClientCertificate) is not { } actor)
                    {
                        return Results.NotFound();
                    }
                    context.Response.Headers.CacheControl = "no-store";
                    if (actor.AccountReference is not { } accountId)
                    {
                        return Results.Json(new { error = "denied", reason = "account_not_associated",
                            request_id = Guid.NewGuid() }, statusCode: StatusCodes.Status403Forbidden);
                    }

                    try
                    {
                        var current = await authority.ReadActiveAsync(accountId, settings.WorldId, context.RequestAborted);
                        return current is null ? Results.Json(new { error = "denied", reason = "no_active_world_grant",
                            request_id = Guid.NewGuid() }, statusCode: StatusCodes.Status403Forbidden) : Results.Json(new
                        {
                            schema_version = 1, operator_id = actor.Id, world_id = settings.WorldId,
                            role = current.Role, authorization_version = current.Version, capabilities = current.Capabilities
                        });
                    }
                    catch (Exception error) when (error is MySqlException or InvalidOperationException or IOException or TimeoutException or AuthenticationException)
                    {
                        return Results.Json(new { error = "authority_unavailable", reason = GmCommandEndpoints.AuthorityFailure(error),
                            request_id = Guid.NewGuid() }, statusCode: StatusCodes.Status503ServiceUnavailable);
                    }
                });
            }
            app.MapGet(OperatorApiPaths.Diagnostics, (HttpContext context) =>
            {
                if (context.Connection.LocalPort != operators.Port ||
                    operators.FindOperator(context.Connection.ClientCertificate) is null)
                {
                    return Results.NotFound();
                }
                context.Response.Headers.CacheControl = "no-store";
                var query = context.Request.Query;
                var after = 0L;
                var limit = 50;
                if ((query.TryGetValue("after", out var cursor) && (cursor.Count != 1 ||
                     !long.TryParse(cursor[0], NumberStyles.None, CultureInfo.InvariantCulture, out after))) ||
                    (query.TryGetValue("limit", out var count) && (count.Count != 1 ||
                     !int.TryParse(count[0], NumberStyles.None, CultureInfo.InvariantCulture, out limit) ||
                     limit is < 1 or > DiagnosticSession.HistoryCapacity)))
                {
                    return Results.BadRequest();
                }

                using var process = Process.GetCurrentProcess();
                return Results.Json(new
                {
                    schema_version = 1,
                    world_id = settings.WorldId,
                    process_id = Environment.ProcessId,
                    instance_id = diagnostics.InstanceId,
                    uptime_ms = diagnostics.ElapsedMilliseconds,
                    working_set_bytes = Environment.WorkingSet,
                    cpu_time_ms = process.TotalProcessorTime.TotalMilliseconds,
                    dropped_deliveries = diagnostics.DroppedDeliveries,
                    failed_sinks = diagnostics.FailedSinks,
                    events = diagnostics.ReadRecent(after, limit)
                }, DiagnosticEvent.Json);
            });
            DeveloperOperatorEndpoints.Map(app, settings, readiness, diagnostics, operators, commands);
        }
        app.MapGet("/health/live", (HttpContext context) =>
            Health(context, settings.WorldId, healthScope, "live", StatusCodes.Status200OK));
        app.MapGet("/health/ready", (HttpContext context) =>
        {
            var dependencies = readiness.Current;
            var ready = app.Lifetime.ApplicationStarted.IsCancellationRequested &&
                !app.Lifetime.ApplicationStopping.IsCancellationRequested && dependencies.IsReady;
            return ready
                ? Health(context, settings.WorldId, healthScope, "ready", StatusCodes.Status200OK, dependencies)
                : Health(context, settings.WorldId, healthScope, "not_ready", StatusCodes.Status503ServiceUnavailable, dependencies);
        });
        return app;
    }

    private static IResult Health(
        HttpContext context, string worldId, string scope, string status, int statusCode, DependencyState? dependencies = null)
    {
        context.Response.Headers.CacheControl = "no-store";
        object report = dependencies switch
        {
            { Updater: not null } managed => new { world_id = worldId, scope, status, process_id = Environment.ProcessId, mysql_status = managed.MySql,
                directory_status = managed.Directory, updater_status = managed.Updater, authentication_status = managed.Authentication,
                discovery_status = managed.Discovery },
            { MySql: not null } world => new { world_id = worldId, scope, status, process_id = Environment.ProcessId, mysql_status = world.MySql,
                directory_status = world.Directory },
            _ => new { world_id = worldId, scope, status, process_id = Environment.ProcessId }
        };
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

    private static void WaitForStopCommand(IHostApplicationLifetime lifetime, bool stopOnInputClose)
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
        if (stopOnInputClose)
        {
            lifetime.StopApplication();
        }
    }
}
