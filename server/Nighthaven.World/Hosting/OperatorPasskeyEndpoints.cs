using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Nighthaven.Diagnostics;

namespace Nighthaven.World.Hosting;

internal static class OperatorPasskeyEndpoints
{
    private const string BasePath = "/internal/operator/webauthn";
    private const string ProofCookie = "__Secure-Nighthaven-GmProof";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    public static void Configure(WebApplicationBuilder builder, OperatorAuthentication operators, string logDirectory)
    {
        builder.Services.AddSingleton(new OperatorPasskeyData(Path.Combine(logDirectory, "operator-passkeys.json")));
        builder.Services.AddSingleton(new Ceremonies());
        builder.Services.AddIdentityCore<PasskeyOperator>().AddUserStore<OperatorPasskeyStore>();
        builder.Services.AddScoped<IPasskeyHandler<PasskeyOperator>, PasskeyHandler<PasskeyOperator>>();
        builder.Services.Configure<IdentityPasskeyOptions>(options =>
        {
            options.ServerDomain = "localhost";
            options.UserVerificationRequirement = "required";
            options.ResidentKeyRequirement = "preferred";
            options.AttestationConveyancePreference = "none";
            options.AuthenticatorTimeout = Lifetime;
            options.ValidateOrigin = context => ValueTask.FromResult(context.Origin == Origin(operators) &&
                !context.CrossOrigin && context.TopOrigin is null);
        });
    }

