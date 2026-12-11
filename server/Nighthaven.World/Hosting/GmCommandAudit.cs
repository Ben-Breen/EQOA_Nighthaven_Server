using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nighthaven.World.Hosting;

internal sealed class GmCommandAudit(string directory, int retentionDays = 0)
{
    public const string FileName = "gm-command-audit.ndjson";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private readonly string path = Path.Combine(directory, FileName);
    private readonly object sync = new();
    private DateOnly? maintenanceDay;

    public bool TryAppend(GmAuditRecord record)
    {
        lock (sync) return Append(record);
    }

    private bool Append(GmAuditRecord record)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                using var created = OperatorPrivateFile.Create(file);
            }
            OperatorPrivateFile.Ensure(file);

            // Refuse to concatenate a new record to an interrupted write. The journal
            // must be reviewed before re-enabling GM commands if its tail is damaged.
            using (var read = file.Open(FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (read.Length != 0)
                {
                    read.Seek(-1, SeekOrigin.End);
                    if (read.ReadByte() != '\n') return false;
                }
            }

            var day = DateOnly.FromDateTime(record.TimestampUtc.UtcDateTime);
            if (retentionDays > 0 && maintenanceDay != day)
            {
                if (file.Length > 0 && DateOnly.FromDateTime(file.LastWriteTimeUtc) < day)
                {
                    File.Move(path, Path.Combine(directory, $"gm-command-audit-{Guid.NewGuid():N}.ndjson"));
                    using var created = OperatorPrivateFile.Create(new FileInfo(path));
                }
                var cutoff = record.TimestampUtc.UtcDateTime.AddDays(-retentionDays);
                foreach (var archive in new DirectoryInfo(directory).EnumerateFiles("gm-command-audit-*.ndjson"))
                {
                    if (archive.Name.Length != 56 || !Guid.TryParseExact(archive.Name.AsSpan(17, 32), "N", out _) ||
                        archive.LastWriteTimeUtc >= cutoff) continue;
                    OperatorPrivateFile.Ensure(archive);
                    archive.Delete();
                }
                maintenanceDay = day;
            }
            var bytes = JsonSerializer.SerializeToUtf8Bytes(record, Json);
            using var write = file.Open(FileMode.Append, FileAccess.Write, FileShare.Read);
            write.Write(bytes);
            write.WriteByte((byte)'\n');
            write.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            return false;
        }
    }
}

internal sealed record GmAuditRecord(int SchemaVersion, Guid RequestId, DateTimeOffset TimestampUtc, string WorldId,
    string OperatorId, string OperatorFingerprint, string Command, string Outcome, ulong? AuthorizationVersion,
    bool? OnDuty, string? SessionTransition,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountReference = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CharacterId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Origin = null);
