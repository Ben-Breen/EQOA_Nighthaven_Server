using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nighthaven.Nod;

internal sealed record WorldSource(string WorldId, int HealthPort, string EventLog, int? OperatorPort);

internal static class DashboardConfiguration
{
    private const int MaximumConfigurationSize = 16 * 1024;
    private const int MaximumWorlds = 12;

    public static IReadOnlyList<WorldSource> Read(string configPath)
    {
        var path = ResolveLocalPath(configPath, Directory.GetCurrentDirectory());
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > MaximumConfigurationSize)
        {
            throw new DashboardConfigurationException("The NOD configuration must contain at most 16 KiB of JSON.");
        }

        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
        {
            throw new DashboardConfigurationException("The NOD configuration changed while being read.");
        }

        ReadOnlySpan<byte> payload = bytes;
        if (payload.StartsWith("\uFEFF"u8))
        {
            payload = payload[3..];
        }

        var configuration = JsonSerializer.Deserialize<ConfiguredSources>(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            MaxDepth = 8
        });
        if (configuration?.Worlds is not { Length: >= 1 and <= MaximumWorlds } worlds)
        {
            throw new DashboardConfigurationException("Configure one to twelve monitored worlds.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var ports = new HashSet<int>();
        var operatorPorts = new HashSet<int>();
        var sources = new List<WorldSource>(worlds.Length);
        var directory = Path.GetDirectoryName(path)!;
        foreach (var world in worlds)
        {
            if (world?.WorldId is not { Length: >= 1 and <= 48 } id ||
                !id.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_') ||
                world.HealthPort is < 1 or > 65535 || string.IsNullOrWhiteSpace(world.EventLog))
            {
                throw new DashboardConfigurationException("Each world needs a lowercase world ID, loopback health port and local event log path.");
            }

            if (!ids.Add(id) || !ports.Add(world.HealthPort))
            {
                throw new DashboardConfigurationException("Each world ID and health port must be unique.");
            }

            if (world.OperatorPort is { } operatorPort &&
                (operatorPort is < 1 or > 65535 || !operatorPorts.Add(operatorPort)))
            {
                throw new DashboardConfigurationException("Choose a unique valid operator HTTPS port for each console link.");
            }
            sources.Add(new WorldSource(id, world.HealthPort, ResolveLocalPath(world.EventLog, directory), world.OperatorPort));
        }

        if (ports.Overlaps(operatorPorts))
        {
            throw new DashboardConfigurationException("Console links require ports separate from monitored health ports.");
        }

        return sources;
    }

    private static string ResolveLocalPath(string value, string directory)
    {
        var path = Path.GetFullPath(value, directory);
        if (OperatingSystem.IsWindows())
        {
            var root = Path.GetPathRoot(path);
            if (root is not { Length: 3 } || root[1] != ':' || new DriveInfo(root).DriveType == DriveType.Network ||
                path.AsSpan(2).Contains(':'))
            {
                throw new DashboardConfigurationException("Use paths on a local filesystem for NOD configuration and events.");
            }
        }
        return path;
    }

    private sealed record ConfiguredSources(ConfiguredWorld?[] Worlds);
    private sealed record ConfiguredWorld(string WorldId, int HealthPort, string EventLog, int? OperatorPort);
}

internal sealed class DashboardConfigurationException(string message) : Exception(message);
