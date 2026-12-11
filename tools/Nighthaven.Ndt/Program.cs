using System.Text.Json;
using Nighthaven.Diagnostics;
using Nighthaven.Ndt;

const string usage = "Usage: nighthaven-ndt inspect-events <host.ndjson> [--json]";
if (args is ["--help"] or ["help"] or ["help", "inspect-events"] or ["inspect-events", "--help"])
{
    Console.WriteLine($"""
        {usage}

        inspect-events  Validate and summarize Nighthaven world diagnostic records offline.
        --json          Write one JSON summary for automation.

        The tool reads up to 64 MiB, skips an unfinished final line, and reports counts
        without reproducing diagnostic messages or other record contents.
        Exit 0 for valid records, 1 for invalid records, or 2 for usage or input errors.
        """);
    return 0;
}
if (args is not (["inspect-events", _] or ["inspect-events", _, "--json"]))
{
    Console.Error.WriteLine(usage);
    return 2;
}

try
{
    using var log = new FileStream(args[1], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    var report = EventInspection.Read(log);
    if (args.Length == 3)
    {
        Console.WriteLine(JsonSerializer.Serialize(report, DiagnosticEvent.Json));
    }
    else
    {
        OperationsConsole.WriteBanner("Development Toolkit");
        if (OperationsConsole.Interactive)
        {
            Console.WriteLine(OperationsConsole.Describe(report.InvalidRecords == 0 && report.Errors == 0
                ? OperationalState.Ready : OperationalState.NotReady));
        }
        Console.WriteLine($"Diagnostic events: {report.ValidRecords} valid, {report.InvalidRecords} invalid");
        Console.WriteLine($"Warnings: {report.Warnings}   Errors: {report.Errors}   Worlds: {report.Worlds}");
        if (report.IncompleteTail)
        {
            Console.WriteLine("The unfinished final line was skipped.");
        }
        if (report.FirstInvalidLine is { } line)
        {
            Console.WriteLine($"First invalid record: line {line}");
        }
    }
    return report.InvalidRecords == 0 ? 0 : 1;
}
catch (InvalidDataException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine("Unable to read the diagnostic event file.");
    return 2;
}
