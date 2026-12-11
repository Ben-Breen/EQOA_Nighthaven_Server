using System.Text;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal enum WorldChatInputKind { Speech, Shout, Guild, Mode, ShoutPreference, GuildPreference }

internal readonly record struct WorldChatInput(WorldChatInputKind Kind, string? Text = null, byte Value = 0);

internal static class WorldChatWire
{
    internal const int MaximumInput = 160;
    private const int MaximumOutput = 220;
    private const int ChatHeaderLength = 6;
    private const int ChatTargetLength = sizeof(uint);
    private static readonly Encoding Wide = new UnicodeEncoding(false, false, true);

    internal static WorldChatInput? Decode(Continuation frame)
    {
        var bytes = frame.Body.Span;
        if (frame.Kind != 0xfb || bytes.Length < 2) return null;
        return U16(bytes) switch
        {
            // The selected target does not grant authority or select a private recipient.
            0x000b => Line(bytes, WorldChatInputKind.Speech, ChatHeaderLength, ChatTargetLength),
            0x000e when bytes.Length == 3 && bytes[2] <= 4 => new(WorldChatInputKind.Mode, Value: bytes[2]),
            0x0c01 when bytes.Length == 4 && bytes[2] == 1 && bytes[3] <= 1 =>
                new(WorldChatInputKind.ShoutPreference, Value: bytes[3]),
            0x0c01 when bytes.Length >= 3 && bytes[2] == 2 => Line(bytes, WorldChatInputKind.Shout, 7, 0),
            0x0578 when bytes.Length == 4 && bytes[2] == 13 && bytes[3] <= 1 =>
                new(WorldChatInputKind.GuildPreference, Value: bytes[3]),
            0x0578 when bytes.Length >= 3 && bytes[2] == 12 => Line(bytes, WorldChatInputKind.Guild, 7, 0),
            _ => null
        };
    }

    private static WorldChatInput? Line(ReadOnlySpan<byte> bytes, WorldChatInputKind kind, int textOffset, int suffix)
    {
        if (bytes.Length < textOffset) return null;
        var units = U32(bytes[(textOffset - 4)..]);
        if (units is 0 or > MaximumInput) return null;
        var textLength = (int)units * sizeof(char);
        if (bytes.Length != textOffset + textLength + suffix) return null;
        try
        {
            var text = Wide.GetString(bytes.Slice(textOffset, textLength));
            return text.Any(char.IsControl) || string.IsNullOrWhiteSpace(text) ? null : new(kind, text);
        }
        catch (DecoderFallbackException) { return null; }
    }

    // The private colored text envelope already appears in the W06 world entry.
    internal static byte[] CommandReply(NativeCommandReply reply) => ColoredText(reply.Text, reply.Color switch
    {
        GmDisplayMode.Gold => (255, 216, 87),
        GmDisplayMode.Blue => (106, 189, 255),
        GmDisplayMode.Purple => (206, 146, 255),
        _ => (255, 255, 255)
    });

    // Only the private GM reply carries this footer. Frontiers reads the counted text and RGB as usual.
    internal static byte[] DisplayReply(NativeCommandReply reply, NativeCommandSession player)
    {
        const int labelLength = 32;
        var notice = CommandReply(reply);
        var message = new byte[notice.Length + 5 + labelLength];
        notice.CopyTo(message, 0);
        "NHGM"u8.CopyTo(message.AsSpan(notice.Length));
        message[notice.Length + 4] = (byte)player.DisplayMode;
        if (player.DisplayMode != GmDisplayMode.Off)
            Encoding.ASCII.GetBytes(player.DisplayName, message.AsSpan(notice.Length + 5, labelLength - 1));
        return message;
    }

    internal static byte[] ColoredText(string text, (byte Red, byte Green, byte Blue) color)
    {
        using var body = new MemoryStream();
        Write16(body, 0x0a7b);
        WriteText(body, text);
        body.WriteByte(color.Red);
        body.WriteByte(color.Green);
        body.WriteByte(color.Blue);
        return body.ToArray();
    }

    internal static byte[] TellReplyName(string name)
    {
        using var body = new MemoryStream();
        Write16(body, 0x07a3);
        Write32(body, (uint)name.Length);
        body.Write(Encoding.ASCII.GetBytes(name));
        return body.ToArray();
    }

    internal static byte[] GuildInfo(string name, string motd)
    {
        using var body = new MemoryStream();
        Write16(body, 0x0468);
        body.WriteByte(1);
        WriteText(body, name);
        WriteText(body, motd);
        return body.ToArray();
    }

    internal static byte[] GuildStatus(byte status) => [0x68, 0x04, status];

    internal static byte[] GuildLine(uint sender, string line)
    {
        using var body = new MemoryStream();
        Write16(body, 0x0468);
        body.WriteByte(5);
        Write32(body, sender);
        WriteText(body, line);
        return body.ToArray();
    }

    private static void WriteText(Stream body, string text)
    {
        var length = Math.Min(text.Length, MaximumOutput);
        if (length != 0 && char.IsHighSurrogate(text[length - 1])) length--;
        Write32(body, (uint)length);
        body.Write(Wide.GetBytes(text.AsSpan(0, length).ToString()));
    }
}
