using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using Nighthaven.Diagnostics;

namespace Nighthaven.Nos;

internal sealed class FleetSupervisor(FleetConfiguration fleet, WorldHealth health, bool interactive)
{
    private static readonly string[] RuntimeEnvironment =
    [
        "PATH", "SystemRoot", "WINDIR", "TEMP", "TMP", "TMPDIR", "HOME", "USERPROFILE", "DOTNET_ROOT",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE", "DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"
    ];
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ForcedShutdownTimeout = TimeSpan.FromSeconds(5);
    private static readonly string InstanceId = Guid.NewGuid().ToString("D");

    public async Task<bool> RunAsync(CancellationToken stopping)
    {
        var results = await Task.WhenAll(fleet.Worlds.Select(world => SuperviseAsync(world, stopping)));
        return stopping.IsCancellationRequested && results.All(result => result);
    }

    public async Task<bool> StatusAsync(CancellationToken stopping)
    {
        var results = await Task.WhenAll(fleet.Worlds.Select(async world => (World: world,
            Health: await health.CheckAsync(world, null, stopping))));
        foreach (var result in results)
        {
            Emit(result.World, "status", result.Health.State, observed: result.Health);
        }
        return results.All(result => result.Health.State == "ready");
    }

    private async Task<bool> SuperviseAsync(WorldTarget world, CancellationToken stopping)
    {
        try
        {
            for (var restarts = 0; ; restarts++)
            {
                stopping.ThrowIfCancellationRequested();
                if (await PortInUseAsync(world, stopping))
                {
                    Emit(world, "start_refused", "port_in_use");
                    return false;
                }
                stopping.ThrowIfCancellationRequested();

                using var process = Start(world);
                if (process is null)
                {
                    Emit(world, "start_failed", "process_start_failed");
                    return false;
                }

                var drained = Task.WhenAll(
                    process.StandardOutput.BaseStream.CopyToAsync(Stream.Null),
                    process.StandardError.BaseStream.CopyToAsync(Stream.Null));
                var closed = false;
                try
                {
                    Emit(world, "started", "starting", process.Id);
                    await ObserveAsync(world, process, stopping);
                }
                finally
                {
                    // The process handle came from Start. NOS never adopts other listeners.
                    closed = await StopOwnedAsync(world, process);
                    try
                    {
                        await drained.WaitAsync(TimeSpan.FromSeconds(1));
                    }
                    catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException)
                    {
                        // A child can leave inherited pipes open during abnormal exit.
                    }
                }

                if (!closed)
                {
                    return false;
                }
                if (stopping.IsCancellationRequested)
                {
                    return true;
                }
                Emit(world, "exited", "exited", process.Id, exitCode: process.ExitCode);
                if (restarts >= fleet.RestartLimit)
                {
                    Emit(world, "restart_limit_reached", "failed");
                    return false;
                }
                Emit(world, "restart_scheduled", "waiting_to_restart");
                await Task.Delay(TimeSpan.FromSeconds(2), stopping);
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return true;
        }
    }

