using System.Text;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Nighthaven.World.Configuration;

internal sealed class ConfigurationException(string message) : Exception(message);

internal readonly record struct ConfigLocation(string File, string Key = "", long Line = 1, long Column = 1)
{
    public ConfigLocation Child(string member) => this with
    {
        Key = Key.Length == 0 ? SafeName(member) : $"{Key}.{SafeName(member)}"
    };

    private static string SafeName(string member) => member switch
    {
        "schema_version" or "world_id" or "profile" or "advertised_name" or "listener" or
        "address" or "port" or "database" or "host" or "name" or "user" or "password_env" or
        "creation" or "policy" or "experimental_allowlist" or "roster_pages" or "client_pager" or "race" or "class" or "origin" or
        "features" or "logging" or "directory" or "level" or "coach_travel" or "enabled" or "stops" or
        "stop_id" or "destination_name" or "npc" or "landing" => member,
        _ => "<unknown key>"
    };

    public ConfigLocation Item(int index) => this with { Key = $"{Key}[{index}]" };

    public ConfigLocation At(Mark mark) => this with
    {
        Line = mark.Line,
        Column = mark.Column
    };

    public ConfigurationException Error(string message)
    {
        // Keep scalar contents and parser exception messages out of operator output.
        var file = string.Concat(Path.GetFileName(File).Select(c => char.IsControl(c) ? '?' : c));
        var key = Key.Length == 0 ? "" : $" {Key}";
        return new ConfigurationException($"{file}({Line},{Column}){key}: {message}");
    }
}

internal abstract record ConfigValue(ConfigLocation Location)
{
    public ConfigMap Map() => this as ConfigMap ?? throw Location.Error("Expected a mapping.");

    public IReadOnlyList<ConfigValue> List() => this is ConfigList list
        ? list.Items
        : throw Location.Error("Expected a sequence.");

    public ConfigScalar Scalar() => this as ConfigScalar ?? throw Location.Error("Expected a scalar.");
}

internal sealed record ConfigMap(
    ConfigLocation Location,
    IReadOnlyDictionary<string, ConfigValue> Entries) : ConfigValue(Location)
{
    public ConfigValue? Get(string key) => Entries.GetValueOrDefault(key);

    public ConfigValue Require(string key) => Get(key)
        ?? throw Location.Child(key).Error("Required setting is missing.");

    public void Only(params string[] keys)
    {
        foreach (var (key, value) in Entries)
        {
            if (!keys.Contains(key, StringComparer.Ordinal))
            {
                var location = value.Location with { Key = Location.Key };
                throw location.Error("Unknown setting in this mapping.");
            }
        }
    }
}

internal sealed record ConfigList(
    ConfigLocation Location,
    IReadOnlyList<ConfigValue> Items) : ConfigValue(Location);

internal sealed record ConfigScalar(
    ConfigLocation Location,
    string Value,
    ScalarStyle Style) : ConfigValue(Location);

internal static class ConfigurationDocument
{
    private const int MaxDocumentSize = 64 * 1024;
    private const int MaxDepth = 16;

    public static ConfigMap Read(string path)
    {
        var location = new ConfigLocation(path);
        Parser? parser = null;
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
            if (stream.Length > MaxDocumentSize)
            {
                throw location.Error("Configuration file exceeds 64 KiB.");
            }

            // Bound the input even if the file grows after it was opened.
            var buffer = new char[MaxDocumentSize + 1];
            var length = reader.ReadBlock(buffer, 0, buffer.Length);
            if (length > MaxDocumentSize)
            {
                throw location.Error("Configuration file exceeds 64 KiB.");
            }

            using var content = new StringReader(new string(buffer, 0, length));
            parser = new Parser(content);
            parser.Consume<StreamStart>();
            parser.Consume<DocumentStart>();
            var root = ReadValue(parser, location, 0).Map();
            parser.Consume<DocumentEnd>();
            if (!parser.TryConsume<StreamEnd>(out _))
            {
                throw location.Error("Expected exactly one YAML document.");
            }

            return root;
        }
        catch (YamlException error)
        {
            throw location.At(error.Start).Error("Malformed YAML.");
        }
        catch (InvalidOperationException) when (parser is not null)
        {
            // The YAML scanner can raise this while scanning a malformed flow mapping.
            var lastEvent = parser.Current;
            throw (lastEvent is null ? location : location.At(lastEvent.End)).Error("Malformed YAML.");
        }
        catch (DecoderFallbackException)
        {
            throw location.Error("Configuration file contains invalid text encoding.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw location.Error("Configuration file could not be read.");
        }
    }

    private static ConfigValue ReadValue(IParser parser, ConfigLocation location, int depth)
    {
        if (parser.Current is null)
        {
            throw location.Error("Expected a YAML value.");
        }

        location = location.At(parser.Current.Start);
        if (depth > MaxDepth)
        {
            throw location.Error("YAML nesting exceeds the configuration limit.");
        }

        if (parser.Current is not NodeEvent node || !node.Anchor.IsEmpty || !node.Tag.IsEmpty)
        {
            throw location.Error("Expected an untagged YAML value without anchors or aliases.");
        }

        if (parser.TryConsume<MappingStart>(out _))
        {
            var entries = new Dictionary<string, ConfigValue>(StringComparer.Ordinal);
            while (!parser.TryConsume<MappingEnd>(out _))
            {
                var key = parser.Consume<Scalar>();
                if (!key.Anchor.IsEmpty || !key.Tag.IsEmpty ||
                    key.Style is not (ScalarStyle.Plain or ScalarStyle.SingleQuoted or ScalarStyle.DoubleQuoted) ||
                    string.IsNullOrEmpty(key.Value))
                {
                    throw location.At(key.Start).Error("Expected an untagged scalar setting name.");
                }

                if (entries.ContainsKey(key.Value))
                {
                    throw location.Child(key.Value).At(key.Start).Error("Duplicate setting in this mapping.");
                }

                entries.Add(key.Value, ReadValue(parser, location.Child(key.Value), depth + 1));
            }

            return new ConfigMap(location, entries);
        }

        if (parser.TryConsume<SequenceStart>(out _))
        {
            var items = new List<ConfigValue>();
            while (!parser.TryConsume<SequenceEnd>(out _))
            {
                items.Add(ReadValue(parser, location.Item(items.Count), depth + 1));
            }

            return new ConfigList(location, items);
        }

        var scalar = parser.Consume<Scalar>();
        return new ConfigScalar(location, scalar.Value, scalar.Style);
    }
}
