using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nighthaven.Diagnostics;

namespace Nighthaven.Nod;

internal enum OperatorOperation
{
    ApiCatalog,
    DeveloperStatus,
    Status,
    Diagnostics,
    GmAuthorization,
    GmStatus,
    GmDutyOn,
    GmDutyOff,
    GmApproveNativeDuty
}

internal sealed record OperatorArguments(long? After = null, int? Limit = null, string? Reference = null);

internal sealed record OperatorOperationDescriptor(OperatorOperation Operation, string Id, string Method, string Path, bool CanReplay);

internal sealed record OperatorResponse(int StatusCode, string Json, string? RequestId, TimeSpan Elapsed,
    string RequestPreview, bool CanReplay);

internal sealed class OperatorTransportException(string message) : Exception(message);

internal sealed partial class OperatorClient : IDisposable
{
    private const string ActionHeader = "X-Nighthaven-Operator-Action";
    private const string SessionHeader = "X-Nighthaven-Gm-Session";
    private const int MaximumResponseBytes = 256 * 1024;
    private readonly HttpClient client;
    private readonly string requestOrigin;
    private readonly string? expectedWorld;
    private readonly SemaphoreSlim requests = new(1, 1);
    private string? dutyToken;
    private long dutyStarted;
    private TimeSpan dutyLifetime;

    internal static IReadOnlyList<OperatorOperationDescriptor> Operations { get; } = Array.AsReadOnly<OperatorOperationDescriptor>(
    [
        new(OperatorOperation.ApiCatalog, "catalog", "GET", OperatorApiPaths.Catalog, true),
        new(OperatorOperation.DeveloperStatus, "developer_status", "GET", OperatorApiPaths.DeveloperStatus, true),
        new(OperatorOperation.Status, "world_status", "GET", OperatorApiPaths.WorldStatus, true),
        new(OperatorOperation.Diagnostics, "diagnostics", "GET", OperatorApiPaths.Diagnostics, true),
        new(OperatorOperation.GmAuthorization, "gm_status", "GET", OperatorApiPaths.GmAuthorization, true),
        new(OperatorOperation.GmStatus, "duty_status", "POST", OperatorApiPaths.GmCommands, true),
        new(OperatorOperation.GmDutyOn, "duty_on", "POST", OperatorApiPaths.GmCommands, false),
        new(OperatorOperation.GmDutyOff, "duty_off", "POST", OperatorApiPaths.GmCommands, false),
        new(OperatorOperation.GmApproveNativeDuty, "approve_native_duty", "POST", OperatorApiPaths.GmCommands, false)
    ]);

