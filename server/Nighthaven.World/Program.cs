using System.Globalization;
using System.Net;
using System.Text.Json;
using Nighthaven.Diagnostics;
using Nighthaven.World.Configuration;
using Nighthaven.World.Discovery;
using Nighthaven.World.Hosting;
using Nighthaven.World.WorldDirectory;

const string usage = """
    nighthaven-world --config <world.yaml> (--validate-config | --print-effective-config)
                    [--advertised-name <name>] [--log-level <level>]
    nighthaven-world --validate-inventory <worlds-directory>
    nighthaven-world --config <world.yaml> --run-development --health-port <port>
                    [--require-mysql [--directory-port <port>]]
                    [--advertised-name <name>] [--log-level <level>]
    nighthaven-world --config <world.yaml> --run-world --health-port <port>
                    [--service-plan <services.json>] [--directory-port <port>] [--operator-auth <operator.yaml>]
                    [--stop-on-stdin-close]
                    [--advertised-name <name>] [--log-level <level>]
    nighthaven-world --run-directory <worlds-directory> --directory-port <port> [--release-worlds]
    nighthaven-world --run-updater <manifest.json> --updater-port <port>
    nighthaven-world --run-station <port>
    nighthaven-world --config <world.yaml> --run-discovery --lobby-port <port>
                    [--client-address <private-ipv4>] [--stop-on-stdin-close]
    nighthaven-world --help
    """;

if (args is ["--help"])
{
    OperationsConsole.WriteBanner("World server");
    Console.WriteLine(usage);
    Console.WriteLine("Use --help world, directory, services, operator, or discovery for examples.");
    return 0;
}
if (args is ["--help", var topic])
{
    return ServerCommandHelp.Print(topic);
}

