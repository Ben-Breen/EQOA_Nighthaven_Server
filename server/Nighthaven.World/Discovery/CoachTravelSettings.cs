using Nighthaven.World.Configuration;

namespace Nighthaven.World.Discovery;

internal sealed record CoachStop(string Id, string Name, StaticWorldNpc Coach, WorldEntryProfile.Spawn Landing);

internal sealed record CoachTravelSettings(IReadOnlyList<CoachStop> Stops)
{
    internal CoachTravelSettings(CoachStop first, CoachStop second) : this([first, second]) { }

    internal IReadOnlyList<StaticWorldNpc> Placements { get; } = Stops.Select(stop => stop.Coach).ToArray();

    internal CoachStop? Find(uint actor) => Stops.FirstOrDefault(stop => stop.Coach.Id == actor);

    internal static CoachTravelSettings? Read(ConfigMap settings)
    {
        settings.Only("enabled", "stops");
        var flag = settings.Require("enabled").Scalar();
        if (flag.Value is not ("true" or "false"))
            throw flag.Location.Error("Expected true or false.");
        if (flag.Value == "false") return null;

        var stops = settings.Require("stops").List();
        if (stops.Count is < 2 or > 32) throw settings.Location.Error("Expected between two and 32 coach stops.");

        var result = stops.Select(value => ReadStop(value.Map())).ToArray();
        if (result.Select(stop => stop.Id).Distinct(StringComparer.Ordinal).Count() != result.Length ||
            result.Select(stop => stop.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Length ||
            result.Select(stop => stop.Coach.Id).Distinct().Count() != result.Length)
            throw settings.Location.Error("Expected unique stop IDs, actor IDs, and destination names.");
        if (result.Any(origin => result.Any(other => other != origin &&
            (origin.Landing.World != other.Landing.World ||
             CoachTrip.Near(origin.Coach.Position, other.Coach.Position) ||
             CoachTrip.Near(origin.Coach.Position, other.Landing) ||
             CoachTrip.Near(origin.Landing, other.Landing)))))
            throw settings.Location.Error("Expected separate stops and landings on the same map.");
        return new(result);
    }

    private static CoachStop ReadStop(ConfigMap row)
    {
        row.Only("stop_id", "destination_name", "npc", "landing");
        var id = row.Require("stop_id").Scalar();
        if (id.Value.Length is < 1 or > 32 ||
            id.Value.Any(ch => ch is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '_')))
            throw id.Location.Error("Expected a lowercase ASCII stop identifier.");
        var name = row.Require("destination_name").Scalar();
        if (!StaticWorldNpcCatalog.ValidName(name.Value))
            throw name.Location.Error("Expected a printable ASCII destination name.");
        var npc = StaticWorldNpcCatalog.ReadNpc(row.Require("npc").Map());
        var landing = row.Require("landing").Map();
        landing.Only("world", "x", "y", "z", "heading");
        var point = StaticWorldNpcCatalog.ReadPosition(landing);
        if (npc.Role != StaticWorldNpcRole.Coach || npc.Position.World != point.World ||
            !CoachTrip.Near(npc.Position, point) ||
            MathF.Max(MathF.Abs(npc.Position.X - point.X), MathF.Abs(npc.Position.Z - point.Z)) < 2)
            throw landing.Location.Error("Expected a separate passenger landing near the coach.");
        return new(id.Value, name.Value, npc, point);
    }
}
