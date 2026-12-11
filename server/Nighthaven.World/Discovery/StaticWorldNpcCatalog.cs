using System.Globalization;
using Nighthaven.World.Configuration;

namespace Nighthaven.World.Discovery;

internal enum StaticWorldNpcRole
{
    Coach,
    SpiritMaster
}

internal sealed record StaticWorldNpc(uint Id, string Name, int Race, int Gender, WorldEntryProfile.Spawn Position,
    StaticWorldNpcRole Role);

internal static class StaticWorldNpcCatalog
{
    internal const string FileName = "city-staff.yaml";
    private const int MaximumNpcCount = 256;
    // World entry allocates the player's avatar from 0x200000 through 0x2fffff.
    private const int MinimumId = 0x300000;
    private const int MaximumId = 0x3fffff;

    internal static IReadOnlyList<StaticWorldNpc> Read(string path, Action<string, string>? report = null)
    {
        try
        {
            return ReadStrict(path);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (Exception error) when (error is ConfigurationException or IOException or UnauthorizedAccessException)
        {
            report?.Invoke("ignored", "city_staff_invalid");
            return [];
        }
    }

    internal static IReadOnlyList<StaticWorldNpc> ReadStrict(string path, bool allowMissing = false)
    {
        try { _ = File.GetAttributes(path); }
        catch (Exception error) when (allowMissing && (error is FileNotFoundException or DirectoryNotFoundException))
        {
            return [];
        }
        var document = ConfigurationDocument.Read(path);
        document.Only("npcs");
        var npcs = document.Require("npcs");
        var rows = npcs.List();
        if (rows.Count > MaximumNpcCount) throw npcs.Location.Error("Too many city staff placements.");

        var result = new List<StaticWorldNpc>(rows.Count);
        var ids = new HashSet<uint>();
        foreach (var row in rows)
        {
            var npc = ReadNpc(row.Map());
            if (!ids.Add(npc.Id)) throw row.Location.Error("Duplicate NPC ID.");
            result.Add(npc);
        }
        return result;
    }

    internal static bool ValidPlacement(StaticWorldNpc npc) =>
        npc.Id >= MinimumId && npc.Id <= MaximumId && ValidName(npc.Name) &&
        npc.Race is >= 0 and <= 9 && npc.Gender is 0 or 1 &&
        npc.Position is { World: <= 1,
            X: >= EntryRehearsalSettings.HorizontalMinimum and <= EntryRehearsalSettings.HorizontalMaximum,
            Y: >= EntryRehearsalSettings.VerticalMinimum and <= EntryRehearsalSettings.VerticalMaximum,
            Z: >= EntryRehearsalSettings.HorizontalMinimum and <= EntryRehearsalSettings.HorizontalMaximum,
            Heading: >= -MathF.PI and <= MathF.PI };

    internal static bool HasCapacity(int count) => count < MaximumNpcCount;

    internal static bool ValidName(string name) => name.Length <= 23 && !string.IsNullOrWhiteSpace(name) &&
        name.All(character => character is >= ' ' and <= '~');

    internal static StaticWorldNpc ReadNpc(ConfigMap row)
    {
        row.Only("id", "role", "name", "race", "gender", "world", "x", "y", "z", "heading");
        var name = row.Require("name").Scalar();
        if (!ValidName(name.Value))
        {
            throw name.Location.Error("Expected a printable ASCII name of up to 23 characters.");
        }

        var role = row.Require("role").Scalar();
        var npcRole = ParseRole(role.Value) ?? throw role.Location.Error("Expected coach or spirit_master.");
        return new StaticWorldNpc((uint)ReadInt(row.Require("id"), MinimumId, MaximumId), name.Value,
            ReadInt(row.Require("race"), 0, 9), ReadInt(row.Require("gender"), 0, 1), ReadPosition(row), npcRole);
    }

    internal static WorldEntryProfile.Spawn ReadPosition(ConfigMap row) =>
        new((byte)ReadInt(row.Require("world"), 0, 1),
            ReadFloat(row.Require("x"), EntryRehearsalSettings.HorizontalMinimum, EntryRehearsalSettings.HorizontalMaximum),
            ReadFloat(row.Require("y"), EntryRehearsalSettings.VerticalMinimum, EntryRehearsalSettings.VerticalMaximum),
            ReadFloat(row.Require("z"), EntryRehearsalSettings.HorizontalMinimum, EntryRehearsalSettings.HorizontalMaximum),
            ReadFloat(row.Require("heading"), -MathF.PI, MathF.PI));

    internal static IReadOnlyList<StaticWorldNpc> WithReserved(IReadOnlyList<StaticWorldNpc> placements,
        IReadOnlyList<StaticWorldNpc>? reserved) => reserved is null ? placements :
        [.. reserved, .. placements.Where(npc => !reserved.Any(coach => coach.Id == npc.Id))];

    internal static StaticWorldNpcRole? ParseRole(string role) => role switch
    {
        "coach" => StaticWorldNpcRole.Coach,
        "spirit_master" => StaticWorldNpcRole.SpiritMaster,
        _ => null
    };

    internal static string RoleName(StaticWorldNpcRole role) => role == StaticWorldNpcRole.Coach ? "coach" : "spirit_master";

    private static int ReadInt(ConfigValue setting, int minimum, int maximum) =>
        int.TryParse(setting.Scalar().Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
        value >= minimum && value <= maximum ? value : throw setting.Location.Error("Integer out of range.");

    private static float ReadFloat(ConfigValue setting, float minimum, float maximum) =>
        float.TryParse(setting.Scalar().Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
        float.IsFinite(value) && value >= minimum && value <= maximum
            ? value : throw setting.Location.Error("Value out of range.");
}
