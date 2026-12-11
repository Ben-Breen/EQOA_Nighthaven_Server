using System.Text;
using Nighthaven.World.Configuration;

namespace Nighthaven.World.Discovery;

internal sealed class CityStaffRuntime
{
    internal const string CaptureFileName = "city-staff-captures.yaml";
    private readonly string path;
    private readonly string captures;
    private readonly IReadOnlyList<StaticWorldNpc>? reserved;
    private IReadOnlyList<StaticWorldNpc> active;

    internal CityStaffRuntime(string directory, Action<string, string>? report = null,
        IReadOnlyList<StaticWorldNpc>? reserved = null)
    {
        path = Path.Combine(directory, StaticWorldNpcCatalog.FileName);
        captures = Path.Combine(directory, CaptureFileName);
        this.reserved = reserved;
        active = StaticWorldNpcCatalog.WithReserved(StaticWorldNpcCatalog.Read(path, report), reserved);
    }

    internal IReadOnlyList<StaticWorldNpc> Active => active;

    internal string Reload()
    {
        try
        {
            var next = StaticWorldNpcCatalog.WithReserved(
                StaticWorldNpcCatalog.ReadStrict(path, allowMissing: reserved is not null), reserved);
            active = next;
            return $"City staff reloaded. {next.Count} placements.";
        }
        catch (Exception error) when (CatalogFailure(error))
        {
            return "City staff reload failed. The previous catalog is still active.";
        }
    }

    internal string Capture(StaticWorldNpc placement)
    {
        if (!StaticWorldNpcCatalog.ValidPlacement(placement)) return "Invalid NPC placement.";
        try
        {
            var configured = StaticWorldNpcCatalog.ReadStrict(path, allowMissing: true);
            var staged = StaticWorldNpcCatalog.ReadStrict(captures, allowMissing: true);
            if (active.Concat(configured).Concat(staged).Any(npc => npc.Id == placement.Id ||
                (npc.Position == placement.Position && npc.Role == placement.Role &&
                 string.Equals(npc.Name, placement.Name, StringComparison.OrdinalIgnoreCase))))
            {
                return "That NPC ID or named placement already exists.";
            }
            if (!StaticWorldNpcCatalog.HasCapacity(staged.Count)) return "The NPC capture catalog is full.";

            var temporary = $"{captures}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var file = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var output = new StreamWriter(file, new UTF8Encoding(false), leaveOpen: true))
                    {
                        output.WriteLine("npcs:");
                        foreach (var npc in staged.Append(placement))
                        {
                            var pos = npc.Position;
                            var name = npc.Name.Replace("'", "''", StringComparison.Ordinal);
                            output.WriteLine(FormattableString.Invariant(
                                $"  - {{ id: {npc.Id}, role: {StaticWorldNpcCatalog.RoleName(npc.Role)}, name: '{name}', race: {npc.Race}, gender: {npc.Gender}, world: {pos.World}, x: {pos.X:R}, y: {pos.Y:R}, z: {pos.Z:R}, heading: {pos.Heading:R} }}"));
                        }
                    }
                    file.Flush(flushToDisk: true);
                }
                File.Move(temporary, captures, overwrite: true);
            }
            finally { File.Delete(temporary); }
            return $"NPC {placement.Id} saved to {CaptureFileName}.";
        }
        catch (Exception error) when (CatalogFailure(error))
        {
            return "NPC capture failed. Check the placement files in the world log directory.";
        }
    }

    private static bool CatalogFailure(Exception error) =>
        error is ConfigurationException or IOException or UnauthorizedAccessException;
}
