using System.Globalization;
using Nighthaven.World.Discovery;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using YamlDotNet.Core;

namespace Nighthaven.World.Configuration;

internal static class WorldConfigurationLoader
{
    public const int SchemaVersion = 1;
    public const string LogLevelEnvironmentVariable = "NIGHTHAVEN_LOG_LEVEL";

    public static WorldConfiguration Load(
        string worldFile, string? environmentLogLevel, string? cliLogLevel = null, string? cliName = null)
    {
        var root = GetConfigRoot(worldFile);
        var world = ConfigurationDocument.Read(worldFile);
        var worldId = ReadToken(world.Require("world_id"), "Expected a lowercase world ID.");
        var profile = ReadChoice(world.Require("profile"), "production", "testing", "development");
        ValidateIdentity(world, worldId, profile);

        var defaults = ConfigurationDocument.Read(Path.Combine(root, "defaults.yaml"));
        var profileSettings = ConfigurationDocument.Read(Path.Combine(root, "profiles", $"{profile}.yaml"));
        var settings = new LayeredSettings();
        settings.Apply(defaults);
        settings.Apply(profileSettings);
        settings.Apply(world, isWorld: true);

        var name = ReadText(world.Require("advertised_name"));
        if (cliName is not null)
        {
            name = ReadText(new ConfigScalar(new ConfigLocation("command line", "advertised_name"),
                cliName, ScalarStyle.DoubleQuoted));
        }

        var logLevel = settings.LogLevel;
        if (environmentLogLevel is not null)
        {
            logLevel = ReadLogLevel(new ConfigScalar(
                new ConfigLocation(LogLevelEnvironmentVariable, "logging.level"),
                environmentLogLevel, ScalarStyle.DoubleQuoted));
        }

        if (cliLogLevel is not null)
        {
            logLevel = ReadLogLevel(new ConfigScalar(new ConfigLocation("command line", "logging.level"),
                cliLogLevel, ScalarStyle.DoubleQuoted));
        }

        return settings.Resolve(world, root, worldId, profile, name, logLevel);
    }

    private static string GetConfigRoot(string worldFile)
    {
        var parent = Path.GetDirectoryName(worldFile);
        if (parent is null || !Path.GetFileName(parent).Equals("worlds", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigLocation(worldFile).Error("World files must be in a worlds directory.");
        }

        return Path.GetDirectoryName(parent) ?? throw new ConfigLocation(worldFile)
            .Error("The worlds directory must have a parent for shared configuration.");
    }

    private static void ValidateIdentity(ConfigMap world, string worldId, string profile)
    {
        if ((worldId == "nighthaven" && profile != "production") ||
            (worldId == "grease_monkey" && profile != "testing"))
        {
            throw world.Require("profile").Location.Error("The profile does not match the reserved world ID.");
        }
    }

    private static string ReadText(ConfigValue value)
    {
        var scalar = value.Scalar();
        var text = scalar.Value;
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl) ||
            scalar.Style is not (ScalarStyle.Plain or ScalarStyle.SingleQuoted or ScalarStyle.DoubleQuoted) ||
            (scalar.Style == ScalarStyle.Plain && IsPlainNonString(text)))
        {
            throw scalar.Location.Error("Expected a nonempty single-line string.");
        }

