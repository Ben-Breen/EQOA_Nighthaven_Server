using System.Security.Cryptography;
using System.Text;

namespace Nighthaven.Guts;

internal sealed record SourceEvidence(string Commit, bool Dirty, string InputsSha256, SortedDictionary<string, string> InputFiles)
{
    private static readonly string[] Inputs =
    [
        ".gitattributes", "global.json", "NuGet.Config", "nuget.config",
        "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props",
        "server/Nighthaven.World", "server/Nighthaven.Accounts", "server/Nighthaven.Diagnostics",
        "tools/Nighthaven.Guts", "tests/Nighthaven.Discovery.Smoke",
        "tests/Test-WorldConfiguration.ps1", "tests/Test-MySqlReadiness.ps1", "tests/Test-MySqlDiscovery.ps1",
        "tests/Test-GmOperatorCommands.py",
        "config/defaults.yaml", "config/profiles", "config/worlds",
        "deployment/mysql/create_nighthaven_accounts.sql", "deployment/mysql/add_gm_provisioning.sql",
        "deployment/mysql/add_grease_monkey_world_metadata.sql", "deployment/mysql/create_nighthaven_prod.sql",
        "deployment/mysql/add_station_account_ids.sql", "deployment/mysql/add_grease_monkey_character_positions.sql",
        "deployment/mysql/Backup-NighthavenMySql.ps1", "deployment/mysql/Restore-NighthavenMySql.ps1",
        "deployment/mysql/MySqlSnapshot.Common.ps1", "tools/DatabaseLab/mysql/create_nighthaven_test.sql",
        "tools/DatabaseLab/mysql/extend_lab_character_creation.sql"
    ];

    public static async Task<SourceEvidence> ReadAsync(string repository, CancellationToken cancellationToken)
    {
        async Task<string> Git(params string[] arguments)
        {
            var result = await CheckProcess.RunAsync("git", ["--no-optional-locks", .. arguments], repository,
                TimeSpan.FromSeconds(15), cancellationToken);
            if (result.ExitCode != 0) throw new IOException($"Git could not record provenance. {result.Error.Trim()}");
            return result.Output;
        }

        var commit = (await Git("rev-parse", "HEAD")).Trim();
        var dirty = (await Git("status", "--porcelain=v1", "--untracked-files=normal")).Length != 0;
        var names = await Git(["ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", .. Inputs]);
        var files = EvidenceHash.Files(repository, names.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => Path.Combine(repository, name)).Where(File.Exists));
        return new(commit, dirty, EvidenceHash.Manifest(files), files);
    }
}

internal sealed record RuntimeBundle(string EntryPoint, string Sha256, SortedDictionary<string, string> Files)
{
    public static RuntimeBundle Read(string directory, string entryPoint)
    {
        var files = EvidenceHash.Files(directory, Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => !string.Equals(Path.GetExtension(path), ".pdb", StringComparison.OrdinalIgnoreCase)));
        if (!files.ContainsKey(entryPoint) || !files.ContainsKey(Path.ChangeExtension(entryPoint, ".runtimeconfig.json")))
            throw new IOException($"The Release output for {entryPoint} is incomplete.");
        return new(entryPoint, EvidenceHash.Manifest(files), files);
    }
}

internal static class EvidenceHash
{
    public static SortedDictionary<string, string> Files(string root, IEnumerable<string> paths)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            using var file = File.OpenRead(path);
            files[Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')] =
                Convert.ToHexStringLower(SHA256.HashData(file));
        }
        return files;
    }

    public static string Manifest(SortedDictionary<string, string> files) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Concat(files.Select(file => $"{file.Key}\0{file.Value}\n")))));
}
