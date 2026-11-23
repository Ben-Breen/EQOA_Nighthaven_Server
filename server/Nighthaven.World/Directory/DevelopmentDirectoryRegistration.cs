using System.Net;
using System.Net.Http.Headers;

namespace Nighthaven.World.WorldDirectory;

internal sealed class DevelopmentDirectoryRegistration : IDisposable
{
    public const string Registered = "registered";
    private readonly string? token;
    private readonly Uri endpoint;
    private readonly HttpClient client;
    private readonly string listener;
    private readonly string instanceId = Guid.NewGuid().ToString("D");
    private bool leaseMayExist;

    public DevelopmentDirectoryRegistration(string worldId, int port, IPEndPoint listener)
    {
        token = Environment.GetEnvironmentVariable(DevelopmentWorldDirectory.GetTokenVariable(worldId));
        endpoint = new Uri($"http://127.0.0.1:{port}/internal/worlds/{Uri.EscapeDataString(worldId)}");
        this.listener = listener.ToString();
        client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(1)
        };
    }

    public async Task<string> RenewAsync(CancellationToken stopping)
    {
        if (!DevelopmentWorldDirectory.IsValidToken(token))
        {
            return "missing_credentials";
        }

        // An interrupted response can leave a lease behind. Attempt withdrawal if needed.
        leaseMayExist = true;
        var status = await SendAsync(HttpMethod.Post, stopping);
        return status switch
        {
            HttpStatusCode.NoContent => Registered,
            HttpStatusCode.Conflict => "registration_conflict",
            HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound =>
                "registration_rejected",
            _ => "directory_unavailable"
        };
    }

    public async Task WithdrawAsync(CancellationToken stopping)
    {
        if (leaseMayExist && await SendAsync(HttpMethod.Delete, stopping) == HttpStatusCode.NoContent)
        {
            leaseMayExist = false;
        }
    }

    private async Task<HttpStatusCode?> SendAsync(HttpMethod method, CancellationToken stopping)
    {
        using var request = new HttpRequestMessage(method, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add(DevelopmentWorldDirectory.InstanceHeader, instanceId);
        if (method == HttpMethod.Post)
        {
            request.Headers.Add(DevelopmentWorldDirectory.ListenerHeader, listener);
        }
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stopping);
            return response.StatusCode;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return null;
        }
    }

    public void Dispose() => client.Dispose();
}
