namespace Nighthaven.World.Discovery;

// Channels 1–5 carry the stationary actor projection used in the W10/W11 tests.
internal sealed class StaticWorldNpcView(Func<IReadOnlyList<StaticWorldNpc>> readCatalog, TimeProvider clock)
{
    internal StaticWorldNpcView(IReadOnlyList<StaticWorldNpc> catalog, TimeProvider clock) : this(() => catalog, clock) { }
    private const int ChannelCount = 5;
    private const double EnterRadiusSquared = 40 * 40;
    private const double ExitRadiusSquared = 60 * 60;
    private const int SendLimit = 5;
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
    private readonly Channel[] channels = Enumerable.Range(1, ChannelCount).Select(number => new Channel((byte)number)).ToArray();

    internal void Update(WorldEntryProfile.Spawn player, IReadOnlyDictionary<byte, ushort> acknowledgements)
    {
        var catalog = readCatalog();
        foreach (var channel in channels)
        {
            if (channel is { Frame: not null, Attempts: > 0 } &&
                acknowledgements.TryGetValue(channel.Number, out var sequence) && sequence == channel.Sequence)
            {
                channel.Frame = null;
                if (channel.Hiding) channel.Npc = null;
                channel.Hiding = false;
            }
            if (!channel.Hiding && channel.Npc is { } active &&
                (DistanceSquared(player, active.Position) > ExitRadiusSquared || !catalog.Contains(active)))
            {
                channel.Frame = StaticWorldNpcWire.Hidden(channel.Number, ++channel.Sequence);
                channel.Hiding = true;
                channel.Attempts = 0;
            }
        }

        if (channels.All(channel => channel.Npc is not null)) return;
        var candidates = catalog.Select(npc => (Npc: npc, Distance: DistanceSquared(player, npc.Position)))
            .Where(candidate => candidate.Distance <= EnterRadiusSquared)
            .OrderBy(candidate => candidate.Distance).ThenBy(candidate => candidate.Npc.Id);
        foreach (var (npc, _) in candidates)
        {
            if (channels.Any(channel => channel.Npc?.Id == npc.Id)) continue;
            var open = Array.Find(channels, channel => channel.Npc is null);
            if (open is null) break;
            open.Npc = npc;
            open.Frame = StaticWorldNpcWire.Baseline(open.Number, ++open.Sequence, npc);
            open.Attempts = 0;
        }
    }

    internal bool IsDue(long now) => channels.Any(channel => IsDue(channel, now));

    internal byte[] TakeFrames(long now)
    {
        using var frames = new MemoryStream();
        foreach (var channel in channels)
        {
            if (!IsDue(channel, now)) continue;
            frames.Write(channel.Frame!);
            channel.SentAt = now;
            channel.Attempts++;
        }
        return frames.ToArray();
    }

    private bool IsDue(Channel channel, long now) => channel.Frame is not null && channel.Attempts < SendLimit &&
        (channel.Attempts == 0 || clock.GetElapsedTime(channel.SentAt, now) >= RetryInterval);

    private static double DistanceSquared(WorldEntryProfile.Spawn player, WorldEntryProfile.Spawn npc)
    {
        if (player.World != npc.World) return double.PositiveInfinity;
        var x = player.X - npc.X;
        var z = player.Z - npc.Z;
        return (double)x * x + (double)z * z;
    }

    private sealed class Channel(byte number)
    {
        internal byte Number { get; } = number;
        internal ushort Sequence { get; set; }
        internal StaticWorldNpc? Npc { get; set; }
        internal byte[]? Frame { get; set; }
        internal bool Hiding { get; set; }
        internal int Attempts { get; set; }
        internal long SentAt { get; set; }
    }
}
