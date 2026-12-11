using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nighthaven.Accounts;

/// <summary>Authenticates a shared account and requests a single-use grant from the loopback development directory.</summary>
public sealed class DevelopmentAccountLogin : IDisposable
{
    private readonly SharedAccountRepository accounts;
    private readonly HttpClient directory;

    public DevelopmentAccountLogin(SharedAccountRepository accounts, int directoryPort, string loginToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentOutOfRangeException.ThrowIfLessThan(directoryPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(directoryPort, 65535);
        if (loginToken is not { Length: >= 32 and <= 256 } ||
            !loginToken.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/' or '='))
        {
            throw new ArgumentException("Supply a valid development directory login credential.", nameof(loginToken));
        }

        this.accounts = accounts;
        directory = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", directoryPort).Uri,
            Timeout = TimeSpan.FromSeconds(3),
            MaxResponseContentBufferSize = 4096
        };
        directory.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginToken);
    }

    public async Task<DevelopmentWorldGrant?> LoginAsync(
        string worldId, string username, ReadOnlyMemory<char> password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(worldId) || !char.IsAsciiLetterLower(worldId[0]) ||
            !worldId.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            throw new ArgumentException("Supply a valid development world ID.", nameof(worldId));
        }

        var accountId = await accounts.AuthenticateAsync(username, password, cancellationToken).ConfigureAwait(false);
        if (accountId is null)
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"internal/worlds/{worldId}/handoffs");
        try
        {
            request.Headers.Add("X-Nighthaven-Account-Binary", Base64Url.EncodeToString(accountId));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(accountId);
        }

        try
        {
            using var response = await directory.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.Created)
            {
                throw new DevelopmentHandoffException($"The development directory declined the handoff (HTTP {(int)response.StatusCode}).");
            }

            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            using var grant = JsonDocument.Parse(body);
            if (grant.RootElement.ValueKind != JsonValueKind.Object ||
                !grant.RootElement.TryGetProperty("handoff_token", out var token) || token.ValueKind != JsonValueKind.String ||
                token.GetString() is not { Length: 64 } value || !value.All(char.IsAsciiHexDigitUpper) ||
                !grant.RootElement.TryGetProperty("expires_in_seconds", out var expiry) || expiry.ValueKind != JsonValueKind.Number ||
                !expiry.TryGetInt32(out var seconds) || seconds <= 0)
            {
                throw new DevelopmentHandoffException("The development directory returned an invalid handoff.");
            }

            return new DevelopmentWorldGrant(value, seconds);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException ||
            error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new DevelopmentHandoffException("The development directory did not return a usable handoff.");
        }
    }

    public void Dispose() => directory.Dispose();
}

public sealed class DevelopmentWorldGrant(string token, int expiresInSeconds)
{
    public string Token { get; } = token;
    public int ExpiresInSeconds { get; } = expiresInSeconds;
}

public sealed class DevelopmentHandoffException(string message) : Exception(message);
