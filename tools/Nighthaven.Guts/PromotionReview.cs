using System.Security.Cryptography;
using System.Text.Json;

namespace Nighthaven.Guts;

internal sealed record QualificationScope(string RequirementId, string Coverage);

internal static class SessionQualification
{
    public const string Disconnect = "unexpected-disconnect";
    public const string PacketDelivery = "packet-loss-reordering";
    public const string IdleResume = "extended-idle-resume";
    public static IReadOnlyDictionary<string, QualificationScope> Checks { get; } =
        new Dictionary<string, QualificationScope>(StringComparer.Ordinal)
        {
            [Disconnect] = new("NH-E11", "synthetic-loopback-mysql-checkpoint"),
            [PacketDelivery] = new("NH-E11-STABILITY", "synthetic-wire"),
            [IdleResume] = new("NH-E11-STABILITY", "synthetic-clock")
        };
}

internal static class PromotionReview
{
    public static int Run(string feature, string path, string candidateWorldHash)
    {
        if (feature.Length is < 1 or > 64 ||
            !char.IsAsciiLetterOrDigit(feature[0]) || !feature.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ||
            !IsSha256(candidateWorldHash))
        {
            Console.Error.WriteLine("Supply a feature ID and the candidate world bundle's SHA-256.");
            return 2;
        }

        try
        {
            using var file = File.OpenRead(path);
            if (file.Length is <= 0 or > 2_097_152)
                throw new InvalidDataException("Use a version 1 RRTS report of at most 2 MiB.");
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            var report = JsonSerializer.Deserialize<ReportInput>(bytes, RunReport.JsonOptions)
                ?? throw new InvalidDataException("Expected an RRTS report.");
            if (report is not { SchemaVersion: 1, Module: "rrts", Configuration: "Release",
                    Outcome: "passed" or "failed" or "blocked", Checks.Length: > 0 } ||
                report.Checks.Any(check => check is null || string.IsNullOrWhiteSpace(check.Id)) ||
                report.Checks.Select(check => check.Id).Distinct(StringComparer.Ordinal).Count() != report.Checks.Length)
                throw new InvalidDataException("Expected a version 1 Release RRTS report with unique checks.");

            if (report.Source is not { Commit: { Length: 40 or 64 }, Dirty: not null } source ||
                !source.Commit.All(char.IsAsciiHexDigit) || !MatchesManifest(source.InputFiles, source.InputsSha256))
                throw new InvalidDataException("Source provenance is missing or inconsistent.");

            if (report.RuntimeBundles is null || !report.RuntimeBundles.TryGetValue("Nighthaven.World", out var world) ||
                !IsBundle(world, "nighthaven-world.dll") || world.Sha256 != candidateWorldHash.ToLowerInvariant())
                throw new InvalidDataException("The reported world bundle does not match the supplied Release candidate.");
            report.RuntimeBundles.TryGetValue("Nighthaven.Discovery.Smoke", out var probe);
            if (probe is not null && (!IsBundle(probe, "Nighthaven.Discovery.Smoke.dll") ||
                !probe.Files.TryGetValue(world.EntryPoint, out var referencedWorld) || referencedWorld != world.Files[world.EntryPoint]))
                throw new InvalidDataException("The discovery probe is not attributable to the candidate world assembly.");

            var checks = SessionQualification.Checks.Select(required =>
            {
                var check = report.Checks.SingleOrDefault(result => result.Id == required.Key);
                var outcome = check switch
                {
                    null => "missing",
                    { Outcome: "failed" } => "failed",
                    { Outcome: "blocked" } => "blocked",
                    { Outcome: "passed", ExitCode: 0, Assertions.Length: > 0 } when probe is not null &&
                        check.Qualification == required.Value && check.Assertions.All(assertion => !string.IsNullOrWhiteSpace(assertion)) &&
                        (check.Id == SessionQualification.Disconnect
                            ? check.RuntimeSha256 == world.Sha256 && check.ProbeRuntimeSha256 == probe.Sha256
                            : check.RuntimeSha256 == probe.Sha256) => "passed",
                    _ => "invalid"
                };
                return new { id = required.Key, qualification = required.Value, outcome, assertions = check?.Assertions ?? [] };
            }).ToArray();
            var outcome = report.Error is not null || report.Outcome == "blocked" ||
                checks.Any(check => check.outcome is "blocked" or "missing" or "invalid") ? "blocked"
                : report.Outcome == "failed" || checks.Any(check => check.outcome == "failed") ? "failed"
                : "automated_evidence_ready";

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema_version = 1,
                feature_id = feature,
                promotion_requirement_id = "NH-FEATURE-001",
                outcome,
                source_commit = source.Commit,
                source_dirty = source.Dirty,
                source_inputs_sha256 = source.InputsSha256,
                candidate_world_sha256 = world.Sha256,
                report_sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                checks,
                promotion_status = "owner_review_required",
                remaining_review = new[]
                {
                    "supported_client_qualification", "feature_dependencies_and_effective_configuration",
                    "approved_release_and_explicit_activation", "tested_rollback"
                }
            }, RunReport.JsonOptions));
            return outcome switch { "automated_evidence_ready" => 0, "failed" => 1, _ => 2 };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
        {
            Console.Error.WriteLine($"Promotion evidence could not be read: {error.Message}");
            return 2;
        }
    }

    private static bool IsSha256(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);

    private static bool MatchesManifest(SortedDictionary<string, string>? files, string? sha256) =>
        IsSha256(sha256) && files is { Count: > 0 } &&
        files.All(file => file.Key.Length > 0 && !file.Key.Contains('\n') && !file.Key.Contains('\0') && IsSha256(file.Value)) &&
        sha256 == EvidenceHash.Manifest(new SortedDictionary<string, string>(files, StringComparer.Ordinal));

    private static bool IsBundle(RuntimeBundle? bundle, string entryPoint) =>
        bundle?.EntryPoint == entryPoint && MatchesManifest(bundle.Files, bundle.Sha256) &&
        bundle.Files.ContainsKey(entryPoint) && bundle.Files.ContainsKey(Path.ChangeExtension(entryPoint, ".runtimeconfig.json"));

    private sealed record ReportInput(int SchemaVersion, string? Module, string? Configuration, string? Outcome,
        string? Error, SourceInput? Source, Dictionary<string, RuntimeBundle>? RuntimeBundles, CheckResult[]? Checks);

    private sealed record SourceInput(string? Commit, bool? Dirty, string? InputsSha256, SortedDictionary<string, string>? InputFiles);
}
