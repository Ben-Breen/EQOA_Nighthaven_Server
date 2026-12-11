using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nighthaven.Guts;
using static Nighthaven.Guts.SessionQualification;

const string worldConfiguration = "world-configuration";
const string discoverySmoke = "discovery-smoke";
const string gmRestart = "gm-authority-restart";
const string mysqlOutage = "mysql-outage";
const string mysqlBackupRestore = "mysql-backup-restore";
const string worldProject = "server/Nighthaven.World/Nighthaven.World.csproj";
const string smokeProject = "tests/Nighthaven.Discovery.Smoke/Nighthaven.Discovery.Smoke.csproj";
const string worldAssembly = "nighthaven-world.dll";
const string smokeAssembly = "Nighthaven.Discovery.Smoke.dll";
const string usage = """
    nighthaven-guts list
    nighthaven-guts test [world-configuration | discovery-smoke | gm-authority-restart | --all] [--mysql-bin <directory>]
    nighthaven-guts test --module rrts [session-qualification | <scenario>] [--mysql-bin <directory>]
    nighthaven-guts review-promotion <feature-id> <rrts-report.json> --candidate-world-sha256 <hash>

    test runs the configuration and discovery checks by default.
    Select gm-authority-restart or --all and supply --mysql-bin for the GM restart check.
    Select the RRTS module to run all resilience scenarios. See list for names.
    Supply --mysql-bin for the MySQL and unexpected disconnect scenarios.
    The report is JSON on stdout. Exit 0 for pass, 1 for test failure, or 2 for a blocked or invalid run.
    """;

if (args is [] or ["--help"] or ["-h"])
{
    Console.WriteLine(usage);
    return 0;
}
if (args is ["list"])
{
    Console.WriteLine(worldConfiguration);
    Console.WriteLine(discoverySmoke);
    Console.WriteLine($"{gmRestart} (explicit selection, disposable MySQL)");
    Console.WriteLine("RRTS module");
    Console.WriteLine($"  {mysqlOutage} (disposable MySQL)");
    Console.WriteLine($"  {mysqlBackupRestore} (disposable MySQL)");
    Console.WriteLine($"  {Disconnect} (disposable MySQL)");
    Console.WriteLine($"  {PacketDelivery}");
    Console.WriteLine($"  {IdleResume}");
    Console.WriteLine("  session-qualification (disconnect, packet delivery, and idle/resume)");
    return 0;
}
if (args is ["review-promotion", var feature, var reportPath, "--candidate-world-sha256", var candidateHash])
    return PromotionReview.Run(feature, reportPath, candidateHash);