        return text;
    }

    // YAML core types must be quoted when users intend to use them as strings.
    private static bool IsPlainNonString(string value) =>
        value.ToLowerInvariant() is "null" or "~" or "true" or "false" or ".nan" or ".inf" or "+.inf" or "-.inf" ||
        Regex.IsMatch(value, @"\A[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?\z") ||
        Regex.IsMatch(value, @"\A(?:0x[0-9a-fA-F]+|0o[0-7]+)\z");

    private static string ReadToken(ConfigValue value, string error)
    {
        var token = ReadText(value);
        if (!Regex.IsMatch(token, @"\A[a-z][a-z0-9_]*\z"))
        {
            throw value.Location.Error(error);
        }

        return token;
    }

    private static string ReadChoice(ConfigValue value, params string[] choices)
    {
        var text = ReadText(value);
        return choices.Contains(text, StringComparer.Ordinal)
            ? text
            : throw value.Location.Error($"Expected one of {string.Join(", ", choices)}.");
    }

    private static string ReadLogLevel(ConfigValue value) =>
        ReadChoice(value, "Trace", "Debug", "Information", "Warning", "Error", "Critical", "None");

    private static int ReadInteger(ConfigValue value, int min, int max)
    {
        var scalar = value.Scalar();
        if (scalar.Style != ScalarStyle.Plain ||
            !int.TryParse(scalar.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var integer) ||
            integer < min || integer > max)
        {
            throw value.Location.Error($"Expected a decimal integer from {min} through {max}.");
        }

        return integer;
    }

    private static IPAddress ReadAddress(ConfigValue value)
    {
        var text = ReadText(value);
        if (!IPAddress.TryParse(text, out var address) ||
            (address.AddressFamily == AddressFamily.InterNetwork && text != address.ToString()) ||
            text.Contains('[') || text.Contains(']'))
        {
            throw value.Location.Error("Expected an IPv4 or IPv6 address literal.");
        }

        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    private static string ReadHost(ConfigValue value)
    {
        var text = ReadText(value);
        if (IPAddress.TryParse(text, out var address))
        {
            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }

        if (Uri.CheckHostName(text) != UriHostNameType.Dns)
        {
            throw value.Location.Error("Expected a database hostname or IP address.");
        }

        return text.TrimEnd('.').ToLowerInvariant();
    }

    private static string ReadPasswordReference(ConfigValue value)
    {
        var text = ReadText(value);
        if (!Regex.IsMatch(text, @"\A[A-Z_][A-Z0-9_]*\z") || text == LogLevelEnvironmentVariable)
        {
            throw value.Location.Error("Expected a dedicated uppercase password environment variable name.");
        }

        return text;
    }

    private static IReadOnlyList<CreationTuple> ReadAllowlist(ConfigValue value)
    {
        var tuples = new List<CreationTuple>();
        var seen = new HashSet<CreationTuple>();
        foreach (var item in value.List())
        {
            var tuple = item.Map();
            tuple.Only("race", "class", "origin");
            var race = ReadChoice(tuple.Require("race"), "barbarian", "dark_elf", "dwarf", "elf", "erudite",
                "gnome", "halfling", "human", "ogre", "troll");
            var characterClass = ReadChoice(tuple.Require("class"), "alchemist", "bard", "cleric", "druid",
                "enchanter", "magician", "monk", "necromancer", "paladin", "ranger", "rogue",
                "shadowknight", "shaman", "warrior", "wizard");
            var originValue = tuple.Require("origin");
            var origin = race == "human"
                ? ReadChoice(originValue, "default", "east", "west")
                : ReadChoice(originValue, "default");

            var creationTuple = new CreationTuple(race, characterClass, origin);
            if (!seen.Add(creationTuple))
            {
                throw item.Location.Error("Duplicate experimental creation tuple.");
            }

            tuples.Add(creationTuple);
        }

        return tuples.AsReadOnly();
    }

    private sealed class LayeredSettings
    {
        private IPAddress? listenerAddress;
        private int? listenerPort;
        private string? databaseHost;
        private int? databasePort;
        private string? databaseName;
        private string? databaseUser;
        private string? databasePasswordEnv;
        private string? creationPolicy;
        private int rosterPages = CreationSettings.DefaultRosterPages;
        private ConfigLocation? pagerLocation;
        private ConfigLocation? policyLocation;
        private IReadOnlyList<CreationTuple> allowlist = Array.Empty<CreationTuple>();
        private ConfigLocation? allowlistLocation;
        private string? logDirectory;
        private ConfigLocation? logDirectoryLocation;

        public string LogLevel { get; private set; } = "Information";

        public void Apply(ConfigMap layer, bool isWorld = false)
        {
            if (isWorld)
            {
                layer.Only("schema_version", "world_id", "profile", "advertised_name", "listener",
                    "database", "creation", "features", "logging");
            }
            else
            {
                layer.Only("schema_version", "listener", "database", "creation", "features", "logging");
            }

            if (layer.Get("schema_version") is { } version)
            {
                ReadInteger(version, SchemaVersion, SchemaVersion);
            }

            if (layer.Get("listener")?.Map() is { } listener)
            {
                listener.Only("address", "port");
                if (listener.Get("address") is { } address) listenerAddress = ReadAddress(address);
                if (listener.Get("port") is { } port) listenerPort = ReadInteger(port, 1, 65535);
            }

            if (layer.Get("database")?.Map() is { } database)
            {
                database.Only("host", "port", "name", "user", "password_env");
                if (database.Get("host") is { } host) databaseHost = ReadHost(host);
                if (database.Get("port") is { } port) databasePort = ReadInteger(port, 1, 65535);
                if (database.Get("name") is { } name) databaseName = ReadToken(name, "Expected a lowercase database name.");
                if (database.Get("user") is { } user) databaseUser = ReadText(user);
                if (database.Get("password_env") is { } password) databasePasswordEnv = ReadPasswordReference(password);
            }

            if (layer.Get("creation")?.Map() is { } creation)
            {
                creation.Only("policy", "experimental_allowlist", "roster_pages", "client_pager");
                if (creation.Get("roster_pages") is { } pages)
                    rosterPages = ReadInteger(pages, 1, CreationSettings.MaximumRosterPages);
                if (creation.Get("client_pager") is { } pager)
                {
                    pagerLocation = pager.Scalar().Value switch
                    {
                        "true" => pager.Location,
                        "false" => null,
                        _ => throw pager.Location.Error("Expected true or false.")
                    };
                }
                if (creation.Get("policy") is { } policy)
                {
                    creationPolicy = ReadChoice(policy, "original", "original_plus_allowlist");
                    policyLocation = policy.Location;
                }

                if (creation.Get("experimental_allowlist") is { } entries)
                {
                    allowlist = ReadAllowlist(entries);
                    allowlistLocation = entries.Location;
                }
            }

            if (layer.Get("features")?.Map() is { } features)
            {
                features.Only("native_commands", "coach_travel");
                if (features.Get("coach_travel") is { } coaches)
                    CoachTravel = CoachTravelSettings.Read(coaches.Map());
                if (features.Get("native_commands") is { } native)
                    NativeCommands = NativeCommandSettings.Read(native.Map());
            }

            if (layer.Get("logging")?.Map() is { } logging)
            {
                logging.Only("directory", "level");
                if (logging.Get("directory") is { } directory)
                {
                    logDirectory = ReadText(directory);
                    logDirectoryLocation = directory.Location;
                }

                if (logging.Get("level") is { } level) LogLevel = ReadLogLevel(level);
            }
        }

        private NativeCommandSettings? NativeCommands { get; set; }
        private CoachTravelSettings? CoachTravel { get; set; }

        public WorldConfiguration Resolve(
            ConfigMap world, string root, string worldId, string profile, string name, string logLevel)
        {
            var location = world.Location;
            if (pagerLocation is { } pager && (worldId != "grease_monkey" || profile != "testing"))
                throw pager.Error("The Frontiers client pager is available only on Grease-Monkey.");
            if (NativeCommands is not null && (worldId != "grease_monkey" || profile != "testing"))
            {
                throw location.Error("Native command rehearsal is available only on Grease-Monkey.");
            }
            if (CoachTravel is not null && (worldId != "grease_monkey" || profile != "testing"))
                throw location.Error("The coach travel pilot is available only on Grease-Monkey.");
            var policy = creationPolicy ?? throw Missing(location, "creation.policy");
            if (profile == "production" && policy != "original")
            {
                throw policyLocation!.Value.Error("Production requires original character creation policy.");
            }

            if (policy == "original" && allowlist.Count != 0)
            {
                throw allowlistLocation!.Value.Error("Original character creation policy requires an empty allowlist.");
            }

            var listener = new ListenerSettings(
                listenerAddress ?? throw Missing(location, "listener.address"),
                listenerPort ?? throw Missing(location, "listener.port"));
            var database = new DatabaseSettings(
                databaseHost ?? throw Missing(location, "database.host"),
                databasePort ?? throw Missing(location, "database.port"),
                databaseName ?? throw Missing(location, "database.name"),
                databaseUser ?? throw Missing(location, "database.user"),
                databasePasswordEnv ?? throw Missing(location, "database.password_env"));
            var logging = new LoggingSettings(
                ResolveDirectory(logDirectory ?? throw Missing(location, "logging.directory"), root),
                logLevel);

            return new WorldConfiguration(SchemaVersion, worldId, profile, name, listener, database,
                new CreationSettings(policy, allowlist, rosterPages, pagerLocation.HasValue), logging, NativeCommands, CoachTravel);
        }

        private string ResolveDirectory(string path, string root)
        {
            try
            {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, root));
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
            {
                throw logDirectoryLocation!.Value.Error("Expected a valid log directory path.");
            }
        }

        private static ConfigurationException Missing(ConfigLocation location, string key) =>
            (location with { Key = key }).Error("Required setting is missing.");
    }
}
