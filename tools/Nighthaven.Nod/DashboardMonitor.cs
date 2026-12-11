using System.Net;
using System.Text.Json;

namespace Nighthaven.Nod;

internal sealed record DiagnosticEvent(DateTimeOffset TimestampUtc, string Subsystem, string Event, string? Reason);

internal sealed record WorldSnapshot(
    string WorldId, string Status, string? MysqlStatus, string? DirectoryStatus, string? UpdaterStatus,
    string? AuthenticationStatus, string? DiscoveryStatus, string EventLogStatus, IReadOnlyList<DiagnosticEvent> Events,
    int? OperatorPort);

internal sealed record DashboardSnapshot(DateTimeOffset? SampledAtUtc, IReadOnlyList<WorldSnapshot> Worlds);

internal sealed class DashboardMonitor(IReadOnlyList<WorldSource> sources) : IDisposable
{
    private const int MaximumHealthSize = 4 * 1024;
    private const int MaximumTailSize = 128 * 1024;
    private const int MaximumEventSize = 8 * 1024;
    private const int MaximumEventsPerWorld = 12;

    private static readonly HashSet<string> KnownCodes = new(StringComparer.Ordinal)
    {
        "authentication_failed", "child_exited", "database_unavailable", "directory_unavailable", "exited", "identity_mismatch",
        "missing_credentials", "not_ready", "pending", "ready", "registered", "registration_conflict",
        "process_start_failed", "readiness_timeout", "registration_rejected", "schema_mismatch", "startup_error",
        "unavailable", "waiting_for_mysql", "waiting_for_services"
    };

    private static readonly HashSet<string> KnownSubsystems = new(StringComparer.Ordinal)
    {
        "authentication", "diagnostics", "directory", "discovery", "mysql", "updater", "world", "world_listener"
    };

    private static readonly HashSet<string> KnownEvents = new(StringComparer.Ordinal)
    {
        "bound", "exited", "not_ready", "ready", "started", "starting", "startup_failed", "stopped", "stopping", "unavailable"
    };

    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        PooledConnectionLifetime = TimeSpan.FromSeconds(15)
    })
    {
        Timeout = TimeSpan.FromSeconds(2),
        MaxResponseContentBufferSize = MaximumHealthSize
    };

    public DashboardSnapshot Initial() => new(null, sources.Select(source =>
        new WorldSnapshot(source.WorldId, "checking", null, null, null, null, null, "checking", [], source.OperatorPort)).ToArray());

    public async Task<DashboardSnapshot> CollectAsync(CancellationToken cancellationToken)
    {
        var worlds = await Task.WhenAll(sources.Select(source => CollectWorldAsync(source, cancellationToken)));
        return new DashboardSnapshot(DateTimeOffset.UtcNow, worlds);
    }

    private async Task<WorldSnapshot> CollectWorldAsync(WorldSource source, CancellationToken cancellationToken)
    {
        var healthTask = ReadHealthAsync(source, cancellationToken);
        var events = await ReadEventsAsync(source, cancellationToken);
        var health = await healthTask;
        return new WorldSnapshot(source.WorldId, health.Status, health.Mysql, health.Directory, health.Updater,
            health.Authentication, health.Discovery, events.Status, events.Items, source.OperatorPort);
    }

    private async Task<Readiness> ReadHealthAsync(WorldSource source, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(
                new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", source.HealthPort, "/health/ready").Uri, cancellationToken);
            var expected = response.StatusCode switch
            {
                HttpStatusCode.OK => "ready",
                HttpStatusCode.ServiceUnavailable => "not_ready",
                _ => null
            };
            if (expected is null)
            {
                return new Readiness("invalid_response");
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
            var root = document.RootElement;
            if (ReadString(root, "world_id") != source.WorldId || ReadString(root, "status") != expected ||
                ReadString(root, "scope") is not ("world_host" or "development_host"))
            {
                return new Readiness("invalid_response");
            }

            var discovery = ReadString(root, "discovery_status");
            return new Readiness(expected, ReadCode(root, "mysql_status"), ReadCode(root, "directory_status"),
                ReadCode(root, "updater_status"), ReadCode(root, "authentication_status"),
                discovery is "ready" or "pending" or "exited" or "unavailable" ? discovery : null);
        }
        catch (JsonException)
        {
            return new Readiness("invalid_response");
        }
        catch (HttpRequestException)
        {
            return new Readiness("unavailable");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new Readiness("unavailable");
        }
    }

    private static async Task<(string Status, IReadOnlyList<DiagnosticEvent> Items)> ReadEventsAsync(
        WorldSource source, CancellationToken cancellationToken)
    {
        try
        {
            await using var file = new FileStream(source.EventLog, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, FileOptions.Asynchronous);
            var length = file.Length;
            var skip = Math.Max(0, length - MaximumTailSize);
            var bytes = new byte[(int)(length - skip)];
            file.Position = skip;
            var count = await file.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken);
            var events = ReadCompleteRecords(bytes.AsMemory(0, count), skip > 0, source.WorldId);
            return ("available", events);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ("unavailable", []);
        }
    }

    private static IReadOnlyList<DiagnosticEvent> ReadCompleteRecords(
        ReadOnlyMemory<byte> bytes, bool skippedBeginning, string worldId)
    {
        var events = new Queue<DiagnosticEvent>(MaximumEventsPerWorld);
        while (bytes.Span.IndexOf((byte)'\n') is var end && end >= 0)
        {
            var line = bytes[..end];
            bytes = bytes[(end + 1)..];
            if (!skippedBeginning && line.Length is > 0 and <= MaximumEventSize && ParseEvent(line, worldId) is { } item)
            {
                if (events.Count == MaximumEventsPerWorld)
                {
                    events.Dequeue();
                }
                events.Enqueue(item);
            }
            skippedBeginning = false;
        }
        return events.Reverse().ToArray();
    }

    private static DiagnosticEvent? ParseEvent(ReadOnlyMemory<byte> line, string worldId)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema_version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schemaVersion) || schemaVersion != 1 ||
                ReadString(root, "world_id") != worldId || ReadString(root, "service") != "nighthaven-world" ||
                ReadString(root, "subsystem") is not { } subsystem || !KnownSubsystems.Contains(subsystem) ||
                ReadString(root, "event") is not { } name || !KnownEvents.Contains(name) ||
                !root.TryGetProperty("timestamp_utc", out var time) || time.ValueKind != JsonValueKind.String ||
                !time.TryGetDateTimeOffset(out var timestamp))
            {
                return null;
            }

            return new DiagnosticEvent(timestamp.ToUniversalTime(), subsystem, name, ReadCode(root, "reason"));
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // A malformed record cannot invalidate adjacent events.
            return null;
        }
    }

    private static string? ReadCode(JsonElement element, string property)
    {
        var value = ReadString(element, property);
        return value is not null && KnownCodes.Contains(value) ? value : null;
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public void Dispose() => client.Dispose();

    private sealed record Readiness(
        string Status, string? Mysql = null, string? Directory = null, string? Updater = null, string? Authentication = null,
        string? Discovery = null);
}
