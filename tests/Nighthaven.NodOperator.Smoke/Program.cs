using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;
using Nighthaven.Diagnostics;
using Nighthaven.Nod;

const string ProofFixture = "fixture-unexported-proof";
const string HeaderFixture = "fixture-unexported-header";
const string Reference = "AB12CD34";
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
var requestId = Guid.NewGuid();
var checkId = Guid.NewGuid();
var statusHeaders = new List<string>();
var redirectHits = 0;
var redirectCatalog = false;
var showWorldIdentity = false;
var passkeyRequired = false;
var dutyLifetime = 14400;
var now = DateTimeOffset.UtcNow;
using var authorityKey = RSA.Create(2048);
var signer = new CertificateRequest("CN=NOD disposable test authority", authorityKey, HashAlgorithmName.SHA256,
    RSASignaturePadding.Pkcs1);
signer.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
signer.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
using var issuer = signer.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
using var publicIssuer = X509CertificateLoader.LoadCertificate(issuer.Export(X509ContentType.Cert));
using var clientCertificate = Issue("NOD fixture client", "1.3.6.1.5.5.7.3.2", false);
using var otherCertificate = Issue("NOD fixture other client", "1.3.6.1.5.5.7.3.2", false);
using var serverCertificate = Issue("localhost", "1.3.6.1.5.5.7.3.1", true);

var builder = WebApplication.CreateSlimBuilder([]);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(kestrel =>
    kestrel.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(new HttpsConnectionAdapterOptions
    {
        ServerCertificate = serverCertificate,
        ClientCertificateMode = ClientCertificateMode.RequireCertificate,
        ClientCertificateValidation = (certificate, _, _) => certificate.Thumbprint == clientCertificate.Thumbprint
    })));
await using var app = builder.Build();
app.MapGet(OperatorApiPaths.Catalog, () => redirectCatalog ? Results.Redirect("/unexpected", preserveMethod: true) : Results.Json(new
{
    request_body = new { properties = new { reference = new { type = "string", pattern = "^[0-9A-F]{8}$" } } },
    example_body = new { reference = Reference }
}));
app.MapGet("/unexpected", () => { redirectHits++; return Results.Ok(); });
app.MapGet(OperatorApiPaths.WorldStatus, (HttpRequest request) => showWorldIdentity
    ? Results.Json(new { world_id = "grease_monkey", bound = request.Headers[OperatorApiPaths.ExpectedWorldHeader] == "grease_monkey" })
    : Results.Text("<html>" + ProofFixture + "</html>", "text/html"));
app.MapGet(OperatorApiPaths.DeveloperStatus, () => Results.Json(new { example = new string('x', 256 * 1024) }));
app.MapGet(OperatorApiPaths.GmAuthorization, () => Results.Text("{bad", "application/json"));
app.MapGet(OperatorApiPaths.Diagnostics, (HttpRequest request) => Results.Json(new
{
    request_id = checkId,
    query = request.QueryString.Value,
    authorization = "Pinned operator certificate",
    authorization_version = 42,
    nested = new[] { new { headers = new { Authorization = HeaderFixture }, proof_cookie = ProofFixture } }
}));
app.MapPost(OperatorApiPaths.GmCommands, async (HttpRequest request) =>
{
    Check(request.Headers["X-Nighthaven-Operator-Action"] == "gm-command", "the expected action header");
    Check(request.Headers[OperatorApiPaths.ExpectedWorldHeader] == "grease_monkey", "the expected world header");
    Check(request.Headers.Origin == $"https://{request.Host}", "the expected HTTPS origin");
    Check(!request.Headers.ContainsKey("Cookie"), "no proof cookie leaves the client");
    using var body = await JsonDocument.ParseAsync(request.Body);
    var command = body.RootElement.GetProperty("command").GetString();
    var header = request.Headers["X-Nighthaven-Gm-Session"].ToString();
    return command switch
    {
        "status" => Status(),
        "duty_on" => passkeyRequired
            ? Results.Json(new { error = "passkey_required", proof = ProofFixture }, statusCode: 403)
            : Results.Json(new { duty_token = token, on_duty = true, expires_in_seconds = dutyLifetime, request_id = requestId }),
        "duty_off" => header == token ? Results.Json(new { on_duty = false }) : Results.Json(new { error = "invalid_duty_session" }, statusCode: 409),
        "approve_native_duty" => body.RootElement.GetProperty("reference").GetString() == Reference && header.Length == 0
            ? Results.Json(new { on_duty = true, reference = Reference })
            : Results.BadRequest(),
        _ => Results.NotFound()
    };

    IResult Status()
    {
        statusHeaders.Add(header);
        return Results.Json(new { on_duty = header == token, detail = token.ToLowerInvariant() });
    }
});

await app.StartAsync();
var endpoint = new UriBuilder(app.Urls.Single()) { Host = "localhost" }.Uri;
using var client = new OperatorClient(endpoint, clientCertificate, publicIssuer, "grease_monkey");
var world = await client.ExecuteAsync(OperatorOperation.Status);
Check(world.StatusCode == 200 && !world.Json.Contains(ProofFixture), "non-JSON response content is never returned");
var diagnostics = await client.ExecuteAsync(OperatorOperation.Diagnostics, new(10, 2));
Check(diagnostics.RequestId == checkId.ToString("D") && diagnostics.RequestPreview.EndsWith("?after=10&limit=2", StringComparison.Ordinal) &&
    diagnostics.Json.Contains("Pinned operator certificate") && diagnostics.Json.Contains("authorization_version") &&
    !diagnostics.Json.Contains(ProofFixture) && !diagnostics.Json.Contains(HeaderFixture), "diagnostics expose correlation and recursively filter secrets");
