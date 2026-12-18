using System.Collections.Concurrent;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using MySqlConnector;
using Nighthaven.Accounts;
using Nighthaven.Diagnostics;
using Nighthaven.World.Discovery;

namespace Nighthaven.World.Hosting;

internal static class GmCommandEndpoints
{
    internal const string CommandPath = OperatorApiPaths.GmCommands;
    private const int MaxBodyBytes = 512;
    private const string ActionHeader = "X-Nighthaven-Operator-Action";
    private const string SessionHeader = "X-Nighthaven-Gm-Session";

    public static void Map(WebApplication app, OperatorAuthentication operators, string worldId, GmDutyCommands commands,
        NativeSlashCommands? native, Func<HttpContext, bool>? consumeDutyProof = null)
    {
        if (operators.GmAuthority is not { } authority) return;

        var parallel = new SemaphoreSlim(8);
        var inFlight = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        var rate = PartitionedRateLimiter.Create<string, string>(fingerprint => RateLimitPartition.GetFixedWindowLimiter(fingerprint,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromSeconds(10), QueueLimit = 0 }));
        app.Lifetime.ApplicationStopped.Register(rate.Dispose);

        app.MapPost(CommandPath, async (HttpContext context) =>
        {
            var certificate = context.Connection.ClientCertificate;
            if (!context.Request.IsHttps || context.Connection.LocalPort != operators.Port ||
                operators.FindOperator(certificate) is not { } actor || certificate is null)
            {
                return Results.NotFound();
            }
            context.Response.Headers.CacheControl = "no-store";

            if (context.Request.Headers.TryGetValue(OperatorApiPaths.ExpectedWorldHeader, out var expectedWorld) &&
                (expectedWorld.Count != 1 || !string.Equals(expectedWorld[0], worldId, StringComparison.Ordinal)))
            {
                return Results.BadRequest(new { error = "unexpected_world" });
            }
            if (!IsSameOrigin(context.Request, operators.Port) || !HasActionHeader(context.Request) ||
                !TryReadSession(context.Request, out var session))
            {
                return Results.BadRequest(new { error = "invalid_command_request" });
            }

            var fingerprint = certificate.GetCertHashString(HashAlgorithmName.SHA256);
            using var permit = rate.AttemptAcquire(fingerprint);
            if (!permit.IsAcquired || !parallel.Wait(0))
            {
                return Results.Json(new { error = "command_rate_limited" }, statusCode: 429);
            }

            if (!inFlight.TryAdd(fingerprint, 0))
            {
                parallel.Release();
                return Results.Json(new { error = "command_in_progress" }, statusCode: 409);
            }

            try
            {
                var command = await ReadCommandAsync(context);
                if (command is null) return Results.BadRequest(new { error = "invalid_command_request" });
                if (command.Reference is not null && native?.GmEnabled != true)
                    return Results.BadRequest(new { error = "invalid_command_request" });

                GmAuthorization? active = null;
                string? failure = null;
                if (actor.AccountReference is { } accountId)
                {
                    try
                    {
                        active = await authority.ReadActiveAsync(accountId, worldId, context.RequestAborted);
                    }
                    catch (Exception error) when (error is MySqlException or InvalidOperationException or IOException
                        or TimeoutException or AuthenticationException)
                    {
                        failure = AuthorityFailure(error);
                    }
                }

                var version = active?.Capabilities.Contains("gm.duty", StringComparer.Ordinal) == true ? active.Version : (ulong?)null;
                var reason = failure ?? (actor.AccountReference is null ? "account_not_associated" :
                    active is null ? "no_active_world_grant" : version is null ? "missing_duty_capability" : null);
                Func<bool>? proof = consumeDutyProof is null ? null : () => consumeDutyProof(context);
                if (command.Reference is { } reference)
                {
                    version = native!.MayApprove(active) ? version : null;
                    var approved = commands.ApproveNative(actor.Id, fingerprint,
                        Convert.ToHexString(actor.AccountReference ?? []), reference, version, failure is not null, proof);
                    return Render(approved, actor.Id, worldId, version, commands.LifetimeSeconds, reason);
                }
                var result = commands.Execute(actor.Id, fingerprint, command.Name, session, version, failure is not null, proof);
                return Render(result, actor.Id, worldId, version, commands.LifetimeSeconds, reason);
            }
            finally
            {
                inFlight.TryRemove(fingerprint, out _);
                parallel.Release();
            }
        });
    }

    // Only return fixed categories to a pinned operator. Provider messages can contain connection details.
    internal static string AuthorityFailure(Exception error)
    {
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is AuthenticationException) return "authority_tls_failed";
            if (cause is AccountDatabaseIdentityException) return "authority_identity_mismatch";
        }
        return "authority_unavailable";
    }

    private static IResult Render(GmCommandResult result, string operatorId, string worldId, ulong? version,
        int lifetimeSeconds, string? authorityReason)
    {
        var reason = result.SessionExpired ? "duty_session_expired" :
            result.Outcome is "authority_unavailable" or "denied" ? authorityReason : null;
        if (result.Status != 200)
        {
            return Results.Json(new { error = result.Outcome, reason, request_id = result.RequestId }, statusCode: result.Status);
        }
        return result.DutyToken is { } token
            ? Results.Json(new { operator_id = operatorId, world_id = worldId, authorization_version = version,
                on_duty = result.OnDuty, request_id = result.RequestId, duty_token = token, expires_in_seconds = lifetimeSeconds,
                remaining_seconds = result.RemainingSeconds })
            : Results.Json(new { operator_id = operatorId, world_id = worldId, authorization_version = version,
                on_duty = result.OnDuty, request_id = result.RequestId, remaining_seconds = result.RemainingSeconds, reason });
    }

    private static bool IsSameOrigin(HttpRequest request, int port)
    {
        var host = request.Host;
        if ((host.Port ?? 443) != port || !(host.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                                          host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))) return false;
        var origin = request.Headers.Origin;
        return origin.Count == 0 || (origin.Count == 1 &&
            string.Equals(origin[0], $"https://{host.Value}", StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasActionHeader(HttpRequest request) =>
        request.Headers.TryGetValue(ActionHeader, out var action) && action.Count == 1 && action[0] == "gm-command";

    private static bool TryReadSession(HttpRequest request, out string? session)
    {
        session = null;
        if (!request.Headers.TryGetValue(SessionHeader, out var token)) return true;
        if (token.Count != 1 || token[0] is not { Length: 64 } hex || !hex.All(char.IsAsciiHexDigitUpper)) return false;
        session = hex;
        return true;
    }

    private static async Task<CommandRequest?> ReadCommandAsync(HttpContext context)
    {
        var request = context.Request;
        if (!request.HasJsonContentType() || request.ContentLength is not (>= 1 and <= MaxBodyBytes) ||
            request.Headers.ContainsKey("Transfer-Encoding")) return null;
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxBodyBytes;
        }

        var bytes = new byte[(int)request.ContentLength.Value];
        try
        {
            await request.Body.ReadExactlyAsync(bytes, context.RequestAborted);
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            var properties = json.RootElement.EnumerateObject();
            if (!properties.MoveNext() || !properties.Current.NameEquals("command") ||
                properties.Current.Value.ValueKind != JsonValueKind.String) return null;
            var command = properties.Current.Value.GetString();
            if (command is "status" or "duty_on" or "duty_off")
                return properties.MoveNext() ? null : new(command);
            if (command != "approve_native_duty" || !properties.MoveNext() || !properties.Current.NameEquals("reference") ||
                properties.Current.Value.ValueKind != JsonValueKind.String ||
                properties.Current.Value.GetString() is not { Length: 8 } reference ||
                !reference.All(char.IsAsciiHexDigitUpper) || properties.MoveNext()) return null;
            return new(command, reference);
        }
        catch (Exception error) when (error is JsonException or IOException or BadHttpRequestException)
        {
            return null;
        }
    }

    private sealed record CommandRequest(string Name, string? Reference = null);
}
