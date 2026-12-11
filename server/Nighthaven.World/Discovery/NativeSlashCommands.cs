using System.Globalization;
using Nighthaven.Accounts;
using Nighthaven.World.Configuration;
using Nighthaven.World.Hosting;

namespace Nighthaven.World.Discovery;

internal sealed class NativeSlashCommands(
    string worldId, NativeCommandSettings settings, CityStaffRuntime cityStaff, GmDutyCommands? duty,
    Func<byte[], string, CancellationToken, Task<GmAuthorization?>>? readAuthority,
    Func<byte[], bool>? canApprove, TimeProvider clock, Action<string, string>? report)
{
    private static readonly Command[] Registry =
    [
        new("help", "/help [command]", "Show player commands", PlayerHelp, Aliases: ["commands"]),
        new("gm_help", "/gm help [command]", "Show authorized GM commands", GmHelp, "gm.duty", Aliases: ["gm"]),
        new("gm_status", "/gm status", "Show your authorization and duty", Status, "gm.duty"),
        new("gm_duty_on", "/gm duty on", "Request approval in NOD", DutyOn, "gm.duty"),
        new("gm_duty_off", "/gm duty off", "End your current in-game duty", _ => new("In-game duty ended."), "gm.duty"),
        new("gm_display", "/gm display [gold|blue|purple|off]", "Set the visible GM tag for this session", Display, "gm.display", true),
        new("gm_position", "/gm position", "Show position and heading", Position, "gm.duty", true, ["gm pos"]),
        new("gm_npc_capture", "/gm npc capture <id> <role> <race> <gender> <name>", "Save a placement for review", Capture, "gm.npc.capture", true),
        new("gm_coach_register", "/gm coach register all", "Sign all coach ledgers for your account", FillCoachLedger, "gm.duty", true),
        new("gm_npc_list", "/gm npc list [page]", "List active city staff", ListNpcs, "gm.npc.list", true),
        new("gm_npc_reload", "/gm npc reload", "Validate and reload city-staff.yaml", Reload, "gm.npc.reload", true)
    ];
    private static readonly Dictionary<string, Command> Names = Registry
        .SelectMany(command => (command.Aliases ?? []).Prepend(command.Id.Replace('_', ' ')).Select(path => (path, command)))
        .ToDictionary(entry => entry.path, entry => entry.command, StringComparer.OrdinalIgnoreCase);

    internal CityStaffRuntime CityStaff => cityStaff;
    private string WorldId => worldId;
    internal bool GmEnabled => settings.GmEnabled && duty is not null;
    internal static bool Knows(string id) => Registry.Any(command => command.Id == id);

    internal bool MayApprove(GmAuthorization? authorization) =>
        GmEnabled && Allows(Names["gm duty on"], authorization);

    internal void Close(NativeCommandSession player) => duty?.CloseNative(player.Actor.SessionId);

    internal bool Accepts(string text) => settings.Enabled && (text.StartsWith('/') || settings.TextAliases && text.StartsWith('!'));

    internal bool IsDisplayCheckDue(NativeCommandSession player) =>
        player.DisplayMode != GmDisplayMode.Off && player.TakeRate("display_authority", 5000, clock);

    internal async Task<bool> RefreshDisplayAsync(NativeCommandSession player, CancellationToken stopping)
    {
        if (player.DisplayMode == GmDisplayMode.Off) return false;
        GmAuthorization? authorization = null;
        try
        {
            if (GmEnabled && readAuthority is not null)
                authorization = await readAuthority(player.AccountId, worldId, stopping);
        }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error)) { }

        var version = Has(authorization, "gm.duty") ? authorization!.Version : (ulong?)null;
        if (duty?.HasNativeDuty(player.Actor.SessionId, version) == true && Allows(Names["gm display"], authorization))
            return false;

        player.DisplayMode = GmDisplayMode.Off;
        return true;
    }

    internal void Observe(NativeCommandSession player, string text)
    {
        if (!settings.ObserveChat) return;
        var eventId = text switch
        {
            "nh-chat-probe" => "native_plain_chat_observed",
            "/help" => "native_literal_slash_observed",
            "!help" => "native_text_alias_observed",
            _ => null
        };
        if (eventId is not null && player.TakeObservation(clock)) report?.Invoke("observed", eventId);
    }

    internal async Task<NativeCommandReply?> ExecuteAsync(NativeCommandSession player, string text,
        WorldEntryProfile.Spawn? position, CancellationToken stopping)
    {
        if (!Accepts(text)) return null;
        if (!player.TakeRate("", 250, clock)) return null;
        if (!TryTokenize(text[1..], out var words) || Find(words, out var used) is not { } command)
            return new("Unknown command. Try /help.");
        var arguments = words[used..];
        if (IsDisabled(command)) return new("That command is disabled on this world.");
        var rule = settings.Rules.GetValueOrDefault(command.Id);
        if (!player.TakeRate(command.Id, rule?.CooldownMilliseconds ?? 1000, clock)) return new("Please wait before repeating that command.");

        GmAuthorization? authorization = null;
        GmCommandResult? decision = null;
        if (command.Capability is not null)
        {
            if (!GmEnabled || readAuthority is null) return new("GM commands are unavailable on this world.");
            var unavailable = false;
            try { authorization = await readAuthority(player.AccountId, worldId, stopping); }
            catch (Exception error) when (DiscoveryHost.DatabaseFailure(error)) { unavailable = true; }

            var version = Has(authorization, "gm.duty") ? authorization!.Version : (ulong?)null;
            var approvable = command.Id != "gm_duty_on" || canApprove?.Invoke(player.AccountId) == true;
            var permitted = approvable && Allows(command, authorization);
            // Validate arguments before invoking commands that change duty.
            if (arguments.Length != 0 && (command.Id is "gm_duty_on" or "gm_duty_off")) return new(command.Syntax);
            decision = duty!.ExecuteNative(player.Actor, command.Id, version, permitted, command.RequiresDuty, unavailable);
            if (decision.OnDuty != true || !Allows(Names["gm display"], authorization)) player.DisplayMode = GmDisplayMode.Off;
            if (decision.Status != 200)
                return new(decision.Outcome switch
                {
                    "duty_required" => "Enter in-game duty first. Use /gm duty on.",
                    "audit_unavailable" => "GM audit storage is unavailable.",
                    "authority_unavailable" => "GM authorization is unavailable.",
                    "duty_capacity" => "In-game duty approvals are busy. Try again shortly.",
                    _ when !approvable && version is not null => "Ask an administrator to link your account to a pinned operator certificate.",
                    _ => "You are not authorized for that GM command on this world."
                });
        }

        return command.Handler(new(this, player, arguments, position, authorization, decision));
    }

    private bool IsDisabled(Command command) => settings.Rules.GetValueOrDefault(command.Id)?.Enabled == false;

    private bool Allows(Command command, GmAuthorization? authorization) => !IsDisabled(command) &&
        (command.Capability is null || Has(authorization, "gm.duty") && Has(authorization, command.Capability) &&
          (settings.Rules.GetValueOrDefault(command.Id)?.RequiredCapability is not { } extra || Has(authorization, extra)));

    private static bool Has(GmAuthorization? authorization, string capability) =>
        authorization?.Capabilities.Contains(capability, StringComparer.Ordinal) == true;

    private static NativeCommandReply PlayerHelp(Context context) => Help(context, false);
    private static NativeCommandReply GmHelp(Context context) => Help(context, true);

    private static NativeCommandReply Help(Context context, bool gm)
    {
        var visible = Registry.Where(command => (command.Capability is not null) == gm &&
            context.Owner.Allows(command, context.Authorization)).ToArray();
        if (context.Arguments.Length == 0)
        {
            var names = visible.Select(command => "/" + command.Id.Replace('_', ' '));
            return new(string.Join(" | ", names));
        }
        var topic = string.Join(' ', context.Arguments).TrimStart('/');
        if (gm && !topic.StartsWith("gm ", StringComparison.OrdinalIgnoreCase)) topic = "gm " + topic;
        return Names.TryGetValue(topic, out var found) && visible.Contains(found)
            ? new($"{found.Syntax} - {found.Description}.")
            : new("No help is available for that command.");
    }

    private static NativeCommandReply Status(Context context) => context.Arguments.Length == 0
        ? new($"Verified GM in {context.Owner.WorldId}. Duty {(context.Decision!.OnDuty == true ? "on" : "off")}. Display {context.Player.DisplayMode.ToString().ToLowerInvariant()}.")
        : new("/gm status");

    private static NativeCommandReply DutyOn(Context context) => context.Decision!.ApprovalReference is { } reference
        ? new($"Approve in-game duty in NOD within 2 minutes. Approval reference {reference}.")
        : new("In-game duty is active.");

    private static NativeCommandReply Display(Context context)
    {
        if (context.Arguments is [var color])
        {
            var mode = color.ToLowerInvariant() switch
            {
                "gold" => GmDisplayMode.Gold,
                "blue" => GmDisplayMode.Blue,
                "purple" => GmDisplayMode.Purple,
                "off" => GmDisplayMode.Off,
                _ => (GmDisplayMode?)null
            };
            if (mode is null) return new("/gm display [gold|blue|purple|off]");
            context.Player.DisplayMode = mode.Value;
        }
        else if (context.Arguments.Length != 0) return new("/gm display [gold|blue|purple|off]");
        var display = context.Player.DisplayMode;
        var text = display == GmDisplayMode.Off ? "GM identification display is off." :
            $"{context.Player.DisplayName} ({display.ToString().ToLowerInvariant()} GM display).";
        return new(text, display, PublishDisplay: true);
    }

    private static NativeCommandReply FillCoachLedger(Context context) => context.Arguments is [var scope] && scope.Equals("all", StringComparison.OrdinalIgnoreCase)
        ? new("", FillCoachLedger: true) : new("/gm coach register all");

    private static NativeCommandReply Position(Context context) => context.Arguments.Length != 0 ? new("/gm position") :
        context.Position is { } p
            ? new(FormattableString.Invariant($"{context.Owner.WorldId} map {p.World}. X {p.X:F3}, Y {p.Y:F3}, Z {p.Z:F3}, heading {p.Heading:F5} rad."))
            : new("Move or turn once in the world to get a position sample.");

    private static NativeCommandReply Capture(Context context)
    {
        if (context.Arguments is not [var id, var role, var race, var gender, .. var name] || name.Length == 0 ||
            !uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var npcId) ||
            !int.TryParse(race, NumberStyles.None, CultureInfo.InvariantCulture, out var raceId) ||
            !int.TryParse(gender, NumberStyles.None, CultureInfo.InvariantCulture, out var genderId) ||
            StaticWorldNpcCatalog.ParseRole(role.ToLowerInvariant()) is not { } npcRole)
            return new("/gm npc capture <id> <coach|spirit_master> <race 0-9> <gender 0-1> <name>");
        if (context.Position is not { } position) return new("Move or turn before capturing a placement.");
        return new(context.Owner.CityStaff.Capture(new(npcId, string.Join(' ', name), raceId, genderId, position, npcRole)));
    }

    private static NativeCommandReply ListNpcs(Context context)
    {
        const int pageSize = 4;
        var rows = context.Owner.CityStaff.Active;
        var pages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize);
        var page = 1;
        if (context.Arguments.Length != 0 && (context.Arguments is not [var value] ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1 || page > pages))
            return new($"/gm npc list [page 1-{pages}]");
        if (rows.Count == 0) return new("The active city staff catalog is empty.");
        return new($"City staff {page}/{pages} | " +
            string.Join(" | ", rows.Skip((page - 1) * pageSize).Take(pageSize).Select(npc => $"{npc.Id} {npc.Name}")));
    }

    private static NativeCommandReply Reload(Context context) => context.Arguments.Length == 0
        ? new(context.Owner.CityStaff.Reload()) : new("/gm npc reload");

    private static Command? Find(string[] words, out int used)
    {
        for (used = Math.Min(3, words.Length); used > 0; used--)
            if (Names.TryGetValue(string.Join(' ', words, 0, used), out var found)) return found;
        return null;
    }

    private static bool TryTokenize(string input, out string[] words)
    {
        words = [];
        if (input.Length > WorldChatWire.MaximumInput || input.Any(char.IsControl)) return false;
        var tokens = new List<string>(8);
        var rest = input.AsSpan().Trim();
        while (!rest.IsEmpty)
        {
            var quoted = rest[0] == '"';
            if (quoted) rest = rest[1..];
            var end = rest.IndexOf(quoted ? '"' : ' ');
            if (quoted && (end < 1 || (end + 1 < rest.Length && rest[end + 1] != ' '))) return false;
            if (tokens.Count == 12) return false;
            tokens.Add((end < 0 ? rest : rest[..end]).ToString());
            rest = end < 0 ? [] : rest[(end + 1)..].TrimStart();
        }
        words = tokens.ToArray();
        return tokens.Count != 0;
    }

    private sealed record Command(string Id, string Syntax, string Description, Func<Context, NativeCommandReply> Handler,
        string? Capability = null, bool RequiresDuty = false, string[]? Aliases = null);
    private sealed record Context(NativeSlashCommands Owner, NativeCommandSession Player, string[] Arguments,
        WorldEntryProfile.Spawn? Position, GmAuthorization? Authorization, GmCommandResult? Decision);
}

internal enum GmDisplayMode { Off, Gold, Blue, Purple }

internal sealed class NativeCommandSession(byte[] accountId, int characterId, string characterName)
{
    internal byte[] AccountId { get; } = accountId;
    internal NativeGmActor Actor { get; } = new(Guid.NewGuid(), Convert.ToHexString(accountId), characterId);
    internal GmDisplayMode DisplayMode { get; set; }
    internal string DisplayName => DisplayMode == GmDisplayMode.Off ? characterName : $"[GM]{characterName}";
    private readonly Dictionary<string, long> accepted = new(StringComparer.Ordinal);

    internal bool TakeRate(string key, int milliseconds, TimeProvider clock)
    {
        var now = clock.GetTimestamp();
        if (accepted.TryGetValue(key, out var last) && clock.GetElapsedTime(last, now) < TimeSpan.FromMilliseconds(milliseconds))
            return false;
        accepted[key] = now;
        return true;
    }

    internal bool TakeObservation(TimeProvider clock) => TakeRate("observe", 500, clock);
}

internal sealed record NativeCommandReply(string Text, GmDisplayMode Color = GmDisplayMode.Off, bool PublishDisplay = false,
    bool FillCoachLedger = false);
