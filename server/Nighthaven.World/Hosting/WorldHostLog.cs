using System.Text;
using Nighthaven.Diagnostics;

namespace Nighthaven.World.Hosting;

internal sealed class WorldHostLog : IAsyncDisposable
{
    public DiagnosticSession Diagnostics { get; }

    public WorldHostLog(string directory, string worldId, bool console)
    {
        var writer = new StreamWriter(new FileStream(Path.Combine(directory, "host.ndjson"),
            FileMode.Append, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        Diagnostics = new DiagnosticSession("nighthaven-world", worldId, writer, console ? Console.Out : null);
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

    public void Write(string name, string? reason = null, string? directoryStatus = null, string subsystem = "world") =>
        Diagnostics.Publish(name, subsystem, reason, directoryStatus);

    public ValueTask DisposeAsync() => Diagnostics.DisposeAsync();
}
