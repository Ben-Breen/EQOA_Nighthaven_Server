using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nighthaven.World.Hosting;

internal sealed record ManagedCommand(string Executable, string[] Arguments, int HealthPort, string[] Environment);

internal sealed record DiscoveryPlan(int LobbyPort, int SelectedWorldPort);

internal sealed record ServicePlan(ManagedCommand Updater, ManagedCommand Authentication, string? ClientAddress = null,
    DiscoveryPlan? Discovery = null)
{
    public static ServicePlan Load(string path, int worldHealthPort, int? directoryPort)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 16 * 1024)
            {
                throw new DevelopmentHostException("The service plan exceeds 16 KiB.");
            }

            var plan = JsonSerializer.Deserialize<ServicePlan>(stream, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            });
            if (plan is null || !Valid(plan.Updater) || !Valid(plan.Authentication) ||
                plan.Updater.HealthPort == plan.Authentication.HealthPort ||
                plan.Updater.HealthPort == worldHealthPort || plan.Authentication.HealthPort == worldHealthPort ||
                plan.Updater.HealthPort == directoryPort || plan.Authentication.HealthPort == directoryPort)
            {
                throw new DevelopmentHostException("The service plan requires two executable commands and distinct health ports.");
            }
            if (plan.Discovery is { } discovery && (discovery.LobbyPort is < 1 or > 65535 ||
                discovery.SelectedWorldPort is < 1 or > 65535 || discovery.LobbyPort == discovery.SelectedWorldPort))
            {
                throw new DevelopmentHostException("Discovery requires two distinct UDP ports from 1 through 65535.");
            }

            return plan;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new DevelopmentHostException("The service plan is unreadable or invalid JSON.");
        }
    }

    private static bool Valid(ManagedCommand? command) =>
        command?.Executable is { } executable && Path.IsPathFullyQualified(executable) && File.Exists(executable) &&
        command.HealthPort is >= 1 and <= 65535 && command.Arguments is { Length: <= 32 } &&
        command.Arguments.All(argument => argument is not null && !argument.Contains('\0')) &&
        command.Environment is { Length: <= 32 } && command.Environment.All(key =>
            key is not null && key.StartsWith("NIGHTHAVEN_", StringComparison.Ordinal) &&
            !key.StartsWith("NIGHTHAVEN_MANAGED_", StringComparison.Ordinal) &&
            key.All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character) || character == '_'));
}

internal sealed class ManagedServices(ServicePlan plan, WorldHostLog log, IPAddress clientAddress) : IAsyncDisposable
{
    internal const string ClientAddressVariable = "NIGHTHAVEN_MANAGED_CLIENT_ADDRESS";
    private static readonly string[] RuntimeEnvironment = [
        "PATH", "SystemRoot", "WINDIR", "TEMP", "TMP", "TMPDIR", "HOME", "USERPROFILE", "DOTNET_ROOT"
    ];
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(4);
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(1)
    };
    private readonly List<Child> children = [];

    public async Task StartAsync(CancellationToken stopping)
    {
        await StartAsync("updater", plan.Updater, stopping);
        await StartAsync("authentication", plan.Authentication, stopping);
    }

    public async Task<(string Updater, string Authentication)> CheckAsync(CancellationToken stopping)
    {
        var checks = await Task.WhenAll(children.Select(child => CheckAsync(child, stopping)));
        return (checks[0], checks[1]);
    }

    private async Task StartAsync(string name, ManagedCommand command, CancellationToken stopping)
    {
        stopping.ThrowIfCancellationRequested();
        log.Write("starting", subsystem: name);
        var start = new ProcessStartInfo(command.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        foreach (var argument in command.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var key in RuntimeEnvironment.Concat(command.Environment))
        {
            if (Environment.GetEnvironmentVariable(key) is { } value)
            {
                start.Environment[key] = value;
            }
        }

        var healthKey = RandomNumberGenerator.GetBytes(32);
        start.Environment["NIGHTHAVEN_MANAGED_HEALTH_TOKEN"] = Convert.ToHexString(healthKey);
        start.Environment["NIGHTHAVEN_MANAGED_HEALTH_PORT"] = command.HealthPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment[ClientAddressVariable] = clientAddress.ToString();

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.Write("startup_failed", "process_start_failed", subsystem: name);
            throw new DevelopmentHostException($"The {name} service could not start.");
        }

        // Drain both pipes so legacy console output cannot block the child or enter diagnostics.
        var child = new Child(name, process, command.HealthPort, healthKey, Task.WhenAll(
            process.StandardOutput.BaseStream.CopyToAsync(Stream.Null), process.StandardError.BaseStream.CopyToAsync(Stream.Null)));
        children.Add(child);
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < StartupTimeout)
        {
            var status = await CheckAsync(child, stopping);
            if (status == "ready")
            {
                log.Write("ready", subsystem: name);
                return;
            }

            if (status == "exited")
            {
                log.Write("startup_failed", "child_exited", subsystem: name);
                throw new DevelopmentHostException($"The {name} service exited before readiness.");
            }

            await Task.Delay(150, stopping);
        }

        log.Write("startup_failed", "readiness_timeout", subsystem: name);
        throw new DevelopmentHostException($"The {name} service did not report readiness in time.");
    }

    private async Task<string> CheckAsync(Child child, CancellationToken stopping)
    {
        if (child.Process.HasExited)
        {
            return "exited";
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{child.Port}/health/ready");
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        request.Headers.Add("X-Nighthaven-Health-Challenge", nonce);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stopping);
            if (response.StatusCode != HttpStatusCode.NoContent || child.Process.HasExited ||
                !response.Headers.TryGetValues("X-Nighthaven-Health-Proof", out var values))
            {
                return "unavailable";
            }
            var proof = values.ToArray();
            var expected = Convert.ToHexString(HMACSHA256.HashData(child.Key, Encoding.ASCII.GetBytes(nonce)));
            return proof.Length == 1 && proof[0].Length == 64 &&
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(proof[0]))
                    ? "ready" : "unavailable";
        }
        catch (HttpRequestException)
        {
            return "unavailable";
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return "unavailable";
        }
    }

    public async ValueTask DisposeAsync()
    {
        var cleanupFailed = false;
        foreach (var child in Enumerable.Reverse(children))
        {
            using var process = child.Process;
            try
            {
                if (!process.HasExited)
                {
                    log.Write("stopping", subsystem: child.Name);
                    try
                    {
                        await process.StandardInput.WriteLineAsync("stop").WaitAsync(ShutdownTimeout);
                        process.StandardInput.Close();
                        await process.WaitForExitAsync().WaitAsync(ShutdownTimeout);
                    }
                    catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException)
                    {
                        if (!process.HasExited)
                        {
                            process.Kill(entireProcessTree: true);
                            await process.WaitForExitAsync().WaitAsync(ShutdownTimeout);
                        }
                    }
                }

                await child.Drain.WaitAsync(ShutdownTimeout);
                log.Write("stopped", subsystem: child.Name);
            }
            catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                cleanupFailed = true;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(child.Key);
            }
        }

        http.Dispose();
        if (cleanupFailed)
        {
            throw new DevelopmentHostException("A managed service could not finish shutting down.");
        }
    }

    private sealed record Child(string Name, Process Process, int Port, byte[] Key, Task Drain);
}
