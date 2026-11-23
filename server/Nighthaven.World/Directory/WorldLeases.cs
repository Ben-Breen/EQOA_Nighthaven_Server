namespace Nighthaven.World.WorldDirectory;

internal sealed class WorldLeases
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(6);

    private readonly object sync = new();
    private readonly Dictionary<string, Lease> leases = new(StringComparer.Ordinal);

    public bool Update(string worldId, Guid instanceId, bool withdraw)
    {
        lock (sync)
        {
            var now = TimeProvider.System.GetTimestamp();
            if (leases.TryGetValue(worldId, out var lease) && IsActive(lease, now) && lease.InstanceId != instanceId)
            {
                return false;
            }

            if (withdraw)
            {
                leases.Remove(worldId);
            }
            else
            {
                leases[worldId] = new Lease(instanceId, now);
            }

            return true;
        }
    }

    public bool IsReady(string worldId)
    {
        lock (sync)
        {
            return leases.TryGetValue(worldId, out var lease) && IsActive(lease, TimeProvider.System.GetTimestamp());
        }
    }

    public string[] ReadyWorldIds()
    {
        lock (sync)
        {
            var now = TimeProvider.System.GetTimestamp();
            return leases.Where(pair => IsActive(pair.Value, now))
                .Select(pair => pair.Key)
                .Order(StringComparer.Ordinal)
                .ToArray();
        }
    }

    private static bool IsActive(Lease lease, long now) =>
        TimeProvider.System.GetElapsedTime(lease.Renewed, now) < LeaseDuration;

    private sealed record Lease(Guid InstanceId, long Renewed);
}
