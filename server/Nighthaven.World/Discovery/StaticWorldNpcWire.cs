using System.Text;

namespace Nighthaven.World.Discovery;

internal static class StaticWorldNpcWire
{
    // W09 used a full creature baseline and a one-byte clear on entity channel 1.
    // W10 confirmed concurrent baselines on channels 1 through 5.
    internal static byte[] Baseline(byte channel, ushort sequence, StaticWorldNpc npc) =>
        WorldCreatureWire.Baseline(channel, sequence, npc.Id, npc.Name, npc.Position,
            CharacterRoster.ModelFor(npc.Gender, npc.Race), 255, [0, 0, 0, 0],
            [1, 1, 0, 1, (byte)npc.Race, 6]);

    internal static byte[] Hidden(byte channel, ushort sequence) =>
        WorldEntryWire.StateFrame(channel, [0], sequence);
}

internal static class WorldCreatureWire
{
    internal static byte[] Baseline(byte channel, ushort sequence, uint entityId, string name,
        WorldEntryProfile.Spawn spawn, int model, byte health, ReadOnlySpan<byte> appearance, ReadOnlySpan<byte> flags)
    {
        using var buffer = new MemoryStream();
        using var body = new BinaryWriter(buffer);
        body.Write((byte)1);
        body.Write(entityId);
        body.Write((byte)130);
        foreach (var axis in new[] { spawn.X, spawn.Y, spawn.Z })
        {
            var position = (int)(axis * 128);
            body.Write(new byte[] { (byte)(position >> 16), (byte)(position >> 8), (byte)position });
        }
        body.Write(unchecked((byte)(int)Math.Round(spawn.Heading * 128 / Math.PI)));
        body.Write((byte)0);
        body.Write(spawn.World);
        body.Write(0UL);
        body.Write((byte)1);
        body.Write(health);
        body.Write(model);
        body.Write(0u);
        body.Write(1f);
        body.Write(new byte[10]); // Stationary movement state
        body.Write(spawn.Y);
        body.Write(spawn.Heading);
        body.Write((byte)0);
        body.Write(uint.MaxValue);
        body.Write(0u);
        body.Write(new byte[24]); // Equipment overlays
        body.Write(new byte[] { 0, 0, 255, 255, 255, 255, 255, 255, 0, 0, 0, 0, 0, 0 });
        body.Write(appearance);
        body.Write(new byte[] { 255, 0 });
        body.Write(0u);
        body.Write((byte)0);
        var encodedName = new byte[24];
        Encoding.ASCII.GetBytes(name, encodedName);
        body.Write(encodedName);
        body.Write(flags);
        body.Write((ushort)0);
        body.Write(uint.MaxValue);
        body.Write(new byte[] { 0, 24, 0, 0, 1, 0 });
        body.Write(0x71727374u);
        return WorldEntryWire.StateFrame(channel, buffer.GetBuffer().AsSpan(0, (int)buffer.Length), sequence);
    }
}