try
{
    var options = ParseArguments(args);
    var environmentLogLevel = Environment.GetEnvironmentVariable(WorldConfigurationLoader.LogLevelEnvironmentVariable);
    if (options.ContainsKey("--run-discovery"))
    {
        var stopDiscoveryOnInputClose = options.ContainsKey("--stop-on-stdin-close");
        var clientAddress = options.GetValueOrDefault("--client-address");
        if (options.Count != 3 + (stopDiscoveryOnInputClose ? 1 : 0) + (clientAddress is null ? 0 : 1) ||
            !options.TryGetValue("--config", out var discoveryConfig) || !options.ContainsKey("--lobby-port"))
        {
            throw new ArgumentException("--run-discovery requires a world configuration and --lobby-port.");
        }
        var discoverySettings = WorldConfigurationLoader.Load(FullPath(discoveryConfig!), environmentLogLevel, null, null);
        if (clientAddress is not null)
        {
            discoverySettings = discoverySettings with { Listener = discoverySettings.Listener with { Address = ClientEndpoint.Parse(clientAddress) } };
        }
        await DiscoveryHost.RunAsync(discoverySettings, ReadPort(options, "--lobby-port"), stopDiscoveryOnInputClose);
        return 0;
    }
    if (options.ContainsKey("--lobby-port") || options.ContainsKey("--client-address"))
    {
        throw new ArgumentException("--lobby-port and --client-address require --run-discovery.");
    }
    if (options.ContainsKey("--run-station"))
    {
        if (options.Count != 1)
        {
            throw new ArgumentException("--run-station requires only its TCP port.");
        }
        await StationHost.RunAsync(ReadPort(options, "--run-station"), ManagedClientAddress());
        return 0;
    }
    if (options.TryGetValue("--run-updater", out var updaterManifest))
    {
        if (options.Count != 2 || !options.ContainsKey("--updater-port"))
        {
            throw new ArgumentException("--run-updater requires a manifest and --updater-port.");
        }

        await ManagedUpdater.RunAsync(FullPath(updaterManifest!), ReadPort(options, "--updater-port"), ManagedClientAddress());
        return 0;
    }
    if (options.ContainsKey("--updater-port"))
    {
        throw new ArgumentException("--updater-port requires --run-updater.");
    }
    if (options.TryGetValue("--run-directory", out var directoryConfig))
    {
        var releaseDirectory = options.ContainsKey("--release-worlds");
        if (options.Count != (releaseDirectory ? 3 : 2) || !options.ContainsKey("--directory-port"))
        {
            throw new ArgumentException("--run-directory requires a world directory and --directory-port.");
        }

        await DevelopmentWorldDirectory.RunAsync(
            Path.TrimEndingDirectorySeparator(FullPath(directoryConfig!)),
            ReadPort(options, "--directory-port"), environmentLogLevel, releaseDirectory);
        return 0;
    }
    if (options.ContainsKey("--release-worlds"))
    {
        throw new ArgumentException("--release-worlds requires --run-directory.");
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

    var modes = new[] { "--print-effective-config", "--validate-config", "--run-development", "--run-world" };
    if (!options.TryGetValue("--config", out var config) || modes.Count(options.ContainsKey) != 1)
    {
        throw new ArgumentException("Specify a world configuration and exactly one inspection mode or run mode.");
    }

    var runDevelopment = options.ContainsKey("--run-development");
    var runWorld = options.ContainsKey("--run-world");
    var requireMySql = options.ContainsKey("--require-mysql");
    var register = options.ContainsKey("--directory-port");
    var managed = options.TryGetValue("--service-plan", out var servicePlanPath);
    var operatorAuth = options.TryGetValue("--operator-auth", out var operatorSettingsPath);
    var ownedInput = options.ContainsKey("--stop-on-stdin-close");
    if ((!runDevelopment && requireMySql) || (!runDevelopment && !runWorld && register) ||
        (!runWorld && (managed || operatorAuth || ownedInput)))
    {
        throw new ArgumentException("Use --require-mysql with --run-development and service or operator settings with --run-world.");
    }

    if (!runDevelopment && !runWorld && options.ContainsKey("--health-port"))
    {
        throw new ArgumentException("--health-port requires --run-development or --run-world.");
    }

    if (register && runDevelopment && !requireMySql)
    {
        throw new ArgumentException("World registration requires --require-mysql.");
    }

    var healthPort = runDevelopment || runWorld ? ReadPort(options, "--health-port") : 0;
    int? directoryPort = register ? ReadPort(options, "--directory-port") : null;
    var settings = WorldConfigurationLoader.Load(FullPath(config!), environmentLogLevel,
        options.GetValueOrDefault("--log-level"), options.GetValueOrDefault("--advertised-name"));

    if (runDevelopment || runWorld)
    {
        var plan = managed ? ServicePlan.Load(FullPath(servicePlanPath!), healthPort, directoryPort) : null;
        using var operators = operatorAuth ? OperatorAuthentication.Load(FullPath(operatorSettingsPath!), healthPort, directoryPort) : null;
        if (operators is not null && plan is not null &&
            (plan.Updater.HealthPort == operators.Port || plan.Authentication.HealthPort == operators.Port))
        {
            throw new ArgumentException("Use a separate port for operator authentication.");
        }
        await WorldHost.RunAsync(settings, healthPort, runDevelopment, requireMySql, directoryPort, plan, operators, ownedInput);
    }
    else if (options.ContainsKey("--print-effective-config"))
    {
        var features = new Dictionary<string, object>();
        if (settings.NativeCommands is { } native) features["native_commands"] = native;
        if (settings.CoachTravel is not null) features["coach_travel"] = new { Enabled = true };

        var report = new
        {
            settings.SchemaVersion,
            settings.WorldId,
            settings.Profile,
            settings.AdvertisedName,
            Listener = new { Address = settings.Listener.Address.ToString(), settings.Listener.Port },
            Database = "[redacted]",
            settings.Creation,
            Features = features,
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
            case "--run-world":
            case "--run-discovery":
            case "--require-mysql":
            case "--release-worlds":
            case "--stop-on-stdin-close":
                value = null;
                break;
            case "--config":
            case "--validate-inventory":
            case "--run-directory":
            case "--advertised-name":
            case "--log-level":
            case "--health-port":
            case "--lobby-port":
            case "--client-address":
            case "--directory-port":
            case "--service-plan":
            case "--operator-auth":
            case "--run-updater":
            case "--run-station":
            case "--updater-port":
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

static IPAddress ManagedClientAddress() => Environment.GetEnvironmentVariable(ManagedServices.ClientAddressVariable) is { } address
    ? ClientEndpoint.Parse(address) : IPAddress.Loopback;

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
