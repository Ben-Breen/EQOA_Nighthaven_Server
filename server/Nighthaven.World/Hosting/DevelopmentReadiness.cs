using System.Diagnostics;
using Nighthaven.World.Discovery;
using Nighthaven.World.Persistence;
using Nighthaven.World.WorldDirectory;

namespace Nighthaven.World.Hosting;

internal sealed class DevelopmentReadiness(
    MySqlReadinessProbe? mysql,
    DevelopmentDirectoryRegistration? registration)
{
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(1);
    private DependencyState current = new(mysql is null ? null : "pending", registration is null ? null : "pending");

    public DependencyState Current => Volatile.Read(ref current);

    public void WaitForServices(bool discovery) => current = current with
        { Updater = "pending", Authentication = "pending", Discovery = discovery ? "pending" : null };

    public async Task MonitorAsync(CancellationToken stopping, WorldHostLog log, ManagedServices? services, DiscoveryHost? discovery)
    {
        if (mysql is null)
        {
            return;
        }

        var discoveryStatus = discovery is null ? null : "ready";
        var discoveryChecked = Stopwatch.GetTimestamp();
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                var status = await mysql.CheckAsync(stopping);
                (string? Updater, string? Authentication) checks = services is null
                    ? (null, null) : await services.CheckAsync(stopping);
                if (discovery is not null && Stopwatch.GetElapsedTime(discoveryChecked) >= TimeSpan.FromSeconds(5))
                {
                    try
                    {
                        await discovery.CheckAsync(stopping);
                        discoveryStatus = "ready";
                    }
                    catch (DevelopmentHostException)
                    {
                        discoveryStatus = "unavailable";
                    }
                    discoveryChecked = Stopwatch.GetTimestamp();
                }
                var next = new DependencyState(status, null, checks.Updater, checks.Authentication, discoveryStatus);
                if (registration is null)
                {
                    Publish(next, log);
                }
                else if (next.IsReady)
                {
                    var result = await registration.RenewAsync(stopping);
                    Publish(next with { Directory = result }, log);
                }
                else
                {
                    Publish(next with { Directory = status == MySqlReadinessProbe.Ready ? "waiting_for_services" : "waiting_for_mysql" }, log);
                    await registration.WithdrawAsync(stopping);
                }

                await Task.Delay(ProbeInterval, stopping);
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        finally
        {
            if (registration is not null)
            {
                await registration.WithdrawAsync(CancellationToken.None);
            }
        }
    }

    private void Publish(DependencyState next, WorldHostLog log)
    {
        var previous = Current;
        Volatile.Write(ref current, next);
        if (previous != next)
        {
            if (previous.Updater != next.Updater && (previous.Updater != "pending" || next.Updater != "ready"))
            {
                log.Write(next.Updater!, subsystem: "updater");
            }
            if (previous.Authentication != next.Authentication && (previous.Authentication != "pending" || next.Authentication != "ready"))
            {
                log.Write(next.Authentication!, subsystem: "authentication");
            }
            if (previous.Discovery != next.Discovery && (previous.Discovery != "pending" || next.Discovery != "ready"))
            {
                log.Write(next.Discovery!, subsystem: "discovery");
            }
            log.Write(next.IsReady ? "ready" : "not_ready", next.MySql, next.Directory);
        }
    }
}

internal sealed record DependencyState(string? MySql, string? Directory, string? Updater = null, string? Authentication = null,
    string? Discovery = null)
{
    public bool IsReady => (MySql is null or MySqlReadinessProbe.Ready) &&
        (Directory is null or DevelopmentDirectoryRegistration.Registered) &&
        (Updater is null or "ready") && (Authentication is null or "ready") && (Discovery is null or "ready");
}