string? mysqlBin = null;
if (args is [.., "--mysql-bin", var directory])
{
    mysqlBin = directory;
    args = args[..^2];
}
string[]? selected = args switch
{
    ["test"] => [worldConfiguration, discoverySmoke],
    ["test", "--all"] => [worldConfiguration, discoverySmoke, gmRestart],
    ["test", worldConfiguration or discoverySmoke or gmRestart] => [args[1]],
    ["test", "--module", "rrts"] => [mysqlOutage, mysqlBackupRestore, .. Checks.Keys],
    ["test", "--module", "rrts", "session-qualification"] => [.. Checks.Keys],
    ["test", "--module", "rrts", mysqlOutage or mysqlBackupRestore or Disconnect or PacketDelivery or IdleResume] => [args[3]],
    _ => null
};
if (selected is null || (mysqlBin is not null && !selected.Any(id => id is gmRestart or mysqlOutage or mysqlBackupRestore or Disconnect)))
{
    Console.Error.WriteLine(usage);
    return 2;
}

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
Console.CancelKeyPress += cancel;
var token = cancellation.Token;
var elapsed = Stopwatch.StartNew();
var report = new RunReport { Module = args is ["test", "--module", "rrts", ..] ? "rrts" : null };
DirectoryInfo? scratch = null;
try
{
    var repository = FindRepository(Environment.CurrentDirectory) ?? FindRepository(AppContext.BaseDirectory)
        ?? throw new IOException("Run GUTS from an EQOA_Nighthaven_Server checkout.");
    report.Source = await SourceEvidence.ReadAsync(repository, token);
    report.Toolchain["dotnet_runtime"] = RuntimeInformation.FrameworkDescription;
    report.Toolchain["platform"] = RuntimeInformation.RuntimeIdentifier;
    scratch = Directory.CreateTempSubdirectory("nighthaven-guts-");
    var build = Path.Combine(scratch.FullName, "build");
    var withSmoke = selected.Any(id => id == discoverySmoke || Checks.ContainsKey(id));
    const string world = "Nighthaven.World";
    const string smoke = "Nighthaven.Discovery.Smoke";
    string ReleaseDirectory(string name) => Path.Combine(build, "bin", name, "release");
    var worldDll = Path.Combine(ReleaseDirectory(world), worldAssembly);
    var smokeDll = Path.Combine(ReleaseDirectory(smoke), smokeAssembly);
    if (selected.Any(id => id != mysqlBackupRestore))
    {
        await BuildRelease(withSmoke ? smokeProject : worldProject, repository, build, report, token);
        var worldRuntime = report.RuntimeBundles[world] = RuntimeBundle.Read(ReleaseDirectory(world), worldAssembly);
        if (withSmoke)
        {
            var smokeRuntime = report.RuntimeBundles[smoke] = RuntimeBundle.Read(ReleaseDirectory(smoke), smokeAssembly);
            if (!smokeRuntime.Files.TryGetValue(worldAssembly, out var referencedWorld) ||
                referencedWorld != worldRuntime.Files[worldAssembly])
                throw new IOException("The discovery smoke project did not receive the same world assembly.");
        }
    }

    foreach (var id in selected)
    {
        token.ThrowIfCancellationRequested();
        Console.Error.WriteLine($"Running {id}.");
        var runtime = id == mysqlBackupRestore ? null :
            report.RuntimeBundles[id is discoverySmoke or PacketDelivery or IdleResume ? smoke : world];
        var result = await RunCheck(id, runtime?.Sha256, repository, scratch.FullName, worldDll, smokeDll, mysqlBin, report, token);
        if (Checks.TryGetValue(id, out var qualification))
            result = result with { Qualification = qualification, ProbeRuntimeSha256 = id == Disconnect ? report.RuntimeBundles[smoke].Sha256 : null };
        report.Checks.Add(result);
        Console.Error.WriteLine($"{result.Outcome}: {id} ({result.Assertions.Length} assertions). {result.Reason}".TrimEnd());
    }

    var after = await SourceEvidence.ReadAsync(repository, token);
    if (report.Source.Commit != after.Commit || report.Source.InputsSha256 != after.InputsSha256)
        throw new IOException("The source or fixture inputs changed during the run.");
    foreach (var (projectName, before) in report.RuntimeBundles)
    {
        if (RuntimeBundle.Read(ReleaseDirectory(projectName), before.EntryPoint).Sha256 != before.Sha256)
            throw new IOException($"The {projectName} Release files changed during the run.");
    }
}
catch (OperationCanceledException) when (token.IsCancellationRequested)
{
    report.Error = "The run was cancelled.";
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or TimeoutException)
{
    report.Error = error.Message;
}
finally
{
    Console.CancelKeyPress -= cancel;
    if (scratch is not null)
    {
        try { scratch.Delete(recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            var cleanup = $"Could not remove the GUTS scratch directory. {error.Message}";
            report.Error = report.Error is null ? cleanup : $"{report.Error} {cleanup}";
        }
    }
}

if (report.Error is not null) Console.Error.WriteLine(report.Error);
foreach (var id in selected.Skip(report.Checks.Count))
    report.Checks.Add(new(id, "blocked", null, 0, null, [], report.Error));
report.Outcome = report.Error is not null || report.Checks.Any(check => check.Outcome == "blocked") ? "blocked"
    : report.Checks.Any(check => check.Outcome == "failed") ? "failed" : "passed";
report.DurationMs = elapsed.ElapsedMilliseconds;
Console.WriteLine(JsonSerializer.Serialize(report, RunReport.JsonOptions));
return report.Outcome switch { "passed" => 0, "failed" => 1, _ => 2 };

static async Task BuildRelease(string project, string repository, string build, RunReport report, CancellationToken cancellationToken)
{
    report.BuildProject = project;
    report.Toolchain["dotnet_sdk"] = await VersionAsync("dotnet", repository, cancellationToken);
    Console.Error.WriteLine($"Building {project} in Release.");
    var compiled = await CheckProcess.RunAsync("dotnet",
        ["build", project, "--configuration", "Release", "--artifacts-path", build, "--nologo", "--disable-build-servers",
            "-p:RestoreLockedMode=true", "-p:ContinuousIntegrationBuild=true", $"-p:PathMap={build}=/nighthaven-guts-build",
            "--warnaserror", "-warnNotAsError:NU1900"],
        repository, TimeSpan.FromMinutes(3), cancellationToken);
    report.BuildWarnings = Lines(compiled.Output + "\n" + compiled.Error)
        .Where(line => line.Contains(": warning ", StringComparison.Ordinal)).Distinct().ToArray();
    foreach (var warning in report.BuildWarnings) Console.Error.WriteLine(warning);
    if (compiled.ExitCode != 0)
    {
        Console.Error.WriteLine(compiled.Output + compiled.Error);
        throw new IOException($"The locked Release build failed (exit {compiled.ExitCode}).");
    }
}

static async Task<CheckResult> RunCheck(string id, string? runtimeSha256, string repository, string scratch,
    string worldDll, string smokeDll, string? mysqlBin, RunReport report, CancellationToken cancellationToken)
{
    var timer = Stopwatch.StartNew();
    CheckResult Block(string reason) => new(id, "blocked", runtimeSha256, timer.ElapsedMilliseconds, null, [], reason);

    try
    {
        var executable = "dotnet";
        string[] arguments = [smokeDll];
        var (mysqlMode, completion, timeoutSeconds) = id switch
        {
            gmRestart => ("-GmAuthorityRestart", "GM authority restart checks passed.", 150),
            mysqlOutage => ("-OutageOnly", "MySQL outage and re-registration checks passed.", 240),
            mysqlBackupRestore => ("-BackupRestoreOnly", "MySQL backup and restore checks passed.", 240),
            Disconnect => ("-DisconnectRecoveryOnly", "Unexpected disconnect and position recovery checks passed.", 180),
            worldConfiguration => (null, "configuration checks passed.", 90),
            _ => (null, null, 90)
        };
        if (id is PacketDelivery or IdleResume)
        {
            arguments = [smokeDll, "--session-resilience", id];
        }
        else if (id != discoverySmoke)
        {
            executable = "pwsh";
            if (!report.Toolchain.ContainsKey("powershell"))
                report.Toolchain["powershell"] = await VersionAsync(executable, repository, cancellationToken);
            var script = id == worldConfiguration ? "Test-WorldConfiguration.ps1" : "Test-MySqlReadiness.ps1";
            arguments = ["-NoProfile", "-NonInteractive", "-File", Path.Combine(repository, "tests", script)];
            if (runtimeSha256 is not null)
                arguments = [.. arguments, "-Dotnet", "dotnet", "-WorldDll", worldDll];
            if (id == Disconnect)
                arguments = [.. arguments, "-DiscoveryProbeDll", smokeDll];
        }
        if (mysqlMode is not null)
        {
            if (string.IsNullOrWhiteSpace(mysqlBin))
                return Block("Supply --mysql-bin with the directory containing the MySQL 8.4 executables.");
            var mysqlDirectory = Path.GetFullPath(mysqlBin);
            var extension = OperatingSystem.IsWindows() ? ".exe" : "";
            string[] required = id == mysqlBackupRestore ? ["mysqld", "mysql", "mysqladmin", "mysqldump"] : ["mysqld", "mysql", "mysqladmin"];
            var missing = required.Where(name => !File.Exists(Path.Combine(mysqlDirectory, name + extension))).ToArray();
            if (missing.Length != 0)
                return Block($"Missing MySQL executables: {string.Join(", ", missing)}.");
            if (!report.Toolchain.ContainsKey("mysql"))
                report.Toolchain["mysql"] = await VersionAsync(Path.Combine(mysqlDirectory, "mysqld" + extension), repository, cancellationToken);
            if (!report.Toolchain["mysql"].Contains("Ver 8.4.", StringComparison.Ordinal))
                return Block("The fixture requires MySQL 8.4.");
            arguments = [.. arguments, mysqlMode, "-MySqlBin", mysqlDirectory];
            if (id == gmRestart)
            {
                var python = OperatingSystem.IsWindows() ? "python" : "python3";
                report.Toolchain["python"] = await VersionAsync(python, repository, cancellationToken);
                arguments = [.. arguments, "-Python", python];
            }
        }

        var temporary = Directory.CreateDirectory(Path.Combine(scratch, $"f{report.Checks.Count}")).FullName;
        var result = await CheckProcess.RunAsync(executable, arguments, repository,
            TimeSpan.FromSeconds(timeoutSeconds), cancellationToken, temporary);
        var output = Lines(result.Output);
        var assertions = output.Where(line => line.StartsWith("PASS ", StringComparison.Ordinal))
            .Select(line => line[5..].TrimStart()).ToArray();
        var passed = result.ExitCode == 0 && assertions.Length > 0 &&
            (completion is null || output.Contains($"{assertions.Length} {completion}"));
        if (!passed && result.Error.Length > 0) Console.Error.WriteLine(result.Error.TrimEnd());
        return new(id, passed ? "passed" : "failed", runtimeSha256, timer.ElapsedMilliseconds, result.ExitCode, assertions,
            passed ? null : result.ExitCode == 0 ? "The check did not report completion." : "The check returned an error.");
    }
    catch (TimeoutException error)
    {
        return new(id, "failed", runtimeSha256, timer.ElapsedMilliseconds, null, [], error.Message);
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
    {
        return Block(error.Message);
    }
}

static async Task<string> VersionAsync(string program, string repository, CancellationToken cancellationToken)
{
    var result = await CheckProcess.RunAsync(program, ["--version"], repository, TimeSpan.FromSeconds(15), cancellationToken);
    if (result.ExitCode != 0) throw new IOException($"Could not determine the version of {Path.GetFileName(program)}.");
    var version = (result.Output.Length != 0 ? result.Output : result.Error).Trim();
    return version.Length != 0 ? version : throw new IOException($"No version reported by {Path.GetFileName(program)}.");
}

static string? FindRepository(string start)
{
    for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Combine(directory.FullName, worldProject)) &&
            File.Exists(Path.Combine(directory.FullName, "tests/Test-WorldConfiguration.ps1")))
            return directory.FullName;
    }
    return null;
}

static string[] Lines(string text) =>
    text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

internal sealed record CheckResult(string Id, string Outcome, string? RuntimeSha256, long DurationMs, int? ExitCode,
    string[] Assertions, string? Reason, QualificationScope? Qualification = null, string? ProbeRuntimeSha256 = null);

internal sealed class RunReport
{
    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        AllowDuplicateProperties = false,
        WriteIndented = true
    };

    public int SchemaVersion => 1;
    public DateTimeOffset StartedUtc { get; } = DateTimeOffset.UtcNow;
    public string? Configuration => BuildProject is null ? null : "Release";
    public string? Module { get; init; }
    public string? BuildProject { get; set; }
    public SourceEvidence? Source { get; set; }
    public SortedDictionary<string, string> Toolchain { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, RuntimeBundle> RuntimeBundles { get; } = new(StringComparer.Ordinal);
    public string[] BuildWarnings { get; set; } = [];
    public List<CheckResult> Checks { get; } = [];
    public long DurationMs { get; set; }
    public string Outcome { get; set; } = "blocked";
    public string? Error { get; set; }
}
