using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Nighthaven.Accounts;
using Nighthaven.World.Configuration;
using Nighthaven.World.Discovery;
using Nighthaven.World.Hosting;

internal static class NativeCommandFixture
{
    internal static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("nighthaven-native-commands-");
        try
        {
            var position = new WorldEntryProfile.Spawn(0, 23000.125f, 1.25f, 5000, MathF.PI / 2);
            var clock = new TestClock();
            var audit = new GmCommandAudit(root.FullName);
            var engine = new GmDutyCommands("grease_monkey", audit, clock);
            var cityStaff = new CityStaffRuntime(root.FullName);
            var account = new byte[] { 7, 0, 9 };
            var player = new NativeCommandSession(account, 42, "QuartermasterNightshade");
            var alternateSession = new NativeCommandSession(account, 43, "Another");
            var ordinary = new NativeCommandSession([6], 44, "Traveler");
            var caps = new[] { "gm.duty", "gm.display", "gm.npc.capture", "gm.npc.list", "gm.npc.reload" };
            GmAuthorization? grant = new("game_master", 7, caps);
            var unavailable = false;
            var commands = new NativeSlashCommands("grease_monkey",
                new(true, false, true, true, new(), 0, new Dictionary<string, NativeCommandRule>()),
                cityStaff, engine, ReadAuthority, id => id.AsSpan().SequenceEqual(account), clock, null);
            var cancel = CancellationToken.None;

            var sample = Convert.FromHexString("0B00050000002F00680065006C007000FFFFFFFF");
            Check(WorldChatWire.Decode(new(0xfb, 1, sample)) is { Kind: WorldChatInputKind.Speech, Text: "/help" } &&
                WorldChatWire.Decode(new(0xfb, 1, Chat("!help", 0x12345678)))?.Text == "!help" &&
                WorldChatWire.Decode(new(0xfb, 1, sample[..^4])) is null &&
                WorldChatWire.Decode(new(0xfb, 1, sample[..^1])) is null &&
                WorldChatWire.Decode(new(0xfb, 1, new byte[] { 0x0b, 0, 0xff, 0xff, 0xff, 0xff })) is null &&
                WorldChatWire.Decode(new(0xfb, 1, Convert.FromHexString("0B000100000000D8FFFFFFFF"))) is null &&
                WorldChatWire.Decode(new(0xfb, 1, Chat("/help\n"))) is null &&
                WorldChatWire.Decode(new(0xf9, 1, sample)) is null, "Frontiers chat decodes with a four-byte target and rejects malformed frames.");
            Check((await Invoke(ordinary, "/help")).Text == "/help" &&
                (await Invoke(ordinary, "/help gm")).Text.StartsWith("No help", StringComparison.Ordinal) &&
                (await Invoke(ordinary, "/gm status")).Text.Contains("not authorized"),
                "Player help is available and an ordinary player is denied GM commands.");
            var status = await Invoke(player, "/gm status");
            Check(status.Text.Contains("Verified GM") && status.Text.Contains("Duty off"),
                "A Verified GM can read private authorization before duty.");
            Check((await Invoke(player, "/gm help position")).Text.StartsWith("/gm position", StringComparison.Ordinal),
                "Contextual GM help resolves a subcommand.");
            Check((await Invoke(player, "/gm pos")).Text.Contains("Enter in-game duty"),
                "An authorized but off-duty GM cannot read position.");

            Check((await Invoke(player, "/gm coach register all")).Text.Contains("Enter in-game duty") &&
                !(await Invoke(ordinary, "/gm coach register all")).FillCoachLedger,
                "A regular player and an off-duty GM cannot authorize a coach ledger fill.");

            var reference = await Request();
            var usedProof = 0;
            Check(engine.ApproveNative("other", "pin", ordinary.Actor.AccountReference, reference, 7, false, Proof).Status == 409 &&
                usedProof == 0, "A different pinned account cannot claim a native duty reference.");
            Check(engine.ApproveNative("jack", "pin", player.Actor.AccountReference, reference, 7, false, () => false).Outcome == "passkey_required",
                "An in-game duty request preserves required passkey verification.");
            var approved = engine.ApproveNative("jack", "pin", player.Actor.AccountReference, reference, 7, false, Proof);
            Check(approved is { Status: 200, OnDuty: true, DutyToken: null } && usedProof == 1 &&
                engine.ApproveNative("jack", "pin", player.Actor.AccountReference, reference, 7, false, Proof).Status == 409,
                "Pinned approval binds once and returns no browser or game duty token.");
            Check((await Invoke(alternateSession, "/gm position")).Text.Contains("Enter in-game duty") &&
                engine.Execute("jack", "pin", "status", null, 7).OnDuty == false,
                "In-game approval applies only to the requesting game session.");

            Check((await Invoke(player, "/gm coach register all")).FillCoachLedger,
                "An authorized in-game GM can request a coach ledger fill.");
            var coordinates = await Invoke(player, "/gm position");
            Check(coordinates.Text.Contains("X 23000.125, Y 1.250, Z 5000.000, heading 1.57080 rad."),
                "Position reports the last session sample in world coordinates and radians.");
            clock.Advance(TimeSpan.FromMilliseconds(300));
            Check((await commands.ExecuteAsync(player, "/gm pos", position, cancel))?.Text.Contains("Please wait") == true,
                "Aliases share the canonical per-command rate limit.");
            foreach (var (command, mode, wireValue, rgb) in new[]
            {
                ("gold", GmDisplayMode.Gold, (byte)1, "FFD857"),
                ("blue", GmDisplayMode.Blue, (byte)2, "6ABDFF"),
                ("purple", GmDisplayMode.Purple, (byte)3, "CE92FF")
            })
            {
                var display = await Invoke(player, "/gm display " + command);
                var content = WorldChatWire.DisplayReply(display, player);
                Check(display is { PublishDisplay: true } && display.Color == mode &&
                    display.Text.StartsWith("[GM]QuartermasterNightshade", StringComparison.Ordinal) &&
                    content.AsSpan(content.Length - 40, 3).SequenceEqual(Convert.FromHexString(rgb)) &&
                    content.AsSpan(content.Length - 37, 4).SequenceEqual("NHGM"u8) && content[^33] == wireValue &&
                    content.AsSpan(content.Length - 32, 27).SequenceEqual("[GM]QuartermasterNightshade"u8) && content[^1] == 0,
                    $"The {command} display carries the full staff tag and the expected color.");
            }
            Check((await Invoke(player, "/gm display off")).PublishDisplay && player.DisplayName == "QuartermasterNightshade",
                "Display off removes the tag and preserves the character name.");
            _ = await Invoke(player, "/gm display blue");

            var capturesPath = Path.Combine(root.FullName, CityStaffRuntime.CaptureFileName);
            var activePath = Path.Combine(root.FullName, StaticWorldNpcCatalog.FileName);
            Check((await Invoke(player, "/gm npc capture 1 coach 3 0 Invalid")).Text.Contains("Invalid NPC") &&
                !File.Exists(capturesPath), "An invalid NPC ID has no write side effect.");
            Check((await Invoke(player, "/gm npc capture 3670017 coach 3 0 \"Coach O'Rowan\"")).Text.Contains("saved") &&
                cityStaff.Active.Count == 0, "Capture saves an unpublished placement.");
            var staged = StaticWorldNpcCatalog.ReadStrict(capturesPath);
            Check(staged is [{ Id: 3670017, Name: "Coach O'Rowan" }] && staged[0].Position == position &&
                (await Invoke(player, "/gm npc capture 3670018 coach 3 0 \"Coach O'Rowan\"")).Text.Contains("already exists") &&
                (await Invoke(player, "/gm npc capture 3670017 coach 3 0 Other")).Text.Contains("already exists"),
                "Placement output round-trips through city-staff YAML and rejects duplicate IDs and placements.");
            File.Copy(capturesPath, activePath);
            Check((await Invoke(player, "/gm npc reload")).Text.Contains("1 placements") &&
                (await Invoke(player, "/gm npc list")).Text.Contains("Coach O'Rowan"), "Validated reload publishes the reviewed catalog.");
            File.WriteAllText(activePath, "npcs: invalid");
            Check((await Invoke(player, "/gm npc reload")).Text.Contains("previous catalog") && cityStaff.Active.Count == 1,
                "Invalid reload retains the last valid catalog.");

            var restricted = new NativeSlashCommands("grease_monkey", new(true, false, true, true, new(), 0,
                new Dictionary<string, NativeCommandRule>
                {
                    ["gm_npc_list"] = new(false, 1000, null),
                    ["gm_position"] = new(true, 1000, "gm.position.reviewed")
                }), cityStaff, engine, ReadAuthority, _ => true, clock, null);
            clock.Advance(TimeSpan.FromSeconds(2));
            Check((await restricted.ExecuteAsync(player, "/gm npc list", position, cancel))?.Text.Contains("disabled") == true,
                "World configuration disables an individual command.");
            clock.Advance(TimeSpan.FromSeconds(2));
            Check((await restricted.ExecuteAsync(player, "/gm position", position, cancel))?.Text.Contains("not authorized") == true,
                "A world-added capability must be present on the live grant.");

            unavailable = true;
            Check(await commands.RefreshDisplayAsync(player, cancel) && player.DisplayMode == GmDisplayMode.Off,
                "An authority outage clears the visible tag without requiring another GM command.");
            Check((await Invoke(player, "/gm position")).Text.Contains("authorization is unavailable"),
                "Unavailable authority blocks a privileged operation.");
            unavailable = false;
            Check((await Invoke(player, "/gm position")).Text.Contains("Enter in-game duty"),
                "An authority outage invalidates in-game duty for the rest of the session.");
            reference = await Request();
            Check(engine.ApproveNative("jack", "pin", player.Actor.AccountReference, reference, 7, false, Proof).Status == 200,
                "A new explicit approval can restore duty after an outage.");
            grant = null;
            Check((await Invoke(player, "/gm position")).Text.Contains("not authorized"), "Revocation denies the next native action.");
            grant = new("game_master", 8, caps);
            Check((await Invoke(player, "/gm status")).Text.Contains("Duty off"), "A newer grant cannot inherit duty.");
            reference = await Request();
            Check(engine.ApproveNative("jack", "pin", player.Actor.AccountReference, reference, 8, false, Proof).Status == 200 &&
                (await Invoke(player, "/gm display purple")).Color == GmDisplayMode.Purple &&
                (await Invoke(player, "/gm duty off")).Text.Contains("ended") && player.DisplayMode == GmDisplayMode.Off &&
                (await Invoke(player, "/gm status")).Text.Contains("Duty off"), "An in-game operator can end the bound duty session.");

            var auditPath = Path.Combine(root.FullName, GmCommandAudit.FileName);
            var journal = File.ReadAllText(auditPath);
            Check(journal.Contains("\"origin\":\"native\"") && journal.Contains("\"command\":\"approve_native_duty\"") &&
                journal.Contains("\"character_id\":42") && !journal.Contains(reference),
                "Protected audit records correlate commands without storing approval references.");
            File.AppendAllText(auditPath, "damaged tail");
            var declined = await Invoke(player, "/gm duty on");
            Check(declined.Text.Contains("audit storage") && !declined.Text.Contains("Approval reference"),
                "A broken audit destination prevents native duty changes.");
            VerifyAuditRetention(root.FullName);

            Task<GmAuthorization?> ReadAuthority(byte[] id, string world, CancellationToken _)
            {
                if (unavailable) throw new IOException("Synthetic authority outage.");
                return Task.FromResult(world == "grease_monkey" && id.AsSpan().SequenceEqual(account) ? grant : null);
            }

            bool Proof() { usedProof++; return true; }

            async Task<NativeCommandReply> Invoke(NativeCommandSession actor, string text)
            {
                clock.Advance(TimeSpan.FromSeconds(1.1));
                return await commands.ExecuteAsync(actor, text, position, cancel) ?? throw new InvalidOperationException("No command response.");
            }

            async Task<string> Request()
            {
                var reply = await Invoke(player, "/gm duty on");
                var match = Regex.Match(reply.Text, @"\b[0-9A-F]{8}\b");
                if (!match.Success) throw new InvalidOperationException("Expected a native approval reference.");
                return match.Value;
            }
        }
        finally { root.Delete(recursive: true); }
    }

    internal static byte[] Chat(string text, uint target = uint.MaxValue)
    {
        var payload = new byte[10 + 2 * text.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 0x000b);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(2), (uint)text.Length);
        Encoding.Unicode.GetBytes(text, payload.AsSpan(6));
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(payload.Length - sizeof(uint)), target);
        return payload;
    }

    private static void VerifyAuditRetention(string root)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, "retention")).FullName;
        var active = Path.Combine(directory, GmCommandAudit.FileName);
        var expired = Path.Combine(directory, $"gm-command-audit-{Guid.NewGuid():N}.ndjson");
        var unrelated = Path.Combine(directory, "gm-command-audit-manual.ndjson");
        var now = DateTimeOffset.UtcNow;
        foreach (var path in new[] { active, expired, unrelated })
        {
            using (var file = OperatorPrivateFile.Create(new FileInfo(path))) file.Write("{}\n"u8);
            File.SetLastWriteTimeUtc(path, now.UtcDateTime.AddDays(path == active ? -1 : -5));
        }
        var audit = new GmCommandAudit(directory, 2);
        Check(audit.TryAppend(new(1, Guid.NewGuid(), now, "grease_monkey", "fixture", "pin", "status", "accepted", 1, false, null)) &&
            File.Exists(active) && !File.Exists(expired) && File.Exists(unrelated) &&
            Directory.GetFiles(directory, "gm-command-audit-*.ndjson").Length == 2,
            "Configured audit retention rolls the journal and removes only expired protected archives.");
    }

    private static void Check(bool passed, string description)
    {
        if (!passed) throw new InvalidOperationException(description);
        Console.WriteLine("PASS  " + description);
    }
}