    // The caller retains ownership of both certificates for the life of the adapter.
    internal OperatorClient(Uri origin, X509Certificate2 clientCertificate, X509Certificate2? trustedCa = null,
        string? expectedWorld = null)
    {
        if (!origin.IsAbsoluteUri || !origin.IsWellFormedOriginalString() || origin.Scheme != Uri.UriSchemeHttps ||
            origin.IdnHost is not ("localhost" or "127.0.0.1") || origin.Port is < 1 or > 65535 ||
            origin.UserInfo.Length != 0 || origin.AbsolutePath != "/" || origin.Query.Length != 0 ||
            origin.Fragment.Length != 0)
        {
            throw new ArgumentException("Use an HTTPS loopback origin with an operator port.", nameof(origin));
        }
        if (!clientCertificate.HasPrivateKey)
            throw new ArgumentException("Select an operator certificate with its private key.", nameof(clientCertificate));
        if (expectedWorld is not null && (expectedWorld.Length is < 1 or > 32 || !char.IsAsciiLetterLower(expectedWorld[0]) ||
            !expectedWorld.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_')))
        {
            throw new ArgumentException("Use a lowercase world identifier.", nameof(expectedWorld));
        }

        var tls = new SslClientAuthenticationOptions
        {
            ClientCertificates = [clientCertificate],
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
        };
        if (trustedCa is not null)
        {
            tls.CertificateChainPolicy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                CustomTrustStore = { trustedCa },
                DisableCertificateDownloads = true,
                RevocationMode = tls.CertificateRevocationCheckMode,
                ApplicationPolicy = { new Oid("1.3.6.1.5.5.7.3.1") }
            };
        }

        // Resolve both allowed host spellings to the same socket boundary. TLS
        // still checks the original hostname and chain with the chosen trust store.
        client = new HttpClient(new SocketsHttpHandler
        {
            SslOptions = tls,
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            ConnectCallback = ConnectLoopbackAsync,
            MaxResponseHeadersLength = 16
        })
        {
            BaseAddress = origin,
            Timeout = Timeout.InfiniteTimeSpan
        };
        requestOrigin = origin.GetLeftPart(UriPartial.Authority);
        this.expectedWorld = expectedWorld;
    }

    internal static OperatorOperationDescriptor Describe(OperatorOperation operation) =>
        Operations.FirstOrDefault(item => item.Operation == operation) ??
        throw new ArgumentOutOfRangeException(nameof(operation), "Choose a registered operator operation.");

    internal static string Preview(OperatorOperation operation, OperatorArguments? args = null) =>
        Compose(operation, args).Preview;

    internal async Task<OperatorResponse> ExecuteAsync(OperatorOperation operation, OperatorArguments? args = null,
        CancellationToken cancellationToken = default)
    {
        var plan = Compose(operation, args);
        await requests.WaitAsync(cancellationToken);
        var started = Stopwatch.GetTimestamp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            if (dutyToken is not null && Stopwatch.GetElapsedTime(dutyStarted) >= dutyLifetime)
                dutyToken = null;
            using var request = new HttpRequestMessage(plan.Descriptor.Method == "GET" ? HttpMethod.Get : HttpMethod.Post, plan.Target);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.CacheControl = new() { NoStore = true };
            if (expectedWorld is not null) request.Headers.Add(OperatorApiPaths.ExpectedWorldHeader, expectedWorld);
            if (plan.Command is not null)
            {
                request.Content = new StringContent(plan.Command, Encoding.UTF8, "application/json");
                request.Headers.Add(ActionHeader, "gm-command");
                request.Headers.Add("Origin", requestOrigin);
                if (operation is OperatorOperation.GmStatus or OperatorOperation.GmDutyOff && dutyToken is { } token)
                    request.Headers.Add(SessionHeader, token);
            }

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var httpStatus = (int)response.StatusCode;
            using var json = await ReadJsonAsync(response, timeout.Token);
            var payload = json?.RootElement;
            if (expectedWorld is not null && payload is { ValueKind: JsonValueKind.Object } data &&
                data.TryGetProperty("world_id", out var world) &&
                (world.ValueKind != JsonValueKind.String || world.GetString() != expectedWorld))
            {
                dutyToken = null;
                throw new OperatorTransportException("The operator response belongs to a different world.");
            }
            var returnedToken = Property(payload, "duty_token");
            var error = Property(payload, "error");
            var redacted = payload is { } body
                ? Redact(body, dutyToken, returnedToken, args?.Reference, operation == OperatorOperation.ApiCatalog)
                : "{\n  \"response\": \"No JSON body\"\n}";
            UpdateDuty(operation, httpStatus, payload, error, returnedToken);
            var requestId = Guid.TryParse(Property(payload, "request_id"), out var id) ? id.ToString("D") : null;
            return new(httpStatus, redacted, requestId, Stopwatch.GetElapsedTime(started), plan.Preview, plan.Descriptor.CanReplay);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OperatorTransportException("The operator request timed out.");
        }
        catch (HttpRequestException error) when (error.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            throw new OperatorTransportException("Operator TLS verification or certificate authentication failed.");
        }
        catch (Exception error) when (error is HttpRequestException or IOException or AuthenticationException)
        {
            throw new OperatorTransportException("Could not reach the operator HTTPS endpoint.");
        }
        finally
        {
            requests.Release();
        }
    }

