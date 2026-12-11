using System.Text.Json;
using Nighthaven.Diagnostics;

namespace Nighthaven.Ndt;

internal sealed record EventReport(int ValidRecords, int InvalidRecords, int Warnings, int Errors,
    int Worlds, int? FirstInvalidLine, bool IncompleteTail);

internal static class EventInspection
{
    private const int MaximumFileBytes = 64 * 1024 * 1024;
    private const int MaximumLineBytes = 16 * 1024;
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 8, AllowDuplicateProperties = false };

    public static EventReport Read(FileStream file)
    {
        var remaining = file.Length;
        if (remaining > MaximumFileBytes)
        {
            throw new InvalidDataException("The diagnostic file exceeds 64 MiB. Select a smaller log segment.");
        }

        var buffer = new byte[64 * 1024];
        var record = new byte[MaximumLineBytes];
        var recordLength = 0;
        var oversized = false;
        var lines = 0;
        var valid = 0;
        var invalid = 0;
        var warnings = 0;
        var errors = 0;
        int? firstInvalid = null;
        var worlds = new HashSet<string>(StringComparer.Ordinal);

        while (remaining > 0)
        {
            var length = file.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (length == 0)
            {
                throw new IOException("The log changed while it was being read.");
            }
            remaining -= length;

            var pending = buffer.AsSpan(0, length);
            while (!pending.IsEmpty)
            {
                var newline = pending.IndexOf((byte)'\n');
                var segment = newline == -1 ? pending : pending[..newline];
                oversized |= segment.Length > record.Length - recordLength;
                if (!oversized)
                {
                    segment.CopyTo(record.AsSpan(recordLength));
                    recordLength += segment.Length;
                }
                if (newline == -1)
                {
                    break;
                }

                lines++;
                var content = record.AsMemory(0, recordLength);
                if (lines == 1 && content.Span.StartsWith("\uFEFF"u8))
                {
                    content = content[3..];
                }
                if (!oversized && ReadEvent(content) is { } entry)
                {
                    valid++;
                    warnings += entry.Severity == "warning" ? 1 : 0;
                    errors += entry.Severity == "error" ? 1 : 0;
                    worlds.Add(entry.WorldId);
                }
                else
                {
                    invalid++;
                    firstInvalid ??= lines;
                }
                recordLength = 0;
                oversized = false;
                pending = pending[(newline + 1)..];
            }
        }

        return new EventReport(valid, invalid, warnings, errors, worlds.Count, firstInvalid, oversized || recordLength > 0);
    }

    private static DiagnosticEvent? ReadEvent(ReadOnlyMemory<byte> line)
    {
        try
        {
            using var document = JsonDocument.Parse(line, Options);
            var element = document.RootElement;
            if (element.ValueKind != JsonValueKind.Object ||
                element.Deserialize<DiagnosticEvent>(DiagnosticEvent.Json) is not { } entry ||
                entry.ProcessId <= 0 || entry.TimestampUtc == default ||
                entry.TimestampUtc.Offset != TimeSpan.Zero || !ValidCode(entry.WorldId) || !ValidCode(entry.Name))
            {
                return null;
            }

            if (!element.TryGetProperty("schema_version", out _))
            {
                // The original world host wrote exactly these six fields and had no severity.
                return element.GetPropertyCount() == 6 && element.EnumerateObject().All(property =>
                    property.Name is "timestamp_utc" or "world_id" or "process_id" or "event" or "reason" or "directory_status")
                    ? entry : null;
            }

            if (entry.SchemaVersion != DiagnosticEvent.CurrentVersion || entry.Service != "nighthaven-world" ||
                entry.InstanceId == Guid.Empty || !ValidCode(entry.Subsystem) ||
                (element.TryGetProperty("sequence", out _) && entry.Sequence <= 0) ||
                (element.TryGetProperty("elapsed_milliseconds", out _) && entry.ElapsedMilliseconds < 0) ||
                (element.TryGetProperty("severity", out _) && entry.Severity is not ("information" or "warning" or "error")))
            {
                return null;
            }

            return entry;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool ValidCode(string? value) => value is { Length: >= 1 and <= 64 } &&
        value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '_' or '-');
}
