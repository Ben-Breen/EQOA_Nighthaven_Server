using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace Nighthaven.World.Discovery;

// This codec models only the framing and messages exercised by the private v4 prototype.
internal static class DiscoveryProtocol
{
    public const int MaximumDatagramLength = 1332;
    public const ushort WorldEndpoint = 0x4E48;
    public const uint Startup = 0x87000;
    public const uint Reset = 0x53000;
    private static readonly uint[] CrcTable = CreateCrcTable();

    public static Packet Parse(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 9 or > MaximumDatagramLength) throw new FormatException();
        var body = bytes[..^4];
        var data = body.Span;
        if (Crc(data) != U32(bytes.Span[^4..])) throw new FormatException();
        var position = 4;
        var packed = ReadPacked(data, ref position);
        var flags = packed & ~0x7ffu;
        var length = (int)(packed & 0x7ff);
        if (flags is not (Startup or Reset or 0x7000 or 0x3000 or 0x1000)) throw new FormatException();
        uint? instance = (flags & 0x2000) != 0 ? U32(Take(data, ref position, 4)) : null;
        if ((flags & 0x10000) != 0) _ = Take(data, ref position, 4);
        if (data.Length - position != length) throw new FormatException();
        return new Packet(U16(data), U16(data[2..]), flags, instance, body[position..]);
    }

    public static StartupRequest ParseStartup(Packet packet, ushort expectedOpcode)
    {
        var data = packet.Body.Span;
        if (packet.Flags != Startup || packet.Instance is null || data.Length < 17 || data[0] != 0x20)
        {
            throw new FormatException();
        }
        var position = 3;
        var versionBody = ReadMessage(data, ref position, 1);
        var auth = ReadMessage(data, ref position, 2);
        if (position != data.Length || versionBody.Length != 6 || U16(versionBody) != 0 || U16(auth) != expectedOpcode)
        {
            throw new FormatException();
        }
        var version = U32(versionBody[2..]);
        if (version is not (0x11 or 0x12 or 0x13)) throw new FormatException();

        var offset = auth[2..].IndexOf("EQOA"u8);
        var marker = offset < 0 ? -1 : offset + 2;
        if (marker < 6 || marker + 8 > auth.Length || U32(auth[(marker - 4)..]) != 4) throw new FormatException();
        var count = U32(auth[(marker + 4)..]);
        if (count is < 1 or > 64) throw new FormatException();
        var start = marker + 8;
        var end = start + (int)count;
        if (end + 33 != auth.Length || auth[end] != 1) throw new FormatException();
        var username = auth[start..end];
        foreach (var character in username)
        {
            if (!char.IsAsciiLetterOrDigit((char)character) && character is not ((byte)'_' or (byte)'-'))
            {
                throw new FormatException();
            }
        }

        return new StartupRequest(U16(data[1..]), version == 0x13 ? 0x12u : version,
            Encoding.ASCII.GetString(username), auth[(end + 1)..].ToArray());
    }

    public static Acknowledgement ParseAck(Packet packet)
    {
        var data = packet.Body.Span;
        if (data.Length < 3 || (data[0] & 0x80) != 0) throw new FormatException();
        var flags = data[0];
        var position = 1;
        uint? instance = (flags & 0x40) != 0 ? U32(Take(data, ref position, 4)) : null;
        var arrival = U16(Take(data, ref position, 2));
        ushort? flush = ReadAckNumber(data, ref position, flags, 1, 4);
        ushort? guaranteed = ReadAckNumber(data, ref position, flags, 2, 8);
        if ((flags & 0x10) != 0)
        {
            var terminated = false;
            for (var i = 0; i < 249; i++)
            {
                var channel = Take(data, ref position, 1)[0];
                if (channel == 0xf8) { terminated = true; break; }
                if (channel > 0xf7) throw new FormatException();
                _ = Take(data, ref position, 2);
            }
            if (!terminated) throw new FormatException();
        }
        var messages = new List<Continuation>();
        while (position < data.Length)
        {
            var header = Take(data, ref position, 4);
            if (header[0] is not (0xf9 or 0xfb) || header[1] is 0 or 0xff) throw new FormatException();
            var payloadPosition = position;
            _ = Take(data, ref position, header[1]);
            messages.Add(new Continuation(header[0], U16(header[2..]), packet.Body.Slice(payloadPosition, header[1])));
        }
        return new Acknowledgement(instance, arrival, flush, guaranteed, (flags & 0x10) != 0, messages);
    }

    public static byte[] WorldList(string name, IPAddress listenerAddress, int port)
    {
        var encoded = Encoding.Unicode.GetBytes(name);
        var payload = new byte[17 + encoded.Length];
        W16(payload, 0x07b3);
        payload[2] = 2;
        W32(payload.AsSpan(3), (uint)name.Length);
        encoded.CopyTo(payload.AsSpan(7));
        var tail = payload.AsSpan(7 + encoded.Length);
        tail[0] = 1;
        W16(tail[1..], WorldEndpoint);
        W16(tail[3..], (ushort)port);
        var address = listenerAddress.GetAddressBytes();
        Array.Reverse(address);
        address.CopyTo(tail[5..]);
        return payload;
    }

    public static byte[] MakeReply(Packet request, uint flags, uint instance, ushort sequence, ushort arrival,
        ushort acknowledged, ReadOnlySpan<byte> message)
    {
        using var wire = new MemoryStream();
        Write16(wire, request.Destination);
        Write16(wire, request.Source);
        WritePacked(wire, flags | (uint)(11 + message.Length));
        if ((flags & 0x2000) != 0) Write32(wire, instance);
        wire.WriteByte(0x63);
        Write32(wire, instance);
        Write16(wire, sequence);
        Write16(wire, arrival);
        Write16(wire, acknowledged);
        wire.Write(message);
        Write32(wire, Crc(wire.GetBuffer().AsSpan(0, (int)wire.Length)));
        return wire.ToArray();
    }

    public static byte[] Reliable(ushort sequence, ReadOnlySpan<byte> payload)
    {
        if (payload.Length is < 1 or > 1200) throw new FormatException();
        using var message = new MemoryStream();
        message.WriteByte(0xfb);
        message.WriteByte((byte)Math.Min(payload.Length, 255));
        if (payload.Length >= 255) Write16(message, (ushort)payload.Length);
        Write16(message, sequence);
        message.Write(payload);
        return message.ToArray();
    }

    public static uint ReadPacked(ReadOnlySpan<byte> data, ref int position)
    {
        var value = ReadPacked64(data, ref position);
        if (value > uint.MaxValue) throw new FormatException();
        return (uint)value;
    }

    private static ulong ReadPacked64(ReadOnlySpan<byte> data, ref int position)
    {
        ulong result = 0;
        for (var shift = 0; shift <= 63; shift += 7)
        {
            var next = Take(data, ref position, 1)[0];
            if (shift == 63 && next > 1) throw new FormatException();
            result |= (ulong)(next & 0x7f) << shift;
            if ((next & 0x80) == 0)
            {
                if (shift != 0 && next == 0) throw new FormatException();
                return result;
            }
        }
        throw new FormatException();
    }

    public static void WritePacked(Stream destination, uint value)
    {
        while (value >= 128)
        {
            destination.WriteByte((byte)((value & 0x7f) | 0x80));
            value >>= 7;
        }
        destination.WriteByte((byte)value);
    }

    public static void Write32(Stream destination, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        W32(buffer, value);
        destination.Write(buffer);
    }

    internal static void Write16(Stream destination, ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        W16(buffer, value);
        destination.Write(buffer);
    }

    public static void W16(Span<byte> data, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(data, value);
    public static void W32(Span<byte> data, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data, value);
    public static uint U32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);
    internal static ushort U16(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16LittleEndian(data);

    internal static ushort? ReadAckNumber(ReadOnlySpan<byte> data, ref int position, byte flags, int field, int suffix)
    {
        if ((flags & field) == 0) return null;
        var result = U16(Take(data, ref position, 2));
        // The arrival and reliable histories each cover a full 64-bit mask.
        if ((flags & suffix) != 0) _ = ReadPacked64(data, ref position);
        return result;
    }

    private static ReadOnlySpan<byte> ReadMessage(ReadOnlySpan<byte> data, ref int position, ushort sequence)
    {
        var header = Take(data, ref position, 4);
        if (header[0] != 0xfb || header[1] < 2 || U16(header[2..]) != sequence) throw new FormatException();
        return Take(data, ref position, header[1]);
    }

    internal static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> data, ref int position, int size)
    {
        if (data.Length - position < size) throw new FormatException();
        var result = data.Slice(position, size);
        position += size;
        return result;
    }

    internal static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data) crc = (crc >> 8) ^ CrcTable[(byte)(crc ^ value)];
        return crc ^ 0x11f19ed3;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (var i = 0; i < table.Length; i++)
        {
            var value = (uint)i;
            for (var bit = 0; bit < 8; bit++) value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xedb88320u);
            table[i] = value;
        }
        return table;
    }

    public sealed record Packet(ushort Source, ushort Destination, uint Flags, uint? Instance, ReadOnlyMemory<byte> Body);
    public sealed record StartupRequest(ushort Arrival, uint Version, string Username, byte[] Token);
    public sealed record Continuation(byte Kind, ushort Sequence, ReadOnlyMemory<byte> Body);
    public sealed record Acknowledgement(uint? Instance, ushort Arrival, ushort? Flush, ushort? Guaranteed,
        bool HasStateList, IReadOnlyList<Continuation> Messages);
}
