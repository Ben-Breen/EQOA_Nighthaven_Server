using System.Globalization;
using System.Net;
using Nighthaven.World.Configuration;

namespace Nighthaven.Nos;

internal sealed record FleetConfiguration(string Runtime, string WorldDll, IReadOnlyList<WorldTarget> Worlds,
    TimeSpan StartupTimeout, TimeSpan ShutdownTimeout, int RestartLimit)
{
    public static FleetConfiguration Load(string path)
    {
        path = Path.GetFullPath(path);
        var document = ConfigurationDocument.Read(path);
        document.Only("schema_version", "dotnet", "world_dll", "worlds", "startup_timeout_seconds",
            "shutdown_timeout_seconds", "restart_limit");
        if (ReadText(document.Require("schema_version")) != "1")
        {
            throw document.Location.Error("NOS supports inventory schema version 1.");
        }

        var directory = Path.GetDirectoryName(path)!;
        var runtime = ReadFile(document.Require("dotnet"), directory);
        var worldDll = ReadFile(document.Require("world_dll"), directory);
        if (!Path.GetFileName(runtime).Equals(OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(worldDll).Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            throw document.Location.Error("Supply paths to the dotnet executable and the Release world DLL.");
        }

        var entries = document.Require("worlds").List();
        if (entries.Count is < 1 or > 16)
        {
            throw document.Location.Error("Configure one to sixteen worlds.");
        }

        var worlds = new List<WorldTarget>(entries.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var healthPorts = new HashSet<int>();
        var directoryPorts = new HashSet<int>();
        foreach (var entry in entries)
        {
            var row = entry.Map();
            row.Only("world_id", "config", "health_address", "health_port", "directory_port", "service_plan",
                "operator_auth", "environment");
            var id = ReadText(row.Require("world_id"));
            if (id.Length is < 1 or > 64 || !id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_') ||
                !ids.Add(id))
            {
                throw row.Location.Error("World IDs must be unique lowercase identifiers.");
            }
            var config = ReadFile(row.Require("config"), directory);
            var worldDocument = ConfigurationDocument.Read(config);
            if (ReadText(worldDocument.Require("world_id")) != id ||
                ReadText(worldDocument.Require("profile")) is not ("testing" or "production"))
            {
                throw row.Location.Error("Each entry requires a matching world ID and a testing or production world profile.");
            }

            var healthAddress = row.Get("health_address") is { } address ? ReadText(address) : "127.0.0.1";
            if (healthAddress is not ("127.0.0.1" or "::1"))
            {
                throw row.Location.Error("Use 127.0.0.1 or ::1 for world health probes.");
            }
            var healthPort = ReadNumber(row.Require("health_port"), 1, 65535);
            if (!healthPorts.Add(healthPort))
            {
                throw row.Location.Error("Each world requires a distinct health port.");
            }
            var directoryPort = row.Get("directory_port") is { } port ? ReadNumber(port, 1, 65535) : (int?)null;
            if (directoryPort is { } registrationPort)
            {
                directoryPorts.Add(registrationPort);
            }

            var environment = row.Get("environment")?.List().Select(ReadText).ToArray() ?? [];
            if (environment.Length > 32 || environment.Distinct(StringComparer.Ordinal).Count() != environment.Length ||
                environment.Any(name => name.Length > 128 || !name.All(c => char.IsAsciiLetterUpper(c) ||
                    char.IsAsciiDigit(c) || c == '_') ||
                    !(name.StartsWith("NIGHTHAVEN_", StringComparison.Ordinal) ||
                      name.StartsWith("GREASE_MONKEY_", StringComparison.Ordinal)) ||
                    name.StartsWith("NIGHTHAVEN_MANAGED_", StringComparison.Ordinal)))
            {
                throw row.Location.Error("List only distinct Nighthaven environment variable names.");
            }

            worlds.Add(new WorldTarget(id, config, IPAddress.Parse(healthAddress), healthPort, directoryPort,
                ReadOptionalFile(row, "service_plan", directory), ReadOptionalFile(row, "operator_auth", directory), environment));
        }
        if (healthPorts.Overlaps(directoryPorts))
        {
            throw document.Location.Error("Directory and world health ports must be distinct.");
        }

        return new FleetConfiguration(runtime, worldDll, worlds,
            TimeSpan.FromSeconds(ReadOptionalNumber(document, "startup_timeout_seconds", 45, 1, 300)),
            TimeSpan.FromSeconds(ReadOptionalNumber(document, "shutdown_timeout_seconds", 30, 1, 90)),
            ReadOptionalNumber(document, "restart_limit", 1, 0, 5));
    }

    private static string ReadText(ConfigValue value)
    {
        var scalar = value.Scalar();
        if (string.IsNullOrWhiteSpace(scalar.Value) || scalar.Value.Any(char.IsControl))
        {
            throw value.Location.Error("Supply a nonempty single-line value.");
        }
        return scalar.Value;
    }

    private static int ReadNumber(ConfigValue value, int min, int max)
    {
        if (!int.TryParse(ReadText(value), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number < min || number > max)
        {
            throw value.Location.Error($"Supply an integer from {min} to {max}.");
        }
        return number;
    }

    private static int ReadOptionalNumber(ConfigMap map, string key, int defaultValue, int min, int max) =>
        map.Get(key) is { } value ? ReadNumber(value, min, max) : defaultValue;

    private static string ReadFile(ConfigValue value, string directory)
    {
        try
        {
            var path = Path.GetFullPath(ReadText(value), directory);
            if (File.Exists(path))
            {
                return path;
            }
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw value.Location.Error("Supply a valid file path.");
        }
        throw value.Location.Error("The configured file does not exist.");
    }

    private static string? ReadOptionalFile(ConfigMap map, string key, string directory) =>
        map.Get(key) is { } value ? ReadFile(value, directory) : null;
}

internal sealed record WorldTarget(string Id, string Config, IPAddress HealthAddress, int HealthPort, int? DirectoryPort,
    string? ServicePlan, string? OperatorAuth, string[] Environment)
{
    public Uri HealthEndpoint => new UriBuilder(Uri.UriSchemeHttp, HealthAddress.ToString(), HealthPort, "/health/ready").Uri;
}
