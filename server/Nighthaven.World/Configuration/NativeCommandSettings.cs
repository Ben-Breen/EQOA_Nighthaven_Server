using System.Globalization;
using Nighthaven.Diagnostics;
using Nighthaven.World.Discovery;
using Nighthaven.World.Hosting;

namespace Nighthaven.World.Configuration;

internal sealed record NativeCommandRule(bool Enabled, int CooldownMilliseconds, string? RequiredCapability);

internal sealed record NativeCommandSettings(bool Enabled, bool ObserveChat, bool GmEnabled, bool TextAliases,
    GmDutyPolicy Duty, int AuditRetentionDays, IReadOnlyDictionary<string, NativeCommandRule> Rules)
{
    internal static NativeCommandSettings Read(ConfigMap settings)
    {
        settings.Only("enabled", "observe_chat", "gm_enabled", "text_aliases", "duty", "audit_retention_days", "commands");
        var enabled = Flag(settings, "enabled", false);
        var gmEnabled = Flag(settings, "gm_enabled", false);
        if (!enabled && gmEnabled) throw settings.Location.Error("GM commands require native commands to be enabled.");
        var duty = settings.Get("duty")?.Map();
        duty?.Only("duration_seconds", "inactivity_seconds", "absolute_lifetime_seconds");
        var policy = duty is null ? new GmDutyPolicy() : new GmDutyPolicy(
            Number(duty, "duration_seconds", 900, 1, OperatorDutyLimits.MaximumLifetimeSeconds),
            Number(duty, "inactivity_seconds", 900, 1, OperatorDutyLimits.MaximumLifetimeSeconds),
            Number(duty, "absolute_lifetime_seconds", 900, 1, OperatorDutyLimits.MaximumLifetimeSeconds));
        var rules = new Dictionary<string, NativeCommandRule>(StringComparer.Ordinal);
        if (settings.Get("commands")?.Map() is { } commands)
        {
            foreach (var (name, value) in commands.Entries)
            {
                if (!NativeSlashCommands.Knows(name)) throw value.Location.Error("Unknown native command.");
                var rule = value.Map();
                rule.Only("enabled", "cooldown_ms", "required_capability");
                var capability = rule.Get("required_capability")?.Scalar().Value;
                if (capability is not null && (!name.StartsWith("gm_", StringComparison.Ordinal) || capability.Length is < 1 or > 64 ||
                    !capability.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '.')))
                {
                    throw rule.Location.Error("Use a valid additional GM capability.");
                }
                rules.Add(name, new(Flag(rule, "enabled", true), Number(rule, "cooldown_ms", 1000, 250, 60000), capability));
            }
        }
        return new(enabled, Flag(settings, "observe_chat", false), gmEnabled, Flag(settings, "text_aliases", false),
            policy, Number(settings, "audit_retention_days", 0, 0, 3650), rules);
    }

    private static bool Flag(ConfigMap map, string name, bool fallback) => map.Get(name)?.Scalar().Value switch
    {
        null => fallback,
        "true" => true,
        "false" => false,
        _ => throw map.Require(name).Location.Error("Expected true or false.")
    };

    private static int Number(ConfigMap map, string name, int fallback, int minimum, int maximum) =>
        map.Get(name) is not { } setting ? fallback :
            int.TryParse(setting.Scalar().Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
            number >= minimum && number <= maximum ? number : throw setting.Location.Error("Number is out of range.");
}
