using System.Text.Json;
using Nighthaven.World.Hosting;

using var fixture = new TempFixture();
var clock = new FixtureClock();
var path = Path.Combine(fixture.Directory, GmCommandAudit.FileName);
var commands = new GmDutyCommands("grease_monkey", new GmCommandAudit(fixture.Directory), clock);
const string Actor = "test_operator";
var finger = new string('A', 64);
var otherFinger = new string('B', 64);

Check("new operators begin off duty", commands.Execute(Actor, finger, "status", null, 2) is { Status: 200, OnDuty: false });
Check("an unverified assignment cannot enter duty", commands.Execute(Actor, finger, "duty_on", null, null) is { Status: 403 });
Check("enabled step-up is required only for duty entry",
    commands.Execute(Actor, finger, "duty_on", null, 2, consumeProof: () => false) is { Status: 403, Outcome: "passkey_required" });

var first = commands.Execute(Actor, finger, "duty_on", null, 2, consumeProof: () => true);
Check("entry produces a one-time returned duty token", first is { Status: 200, OnDuty: true, DutyToken.Length: 64 });
Check("status requires the matching token and pinned certificate",
    commands.Execute(Actor, finger, "status", first.DutyToken, 2) is { Status: 200, OnDuty: true, DutyToken: null } &&
    commands.Execute(Actor, otherFinger, "status", first.DutyToken, 2) is { Status: 200, OnDuty: false } &&
    commands.Execute(Actor, finger, "status", null, 2) is { Status: 200, OnDuty: false });

var replacement = commands.Execute(Actor, finger, "duty_on", null, 2);
Check("a replacement invalidates the original token", replacement is { Status: 200, DutyToken.Length: 64 } &&
    replacement.DutyToken != first.DutyToken && commands.Execute(Actor, finger, "duty_off", first.DutyToken, 2) is { Status: 409 });
Check("duty exit uses the matching token without a passkey requirement",
    commands.Execute(Actor, finger, "duty_off", replacement.DutyToken, 2,
        consumeProof: () => throw new InvalidOperationException("Should not invoke passkey here.")) is { Status: 200, OnDuty: false } &&
    commands.Execute(Actor, finger, "status", replacement.DutyToken, 2) is { Status: 200, OnDuty: false });

var timed = commands.Execute(Actor, finger, "duty_on", null, 2);
clock.Advance(TimeSpan.FromSeconds(GmDutyCommands.DutyLifetimeSeconds));
Check("duty expires at the time limit", commands.Execute(Actor, finger, "status", timed.DutyToken, 2) is
    { Status: 200, OnDuty: false, SessionExpired: true });
Check("an invalidated token is distinct from a just-expired session",
    commands.Execute(Actor, finger, "status", timed.DutyToken, 2) is { OnDuty: false, SessionExpired: false });
commands.Execute(Actor, finger, "duty_on", null, 2);
clock.Advance(TimeSpan.FromSeconds(GmDutyCommands.DutyLifetimeSeconds));
Check("a stale tab cannot discover another token's expiry",
    commands.Execute(Actor, finger, "status", timed.DutyToken, 2) is { OnDuty: false, SessionExpired: false });
var revoked = commands.Execute(Actor, finger, "duty_on", null, 2);
Check("a newer authority version invalidates cached duty", commands.Execute(Actor, finger, "status", revoked.DutyToken, 3) is { Status: 200, OnDuty: false });
var disconnected = commands.Execute(Actor, finger, "duty_on", null, 3);
Check("outage denies and clears duty even if the version returns",
    commands.Execute(Actor, finger, "status", disconnected.DutyToken, null, authorityUnavailable: true) is { Status: 503 } &&
    commands.Execute(Actor, finger, "status", disconnected.DutyToken, 3) is { Status: 200, OnDuty: false });

var shortClock = new FixtureClock();
var shortDuty = new GmDutyCommands("grease_monkey", new GmCommandAudit(fixture.Directory), shortClock, new(20, 5, 12));
var idle = shortDuty.Execute(Actor, finger, "duty_on", null, 2);
shortClock.Advance(TimeSpan.FromSeconds(5));
Check("configured inactivity expires an untouched duty session", shortDuty.LifetimeSeconds == 12 &&
    shortDuty.Execute(Actor, finger, "status", idle.DutyToken, 2) is { OnDuty: false, SessionExpired: true });
var busy = shortDuty.Execute(Actor, finger, "duty_on", null, 2);
for (var index = 0; index < 2; index++)
{
    shortClock.Advance(TimeSpan.FromSeconds(4));
    Check("valid activity refreshes inactivity within the total lifetime",
        shortDuty.Execute(Actor, finger, "status", busy.DutyToken, 2).OnDuty == true);
}
shortClock.Advance(TimeSpan.FromSeconds(4));
Check("activity cannot extend duty past its absolute lifetime",
    shortDuty.Execute(Actor, finger, "status", busy.DutyToken, 2).OnDuty == false);

using (var held = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    Check("audit failure denies an attempted duty start", commands.Execute(Actor, finger, "duty_on", null, 3) is
        { Status: 503, Outcome: "audit_unavailable", DutyToken: null });
}

var contents = File.ReadAllText(path);
Check("protected audit records exclude issued tokens", !contents.Contains(first.DutyToken!, StringComparison.Ordinal) &&
    !contents.Contains(replacement.DutyToken!, StringComparison.Ordinal));
var matchingStart = false;
foreach (var line in File.ReadLines(path))
{
    using var json = JsonDocument.Parse(line);
    var record = json.RootElement;
    if (record.GetProperty("request_id").GetGuid() == first.RequestId)
    {
        matchingStart = record.GetProperty("session_transition").GetString() == "started" &&
            record.GetProperty("world_id").GetString() == "grease_monkey" &&
            record.GetProperty("operator_fingerprint").GetString() == finger;
    }
}
Check("audit correlates an accepted command to its scoped actor and request", matchingStart);
File.AppendAllText(path, "{unfinished");
Check("an interrupted audit tail fails closed", commands.Execute(Actor, finger, "duty_on", null, 3) is
    { Status: 503, Outcome: "audit_unavailable", DutyToken: null });

static void Check(string label, bool passed)
{
    if (!passed) throw new InvalidOperationException($"Failed {label}");
    Console.WriteLine($"PASS {label}");
}

sealed class FixtureClock : TimeProvider
{
    private long ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => ticks;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
    public void Advance(TimeSpan interval) => ticks += interval.Ticks;
}

sealed class TempFixture : IDisposable
{
    private readonly DirectoryInfo directory = System.IO.Directory.CreateTempSubdirectory("nh-gm-commands-");
    public string Directory => directory.FullName;

    public void Dispose()
    {
        var path = Path.Combine(directory.FullName, GmCommandAudit.FileName);
        if (File.Exists(path)) File.Delete(path);
        directory.Delete();
    }
}
