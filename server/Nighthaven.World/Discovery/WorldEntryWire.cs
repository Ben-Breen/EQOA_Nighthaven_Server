using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal static class WorldEntryWire
{
    private const uint ExplicitDestination = 0x800;
    private const uint InstancePresent = 0x2000;
    private const uint Reset = 0x10000;
    private const uint Start = 0x80000;
    private const uint ServerRoute = 0x6000;
    private const int MaximumStateLength = 512;

    internal static bool IsWorldPacket(ReadOnlySpan<byte> data)
    {
        var payload = data[..^4];
        var position = 4;
        var packed = ReadPacked(payload, ref position);
        // A zero-length reset with the implicit endpoint can precede a second route.
        return (packed & ExplicitDestination) != 0 ||
            (packed is 0x13000 or 0x53000 && payload.Length - position > 8);
    }

    internal static ClientPacket Parse(ReadOnlyMemory<byte> raw)
    {
        var payload = raw[..^4];
        var data = payload.Span;
        if (Crc(data) != U32(raw.Span[^4..])) throw new FormatException();
        var position = 4;
        var route = ReadRoute(data, ref position);
        Route? predecessor = null;
        if (route.IsReset && position < data.Length)
        {
            predecessor = route;
            route = ReadRoute(data, ref position);
            if (route.IsReset || route.Flags != 0x3800) throw new FormatException();
        }
        if (data.Length - position != route.BodyLength) throw new FormatException();
        if (route.IsReset) return new ClientPacket(route, null, 0, null, null, null, [], [], []);

        var flags = Take(data, ref position, 1)[0];
        if ((flags & 0x80) != 0 || predecessor.HasValue && flags != 0x63) throw new FormatException();
        uint? sessionAck = (flags & 0x40) != 0 ? U32(Take(data, ref position, 4)) : null;
        var arrival = U16(Take(data, ref position, 2));
        var flushed = ReadAckNumber(data, ref position, flags, 1, 4);
        var reliable = ReadAckNumber(data, ref position, flags, 2, 8);
        var stateAcks = (flags & 0x10) != 0 ? ReadStateAcks(data, ref position) : [];
        var messages = new List<Continuation>();
        var positions = new List<State>();
        // The client uses bit 0x20 for state ACK refresh. Frames can follow either value.
        while (position < data.Length)
        {
            var channel = Take(data, ref position, 1)[0];
            var length = (int)Take(data, ref position, 1)[0];
            if (length == 255) length = U16(Take(data, ref position, 2));
            var sequence = U16(Take(data, ref position, 2));
            if (channel < 0xf8)
            {
                var state = ReadState(data, ref position, length, sequence);
                if (channel == 0x40) positions.Add(state);
                continue;
            }
            if (channel == 0xf9 && length != 1 || channel == 0xfb && length < 2 || channel is not (0xf9 or 0xfb))
            {
                throw new FormatException();
            }
            var start = position;
            _ = Take(data, ref position, length);
            var body = payload.Slice(start, length);
            messages.Add(new Continuation(channel, sequence, body));
        }
        return new ClientPacket(route, predecessor, arrival, sessionAck, flushed, reliable, stateAcks, messages, positions);
    }

    internal static byte[] Reply(ushort clientEndpoint, uint instance, uint entityId, ushort arrival,
        ReadOnlySpan<byte> frames, bool isStart, ushort? incoming = null, ushort reliable = 0, ushort? position = null)
    {
        using var wire = new MemoryStream();
        Write16(wire, WorldEndpoint);
        Write16(wire, clientEndpoint);
        var bodyLength = (incoming.HasValue ? 7 : 3) + (position.HasValue ? 4 : 0) + frames.Length;
        WritePacked(wire, ServerRoute | (isStart ? Start : 0) | (uint)bodyLength);
        Write32(wire, instance);
        WritePacked(wire, entityId);
        wire.WriteByte(incoming.HasValue ? (position.HasValue ? (byte)0x33 : (byte)0x23) : (byte)0x20);
        Write16(wire, arrival);
        if (incoming is { } received)
        {
            Write16(wire, received);
            Write16(wire, reliable);
            if (position is { } state)
            {
                wire.WriteByte(0x40);
                Write16(wire, state);
                wire.WriteByte(0xf8);
            }
        }
        wire.Write(frames);
        Write32(wire, Crc(wire.GetBuffer().AsSpan(0, (int)wire.Length)));
        return wire.ToArray();
    }

    internal static byte[] StateFrame(byte channel, ReadOnlySpan<byte> state, ushort sequence = 1)
    {
        using var frame = new MemoryStream();
        frame.WriteByte(channel);
        frame.WriteByte((byte)state.Length);
        Write16(frame, sequence);
        frame.WriteByte(0); // Full state, with no previous sequence reference
        for (var offset = 0; offset < state.Length; offset += 127)
        {
            var length = Math.Min(127, state.Length - offset);
            frame.WriteByte((byte)(0x80 | length));
            frame.WriteByte(0);
            frame.Write(state.Slice(offset, length));
        }
        frame.WriteByte(0);
        return frame.ToArray();
    }

    private static Route ReadRoute(ReadOnlySpan<byte> data, ref int position)
    {
        var packed = ReadPacked(data, ref position);
        var flags = packed & ~0x7ffu;
        if (flags is not (0x1800 or 0x3800 or 0x13000 or 0x13800 or 0x53000 or 0x53800)) throw new FormatException();
        uint? instance = (flags & InstancePresent) != 0 ? U32(Take(data, ref position, 4)) : null;
        var length = (int)(packed & 0x7ff);
        if ((flags & Reset) != 0)
        {
            if (length != 0) throw new FormatException();
            _ = Take(data, ref position, 4); // Sender's reset token
        }
        var remote = (flags & ExplicitDestination) != 0 ? ReadPacked(data, ref position) : U16(data[2..]);
        return new Route(flags, instance, remote, length);
    }

    private static Dictionary<byte, ushort> ReadStateAcks(ReadOnlySpan<byte> data, ref int position)
    {
        var acknowledgements = new Dictionary<byte, ushort>();
        for (var i = 0; i <= 64; i++)
        {
            var channel = Take(data, ref position, 1)[0];
            if (channel == 0xf8) return acknowledgements;
            if (channel > 0xf7 || !acknowledgements.TryAdd(channel, U16(Take(data, ref position, 2)))) throw new FormatException();
        }
        throw new FormatException();
    }

    private static State ReadState(ReadOnlySpan<byte> data, ref int position, int length, ushort sequence)
    {
        if (length is < 1 or > MaximumStateLength) throw new FormatException();
        var reference = Take(data, ref position, 1)[0];
        var output = new byte[length];
        var offset = 0;
        for (var control = Take(data, ref position, 1)[0]; control != 0; control = Take(data, ref position, 1)[0])
        {
            var extended = (control & 0x80) != 0;
            var literals = extended ? control & 0x7f : control >> 4;
            var zeros = extended ? Take(data, ref position, 1)[0] : control & 0xf;
            if (offset + zeros + literals > length) throw new FormatException();
            offset += zeros;
            Take(data, ref position, literals).CopyTo(output.AsSpan(offset));
            offset += literals;
        }
        if (offset != length) throw new FormatException();
        return new State(sequence, reference, output);
    }

    internal readonly record struct Route(uint Flags, uint? Instance, uint Remote, int BodyLength)
    {
        public bool IsReset => (Flags & Reset) != 0;
    }
    internal sealed record State(ushort Sequence, byte Reference, byte[] Body);
    internal sealed record ClientPacket(Route Destination, Route? PredecessorReset, ushort Arrival, uint? SessionAck,
        ushort? Flushed, ushort? Reliable, Dictionary<byte, ushort> StateAcks, List<Continuation> Messages, List<State> Positions);
}