    private async Task ObserveAsync(WorldTarget world, Process process, CancellationToken stopping)
    {
        var startup = Stopwatch.StartNew();
        var reachedReadiness = false;
        var lastState = "starting";
        Health? lastHealth = null;
        using var polling = new PeriodicTimer(PollInterval);
        while (!process.HasExited && !stopping.IsCancellationRequested)
        {
            // Complete the scope on cancellation so cleanup failures can still determine the exit code.
            Health observed;
            try
            {
                observed = await health.CheckAsync(world, process.Id, stopping);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            if (process.HasExited)
            {
                return;
            }
            reachedReadiness |= observed.State == "ready";
            var state = (reachedReadiness, observed.State) switch
            {
                (false, _) when startup.Elapsed >= fleet.StartupTimeout => "startup_timeout",
                (false, "health_unavailable") => "starting",
                _ => observed.State
            };
            if (lastState != state || lastHealth != observed)
            {
                Emit(world, "readiness_changed", state, process.Id, observed);
                lastState = state;
                lastHealth = observed;
            }

            try
            {
                if (!await polling.WaitForNextTickAsync(stopping))
                {
                    return;
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private Process? Start(WorldTarget world)
    {
        var start = new ProcessStartInfo(fleet.Runtime)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(world.Config)!
        };
        foreach (var argument in new[] { fleet.WorldDll, "--config", world.Config, "--run-world", "--stop-on-stdin-close", "--health-port",
                     world.HealthPort.ToString(CultureInfo.InvariantCulture) })
        {
            start.ArgumentList.Add(argument);
        }
        AddOption("--directory-port", world.DirectoryPort?.ToString(CultureInfo.InvariantCulture));
        AddOption("--service-plan", world.ServicePlan);
        AddOption("--operator-auth", world.OperatorAuth);

        start.Environment.Clear();
        foreach (var key in RuntimeEnvironment.Concat(world.Environment))
        {
            if (Environment.GetEnvironmentVariable(key) is { } value)
            {
                start.Environment[key] = value;
            }
        }
        try
        {
            return Process.Start(start);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }

        void AddOption(string option, string? value)
        {
            if (value is not null)
            {
                start.ArgumentList.Add(option);
                start.ArgumentList.Add(value);
            }
        }
    }

    private async Task<bool> StopOwnedAsync(WorldTarget world, Process process)
    {
        if (process.HasExited)
        {
            return process.ExitCode == 0;
        }
        Emit(world, "stopping", "stopping", process.Id);
        var elapsed = Stopwatch.StartNew();
        try
        {
            await process.StandardInput.WriteLineAsync("stop").WaitAsync(fleet.ShutdownTimeout);
            process.StandardInput.Close();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException)
        {
            // The child may have exited before receiving the stop command.
        }
        try
        {
            var remaining = fleet.ShutdownTimeout - elapsed.Elapsed;
            await process.WaitForExitAsync().WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
            Emit(world, "stopped", "stopped", process.Id, exitCode: process.ExitCode);
            return true;
        }
        catch (TimeoutException)
        {
            Emit(world, "shutdown_timeout", "terminating", process.Id);
        }
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            await process.WaitForExitAsync().WaitAsync(ForcedShutdownTimeout);
            Emit(world, "terminated", "terminated", process.Id, exitCode: process.ExitCode);
            return false;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or TimeoutException or AggregateException)
        {
            Emit(world, "shutdown_failed", "shutdown_failed", process.Id);
            return false;
        }
    }

    private static async Task<bool> PortInUseAsync(WorldTarget world, CancellationToken stopping)
    {
        using var probe = new TcpClient(world.HealthAddress.AddressFamily);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        deadline.CancelAfter(TimeSpan.FromMilliseconds(500));
        try
        {
            await probe.ConnectAsync(world.HealthAddress, world.HealthPort, deadline.Token);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return false;
        }
    }

    private void Emit(WorldTarget world, string eventName, string status, int? childPid = null, Health? observed = null,
        int? exitCode = null)
    {
        if (interactive)
        {
            var details = new[] { ("MySQL", observed?.MySql), ("Directory", observed?.Directory),
                ("Updater", observed?.Updater), ("Station", observed?.Authentication), ("Discovery", observed?.Discovery) };
            var line = $"{DateTimeOffset.UtcNow:HH:mm:ss} UTC  {world.Id}  {OperationsConsole.Describe(status)}  {eventName.Replace('_', ' ')}";
            foreach (var (name, value) in details)
            {
                if (value is not null) line += $"  |  {name}: {OperationsConsole.Describe(value)}";
            }
            Console.WriteLine(line);
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema_version = 1,
            timestamp_utc = DateTimeOffset.UtcNow,
            service = "nighthaven-nos",
            subsystem = "orchestration",
            instance_id = InstanceId,
            process_id = Environment.ProcessId,
            world_id = world.Id,
            @event = eventName,
            status,
            child_process_id = childPid,
            exit_code = exitCode,
            health_status = observed?.State,
            mysql_status = observed?.MySql,
            directory_status = observed?.Directory,
            updater_status = observed?.Updater,
            authentication_status = observed?.Authentication,
            discovery_status = observed?.Discovery
        }));
    }
}
