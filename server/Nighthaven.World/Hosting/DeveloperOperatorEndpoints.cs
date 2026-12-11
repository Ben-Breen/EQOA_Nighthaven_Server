using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using MySqlConnector;
using Nighthaven.Accounts;
using Nighthaven.Diagnostics;
using Nighthaven.World.Configuration;
using Nighthaven.World.Discovery;

namespace Nighthaven.World.Hosting;

internal static class DeveloperOperatorEndpoints
{
    private static readonly Assembly Application = typeof(WorldHost).Assembly;
    private static readonly string ApplicationVersion = Application.GetName().Version?.ToString() ?? "unknown";
    private static readonly string BuildId = Application.ManifestModule.ModuleVersionId.ToString("D");
    private static readonly string? GitCommit = ReadGitCommit();

    internal static void Map(WebApplication app, WorldConfiguration world, DevelopmentReadiness readiness,
        DiagnosticSession diagnostics, OperatorAuthentication operators, NativeSlashCommands? native)
    {
        if (operators.DeveloperConsole is not { } options || world.WorldId != "grease_monkey" || world.Profile != "testing") return;

        var startedAt = DateTimeOffset.UtcNow.AddMilliseconds(-diagnostics.ElapsedMilliseconds);
        var rate = PartitionedRateLimiter.Create<string, string>(fingerprint => RateLimitPartition.GetFixedWindowLimiter(fingerprint,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromSeconds(10), QueueLimit = 0 }));
        var parallel = new SemaphoreSlim(4);
        app.Lifetime.ApplicationStopped.Register(rate.Dispose);

        app.MapGet(OperatorApiPaths.DeveloperStatus, (Func<HttpContext, Task<IResult>>)(context => HandleAsync(context, catalog: false)));
        if (options.ApiDiscovery)
        {
            app.MapGet(OperatorApiPaths.Catalog, (Func<HttpContext, Task<IResult>>)(context => HandleAsync(context, catalog: true)));
        }

