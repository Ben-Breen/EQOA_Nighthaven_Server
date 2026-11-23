using System.Text;
using System.Text.Json;

namespace Nighthaven.World.Hosting;

internal sealed class WorldHostLog : IDisposable
{
    private readonly StreamWriter writer;
    private readonly string worldId;

    public WorldHostLog(string directory, string worldId)
    {
        this.worldId = worldId;
        writer = new StreamWriter(new FileStream(Path.Combine(directory, "host.ndjson"),
            FileMode.Append, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
    }

    public static FileStream AcquireDirectory(string directory, string worldId)
    {
        Directory.CreateDirectory(directory);
        // Retain the lock file after release so every process locks the same file.
        var lease = new FileStream(Path.Combine(directory, "host.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            var owner = Encoding.UTF8.GetBytes(worldId);
            if (lease.Length == 0)
            {
                lease.Write(owner);
                lease.Flush();
            }
            else
            {
                if (lease.Length != owner.Length)
                {
                    throw new DevelopmentHostException("The log directory belongs to a different world.");
                }

                var existing = new byte[owner.Length];
                lease.ReadExactly(existing);
                if (!owner.AsSpan().SequenceEqual(existing))
                {
                    throw new DevelopmentHostException("The log directory belongs to a different world.");
                }
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public void Write(string name, string? reason = null, string? directoryStatus = null)
    {
        writer.WriteLine(JsonSerializer.Serialize(new
        {
            timestamp_utc = DateTimeOffset.UtcNow,
            world_id = worldId,
            process_id = Environment.ProcessId,
            @event = name,
            reason,
            directory_status = directoryStatus
        }));
    }

    public void Dispose() => writer.Dispose();
}
