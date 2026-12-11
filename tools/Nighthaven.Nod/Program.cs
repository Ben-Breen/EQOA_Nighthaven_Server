using System.Globalization;
using System.Text;
using Nighthaven.Diagnostics;
using Nighthaven.Nod;

const string usage = "nighthaven-nod --config <dashboard.json> (--status | --watch | --web <port> | --operator <world> <certificate option>)";
if (args is ["--help"])
{
    Console.WriteLine($"""
        {usage}

        --status       Report one snapshot. Exit 1 if any world is unready or unavailable.
        --watch        Watch readiness and diagnostic events until Ctrl+C.
        --web <port>   Serve the read-only dashboard on 127.0.0.1.
        --operator <world> --certificate <thumbprint>    Open the operator terminal with a certificate in your Windows store.
        --operator <world> --client-pfx <path>           Open with a private client PFX. Password input is masked.
        Add --server-ca <pem> to use a dedicated trust root for the operator HTTPS endpoint.

        Set world_id, health_port, and event_log for each world in the JSON worlds list.
        Optional operator_port links to the certificate-protected world console.
        """);
    return 0;
}

if (args is not (["--config", _, "--status" or "--watch"] or ["--config", _, "--web", _] or
    ["--config", _, "--operator", _, ..]))
{
    Console.Error.WriteLine(usage);
    return 2;
}

IReadOnlyList<WorldSource> sources;
try
{
    sources = DashboardConfiguration.Read(args[1]);
}
catch (DashboardConfigurationException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
{
    Console.Error.WriteLine("The NOD configuration is unreadable or contains invalid JSON or paths.");
    return 2;
}

if (args[2] == "--operator")
{
    var source = sources.SingleOrDefault(world => world.WorldId == args[3]);
    if (source?.OperatorPort is not { } operatorPort)
    {
        Console.Error.WriteLine("Choose a configured world with an operator_port.");
        return 2;
    }
    return await OperatorShell.RunAsync(source.WorldId, operatorPort, args[4..]);
}

using var monitor = new DashboardMonitor(sources);
OperationsConsole.WriteBanner("Operations Dashboard");
if (args[2] == "--web")
{
    if (!int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
        port is < 1 or > 65535 || sources.Any(source => source.HealthPort == port || source.OperatorPort == port))
    {
        Console.Error.WriteLine("Choose a valid dashboard port separate from all monitored health ports.");
        return 2;
    }

    return await DashboardWeb.RunAsync(port, monitor);
}

if (args[2] == "--status")
{
    var snapshot = await monitor.CollectAsync(CancellationToken.None);
    Console.Write(Format(snapshot));
    return snapshot.Worlds.All(world => world.Status == "ready") ? 0 : 1;
}

using var stopping = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, signal) =>
{
    signal.Cancel = true;
    stopping.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
    string? previous = null;
    do
    {
        var snapshot = await monitor.CollectAsync(stopping.Token);
        var current = Format(snapshot);
        if (current != previous)
        {
            Console.WriteLine($"Observed {snapshot.SampledAtUtc:yyyy-MM-dd HH:mm:ss} UTC");
            Console.Write(current);
            previous = current;
        }
    } while (await timer.WaitForNextTickAsync(stopping.Token));
}
catch (OperationCanceledException) when (stopping.IsCancellationRequested)
{
}
finally
{
    Console.CancelKeyPress -= cancel;
}
return 0;

static string Format(DashboardSnapshot snapshot)
{
    var output = new StringBuilder();
    foreach (var world in snapshot.Worlds)
    {
        output.AppendLine($"{world.WorldId,-24} {FormatStatus(world.Status)}");
        AppendStatus(output, "MySQL", world.MysqlStatus);
        AppendStatus(output, "Directory", world.DirectoryStatus);
        AppendStatus(output, "Updater", world.UpdaterStatus);
        AppendStatus(output, "Station", world.AuthenticationStatus);
        AppendStatus(output, "Discovery", world.DiscoveryStatus);
        if (world.Events.Count > 0)
        {
            var latest = world.Events[0];
            var reason = latest.Reason is null ? "" : $" ({latest.Reason.Replace('_', ' ')})";
            output.AppendLine($"  Latest event    {latest.TimestampUtc:HH:mm:ss} UTC · {latest.Subsystem.Replace('_', ' ')} · {latest.Event.Replace('_', ' ')}{reason}");
        }
        else
        {
            output.AppendLine(world.EventLogStatus == "available" ? "  No recent events" : "  Event log unavailable");
        }
    }
    return output.ToString();
}

static void AppendStatus(StringBuilder output, string label, string? status)
{
    if (status is not null)
    {
        output.AppendLine($"  {label,-15} {FormatStatus(status)}");
    }
}

static string FormatStatus(string status) => OperationsConsole.Interactive
    ? OperationsConsole.Describe(status) : status.Replace('_', ' ');
