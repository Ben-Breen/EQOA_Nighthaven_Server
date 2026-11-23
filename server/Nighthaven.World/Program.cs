using System.Globalization;
using System.Text.Json;
using Nighthaven.World.Configuration;
using Nighthaven.World.Hosting;
using Nighthaven.World.WorldDirectory;

const string usage = """
    nighthaven-world --config <world.yaml> (--validate-config | --print-effective-config)
                    [--advertised-name <name>] [--log-level <level>]
    nighthaven-world --validate-inventory <worlds-directory>
    nighthaven-world --config <world.yaml> --run-development --health-port <port>
                    [--require-mysql [--directory-port <port>]]
                    [--advertised-name <name>] [--log-level <level>]
    nighthaven-world --run-directory <worlds-directory> --directory-port <port>
    nighthaven-world --help
    """;

if (args is ["--help"])
{
    Console.WriteLine(usage);
    return 0;
}

try
{
    var options = ParseArguments(args);
    var environmentLogLevel = Environment.GetEnvironmentVariable(WorldConfigurationLoader.LogLevelEnvironmentVariable);
    if (options.TryGetValue("--run-directory", out var directoryConfig))
    {
        if (options.Count != 2 || !options.ContainsKey("--directory-port"))
        {
            throw new ArgumentException("--run-directory requires a world directory and --directory-port.");
        }

        await DevelopmentWorldDirectory.RunAsync(
            Path.TrimEndingDirectorySeparator(FullPath(directoryConfig!)),
            ReadPort(options, "--directory-port"), environmentLogLevel);
        return 0;
    }

    if (options.TryGetValue("--validate-inventory", out var directory))
    {
        if (options.Count != 1)
        {
            throw new ArgumentException("--validate-inventory takes only a world directory.");
        }

        var count = WorldInventory.Validate(Path.TrimEndingDirectorySeparator(FullPath(directory!)), environmentLogLevel);
        Console.WriteLine($"Validated {count} world configurations.");
        return 0;
    }

    var modes = new[] { "--print-effective-config", "--validate-config", "--run-development" };
    if (!options.TryGetValue("--config", out var config) || modes.Count(options.ContainsKey) != 1)
    {
        throw new ArgumentException("Specify a world configuration and exactly one inspection mode or --run-development.");
    }

    var runDevelopment = options.ContainsKey("--run-development");
    var requireMySql = options.ContainsKey("--require-mysql");
    var register = options.ContainsKey("--directory-port");
    if (!runDevelopment && (options.ContainsKey("--health-port") || requireMySql || register))
    {
        throw new ArgumentException("Health, MySQL, and registration options apply only to --run-development.");
    }

    if (register && !requireMySql)
    {
        throw new ArgumentException("World registration requires --require-mysql.");
    }

    var healthPort = runDevelopment ? ReadPort(options, "--health-port") : 0;
    int? directoryPort = register ? ReadPort(options, "--directory-port") : null;
    var settings = WorldConfigurationLoader.Load(FullPath(config!), environmentLogLevel,
        options.GetValueOrDefault("--log-level"), options.GetValueOrDefault("--advertised-name"));

    if (runDevelopment)
    {
        await DevelopmentWorldHost.RunAsync(settings, healthPort, requireMySql, directoryPort);
    }
    else if (options.ContainsKey("--print-effective-config"))
    {
        var report = new
        {
            settings.SchemaVersion,
            settings.WorldId,
            settings.Profile,
            settings.AdvertisedName,
            Listener = new { Address = settings.Listener.Address.ToString(), settings.Listener.Port },
            Database = "[redacted]",
            settings.Creation,
            Features = new Dictionary<string, bool>(),
            settings.Logging
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = true
        }));
    }
    else
    {
        Console.WriteLine($"Configuration is valid for {settings.WorldId}.");
    }

    return 0;
}
catch (Exception error) when (error is ConfigurationException or DevelopmentHostException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
catch (ArgumentException error)
{
    Console.Error.WriteLine(error.Message);
    Console.Error.WriteLine(usage);
    return 2;
}

static Dictionary<string, string?> ParseArguments(string[] arguments)
{
    var options = new Dictionary<string, string?>(StringComparer.Ordinal);
    for (var i = 0; i < arguments.Length; i++)
    {
        var option = arguments[i];
        string? value;
        switch (option)
        {
            case "--validate-config":
            case "--print-effective-config":
            case "--run-development":
            case "--require-mysql":
                value = null;
                break;
            case "--config":
            case "--validate-inventory":
            case "--run-directory":
            case "--advertised-name":
            case "--log-level":
            case "--health-port":
            case "--directory-port":
                if (++i == arguments.Length || arguments[i].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"Missing value for {option}.");
                }

                value = arguments[i];
                break;
            default:
                throw new ArgumentException("Unrecognized command-line option.");
        }

        if (!options.TryAdd(option, value))
        {
            throw new ArgumentException($"Duplicate option {option}.");
        }
    }

    return options;
}

static int ReadPort(Dictionary<string, string?> options, string option)
{
    if (!int.TryParse(options.GetValueOrDefault(option), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
        port is < 1 or > 65535)
    {
        throw new ArgumentException($"{option} requires a port from 1 through 65535.");
    }

    return port;
}

static string FullPath(string path)
{
    try
    {
        return Path.GetFullPath(path);
    }
    catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
    {
        throw new ArgumentException("Expected a valid configuration path.");
    }
}
