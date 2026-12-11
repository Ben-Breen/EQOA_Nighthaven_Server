using System.Text;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal enum CoachAction { Talk, Select, ConfirmArrival }

internal readonly record struct CoachRequest(CoachAction Action, uint Actor = 0, byte Option = 0);

internal static class CoachWire
{
    // C02-C08 observed the one-option conversation and relocation token 7.
    internal static CoachRequest? Read(Continuation frame)
    {
        var bytes = frame.Body.Span;
        if (frame.Kind != 0xfb || bytes.Length < 2) return null;
        return U16(bytes) switch
        {
            0x0004 when bytes.Length == 6 => new(CoachAction.Talk, U32(bytes[2..])),
            0x0035 when bytes.Length == 7 && U32(bytes[2..]) == 1 => new(CoachAction.Select, Option: bytes[6]),
            0x0049 when bytes.Length == 3 && bytes[2] == 0x0e => new(CoachAction.ConfirmArrival),
            _ => null
        };
    }

    internal static byte[] Menu(string prompt, IReadOnlyList<string> options)
    {
        using var buffer = new MemoryStream();
        using var output = new BinaryWriter(buffer);
        output.Write((ushort)0x0034);
        output.Write(1u);
        WriteText(prompt);
        output.Write((byte)options.Count);
        foreach (var option in options) WriteText(option);
        return buffer.ToArray();

        void WriteText(string value)
        {
            output.Write(value.Length);
            output.Write(Encoding.Unicode.GetBytes(value));
        }
    }

    internal static byte[] Relocation(WorldEntryProfile.Spawn landing)
    {
        using var buffer = new MemoryStream();
        using var output = new BinaryWriter(buffer);
        output.Write((ushort)0x00b2);
        output.Write(landing.World);
        output.Write(landing.X);
        output.Write(landing.Y);
        output.Write(landing.Z);
        output.Write(landing.Heading);
        output.Write(0f);
        output.Write(0f);
        output.Write(7u);
        return buffer.ToArray();
    }
}
