using System.Security.Cryptography;

namespace Nighthaven.World.Hosting;

internal sealed class GmDutyCommands(string worldId, GmCommandAudit audit, TimeProvider clock, GmDutyPolicy? policy = null)
{
    public const int DutyLifetimeSeconds = 900;
    private const int MaxSessions = 64;
    private static readonly TimeSpan ApprovalLifetime = TimeSpan.FromMinutes(2);
    private readonly GmDutyPolicy policy = policy ?? new();
    private readonly object sync = new();
    private readonly Dictionary<string, Session> sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, NativeDuty> nativeDuty = [];
    private readonly Dictionary<Guid, NativeApproval> approvals = [];

    internal int LifetimeSeconds => policy.LifetimeSeconds;

    public GmCommandResult Execute(string operatorId, string fingerprint, string command, string? token,
        ulong? authorizationVersion, bool authorityUnavailable = false, Func<bool>? consumeProof = null)
    {
        lock (sync)
        {
            var active = sessions.GetValueOrDefault(fingerprint);
            string? transition = null;
            var tokenExpired = false;
            if (active is not null && (active.Version != authorizationVersion || IsExpired(active)))
            {
                transition = authorizationVersion is null && authorityUnavailable ? "authority_unavailable" :
                    active.Version != authorizationVersion ? "authorization_changed" : "expired";
                // A different tab or a stale token must not learn why another session ended.
                tokenExpired = transition == "expired" && TokenMatches(token, active);
                sessions.Remove(fingerprint);
                active = null;
            }

            if (authorizationVersion is not { } version)
            {
                return WriteDecision(authorityUnavailable ? 503 : 403, authorityUnavailable ? "authority_unavailable" : "denied");
            }

            var matches = active is not null && TokenMatches(token, active);
            if (command == "status")
            {
                var result = WriteDecision(200, "accepted", matches);
                if (matches && result.Status == 200)
                {
                    var refreshed = active! with { Activity = clock.GetTimestamp() };
                    sessions[fingerprint] = refreshed;
                    return result with { RemainingSeconds = RemainingSeconds(refreshed.Started, refreshed.Activity) };
                }
                return result;
            }

            if (command == "duty_off")
            {
                if (!matches)
                {
                    return WriteDecision(409, "invalid_duty_session");
                }
                var stopped = WriteDecision(200, "accepted", false, "ended");
                if (stopped.Status == 200) sessions.Remove(fingerprint);
                return stopped;
            }

            if (command != "duty_on") return WriteDecision(400, "unsupported_command");

            if (active is null && sessions.Count >= MaxSessions)
            {
                foreach (var expired in sessions.Where(entry => IsExpired(entry.Value)).Select(entry => entry.Key).ToArray())
                {
                    sessions.Remove(expired);
                }
                if (sessions.Count >= MaxSessions) return WriteDecision(503, "duty_capacity");
            }

            if (consumeProof is not null && !consumeProof()) return WriteDecision(403, "passkey_required");

            var secret = RandomNumberGenerator.GetBytes(32);
            try
            {
                var now = clock.GetTimestamp();
                var replacement = new Session(version, now, now, SHA256.HashData(secret));
                var started = WriteDecision(200, "accepted", true, active is null ? "started" : "replaced");
                if (started.Status != 200) return started;
                sessions[fingerprint] = replacement;
                return started with { DutyToken = Convert.ToHexString(secret), RemainingSeconds = RemainingSeconds(now, now) };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }

            GmCommandResult WriteDecision(int status, string outcome, bool? onDuty = null, string? change = null)
            {
                var id = Guid.NewGuid();
                var record = new GmAuditRecord(1, id, clock.GetUtcNow(), worldId, operatorId, fingerprint, command,
                    outcome, authorizationVersion, onDuty, change ?? transition);
                return audit.TryAppend(record)
                    ? new GmCommandResult(status, outcome, id, onDuty,
                        SessionExpired: tokenExpired && command is "status" or "duty_off")
                    : new GmCommandResult(503, "audit_unavailable", id);
            }
        }
    }

    internal GmCommandResult ExecuteNative(NativeGmActor actor, string command, ulong? version, bool permitted, bool requiresDuty,
        bool authorityUnavailable)
    {
        lock (sync)
        {
            var active = FindNativeDuty(actor.SessionId, version);
            if (approvals.TryGetValue(actor.SessionId, out var pending) &&
                (pending.Version != version || clock.GetElapsedTime(pending.Created) >= ApprovalLifetime))
            {
                approvals.Remove(actor.SessionId);
            }
            if (version is null || !permitted)
                return WriteNative(actor, command, authorityUnavailable ? 503 : 403,
                    authorityUnavailable ? "authority_unavailable" : "denied", version, active);

            if (command == "gm_duty_on" && active is null)
            {
                foreach (var expired in approvals.Values.Where(p => clock.GetElapsedTime(p.Created) >= ApprovalLifetime).ToArray())
                    approvals.Remove(expired.Actor.SessionId);
                if (approvals.TryGetValue(actor.SessionId, out pending))
                {
                    var repeated = WriteNative(actor, command, 200, "approval_pending", version);
                    return repeated.Status == 200 ? repeated with { ApprovalReference = pending.Reference } : repeated;
                }
                if (approvals.Count >= MaxSessions) return WriteNative(actor, command, 503, "duty_capacity", version);
                string reference;
                do { reference = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)); }
                while (approvals.Values.Any(approval => approval.Reference == reference));
                var result = WriteNative(actor, command, 200, "approval_pending", version);
                if (result.Status != 200) return result;
                approvals[actor.SessionId] = new(actor, version.Value, clock.GetTimestamp(), reference);
                return result with { ApprovalReference = reference };
            }