    private static RequestPlan Compose(OperatorOperation operation, OperatorArguments? args)
    {
        var descriptor = Describe(operation);
        args ??= new();
        if ((args.After.HasValue || args.Limit.HasValue) && operation != OperatorOperation.Diagnostics ||
            (args.Reference is not null) != (operation == OperatorOperation.GmApproveNativeDuty))
        {
            throw new ArgumentException("Use only parameters registered for this operator operation.", nameof(args));
        }
        if (args.After is < 0 || args.Limit is < 1 or > 256)
            throw new ArgumentException("Use a nonnegative event cursor and a diagnostic limit from 1 through 256.", nameof(args));
        if (args.Reference is { } reference && (reference.Length != 8 || !reference.All(char.IsAsciiHexDigitUpper)))
            throw new ArgumentException("Enter the eight-character uppercase hexadecimal duty reference.", nameof(args));

        var target = descriptor.Path;
        var query = new List<string>(2);
        if (args.After is { } after) query.Add($"after={after.ToString(CultureInfo.InvariantCulture)}");
        if (args.Limit is { } limit) query.Add($"limit={limit.ToString(CultureInfo.InvariantCulture)}");
        if (query.Count != 0) target += "?" + string.Join('&', query);
        var preview = $"{descriptor.Method} {target}";
        if (descriptor.Method == "GET") return new(descriptor, target, null, preview);

        var action = operation == OperatorOperation.GmStatus ? "status" : descriptor.Id;
        var command = args.Reference is null
            ? JsonSerializer.Serialize(new { command = action })
            : JsonSerializer.Serialize(new { command = action, reference = args.Reference });
        var previewBody = args.Reference is null
            ? command
            : JsonSerializer.Serialize(new { command = action, reference = "[redacted]" });
        return new(descriptor, target, command, preview + "\n" + previewBody);
    }

    private void UpdateDuty(OperatorOperation operation, int status, JsonElement? body, string? error, string? nextToken)
    {
        var onDuty = body is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("on_duty", out var active) &&
            active.ValueKind == JsonValueKind.True;
        if (operation == OperatorOperation.GmDutyOn && status == 200)
        {
            dutyToken = null;
            if (!onDuty || nextToken is not { Length: 64 } || !nextToken.All(char.IsAsciiHexDigitUpper) ||
                body is not { } receipt || !receipt.TryGetProperty("expires_in_seconds", out var expires) ||
                expires.ValueKind != JsonValueKind.Number || !expires.TryGetInt32(out var seconds) ||
                seconds is < 1 or > OperatorDutyLimits.MaximumLifetimeSeconds)
            {
                throw new OperatorTransportException("The server did not return a valid duty session.");
            }
            dutyStarted = Stopwatch.GetTimestamp();
            dutyLifetime = TimeSpan.FromSeconds(seconds);
            dutyToken = nextToken;
        }
        else if (operation is OperatorOperation.GmStatus or OperatorOperation.GmDutyOff &&
            (status == 200 && !onDuty || status is 401 or 403 || error is "invalid_duty_session" or "authority_unavailable"))
        {
            dutyToken = null;
        }
    }

