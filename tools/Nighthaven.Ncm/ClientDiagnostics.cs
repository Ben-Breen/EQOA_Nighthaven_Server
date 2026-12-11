using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;

namespace Nighthaven.Ncm;

internal enum Availability { NotConfigured, Ready, NotReady, Unavailable }

internal sealed record ServiceResult(Availability Availability, string Message);

internal sealed record ClientStatus(ServiceResult World, ServiceResult Updater);

internal sealed class ClientDiagnostics : IDisposable
{
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        UseProxy = false,
        UseCookies = false,
        AllowAutoRedirect = false,
        MaxResponseHeadersLength = 16
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<ClientStatus> CheckAsync(ClientProfile profile, CancellationToken cancellationToken)
    {
        profile.Validate();
        var world = profile.WorldHealthPort is int worldPort
            ? CheckAsync("127.0.0.1", worldPort, "/health/ready", profile.WorldId, cancellationToken)
            : Task.FromResult(new ServiceResult(Availability.NotConfigured, "Set a world health port to check readiness."));
        var updater = profile.UpdaterPort is int updaterPort
            ? CheckUpdaterAsync(profile.UpdaterAddress ?? "127.0.0.1", updaterPort, profile.UpdaterPath, cancellationToken)
            : Task.FromResult(new ServiceResult(Availability.NotConfigured, "Set an updater port and route to check reachability."));
        await Task.WhenAll(world, updater).ConfigureAwait(false);
        return new ClientStatus(world.Result, updater.Result);
    }

    public void Dispose() => client.Dispose();

    private Task<ServiceResult> CheckUpdaterAsync(string host, int port, string path, CancellationToken cancellationToken)
    {
        try
        {
            if (host == "127.0.0.1" || NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Any(address => address.Address.ToString() == host))
            {
                return CheckAsync(host, port, path, null, cancellationToken);
            }
        }
        catch (NetworkInformationException)
        {
            return Task.FromResult(new ServiceResult(Availability.Unavailable, "Could not check this PC's network addresses."));
        }
        return Task.FromResult(new ServiceResult(Availability.Unavailable, "The updater address is not assigned to this PC."));
    }

    private async Task<ServiceResult> CheckAsync(string host, int port, string path, string? expectedWorld, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var address = new UriBuilder("http", host, port, path).Uri;
            using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            if (expectedWorld is null)
            {
                return response.IsSuccessStatusCode
                    ? new(Availability.Ready, "The configured updater route responded.")
                    : new(Availability.Unavailable, $"The updater route returned HTTP {(int)response.StatusCode}.");
            }
            if (response.StatusCode is not HttpStatusCode.OK and not HttpStatusCode.ServiceUnavailable)
            {
                return new(Availability.Unavailable, $"The world health endpoint returned HTTP {(int)response.StatusCode}.");
            }

            const int maxBytes = 16 * 1024;
            if (response.Content.Headers.ContentLength > maxBytes)
            {
                return new(Availability.Unavailable, "The world health response exceeded 16 KiB.");
            }
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            var bytes = new byte[maxBytes + 1];
            var length = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, deadline.Token)
                .ConfigureAwait(false);
            if (length > maxBytes)
            {
                return new(Availability.Unavailable, "The world health response exceeded 16 KiB.");
            }
            using var document = JsonDocument.Parse(bytes.AsMemory(0, length));
            var state = document.RootElement;
            if (state.ValueKind != JsonValueKind.Object || ReadProperty(state, "world_id") is not string actualWorld ||
                ReadProperty(state, "status") is not string status)
            {
                return new(Availability.Unavailable, "The endpoint did not return a recognized world health response.");
            }
            if (!string.Equals(expectedWorld, actualWorld, StringComparison.Ordinal))
            {
                return new(Availability.Unavailable, "The health response belongs to a different world.");
            }
            return (response.StatusCode, status) switch
            {
                (HttpStatusCode.OK, "ready") => new(Availability.Ready, "The configured world reports ready."),
                (HttpStatusCode.ServiceUnavailable, "not_ready") => new(Availability.NotReady, ExplainWaiting(state)),
                _ => new(Availability.Unavailable, "The endpoint returned an inconsistent world health response.")
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(Availability.Unavailable, "The endpoint did not respond within three seconds.");
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException)
        {
            return new(Availability.Unavailable, "A valid response could not be read from the endpoint.");
        }
    }

    private static string ExplainWaiting(JsonElement state)
    {
        return ReadProperty(state, "mysql_status") switch
        {
            "missing_credentials" => "The world reports missing database credentials.",
            "authentication_failed" => "The world reports a rejected database identity.",
            "database_unavailable" => "The world reports that its database is unavailable.",
            "identity_mismatch" or "schema_mismatch" => "The world reports a database identity or schema mismatch.",
            _ when ReadProperty(state, "directory_status") == "directory_unavailable" => "The world is waiting for the directory.",
            _ when ReadProperty(state, "authentication_status") == "unavailable" => "The world reports that Station authentication is unavailable.",
            _ when ReadProperty(state, "updater_status") == "unavailable" => "The world reports that its updater is unavailable.",
            _ => "The world is reachable and still initializing or waiting for a dependency."
        };
    }

    private static string? ReadProperty(JsonElement state, string name) =>
        state.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