var catalog = await client.ExecuteAsync(OperatorOperation.ApiCatalog);
Check(catalog.Json.Contains("^[0-9A-F]{8}$") && !catalog.Json.Contains(Reference), "catalog preserves reference schema without displaying reference values");
redirectCatalog = true;
Check((await client.ExecuteAsync(OperatorOperation.ApiCatalog)).StatusCode == 307 && redirectHits == 0, "redirect is visible without following it");
await MustFail(() => client.ExecuteAsync(OperatorOperation.DeveloperStatus), "size limit");
await MustFail(() => client.ExecuteAsync(OperatorOperation.GmAuthorization), "malformed JSON");

await client.ExecuteAsync(OperatorOperation.GmStatus);
var start = await client.ExecuteAsync(OperatorOperation.GmDutyOn);
Check(start.StatusCode == 200 && start.RequestId == requestId.ToString("D") && !start.CanReplay &&
    !start.Json.Contains(token) && !start.RequestPreview.Contains(token), "four-hour duty activation records only sanitized history");
var active = await client.ExecuteAsync(OperatorOperation.GmStatus);
Check(active.Json.Contains("\"on_duty\": true") && !active.Json.Contains(token, StringComparison.OrdinalIgnoreCase) &&
    active.CanReplay && statusHeaders.SequenceEqual(["", token]), "same adapter attaches the retained proof for status and redacts echoes");
var end = await client.ExecuteAsync(OperatorOperation.GmDutyOff);
var cleared = await client.ExecuteAsync(OperatorOperation.GmStatus);
Check(end.StatusCode == 200 && !end.CanReplay && cleared.Json.Contains("\"on_duty\": false") &&
    !cleared.Json.Contains(token, StringComparison.OrdinalIgnoreCase) && statusHeaders[^1].Length == 0,
    "leaving duty clears local session state and stale token values remain private");
dutyLifetime = OperatorDutyLimits.MaximumLifetimeSeconds + 1;
await MustFail(() => client.ExecuteAsync(OperatorOperation.GmDutyOn), "valid duty session");
await client.ExecuteAsync(OperatorOperation.GmStatus);
Check(statusHeaders[^1].Length == 0, "an over-limit expiry is rejected without retaining the token");

passkeyRequired = true;
var gated = await client.ExecuteAsync(OperatorOperation.GmDutyOn);
Check(gated.StatusCode == 403 && gated.Json.Contains("passkey_required") && !gated.Json.Contains(ProofFixture), "passkey refusal remains actionable");
var approval = await client.ExecuteAsync(OperatorOperation.GmApproveNativeDuty, new(Reference: Reference));
Check(approval.StatusCode == 200 && !approval.CanReplay &&
    !approval.RequestPreview.Contains(Reference) && !approval.Json.Contains(Reference), "native duty reference does not enter display or history");

using var wrongHost = new OperatorClient(new UriBuilder(endpoint) { Host = "127.0.0.1" }.Uri, clientCertificate, publicIssuer);
await MustFail(() => wrongHost.ExecuteAsync(OperatorOperation.Status), "TLS");
using var wrongClient = new OperatorClient(endpoint, otherCertificate, publicIssuer);
await MustFail(() => wrongClient.ExecuteAsync(OperatorOperation.Status));
using var untrusted = new OperatorClient(endpoint, clientCertificate);
await MustFail(() => untrusted.ExecuteAsync(OperatorOperation.Status), "TLS");
showWorldIdentity = true;
Check((await client.ExecuteAsync(OperatorOperation.Status)).Json.Contains("\"bound\": true"), "bound world remains visible on successful status");
using var wrongWorld = new OperatorClient(endpoint, clientCertificate, publicIssuer, "nighthaven");
await MustFail(() => wrongWorld.ExecuteAsync(OperatorOperation.Status), "different world");
Reject(() => _ = new OperatorClient(new Uri("https://example.invalid:10444"), clientCertificate), "non-loopback origin");
Reject(() => _ = new OperatorClient(new Uri(endpoint, "/other"), clientCertificate), "unregistered origin path");
Reject(() => _ = OperatorClient.Preview(OperatorOperation.Status, new(After: 1)), "unregistered query");
Reject(() => _ = OperatorClient.Preview(OperatorOperation.Diagnostics, new(Limit: 257)), "unbounded query");
Reject(() => _ = OperatorClient.Preview(OperatorOperation.GmApproveNativeDuty, new(Reference: "abcdefgh")), "invalid native duty reference");
await app.StopAsync();
Console.WriteLine("NOD operator transport smoke checks passed.");

X509Certificate2 Issue(string name, string usage, bool server)
{
    using var key = RSA.Create(2048);
    var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature |
        X509KeyUsageFlags.KeyEncipherment, true));
    request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(usage) }, true));
    if (server)
    {
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
    }
    using var leaf = request.Create(issuer, now.AddHours(-1), now.AddHours(1), RandomNumberGenerator.GetBytes(16));
    using var withKey = leaf.CopyWithPrivateKey(key);
    var pfx = withKey.Export(X509ContentType.Pkcs12);
    try { return X509CertificateLoader.LoadPkcs12(pfx, null); }
    finally { CryptographicOperations.ZeroMemory(pfx); }
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("NOD transport failed " + message);
}

static void Reject(Action action, string label)
{
    try { action(); }
    catch (ArgumentException) { return; }
    throw new InvalidOperationException("Expected input rejection for " + label);
}

static async Task MustFail(Func<Task<OperatorResponse>> action, string? expected = null)
{
    try { await action(); }
    catch (OperatorTransportException error) when (expected is null || error.Message.Contains(expected, StringComparison.Ordinal)) { return; }
    throw new InvalidOperationException("Expected a safe transport failure.");
}