    private static string? Property(JsonElement? root, string name) =>
        root is { ValueKind: JsonValueKind.Object } body && body.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static async ValueTask<Stream> ConnectLoopbackAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        if (context.DnsEndPoint.Host is not ("localhost" or "127.0.0.1"))
            throw new HttpRequestException("Only loopback operator connections are allowed.");
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, context.DnsEndPoint.Port), cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task<JsonDocument?> ReadJsonAsync(HttpResponseMessage response, CancellationToken stopping)
    {
        var type = response.Content.Headers.ContentType?.MediaType;
        if (type is null || !(type.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
            type.EndsWith("+json", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        if (response.Content.Headers.ContentLength > MaximumResponseBytes)
            throw new OperatorTransportException("The operator response exceeds the console size limit.");

        await using var read = await response.Content.ReadAsStreamAsync(stopping);
        using var output = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(4096);
        try
        {
            int count;
            while ((count = await read.ReadAsync(buffer.AsMemory(0, 4096), stopping)) != 0)
            {
                if (output.Length > MaximumResponseBytes - count)
                    throw new OperatorTransportException("The operator response exceeds the console size limit.");
                output.Write(buffer, 0, count);
            }
            output.Position = 0;
            if (output.Length == 0) return null;
            return JsonDocument.Parse(output, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException)
        {
            throw new OperatorTransportException("The operator response contains malformed JSON.");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            CryptographicOperations.ZeroMemory(output.GetBuffer().AsSpan(0, (int)output.Length));
        }
    }

    private static string Redact(JsonElement payload, string? oldToken, string? newToken, string? reference, bool catalog)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            Write(payload);

            void Write(JsonElement element, string? field = null)
            {
                switch (element.ValueKind)
                {
                    case JsonValueKind.Object:
                        writer.WriteStartObject();
                        foreach (var property in element.EnumerateObject())
                        {
                            writer.WritePropertyName(Sanitize(property.Name));
                            if (Sensitive(property.Name, property.Value, field, catalog)) writer.WriteStringValue("[redacted]");
                            else Write(property.Value, property.Name);
                        }
                        writer.WriteEndObject();
                        break;
                    case JsonValueKind.Array:
                        writer.WriteStartArray();
                        foreach (var entry in element.EnumerateArray()) Write(entry, field);
                        writer.WriteEndArray();
                        break;
                    case JsonValueKind.String:
                        writer.WriteStringValue(Sanitize(element.GetString()!, field));
                        break;
                    default:
                        element.WriteTo(writer);
                        break;
                }
            }
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);

        string Sanitize(string value, string? field = null)
        {
            if (!string.IsNullOrEmpty(oldToken)) value = value.Replace(oldToken, "[redacted]", StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(newToken)) value = value.Replace(newToken, "[redacted]", StringComparison.OrdinalIgnoreCase);
            if (reference is not null) value = value.Replace(reference, "[redacted]", StringComparison.OrdinalIgnoreCase);
            // Preserve the documented opaque identifiers. A 64-digit hex value
            // embedded in other fields can be a duty token, including a stale one.
            return field is "account_ref" or "build_id" or "git_commit"
                ? value
                : DutyTokenShape().Replace(value, "[redacted]");
        }
    }

    [GeneratedRegex(@"(?<![0-9A-Fa-f])[0-9A-Fa-f]{64}(?![0-9A-Fa-f])", RegexOptions.CultureInvariant)]
    private static partial Regex DutyTokenShape();

    private static bool Sensitive(string name, JsonElement value, string? parent, bool catalog)
    {
        var key = string.Concat(name.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
        if (key == "reference")
        {
            return !(catalog && parent == "properties" && value.ValueKind == JsonValueKind.Object &&
                value.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "string" &&
                value.TryGetProperty("pattern", out var pattern) && pattern.ValueKind == JsonValueKind.String &&
                pattern.GetString() == "^[0-9A-F]{8}$" && value.EnumerateObject().All(field => field.Name is "type" or "pattern"));
        }
        return key.Contains("token", StringComparison.Ordinal) || key.Contains("proof", StringComparison.Ordinal) ||
            key.Contains("password", StringComparison.Ordinal) || key.Contains("cookie", StringComparison.Ordinal) ||
            key.Contains("privatekey", StringComparison.Ordinal) || key.Contains("secret", StringComparison.Ordinal) ||
            key is "xnighthavengmsession" or "session" or "sessionid" or "challenge" or "assertion" or "attestation" or
                "attestationobject" or "authenticatordata" or "clientdatajson" or "credentialid" or "credential" or
                "authorizationheader" or "rawid" or "signature" or "userhandle" ||
            key == "authorization" &&
                (string.Equals(parent, "headers", StringComparison.OrdinalIgnoreCase) ||
                    value.ValueKind == JsonValueKind.String && value.GetString() is { } header &&
                    (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
                     header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)));
    }

    public void Dispose()
    {
        dutyToken = null;
        client.Dispose();
        requests.Dispose();
    }

    private sealed record RequestPlan(OperatorOperationDescriptor Descriptor, string Target, string? Command, string Preview);
}
