using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;

namespace Nighthaven.Diagnostics;

public sealed class DiagnosticSession : IAsyncDisposable
{
    public const int HistoryCapacity = 256;
    private readonly Queue<DiagnosticEvent> history = new(HistoryCapacity);
    private readonly object sync = new();
    private readonly string service;
    private readonly string worldId;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Sink[] sinks;
    private long sequence;

    public DiagnosticSession(string service, string worldId, TextWriter file, TextWriter? console)
    {
        this.service = service;
        this.worldId = worldId;
        var fileSink = new Sink(file, FormatJson, disposeWriter: true);
        sinks = console is null ? [fileSink] : [fileSink, new Sink(console, FormatConsole, disposeWriter: false)];
    }

    public Guid InstanceId { get; } = Guid.NewGuid();
    public long ElapsedMilliseconds => elapsed.ElapsedMilliseconds;
    public long DroppedDeliveries => sinks.Sum(sink => sink.Dropped);
    public int FailedSinks => sinks.Count(sink => sink.Failed);

    public void Publish(string name, string subsystem, string? reason = null, string? directoryStatus = null)
    {
        lock (sync)
        {
            var severity = name switch
            {
                "startup_failed" or "exited" => "error",
                "not_ready" or "unavailable" => "warning",
                _ => "information"
            };
            // Values sent to diagnostic sinks are status codes, never inputs or exception details.
            var entry = new DiagnosticEvent(DiagnosticEvent.CurrentVersion, service, DateTimeOffset.UtcNow, worldId,
                InstanceId, Code(subsystem) ?? "unknown", Environment.ProcessId, Code(name) ?? "unknown",
                Code(reason), Code(directoryStatus), ++sequence, severity, elapsed.ElapsedMilliseconds);
            if (history.Count == HistoryCapacity)
            {
                history.Dequeue();
            }
            history.Enqueue(entry);
            foreach (var sink in sinks)
            {
                sink.Publish(entry);
            }
        }
    }

    public DiagnosticEvent[] ReadRecent(long after, int limit)
    {
        if (limit is < 1 or > HistoryCapacity || after < 0)
        {
            throw new ArgumentOutOfRangeException(limit is < 1 or > HistoryCapacity ? nameof(limit) : nameof(after));
        }
        lock (sync)
        {
            return history.Where(entry => entry.Sequence > after).TakeLast(limit).ToArray();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var sink in sinks)
        {
            sink.Complete();
        }
        try
        {
            await Task.WhenAll(sinks.Select(sink => sink.Completion)).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A stalled output must not delay host shutdown indefinitely.
        }
    }

    private static string? Code(string? value) => value is { Length: > 0 and <= 64 } &&
        value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_')
            ? value : null;

    private static string FormatJson(DiagnosticEvent entry) => JsonSerializer.Serialize(entry, DiagnosticEvent.Json);

    private static string FormatConsole(DiagnosticEvent entry)
    {
        var label = OperationsConsole.Interactive ? OperationsConsole.Describe(OperationalStatus.FromCode(entry.Name)) : entry.Name switch
        {
            "starting" => "INIT",
            "bound" => "OK",
            "started" => "WAIT",
            "ready" => "READY",
            "stopping" or "stopped" => "STOP",
            _ => entry.Severity == "error" ? "FAIL" : "WARN"
        };
        var reason = entry.Reason is null ? "" : $" ({entry.Reason})";
        return $"[{label}] {entry.WorldId} / {entry.Subsystem}{reason}";
    }

    private sealed class Sink
    {
        private readonly Channel<DiagnosticEvent> queue;
        private long dropped;
        private volatile bool failed;

        public Sink(TextWriter writer, Func<DiagnosticEvent, string> format, bool disposeWriter)
        {
            queue = Channel.CreateBounded<DiagnosticEvent>(new BoundedChannelOptions(HistoryCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                AllowSynchronousContinuations = false
            }, _ => Interlocked.Increment(ref dropped));
            Completion = Task.Run(async () =>
            {
                try
                {
                    await foreach (var entry in queue.Reader.ReadAllAsync())
                    {
                        await writer.WriteLineAsync(format(entry)).ConfigureAwait(false);
                    }
                }
                catch (Exception error) when (error is IOException or ObjectDisposedException or UnauthorizedAccessException)
                {
                    failed = true;
                    Complete();
                }
                finally
                {
                    if (disposeWriter)
                    {
                        try { await writer.DisposeAsync().ConfigureAwait(false); }
                        catch (IOException) { failed = true; }
                    }
                }
            });
        }

        public long Dropped => Interlocked.Read(ref dropped);
        public bool Failed => failed;
        public Task Completion { get; }
        public void Publish(DiagnosticEvent entry) => queue.Writer.TryWrite(entry);
        public void Complete() => queue.Writer.TryComplete();
    }
}
