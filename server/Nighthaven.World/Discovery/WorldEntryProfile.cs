using System.Text;
using static Nighthaven.World.Discovery.CharacterRoster;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

// First-load state from the private W06/W07 rehearsals. The test host can supply
// a saved position while the remaining fields use synthetic test defaults.
internal sealed class WorldEntryProfile
{
    internal const int InitializationSequence = 8;
    private const int FragmentSize = 1156;
    private const int Health = 60;
    private const int MaximumHealth = 80;
    private const int Power = 15;
    private const int MaximumPower = 40;
    private const float MovementSpeed = 8.833333f;
    private readonly Row character;
    private readonly int[] appearance;
    private readonly Spawn spawn;

    internal WorldEntryProfile(Row character, Spawn? candidate = null)
    {
        this.character = character;
        var (name, fields, _) = Decode(character.Creation ?? throw new FormatException());
        if (name != character.Name || character.Id <= 0) throw new FormatException();
        appearance = fields;
        spawn = candidate ?? (fields[1] switch
        {
            3 => new(0, 23677.9f, 25.3447f, 6390.02f, 1.93538f),
            9 => new(1, 9377.67f, 53.1885f, 7385.81f, -1.53102f),
            _ => new(0, 18216.6f, 75.5557f, 7294.82f, -2.91637f)
        });
    }

    internal byte World => spawn.World;
    internal Spawn StartingPosition => spawn;

    internal IReadOnlyList<byte[]> InitializationFrames()
    {
        var payload = Initialization();
        var frames = new List<byte[]>(15);
        using var buffer = new MemoryStream();
        using var body = new BinaryWriter(buffer);
        void Add(ushort opcode, Action<BinaryWriter>? write = null)
        {
            buffer.SetLength(0);
            body.Write(opcode);
            write?.Invoke(body);
            frames.Add(Reliable((ushort)(frames.Count + 1), buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        }
        static void WriteClock(BinaryWriter body)
        {
            body.Write(0UL);
            body.Write(720000UL);
        }

        Add(0x07d1, body => body.Write(3u));
        Add(0x0013, WriteClock);
        Add(0x07e0);
        for (var offset = 0; offset < payload.Length; offset += FragmentSize)
        {
            var length = Math.Min(FragmentSize, payload.Length - offset);
            var final = offset + length == payload.Length;
            var frame = Reliable((ushort)(frames.Count + 1), payload.AsSpan(offset, length));
            if (!final) frame[0] = 0xfa;
            frames.Add(frame);
        }
        if (frames.Count != InitializationSequence) throw new InvalidOperationException("Unexpected world initialization fragment count.");

        for (var number = 0; number < 3; number++)
        {
            Add(0x0046, body =>
            {
                body.Write(9000 + number);
                WriteWide(body, "Nighthaven lab world-entry test.");
            });
        }
        foreach (var line in new[] { "Nighthaven laboratory.", "World entry under observation." })
        {
            Add(0x0a7b, body =>
            {
                WriteWide(body, line);
                body.Write(new byte[] { 255, 255, 255 });
            });
        }
        frames.Add([0xf9, 1, (byte)(frames.Count + 1), 0, 0x12]);
        Add(0x0013, WriteClock);
        return frames;
    }

    private byte[] Initialization()
    {
        using var buffer = new MemoryStream();
        using var body = new BinaryWriter(buffer);
        body.Write((ushort)0x000d);
        body.Write((byte)0);
        WriteAscii(body, @"data\tunaria.esf");
        WriteSigned(buffer, character.Id);
        WriteAscii(body, character.Name);
        foreach (var field in new[] { 2, 1, 0 }) WriteSigned(buffer, appearance[field]); // Class, race, level
        body.Write(new byte[] { 0, 0, 255 }); // Experience, debt, breath
        foreach (var value in new[] { 0, 0, 20, 255, spawn.World }) WriteSigned(buffer, value);
        foreach (var value in new[] { spawn.X, spawn.Y, spawn.Z, spawn.Heading, 0f, 0f }) body.Write(value);

        // The observed client layout traversed 24 four-slot text sets. Keep the
        // independently authored filler from the verified private load fixture.
        WriteSigned(buffer, 24);
        for (var set = 0; set < 24; set++)
        {
            WriteSigned(buffer, set);
            for (var slot = 0; slot < 4; slot++)
            {
                WriteSigned(buffer, slot);
                WriteWide(body, FormattableString.Invariant($"Lab {set:00}/{slot:00} ") +
                    (set * 4 + slot < 50 ? "." : ""));
                WriteWide(body, "Lab sample!");
            }
        }

        body.Write(0u);
        body.Write(uint.MaxValue);
        body.Write(0u); // Quest count
        body.Write(new byte[10]); // Inventory and bank counts and metadata
        body.Write(new byte[5]); // Lots, bids, bank flag, corpse flag and abilities
        body.Write(MovementSpeed);
        body.Write(0u); // Craft token
        body.Write(new byte[96]); // Six craft slots
        body.Write(0u); // Mastery token
        body.Write(new byte[4]);
        body.Write(MovementSpeed);
        body.Write(new byte[29 + 7]); // Mastery stats and bonuses
        return buffer.ToArray();
    }

    internal byte[] Avatar(uint entityId) =>
        WorldCreatureWire.Baseline(0, 1, entityId, character.Name, spawn, ModelFor(appearance[3], appearance[1]),
            (byte)(255 * Health / MaximumHealth),
            [(byte)appearance[4], (byte)appearance[5], (byte)appearance[6], (byte)appearance[7]],
            [(byte)appearance[0], 0, 2, 1, (byte)appearance[1], (byte)appearance[2]]);

    internal static byte[] Hud()
    {
        const int fields = 29;
        Span<byte> data = stackalloc byte[2 * fields * sizeof(uint) + 1];
        data.Clear();
        var values = new uint[] { Health, MaximumHealth, Power, MaximumPower };
        for (var i = 0; i < values.Length; i++)
        {
            W32(data[((7 + i) * sizeof(uint))..], values[i]);
            W32(data[((7 + i + fields) * sizeof(uint))..], values[i]);
        }
        data[^1] = 255;
        return WorldEntryWire.StateFrame(0x42, data);
    }

    private static void WriteAscii(BinaryWriter body, string text)
    {
        body.Write(text.Length);
        body.Write(Encoding.ASCII.GetBytes(text));
    }

    private static void WriteWide(BinaryWriter body, string text)
    {
        body.Write(text.Length);
        body.Write(Encoding.Unicode.GetBytes(text));
    }

    internal sealed record Spawn(byte World, float X, float Y, float Z, float Heading);
}
