using System.Net;
using System.Text.Json;

namespace Nighthaven.Nos;

internal sealed record Health(string State, string? MySql = null, string? Directory = null, string? Updater = null,
    string? Authentication = null, string? Discovery = null);

internal sealed class WorldHealth : IDisposable
{
    private static readonly Health Unavailable = new("health_unavailable");
    private static readonly Health ContractMismatch = new("health_contract_mismatch");
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        MaxResponseHeadersLength = 8
    })
    {
        MaxResponseContentBufferSize = 8192,
        Timeout = TimeSpan.FromSeconds(2)
    };

    public async Task<Health> CheckAsync(WorldTarget world, int? childPid, CancellationToken stopping)
    {
        try
        {
            using var response = await client.GetAsync(world.HealthEndpoint, stopping);
            var expected = response.StatusCode switch
            {
                HttpStatusCode.OK => "ready",
                HttpStatusCode.ServiceUnavailable => "not_ready",
                _ => null
            };
            if (expected is null)
            {
                return ContractMismatch;
            }
            var bytes = await response.Content.ReadAsByteArrayAsync(stopping);
            using var report = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            var body = report.RootElement;
            if (body.ValueKind != JsonValueKind.Object || ReadString(body, "scope") != "world_host" ||
                ReadString(body, "world_id") != world.Id || ReadString(body, "status") != expected ||
                (childPid is { } pid && body.TryGetProperty("process_id", out var process) &&
                    (process.ValueKind != JsonValueKind.Number || !process.TryGetInt32(out var reportedPid) || reportedPid != pid)))
            {
                return ContractMismatch;
            }

            // Diagnostic values cross into NDJSON only when they match the world health contract.
            var mysql = ReadString(body, "mysql_status") switch
            {
                "ready" or "pending" or "missing_credentials" or "authentication_failed" or "schema_mismatch" or
                    "identity_mismatch" or "database_unavailable" => ReadString(body, "mysql_status"),
                _ => null
            };
            var directory = ReadString(body, "directory_status") switch
            {
                "registered" or "pending" or "missing_credentials" or "directory_unavailable" or "registration_rejected" or
                    "registration_conflict" or "waiting_for_mysql" or "waiting_for_services" => ReadString(body, "directory_status"),
                _ => null
            };
            return new Health(expected, mysql, directory, ReadWorker(body, "updater_status"),
                ReadWorker(body, "authentication_status"), ReadWorker(body, "discovery_status"));
        }
        catch (JsonException)
        {
            return ContractMismatch;
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return Unavailable;
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            return Unavailable;
        }
    }

    private static string? ReadWorker(JsonElement body, string name)
    {
        var value = ReadString(body, name);
        return value is "ready" or "pending" or "exited" or "unavailable" ? value : null;
    }

    private static string? ReadString(JsonElement body, string name) =>
        body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public void Dispose() => client.Dispose();
}