    public static void Map(WebApplication app, OperatorAuthentication operators)
    {
        app.MapGet(BasePath, (HttpContext context) => Page(context, operators, Html, "text/html; charset=utf-8"));
        app.MapGet(BasePath + "/client.js", (HttpContext context) => Page(context, operators, Script, "text/javascript; charset=utf-8"));
        app.MapPost(BasePath + "/{action:regex(^(register|verify)$)}/{phase:regex(^(begin|finish)$)}",
            async (HttpContext context, string action, string phase, IPasskeyHandler<PasskeyOperator> handler,
                Ceremonies ceremonies, OperatorPasskeyData data) =>
            {
                if (!TryActor(context, operators, out var actor, out var owner))
                {
                    return Results.NotFound();
                }
                var origin = context.Request.Headers.Origin;
                var header = context.Request.Headers["X-Nighthaven-Operator-Action"];
                if (origin.Count != 1 || origin[0] != Origin(operators) || header.Count != 1 || header[0] != "webauthn")
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                context.Response.Headers.CacheControl = "no-store";
                var user = new PasskeyOperator(owner);
                var registration = action == "register";
                var operation = (owner, registration);
                if (phase == "begin")
                {
                    if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
                    {
                        return Results.BadRequest();
                    }
                    if (registration)
                    {
                        if (data.List(owner).Length != 0)
                        {
                            return Results.Conflict();
                        }
                        var options = await handler.MakeCreationOptionsAsync(new PasskeyUserEntity
                        {
                            Id = user.Id, Name = actor.Id, DisplayName = actor.Id
                        }, context);
                        if (options.AttestationState is null)
                        {
                            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                        }
                        ceremonies.Set(operation, options.AttestationState);
                        return Results.Content(options.CreationOptionsJson, "application/json");
                    }
                    if (data.List(owner).Length == 0)
                    {
                        return Results.Conflict();
                    }
                    var assertion = await handler.MakeRequestOptionsAsync(user, context);
                    if (assertion.AssertionState is null)
                    {
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                    }
                    ceremonies.Set(operation, assertion.AssertionState);
                    return Results.Content(assertion.RequestOptionsJson, "application/json");
                }

                var state = ceremonies.Take(operation);
                if (state is null || !context.Request.HasJsonContentType() ||
                    context.Request.ContentLength is not (> 0 and <= 32768))
                {
                    return Results.BadRequest();
                }
                if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } maximum)
                {
                    maximum.MaxRequestBodySize = 32768;
                }

                try
                {
                    using var reader = new StreamReader(context.Request.Body);
                    var credential = await reader.ReadToEndAsync(context.RequestAborted);
                    if (registration)
                    {
                        var result = await handler.PerformAttestationAsync(new PasskeyAttestationContext
                        {
                            HttpContext = context, CredentialJson = credential, AttestationState = state
                        });
                        return result.Succeeded && result.UserEntity?.Id == owner && result.Passkey is { } passkey &&
                            data.Save(owner, passkey, registration: true) ? Results.NoContent() : Results.BadRequest();
                    }

                    var verified = await handler.PerformAssertionAsync(new PasskeyAssertionContext
                    {
                        HttpContext = context, CredentialJson = credential, AssertionState = state
                    });
                    if (!verified.Succeeded || verified.User?.Id != owner || verified.Passkey is not { } validated ||
                        !data.Save(owner, validated, registration: false))
                    {
                        return Results.BadRequest();
                    }

                    var proof = ceremonies.IssueProof(owner);
                    context.Response.Cookies.Append(ProofCookie, proof, new CookieOptions
                    {
                        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, MaxAge = Lifetime, Path = OperatorApiPaths.GmCommands
                    });
                    return Results.NoContent();
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException)
                {
                    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                }
            });
    }

    public static bool TryConsumeProof(HttpContext context)
    {
        if (context.Connection.ClientCertificate is not { } certificate || context.Request.Host.Host != "localhost" ||
            !context.Request.Cookies.TryGetValue(ProofCookie, out var proof) || proof.Length != 64 ||
            !proof.All(char.IsAsciiHexDigitUpper))
        {
            return false;
        }
        return context.RequestServices.GetRequiredService<Ceremonies>().ConsumeProof(certificate.GetCertHashString(HashAlgorithmName.SHA256), proof);
    }

    internal static (bool Registered, bool ProofIssued) DescribeStatus(HttpContext context, string owner) =>
        (context.RequestServices.GetRequiredService<OperatorPasskeyData>().IsRegistered(owner),
            context.RequestServices.GetRequiredService<Ceremonies>().HasFreshProof(owner));

    private static string Origin(OperatorAuthentication operators) => operators.Port == 443 ? "https://localhost" : $"https://localhost:{operators.Port}";

    private static bool TryActor(HttpContext context, OperatorAuthentication operators, out OperatorIdentity actor, out string owner)
    {
        if (context.Request.IsHttps && context.Connection.LocalPort == operators.Port &&
            context.Request.Host.Host == "localhost" && context.Request.Host.Port.GetValueOrDefault(443) == operators.Port &&
            context.Connection.ClientCertificate is { } certificate && operators.FindOperator(certificate) is { } authenticated)
        {
            actor = authenticated;
            owner = certificate.GetCertHashString(HashAlgorithmName.SHA256);
            return true;
        }
        actor = null!;
        owner = "";
        return false;
    }

    private static IResult Page(HttpContext context, OperatorAuthentication operators, string content, string type)
    {
        if (!TryActor(context, operators, out _, out _))
        {
            return Results.NotFound();
        }
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.Content(content, type);
    }

    private sealed class Ceremonies
    {
        private readonly object gate = new();
        private readonly Dictionary<(string, bool), Entry> states = [];
        private readonly Dictionary<string, Entry> proofs = [];

        // Each key belongs to one configured certificate. Beginning replaces older state for that ceremony.
        public void Set((string, bool) owner, string state)
        {
            lock (gate) { states[owner] = new Entry(state, TimeProvider.System.GetTimestamp()); }
        }

        public string? Take((string, bool) owner)
        {
            lock (gate) { return states.Remove(owner, out var entry) && Fresh(entry) ? entry.Value : null; }
        }

        public string IssueProof(string owner)
        {
            var proof = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            lock (gate) { proofs[owner] = new Entry(proof, TimeProvider.System.GetTimestamp()); }
            return proof;
        }

        public bool ConsumeProof(string owner, string proof)
        {
            lock (gate)
            {
                if (!proofs.TryGetValue(owner, out var entry) || !Fresh(entry) ||
                    !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(entry.Value), Convert.FromHexString(proof)))
                {
                    return false;
                }
                return proofs.Remove(owner);
            }
        }

        public bool HasFreshProof(string owner)
        {
            lock (gate) { return proofs.TryGetValue(owner, out var entry) && Fresh(entry); }
        }

        private static bool Fresh(Entry entry) => TimeProvider.System.GetElapsedTime(entry.Created) < Lifetime;
        private sealed record Entry(string Value, long Created);
    }

    private const string Html = """
        <!doctype html><html lang="en"><meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Nighthaven operator security keys</title>
        <main><h1>Operator security keys</h1><p>Enroll a passkey or verify an enrolled key before going on GM duty.</p>
        <button type="button" data-action="register">Enroll passkey</button>
        <button type="button" data-action="verify">Verify passkey</button>
        <p id="status" role="status"></p><a href="/internal/operator/console">Command console</a></main>
        <script src="/internal/operator/webauthn/client.js" defer></script></html>
        """;

    private const string Script = """
        const status = document.getElementById('status');
        const headers = {'X-Nighthaven-Operator-Action': 'webauthn', 'Content-Type': 'application/json'};
        const buttons = Array.from(document.querySelectorAll('[data-action]'));
        for (const button of buttons) button.addEventListener('click', async () => {
            for (const control of buttons) control.disabled = true;
            status.textContent = 'Waiting for your authenticator.';
            const action = button.dataset.action;
            const register = action === 'register';
            const base = '/internal/operator/webauthn/' + action;
            try {
                const response = await fetch(base + '/begin', {method:'POST', headers});
                if (!response.ok) throw new Error();
                const options = await response.json();
                const key = register
                    ? await navigator.credentials.create({publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options)})
                    : await navigator.credentials.get({publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options)});
                if (!key) throw new Error();
                const complete = await fetch(base + '/finish', {method:'POST', headers, body:JSON.stringify(key.toJSON())});
                if (!complete.ok) throw new Error();
                status.textContent = register ? 'Passkey enrolled.' : 'Passkey verified. Duty On is available for two minutes.';
            } catch {
                status.textContent = 'The passkey operation did not finish. Check your key, browser support and enrollment, then retry.';
            } finally {
                for (const control of buttons) control.disabled = false;
            }
        });
        """;
}
