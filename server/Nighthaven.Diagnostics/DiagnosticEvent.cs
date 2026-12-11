using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nighthaven.Diagnostics;

public sealed record DiagnosticEvent(
    int SchemaVersion,
    string Service,
    DateTimeOffset TimestampUtc,
    string WorldId,
    Guid InstanceId,
    string Subsystem,
    int ProcessId,
    [property: JsonPropertyName("event")] string Name,
    string? Reason,
    string? DirectoryStatus,
    long Sequence,
    string Severity,
    long ElapsedMilliseconds)
{
    public const int CurrentVersion = 1;

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };
}
