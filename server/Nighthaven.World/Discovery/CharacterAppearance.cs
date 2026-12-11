using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal readonly record struct CharacterAppearance(int HairColor, int HairLength, int HairStyle, int Face)
{
    internal bool IsValid => HairColor is >= 0 and <= 7 && HairLength is >= 0 and <= 3 &&
        HairStyle is >= 0 and <= 3 && Face is >= 0 and <= 3;

    internal static CharacterAppearance FromFields(ReadOnlySpan<int> fields) =>
        new(fields[4], fields[5], fields[6], fields[7]);

    // Frontiers SelectCharacter sends face, style, length, then color as raw little-endian words.
    internal static CharacterAppearance? ReadSelection(ReadOnlySpan<byte> body)
    {
        if (body.Length != 22 || U16(body) != 0x002a) return null;
        var appearance = new CharacterAppearance(unchecked((int)U32(body[18..])),
            unchecked((int)U32(body[14..])), unchecked((int)U32(body[10..])), unchecked((int)U32(body[6..])));
        return appearance.IsValid ? appearance : null;
    }

    internal void Apply(Span<int> fields)
    {
        fields[4] = HairColor;
        fields[5] = HairLength;
        fields[6] = HairStyle;
        fields[7] = Face;
    }
}
