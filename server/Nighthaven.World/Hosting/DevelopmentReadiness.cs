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

    public async Task MonitorAsync(CancellationToken stopping, WorldHostLog log)
    {
        if (mysql is null)
        {
            return;
        }

        try
        {
            while (!stopping.IsCancellationRequested)
            {
                var status = await mysql.CheckAsync(stopping);
                if (registration is null)
                {
                    Publish(new DependencyState(status, null), log);
                }
                else if (status == MySqlReadinessProbe.Ready)
                {
                    var result = await registration.RenewAsync(stopping);
                    Publish(new DependencyState(status, result), log);
                }
                else
                {
                    Publish(new DependencyState(status, "waiting_for_mysql"), log);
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
            log.Write(next.IsReady ? "ready" : "not_ready", next.MySql, next.Directory);
        }
    }
}

internal sealed record DependencyState(string? MySql, string? Directory)
{
    public bool IsReady => (MySql is null or MySqlReadinessProbe.Ready) &&
        (Directory is null or DevelopmentDirectoryRegistration.Registered);
}