        async Task<IResult> HandleAsync(HttpContext context, bool catalog)
        {
            var certificate = context.Connection.ClientCertificate;
            if (!context.Request.IsHttps || context.Connection.LocalPort != operators.Port ||
                certificate is null || operators.FindOperator(certificate) is not { Developer: true } actor)
            {
                return Results.NotFound();
            }

            var requestId = Guid.NewGuid();
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["X-Nighthaven-Request-Id"] = requestId.ToString("D");
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            if (!ValidRequest(context.Request, operators.Port))
            {
                return Error(StatusCodes.Status400BadRequest, "invalid_developer_request", requestId);
            }
            if (context.Request.Headers.TryGetValue("X-Nighthaven-Expected-World", out var expectedWorld) &&
                (expectedWorld.Count != 1 || !string.Equals(expectedWorld[0], world.WorldId, StringComparison.Ordinal)))
            {
                return Error(StatusCodes.Status400BadRequest, "unexpected_world", requestId);
            }

            var owner = certificate.GetCertHashString(HashAlgorithmName.SHA256);
            using var permit = rate.AttemptAcquire(owner);
            if (!permit.IsAcquired || !parallel.Wait(0))
            {
                return Error(StatusCodes.Status429TooManyRequests, "developer_request_rate_limited", requestId);
            }

            try
            {
                var gm = await InspectAuthorization(operators.GmAuthority, actor.AccountReference, world.WorldId, context.RequestAborted);
                if (catalog)
                {
                    var operations = new List<Operation> { Catalog, DeveloperStatus, WorldStatus };
                    if (options.Diagnostics) operations.Add(Diagnostics);
                    if (gm.Authorization is not null) operations.Add(GmStatus);
                    if (gm.DutyEligible)
                    {
                        operations.AddRange([DutyStatus, DutyOn, DutyOff]);
                        if (native?.MayApprove(gm.Authorization) == true) operations.Add(NativeDutyApproval);
                    }
                    return Results.Json(new { schema_version = 1, request_id = requestId, world_id = world.WorldId, operations },
                        DiagnosticEvent.Json);
                }

                var passkey = operators.WebAuthnEnabled ? OperatorPasskeyEndpoints.DescribeStatus(context, owner) : default;
                var worldReady = app.Lifetime.ApplicationStarted.IsCancellationRequested && readiness.Current.IsReady &&
                    !app.Lifetime.ApplicationStopping.IsCancellationRequested;
                return Results.Json(new
                {
                    schema_version = 1,
                    request_id = requestId,
                    world_id = world.WorldId,
                    instance_id = diagnostics.InstanceId,
                    instance_name = world.AdvertisedName,
                    application_version = ApplicationVersion,
                    build_id = BuildId,
                    git_commit = GitCommit,
                    started_at_utc = startedAt,
                    uptime_seconds = diagnostics.ElapsedMilliseconds / 1000,
                    api_status = "available",
                    world_status = worldReady ? "ready" : "not_ready",
                    operational_capabilities = Capabilities(options, operators, gm, native),
                    @operator = new
                    {
                        id = actor.Id,
                        authentication = "mutual_tls",
                        certificate_status = "pinned",
                        certificate_expires_at_utc = certificate.NotAfter.ToUniversalTime(),
                        account_association = actor.AccountReference is null ? "unlinked" : "linked",
                        account_ref = actor.AccountReference is null ? null : Convert.ToHexString(actor.AccountReference),
                        passkey_required = operators.WebAuthnEnabled,
                        passkey_registered = passkey.Registered,
                        passkey_verification = !operators.WebAuthnEnabled ? "not_required" : passkey.ProofIssued ? "proof_issued" : "required"
                    },
                    gm = new
                    {
                        gm.Status,
                        gm.DenialReason,
                        role = gm.Authorization?.Role,
                        capabilities = gm.Authorization?.Capabilities ?? [],
                        authorization_version = gm.Authorization?.Version,
                        gm.DutyEligible
                    }
                }, DiagnosticEvent.Json);
            }
            finally
            {
                parallel.Release();
            }
        }
    }

    private static bool ValidRequest(HttpRequest request, int port)
    {
        if ((request.Host.Port ?? 443) != port ||
            !(request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || request.Host.Host == "127.0.0.1") ||
            request.QueryString.HasValue || request.ContentLength is > 0 || request.Headers.ContainsKey("Transfer-Encoding"))
        {
            return false;
        }
        var origin = request.Headers.Origin;
        return origin.Count == 0 || (origin.Count == 1 &&
            string.Equals(origin[0], $"https://{request.Host.Value}", StringComparison.OrdinalIgnoreCase));
    }

    private static IResult Error(int code, string reason, Guid requestId) =>
        Results.Json(new { error = reason, request_id = requestId }, statusCode: code);

    private static async Task<GmInspection> InspectAuthorization(GmAuthorizationRepository? authority,
        byte[]? account, string world, CancellationToken stopping)
    {
        if (account is null) return new("unlinked", "account_not_associated");
        if (authority is null) return new("unavailable", "gm_authority_disabled");
        try
        {
            var active = await authority.ReadActiveAsync(account, world, stopping);
            if (active is null) return new("denied", "no_active_world_grant");
            var canDuty = active.Capabilities.Contains("gm.duty", StringComparer.Ordinal);
            return new("verified", canDuty ? null : "missing_duty_capability", active, canDuty);
        }
        catch (Exception error) when (error is MySqlException or InvalidOperationException or IOException or TimeoutException or AuthenticationException)
        {
            return new("unavailable", "gm_authority_unavailable");
        }
    }

    private static IEnumerable<string> Capabilities(OperatorDeveloperSettings options, OperatorAuthentication operators,
        GmInspection gm, NativeSlashCommands? native)
    {
        yield return "developer_status";
        yield return "world_status";
        if (options.ApiDiscovery) yield return "api_discovery";
        if (options.Diagnostics) yield return "diagnostics";
        if (operators.WebAuthnEnabled) yield return "passkey";
        if (gm.Authorization is not null) yield return "gm_authorization";
        if (gm.DutyEligible) yield return "gm_duty";
        if (native?.MayApprove(gm.Authorization) == true) yield return "native_duty_approval";
    }

    private static string? ReadGitCommit()
    {
        const string key = "SourceRevisionId";
        var id = Application.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(item => item.Key == key)?.Value;
        if (id is null && Application.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is { } informational)
        {
            var separator = informational.LastIndexOf('+');
            if (separator >= 0) id = informational[(separator + 1)..];
        }
        return id is { Length: >= 7 and <= 64 } && id.All(Uri.IsHexDigit) ? id : null;
    }

    private const string Pin = "Pinned client certificate";
    private const string Developer = Pin + " with developer access";
    private const string WorldGrant = Pin + ", associated account, and live GM grant for this world";
    private const string Duty = WorldGrant + " with gm.duty";
    private const string ReadThrottle = "20 requests per 10 seconds per certificate and four overlapping developer requests";
    private const string DutyThrottle = "20 requests per 10 seconds per certificate, one in flight per certificate, and eight overlapping GM requests";

    private static readonly Operation Catalog = Read("catalog", OperatorApiPaths.Catalog, "List operations available to this operator.", Developer,
        [200, 400, 404, 429], rateLimit: ReadThrottle, responseBody: Schema(
            ("schema_version", "integer"), ("request_id", "string"), ("world_id", "string"), ("operations", "array")));
    private static readonly Operation DeveloperStatus = Read("developer_status", OperatorApiPaths.DeveloperStatus,
        "Inspect the world instance, API readiness, certificate, account association and live GM authorization.", Developer,
        [200, 400, 404, 429], rateLimit: ReadThrottle, responseBody: Schema(
            ("schema_version", "integer"), ("request_id", "string"), ("world_id", "string"), ("instance_id", "string"),
            ("instance_name", "string"), ("application_version", "string"), ("build_id", "string"), ("started_at_utc", "string"),
            ("uptime_seconds", "integer"), ("api_status", "string"), ("world_status", "string"),
            ("operational_capabilities", "array"), ("operator", "object"), ("gm", "object")));
    private static readonly Operation WorldStatus = Read("world_status", OperatorApiPaths.WorldStatus,
        "Read world and dependency readiness.", Pin, [200, 404], responseBody: Schema(
            ("schema_version", "integer"), ("world_id", "string"), ("operator_id", "string"), ("status", "string"), ("process_id", "integer")));
    private static readonly Operation Diagnostics = Read("diagnostics", OperatorApiPaths.Diagnostics,
        "Read recent diagnostic events and process statistics.", Pin, [200, 400, 404],
        [new("after", "query", "integer", false, 0, long.MaxValue, "Show events after this sequence."),
            new("limit", "query", "integer", false, 1, DiagnosticSession.HistoryCapacity, "Maximum event count. Default 50.")],
        responseBody: Schema(("schema_version", "integer"), ("world_id", "string"), ("process_id", "integer"), ("instance_id", "string"),
            ("uptime_ms", "integer"), ("working_set_bytes", "integer"), ("cpu_time_ms", "number"),
            ("dropped_deliveries", "integer"), ("failed_sinks", "integer"), ("events", "array")));
    private static readonly Operation GmStatus = Read("gm_status", OperatorApiPaths.GmAuthorization,
        "Inspect the active GM grant on this world.", WorldGrant, [200, 403, 404, 503], responseBody: Schema(
            ("schema_version", "integer"), ("operator_id", "string"), ("world_id", "string"), ("role", "string"),
            ("authorization_version", "integer"), ("capabilities", "array")));
    private static readonly Operation DutyStatus = Command("duty_status", "status",
        "Check the current duty session. Audits the check and refreshes inactivity for a current session.", sideEffects: false);
    private static readonly Operation DutyOn = Command("duty_on", "duty_on", "Start duty after passkey verification when required.",
        sideEffects: true);
    private static readonly Operation DutyOff = Command("duty_off", "duty_off", "End the current duty session for this certificate.",
        sideEffects: true);
    private static readonly Operation NativeDutyApproval = Command("approve_native_duty", "approve_native_duty",
        "Approve an in-game duty request for this same account after passkey verification when required.", sideEffects: true);

    private static Operation Read(string id, string path, string description, string authorization, int[] codes,
        Parameter[]? parameters = null, string? rateLimit = null, object? responseBody = null) =>
        new(id, "GET", path, description, null, false, true, authorization, parameters ?? [], null, null, codes,
            "No duty session required", "None", rateLimit, null, responseBody);

    private static object Schema(params (string Name, string Type)[] fields) => new
    {
        type = "object",
        properties = fields.ToDictionary(field => field.Name, field => new { type = field.Type }, StringComparer.Ordinal)
    };

    private static Operation Command(string id, string command, string description, bool sideEffects)
    {
        var native = command == "approve_native_duty";
        var properties = new Dictionary<string, object> { ["command"] = new { type = "string", @const = command } };
        if (native) properties["reference"] = new { type = "string", pattern = "^[0-9A-F]{8}$" };
        return new(id, "POST", OperatorApiPaths.GmCommands, description, "gm.duty", sideEffects, !sideEffects, Duty,
            [new("X-Nighthaven-Operator-Action", "header", "string", true, null, null, "Set to gm-command."),
             new("X-Nighthaven-Gm-Session", "header", "managed", command == "duty_off", null, null, "Managed in memory by an authorized client.")],
            native ? new { command, reference = "ABCD1234" } : new { command },
            new { type = "object", required = native ? new[] { "command", "reference" } : ["command"], properties, additionalProperties = false },
            [200, 400, 403, 404, 409, 429, 503], command == "duty_off" ? "Live duty session required" : "No duty session required",
            "Mandatory for a command decision", DutyThrottle, native ? "Enabled for this Grease-Monkey rehearsal" : null,
            Schema(("operator_id", "string"), ("world_id", "string"), ("authorization_version", "integer"),
                ("on_duty", "boolean"), ("request_id", "string"), ("remaining_seconds", "integer")));
    }

    private sealed record Operation(string Id, string Method, string Path, string Description, string? RequiredCapability,
        bool SideEffects, bool ReplaySafe, string Authorization, Parameter[] Parameters, object? ExampleBody, object? RequestBody,
        int[] ExpectedStatusCodes, string SessionRequirements, string Audit, string? RateLimit, string? WorldRestrictions, object? ResponseBody);

    private sealed record Parameter(string Name, string Location, string Type, bool Required, long? Minimum, long? Maximum, string Description);

    private sealed record GmInspection(string Status, string? DenialReason, GmAuthorization? Authorization = null, bool DutyEligible = false);
}
