using System.Buffers.Binary;
using System.Text;
using Nighthaven.World.Configuration;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal static class CharacterRoster
{
    public const int MaximumSlots = 8;
    public const ushort PageRequestOpcode = 0x7f01; // Nighthaven client extension
    public const ushort PageLimitOpcode = 0x7f02;

    // The original Frontiers reader consumes only the counted roster records.
    internal static byte[] WithPageFooter(byte[] roster, int pageCount, int page) =>
        [.. roster, .. "NHPR"u8, 1, (byte)pageCount, (byte)page, 0];

    public static byte[] EncodePage(IEnumerable<Row> rows, int page)
    {
        if (page is < 0 or >= CreationSettings.MaximumRosterPages) throw new ArgumentOutOfRangeException(nameof(page));
        return Encode(rows.Skip(page * MaximumSlots).Take(MaximumSlots).ToArray());
    }

    public static int? ReadDeleteId(ReadOnlySpan<byte> request)
    {
        var position = 2;
        try
        {
            var packed = ReadPacked(request, ref position);
            return position == request.Length && packed != 0 && (packed & 1) == 0 ? (int)(packed >> 1) : null;
        }
        catch (FormatException) { return null; }
    }
    private static readonly int[][] Models =
    [
        [1893243078, -657100808, 2128125354, -1449366763, -1436875705, 1282385202, 1640644319,
            -1545912350, 839650119, -2071956336],
        [223572789, -511108617, -1935979719, 1279296764, 889978302, 1306732289, -1001728746,
            -1977112783, 1327119550, -1396700337]
    ];
    private static readonly byte[] EmptyEquipment = Convert.FromHexString(
        "FFFFFFFF00000000000000000000000000000000FFFFFFFFFFFF000000000000");

    public static byte[] Encode(IReadOnlyList<Row> rows)
    {
        if (rows.Count > MaximumSlots) throw new FormatException();
        using var result = new MemoryStream();
        result.WriteByte(0x2c);
        result.WriteByte(0);
        WriteSigned(result, rows.Count);
        foreach (var row in rows)
        {
            if (row.Id <= 0 || row.Creation is null) throw new FormatException();
            var (name, values, _) = Decode(row.Creation);
            if (!name.Equals(row.Name, StringComparison.Ordinal)) throw new FormatException();

            Write32(result, (uint)name.Length);
            result.Write(Encoding.ASCII.GetBytes(name));
            WriteSigned(result, row.Id);
            WriteSigned(result, ModelFor(values[3], values[1]));
            foreach (var field in new[] { 2, 1, 0, 4, 5, 6, 7 }) WriteSigned(result, values[field]);
            result.Write(EmptyEquipment);
        }
        return result.ToArray();
    }

    internal static Dictionary<int, CharacterAppearance> ReadAppearances(ReadOnlySpan<byte> roster)
    {
        var position = 2;
        var count = ReadPacked(roster, ref position);
        if (U16(roster) != 0x002c || (count & 1) != 0 || count > 2 * MaximumSlots) throw new FormatException();
        var entries = new Dictionary<int, CharacterAppearance>();
        for (var i = 0; i < count / 2; i++)
        {
            var nameLength = U32(Take(roster, ref position, 4));
            if (nameLength is < 3 or > 23) throw new FormatException();
            _ = Take(roster, ref position, (int)nameLength);
            var id = ReadPacked(roster, ref position);
            if (id == 0 || (id & 1) != 0) throw new FormatException();
            // Skip the model, class, race, and level before reading the four appearance fields.
            for (var field = 0; field < 4; field++) _ = ReadPacked(roster, ref position);
            var appearance = new CharacterAppearance(ReadNonnegative(roster, ref position), ReadNonnegative(roster, ref position),
                ReadNonnegative(roster, ref position), ReadNonnegative(roster, ref position));
            if (!appearance.IsValid || !entries.TryAdd((int)(id >> 1), appearance)) throw new FormatException();
            _ = Take(roster, ref position, EmptyEquipment.Length);
        }
        if (position != roster.Length) throw new FormatException();
        return entries;
    }

    private static int ReadNonnegative(ReadOnlySpan<byte> body, ref int position)
    {
        var packed = ReadPacked(body, ref position);
        return (packed & 1) == 0 ? (int)(packed >> 1) : throw new FormatException();
    }

    internal static (string Name, int[] Fields, int[] Stats) Decode(byte[] creation)
    {
        if (creation.Length is < 41 or > 128) throw new FormatException();
        var size = U32(creation);
        if (size is < 3 or > 23) throw new FormatException();
        var name = Encoding.ASCII.GetString(creation, 4, (int)size);
        if (!name.All(char.IsAsciiLetter)) throw new FormatException();
        var position = (int)size + 4;
        var fields = new int[9];
        for (var i = 0; i < fields.Length; i++)
        {
            var value = ReadPacked(creation, ref position);
            fields[i] = (int)(value >> 1) ^ -((int)value & 1);
        }
        if (creation.Length - position != 28 || fields[0] != 1 || fields[1] is < 0 or > 9 ||
            fields[2] is < 0 or > 14 || fields[3] is < 0 or > 1 || !CharacterAppearance.FromFields(fields).IsValid ||
            (fields[1] == 0 ? fields[8] is not (1 or 2) : fields[8] != 0))
        {
            throw new FormatException();
        }

        var stats = new int[7];
        var index = 0;
        for (; position < creation.Length; position += 4)
        {
            var stat = BinaryPrimitives.ReadInt32LittleEndian(creation.AsSpan(position));
            if (stat is < 0 or > 20) throw new FormatException();
            stats[index++] = stat;
        }
        if (stats.Sum() > 20) throw new FormatException();
        return (name, fields, stats);
    }

    internal static byte[] EncodeCreation(string name, ReadOnlySpan<int> fields, ReadOnlySpan<int> stats)
    {
        if (name.Length is < 3 or > 23 || !name.All(char.IsAsciiLetter)) throw new FormatException();
        using var result = new MemoryStream();
        Write32(result, (uint)name.Length);
        result.Write(Encoding.ASCII.GetBytes(name));
        foreach (var field in fields) WriteSigned(result, field);
        foreach (var stat in stats) Write32(result, unchecked((uint)stat));
        return result.ToArray();
    }

    internal static int ModelFor(int gender, int race) => Models[gender][race];

    internal static void WriteSigned(Stream destination, int value) =>
        WritePacked(destination, (uint)((value << 1) ^ (value >> 31)));

    public sealed record Row(int Id, string Name, byte[]? Creation);
}
