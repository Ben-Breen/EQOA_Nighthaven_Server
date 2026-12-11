using System.Globalization;
using Nighthaven.World.Configuration;

namespace Nighthaven.World.Discovery;

internal readonly record struct EntryRehearsalSettings(int? CharacterId, WorldEntryProfile.Spawn? Spawn, bool CapturePosition,
    bool ForceSpawn)
{
    internal const string FileName = "entry-rehearsal.yaml";
    // Coordinates within these bounds remain observable in client movement reports.
    internal const float HorizontalMinimum = -4000f;
    internal const float HorizontalMaximum = 32000f;
    internal const float VerticalMinimum = -1000f;
    internal const float VerticalMaximum = 1000f;

    internal bool AppliesTo(int id) => CharacterId is null || CharacterId == id;

    internal static EntryRehearsalSettings Read(string path, Action<string, string>? report = null)
    {
        try
        {
            _ = File.GetAttributes(path);
            var document = ConfigurationDocument.Read(path);
            document.Only("character_id", "spawn", "capture_position", "force_spawn");
            int? characterId = document.Get("character_id") is { } id ? ReadInt(id, 1, int.MaxValue) : null;
            var capture = document.Get("capture_position") is { } capturePosition && ReadBool(capturePosition);
            var force = document.Get("force_spawn") is { } forceSpawn && ReadBool(forceSpawn);
            if (document.Get("spawn") is not { } configuredSpawn) return new(characterId, null, capture, false);
            if (characterId is null) throw configuredSpawn.Location.Error("A spawn requires a character ID.");

            var spawn = configuredSpawn.Map();
            spawn.Only("world", "x", "y", "z", "heading");
            var point = new WorldEntryProfile.Spawn((byte)ReadInt(spawn.Require("world"), 0, 1),
                ReadFloat(spawn.Require("x"), HorizontalMinimum, HorizontalMaximum),
                ReadFloat(spawn.Require("y"), VerticalMinimum, VerticalMaximum),
                ReadFloat(spawn.Require("z"), HorizontalMinimum, HorizontalMaximum),
                ReadFloat(spawn.Require("heading"), -MathF.PI, MathF.PI));
            return new(characterId, point, capture, force);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return default;
        }
        catch (Exception error) when (error is ConfigurationException or IOException or UnauthorizedAccessException)
        {
            report?.Invoke("ignored", "spawn_candidate_invalid");
            return default;
        }
    }

    private static int ReadInt(ConfigValue setting, int minimum, int maximum) =>
        int.TryParse(setting.Scalar().Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
        value >= minimum && value <= maximum ? value : throw setting.Location.Error("Integer out of range.");

    private static bool ReadBool(ConfigValue setting) => setting.Scalar().Value switch
    {
        "true" => true,
        "false" => false,
        _ => throw setting.Location.Error("Expected true or false.")
    };

    private static float ReadFloat(ConfigValue setting, float minimum, float maximum) =>
        float.TryParse(setting.Scalar().Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
        float.IsFinite(value) && value >= minimum && value <= maximum
            ? value : throw setting.Location.Error("Value out of range.");
}
