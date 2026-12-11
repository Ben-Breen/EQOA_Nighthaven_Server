using System.Security.Cryptography;
using System.Text;

namespace Nighthaven.World.WorldDirectory;

internal sealed class WorldLeases
{
    public const int HandoffLifetimeSeconds = 10;
    private const int MaxPendingHandoffs = 4096;
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan HandoffLifetime = TimeSpan.FromSeconds(HandoffLifetimeSeconds);

    private readonly object sync = new();
    private readonly Dictionary<string, Lease> leases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Handoff> handoffs = new(StringComparer.Ordinal);

    public bool Update(string worldId, Guid instanceId, bool withdraw)
    {
        lock (sync)
        {
            var now = TimeProvider.System.GetTimestamp();
            var lease = FindActiveLease(worldId, now);
            if (lease is not null && lease.InstanceId != instanceId)
            {
                return false;
            }

            if (withdraw)
            {
                leases.Remove(worldId);
            }
            else
            {
                leases[worldId] = lease is null
                    ? new Lease(instanceId, Guid.NewGuid(), now)
                    : lease with { Renewed = now };
            }

            return true;
        }
    }

    public bool IsReady(string worldId)
    {
        lock (sync)
        {
            return FindActiveLease(worldId, TimeProvider.System.GetTimestamp()) is not null;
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

    public (string? Token, bool WorldReady) IssueHandoff(string worldId, HandoffAccount account)
    {
        lock (sync)
        {
            var now = TimeProvider.System.GetTimestamp();
            var lease = FindActiveLease(worldId, now);
            if (lease is null)
            {
                return (null, false);
            }

            // Prune before enforcing the cap so departed instances cannot hold slots.
            var stale = handoffs.Where(pair =>
                    HasExpired(pair.Value, now) ||
                    FindActiveLease(pair.Value.WorldId, now)?.Generation != pair.Value.LeaseGeneration)
                .Select(pair => pair.Key)
                .ToArray();
            foreach (var key in stale)
            {
                handoffs.Remove(key);
            }

            if (handoffs.Count >= MaxPendingHandoffs)
            {
                return (null, true);
            }

            var handoff = new Handoff(account, worldId, lease.Generation, now);
            string token;
            do
            {
                token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            } while (!handoffs.TryAdd(HashHandoff(token), handoff));

            return (token, true);
        }
    }

    public HandoffAccount? RedeemHandoff(string worldId, Guid instanceId, string token)
    {
        var hash = HashHandoff(token);
        lock (sync)
        {
            var now = TimeProvider.System.GetTimestamp();
            var lease = FindActiveLease(worldId, now);
            if (lease?.InstanceId != instanceId ||
                !handoffs.TryGetValue(hash, out var handoff) ||
                handoff.WorldId != worldId || handoff.LeaseGeneration != lease.Generation ||
                HasExpired(handoff, now))
            {
                return null;
            }

            handoffs.Remove(hash);
            return handoff.Account;
        }
    }

    private Lease? FindActiveLease(string worldId, long now) =>
        leases.TryGetValue(worldId, out var lease) && IsActive(lease, now) ? lease : null;

    private static bool IsActive(Lease lease, long now) =>
        TimeProvider.System.GetElapsedTime(lease.Renewed, now) < LeaseDuration;

    private static bool HasExpired(Handoff handoff, long now) =>
        TimeProvider.System.GetElapsedTime(handoff.Issued, now) >= HandoffLifetime;

    private static string HashHandoff(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    private sealed record Lease(Guid InstanceId, Guid Generation, long Renewed);

    private sealed record Handoff(HandoffAccount Account, string WorldId, Guid LeaseGeneration, long Issued);

    public sealed record HandoffAccount(string Reference, bool IsBinary);
}
