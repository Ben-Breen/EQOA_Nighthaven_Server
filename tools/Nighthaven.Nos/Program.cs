using System.Runtime.InteropServices;
using Nighthaven.Diagnostics;
using Nighthaven.Nos;
using Nighthaven.World.Configuration;

const string Usage = "Usage: nighthaven-nos <validate|status|run> <inventory.yaml> [--json]";
if (args is ["--help"] or ["-h"])
{
    Console.WriteLine(Usage);
    return 0;
}
if (args is not (["validate" or "status" or "run", _] or ["status" or "run", _, "--json"]))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

FleetConfiguration fleet;
try
{
    fleet = FleetConfiguration.Load(args[1]);
}
catch (ConfigurationException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
{
    Console.Error.WriteLine("The NOS inventory path is invalid or unavailable.");
    return 2;
}

if (args[0] == "validate")
{
    Console.WriteLine($"Valid NOS inventory for {fleet.Worlds.Count} world(s).");
    return 0;
}

using var stopping = new CancellationTokenSource();
using var health = new WorldHealth();
var interactive = args.Length == 2 && OperationsConsole.Interactive;
if (interactive)
{
    OperationsConsole.WriteBanner("Orchestration");
}
var supervisor = new FleetSupervisor(fleet, health, interactive);
if (args[0] == "status")
{
    return await supervisor.StatusAsync(stopping.Token) ? 0 : 1;
}

Console.CancelKeyPress += StopFromConsole;
using var termination = !OperatingSystem.IsWindows()
    ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        stopping.Cancel();
    }) : null;
_ = Task.Run(async () =>
{
    try
    {
        while (await Console.In.ReadLineAsync(stopping.Token) is { } line)
        {
            if (line == "stop")
            {
                stopping.Cancel();
                return;
            }
        }
    }
    catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException)
    {
        // A headless service can have closed stdin and continue under its supervisor.
    }
});

try
{
    return await supervisor.RunAsync(stopping.Token) ? 0 : 1;
}
finally
{
    stopping.Cancel();
    Console.CancelKeyPress -= StopFromConsole;
}

void StopFromConsole(object? sender, ConsoleCancelEventArgs args)
{
    args.Cancel = true;
    stopping.Cancel();
}