            if (command == "gm_duty_off")
            {
                var ended = WriteNative(actor, command, 200, "accepted", version, active, "ended");
                if (ended.Status != 200) return ended;
                CloseNative(actor.SessionId);
                return ended with { OnDuty = false };
            }

            if (requiresDuty && active is null) return WriteNative(actor, command, 403, "duty_required", version);
            var accepted = WriteNative(actor, command, 200, "accepted", version, active);
            if (accepted.Status == 200 && active is not null)
                nativeDuty[actor.SessionId] = active with { Activity = clock.GetTimestamp() };
            return accepted;
        }
    }

    internal GmCommandResult ApproveNative(string operatorId, string fingerprint, string accountReference,
        string reference, ulong? version, bool unavailable, Func<bool>? consumeProof)
    {
        lock (sync)
        {
            var pending = approvals.Values.FirstOrDefault(p => p.Reference == reference && p.Actor.AccountReference == accountReference);
            if (pending is null || clock.GetElapsedTime(pending.Created) >= ApprovalLifetime)
                return WriteApproval(409, "invalid_duty_request");
            if (version is null || pending.Version != version)
            {
                approvals.Remove(pending.Actor.SessionId);
                return WriteApproval(unavailable ? 503 : 403, unavailable ? "authority_unavailable" : "denied");
            }
            if (consumeProof is not null && !consumeProof()) return WriteApproval(403, "passkey_required");

            var result = WriteApproval(200, "accepted", "started");
            if (result.Status != 200) return result;
            approvals.Remove(pending.Actor.SessionId);
            var now = clock.GetTimestamp();
            nativeDuty[pending.Actor.SessionId] = new(version.Value, now, now, operatorId, fingerprint);
            return result with { OnDuty = true };

            GmCommandResult WriteApproval(int status, string outcome, string? transition = null) =>
                WriteDecision(operatorId, fingerprint, "approve_native_duty", status, outcome, version,
                    transition == "started", transition, accountReference, pending?.Actor.CharacterId, "https");
        }
    }

    internal void CloseNative(Guid sessionId)
    {
        lock (sync)
        {
            nativeDuty.Remove(sessionId);
            approvals.Remove(sessionId);
        }
    }

    internal bool HasNativeDuty(Guid sessionId, ulong? version)
    {
        lock (sync) return FindNativeDuty(sessionId, version) is not null;
    }

    private NativeDuty? FindNativeDuty(Guid sessionId, ulong? version)
    {
        if (nativeDuty.GetValueOrDefault(sessionId) is not { } active) return null;
        if (active.Version == version && !IsExpired(active.Started, active.Activity)) return active;
        nativeDuty.Remove(sessionId);
        return null;
    }

    private GmCommandResult WriteNative(NativeGmActor actor, string command, int status, string outcome, ulong? version,
        NativeDuty? active = null, string? transition = null) =>
        WriteDecision(active?.OperatorId ?? "player", active?.Fingerprint ?? "", command, status, outcome, version,
            active is not null && transition != "ended", transition, actor.AccountReference, actor.CharacterId, "native");

    private GmCommandResult WriteDecision(string operatorId, string fingerprint, string command, int status,
        string outcome, ulong? version, bool onDuty, string? transition, string account, int? character, string origin)
    {
        var id = Guid.NewGuid();
        return audit.TryAppend(new GmAuditRecord(1, id, clock.GetUtcNow(), worldId, operatorId, fingerprint,
            command, outcome, version, onDuty, transition, account, character, origin))
            ? new GmCommandResult(status, outcome, id, onDuty)
            : new GmCommandResult(503, "audit_unavailable", id);
    }

    private bool IsExpired(Session item) => IsExpired(item.Started, item.Activity);

    private bool IsExpired(long started, long activity) =>
        clock.GetElapsedTime(started) >= TimeSpan.FromSeconds(policy.LifetimeSeconds) ||
        clock.GetElapsedTime(activity) >= TimeSpan.FromSeconds(policy.InactivitySeconds);

    private int RemainingSeconds(long started, long activity) => (int)Math.Max(0, Math.Ceiling(Math.Min(
        policy.LifetimeSeconds - clock.GetElapsedTime(started).TotalSeconds,
        policy.InactivitySeconds - clock.GetElapsedTime(activity).TotalSeconds)));

    private static bool TokenMatches(string? provided, Session item)
    {
        if (provided is not { Length: 64 } || !provided.All(char.IsAsciiHexDigitUpper)) return false;
        var bytes = Convert.FromHexString(provided);
        try
        {
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), item.TokenHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private sealed record Session(ulong Version, long Started, long Activity, byte[] TokenHash);
    private sealed record NativeDuty(ulong Version, long Started, long Activity, string OperatorId, string Fingerprint);
    private sealed record NativeApproval(NativeGmActor Actor, ulong Version, long Created, string Reference);
}

internal sealed record GmCommandResult(int Status, string Outcome, Guid RequestId, bool? OnDuty = null,
    string? DutyToken = null, string? ApprovalReference = null, int? RemainingSeconds = null, bool SessionExpired = false);

internal sealed record GmDutyPolicy(int DurationSeconds = 900, int InactivitySeconds = 900, int AbsoluteLifetimeSeconds = 900)
{
    internal int LifetimeSeconds => Math.Min(DurationSeconds, AbsoluteLifetimeSeconds);
}

internal sealed record NativeGmActor(Guid SessionId, string AccountReference, int CharacterId);
