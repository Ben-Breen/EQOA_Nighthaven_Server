using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Nighthaven.Diagnostics;

namespace Nighthaven.World.Hosting;

internal static class NodConsole
{
    public const string Path = "/internal/operator/console";

    public static void Map(WebApplication app, OperatorAuthentication operators, bool webAuthnEnabled = false,
        bool nativeDutyEnabled = false)
    {
        var hasGmAuthority = operators.GmAuthority is not null;
        var enrollment = hasGmAuthority && webAuthnEnabled
            ? "<a class=\"action-link\" id=\"security-key\" href=\"/internal/operator/webauthn\" target=\"_blank\" rel=\"noopener noreferrer\">Verify security key</a>"
            : "";
        var page = hasGmAuthority
            ? Page.Replace("<!-- security-keys -->", enrollment, StringComparison.Ordinal)
                .Replace("<!-- native-duty -->", nativeDutyEnabled ? NativeDutyPanel : "", StringComparison.Ordinal)
            : StatusPage;
        MapAsset(Path, page, "text/html");
        MapAsset(Path + "/style.css", Style, "text/css");
        MapAsset(Path + "/commands.js", hasGmAuthority ? Script : StatusScript, "text/javascript");

        void MapAsset(string route, string content, string contentType)
        {
            app.MapGet(route, (HttpContext context) =>
            {
                if (!context.Request.IsHttps || context.Connection.LocalPort != operators.Port ||
                    operators.FindOperator(context.Connection.ClientCertificate) is null)
                {
                    return Results.NotFound();
                }

                context.Response.Headers.CacheControl = "no-store";
                context.Response.Headers.ContentSecurityPolicy =
                    "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
                context.Response.Headers.XContentTypeOptions = "nosniff";
                context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
                return Results.Content(content, contentType, System.Text.Encoding.UTF8);
            });
        }
    }

    private const string StatusPage = """
        <!doctype html>
        <html lang="en">
          <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>NOD Operator Console</title>
            <link rel="stylesheet" href="/internal/operator/console/style.css">
            <script src="/internal/operator/console/commands.js" defer></script>
          </head>
          <body>
            <main>
              <header><h1>NOD Operator Console</h1></header>
              <section aria-labelledby="status-title">
                <div class="section-title">
                  <h2 id="status-title">World status</h2>
                  <output id="state" class="state" data-status="starting">Checking status</output>
                </div>
                <dl>
                  <div><dt>World</dt><dd id="world">—</dd></div>
                  <div><dt>Operator</dt><dd id="operator">—</dd></div>
                </dl>
                <button id="refresh">Refresh status</button>
                <p id="message" role="status"></p>
                <p>GM duty requires a configured GM authority reader.</p>
              </section>
            </main>
          </body>
        </html>
        """;

    private const string StatusScript = """
        "use strict";
        const refresh = document.getElementById("refresh");
        const state = document.getElementById("state");
        const message = document.getElementById("message");
        async function refreshStatus() {
          if (refresh.disabled) return;
          refresh.disabled = true;
          try {
            const response = await fetch("/internal/operator/status", {
              cache: "no-store", credentials: "same-origin", redirect: "error", signal: AbortSignal.timeout(8000)
            });
            if (!response.ok) throw new Error("Status unavailable");
            const status = await response.json();
            document.getElementById("world").textContent = status.world_id;
            document.getElementById("operator").textContent = status.operator_id;
            const ready = status.status === "ready";
            state.textContent = ready ? "Ready" : "Not ready";
            state.dataset.status = ready ? "ready" : "not_ready";
            message.textContent = "Operator certificate accepted.";
          } catch {
            state.textContent = "Status unavailable";
            state.dataset.status = "unavailable";
            message.textContent = "Check the server and operator certificate.";
          } finally { refresh.disabled = false; }
        }
        refresh.addEventListener("click", refreshStatus);
        refreshStatus();
        """;

    private const string Page = """
        <!doctype html>
        <html lang="en">
          <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>NOD Command Console</title>
            <link rel="stylesheet" href="/internal/operator/console/style.css">
            <script src="/internal/operator/console/commands.js" defer></script>
          </head>
          <body>
            <main>
              <header>
                <h1>NOD Command Console</h1>
              </header>
              <section aria-labelledby="duty-title">
                <div class="section-title">
                  <h2 id="duty-title">GM duty</h2>
                  <output id="state" class="state" data-status="starting">Checking access</output>
                </div>
                <dl>
                  <div><dt>World</dt><dd id="world">—</dd></div>
                  <div><dt>Operator</dt><dd id="operator">—</dd></div>
                </dl>
                <div class="actions">
                  <!-- security-keys -->
                  <button id="enter" disabled>Enter duty</button>
                  <button id="leave" disabled>Leave duty</button>
                  <button id="refresh">Refresh status</button>
                </div>
                <p id="message" role="status"></p>
                <!-- native-duty -->
                <details>
                  <summary>Command help</summary>
                  <ul>
                    <li><strong>Enter duty</strong> opens a temporary duty session for this tab. Verify your security key first if requested.</li>
                    <li><strong>Leave duty</strong> ends this tab’s session. Use it before closing the tab.</li>
                    <li><strong>Refresh status</strong> checks your current authorization and duty session.</li>
                  </ul>
                </details>
              </section>
            </main>
          </body>
        </html>
        """;

    private const string NativeDutyPanel = """
        <div class="native-duty">
          <label for="duty-reference">In-game duty reference</label>
          <input id="duty-reference" maxlength="8" autocomplete="off" spellcheck="false">
          <button id="approve-native" disabled>Approve in-game duty</button>
        </div>
        """;

    private const string Style = """
        :root {
          color-scheme: dark;
          --ready: #5fffc2;
          --starting: #67e8ff;
          --not-ready: #ffe073;
          --unavailable: #ff829d;
          --quiet: #a4afc3;
          font-family: system-ui, sans-serif;
          color: #edf4ff;
          background: #0b111b;
        }
        * { box-sizing: border-box; }
        main { margin: clamp(2rem, 9vh, 6rem) auto; width: min(calc(100% - 2rem), 46rem); }
        header, .section-title { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 1rem; }
        header { margin-bottom: 1.4rem; }
        h1, h2 { margin: 0; }
        h1 { font-size: clamp(1.4rem, 5vw, 2rem); }
        h2 { font-size: 1.2rem; }
        section { padding: clamp(1rem, 5vw, 2rem); border: 1px solid #2b3a50; border-radius: .8rem; background: #111b2a; }
        .state { padding: .3rem .7rem; color: var(--quiet); background: #232d3c; border-radius: .35rem; font: 600 .85rem ui-monospace, monospace; }
        .state[data-status="ready"] { color: var(--ready); background: #123529; }
        .state[data-status="starting"] { color: var(--starting); background: #15313d; }
        .state[data-status="not_ready"] { color: var(--not-ready); background: #382f19; }
        .state[data-status="unavailable"] { color: var(--unavailable); background: #392637; }
        dl { display: flex; gap: clamp(1.5rem, 8vw, 4rem); flex-wrap: wrap; margin: 1.6rem 0; }
        dt { color: var(--quiet); font-size: .875rem; }
        dd { margin: .25rem 0 0; overflow-wrap: anywhere; }
        .actions { display: flex; gap: .6rem; flex-wrap: wrap; }
        button, .action-link { border: 1px solid #45637b; border-radius: .35rem; padding: .65rem .8rem; background: #17283b; color: inherit; font: inherit; cursor: pointer; }
        button:hover:not(:disabled), .action-link:hover { border-color: var(--starting); background: #20374a; }
        button:disabled { opacity: .55; cursor: default; }
        a { color: var(--starting); }
        .action-link { text-decoration: none; }
        a:focus-visible, button:focus-visible { outline: 2px solid var(--starting); outline-offset: 4px; }
        #message { min-height: 1.4rem; color: #c3cee1; margin-bottom: 0; }
        details { margin-top: 1rem; color: #c3cee1; }
        summary { cursor: pointer; }
        li { margin-top: .5rem; }
        .native-duty { margin-top: 1rem; display: flex; align-items: center; gap: .6rem; flex-wrap: wrap; }
        input { width: 9ch; padding: .55rem; color: inherit; background: #17283b; border: 1px solid #45637b; font: inherit; }
        """;

    private static readonly string Script = FormattableString.Invariant($$"""
        "use strict";

        const enter = document.getElementById("enter");
        const leave = document.getElementById("leave");
        const refresh = document.getElementById("refresh");
        const state = document.getElementById("state");
        const world = document.getElementById("world");
        const operator = document.getElementById("operator");
        const message = document.getElementById("message");
        const approval = document.getElementById("approve-native");
        const reference = document.getElementById("duty-reference");

        let active = false;
        let permitted = false;
        let token = null;
        let expiry = null;

        function updateControls() {
          enter.disabled = active || !permitted || token !== null;
          leave.disabled = active || token === null;
          refresh.disabled = active;
          if (approval) approval.disabled = active || !permitted;
        }

        function forgetSession() {
          token = null;
          clearTimeout(expiry);
          expiry = null;
        }

        function showState(label, status) {
          state.textContent = label;
          state.dataset.status = status;
        }

        function showDuty(onDuty) {
          showState(onDuty ? "On duty" : "Off duty", onDuty ? "ready" : "stopped");
        }

        async function execute(command, nativeReference = null) {
          if (active || (command === "duty_off" && token === null)) return;
          active = true;
          updateControls();
          message.textContent = "Contacting world…";
          try {
            const headers = { "Content-Type": "application/json", "X-Nighthaven-Operator-Action": "gm-command" };
            if (token !== null) headers["X-Nighthaven-Gm-Session"] = token;
            const response = await fetch("/internal/operator/gm/commands", {
              method: "POST", headers, body: JSON.stringify(nativeReference === null ? { command } :
                { command, reference: nativeReference }), cache: "no-store",
              credentials: "same-origin", redirect: "error", signal: AbortSignal.timeout(8000)
            });

            if (nativeReference !== null) {
              const result = await response.json();
              if (response.ok && result.on_duty === true) {
                reference.value = "";
                message.textContent = "In-game duty approved. Return to the game and check /gm status.";
              } else if (result.error === "passkey_required") {
                message.textContent = "Choose Verify security key, then try approving in-game duty again.";
              } else {
                message.textContent = "In-game duty approval failed. Check the reference and your authorization.";
              }
              return;
            }

            if (!response.ok) {
              permitted = false;
              showState("Status unavailable", "unavailable");
              switch (response.status) {
                case 401:
                case 403: {
                  forgetSession();
                  const problem = await response.json().catch(() => null);
                  if (problem?.error === "passkey_required" && document.getElementById("security-key")) {
                    permitted = true;
                    showState("Security key required", "not_ready");
                    message.textContent = "Choose Verify security key, then try Enter duty again.";
                    break;
                  }
                  showState("Access denied", "unavailable");
                  message.textContent = "GM duty is unavailable for this operator on this world.";
                  break;
                }
                case 409: {
                  const problem = await response.json().catch(() => null);
                  if (problem?.error === "invalid_duty_session") {
                    forgetSession();
                    message.textContent = "The duty session is no longer valid. Refresh status to continue.";
                  } else {
                    showState("Command in progress", "starting");
                    message.textContent = "Another command is in progress. Try again when it finishes.";
                  }
                  break;
                }
                default:
                  message.textContent = "The world could not complete the command. Refresh status to retry.";
              }
              return;
            }

            const data = await response.json();
            if (typeof data.on_duty !== "boolean" || typeof data.world_id !== "string" ||
                typeof data.operator_id !== "string") throw new Error("Invalid response");

            if (command === "duty_on") {
              if (!data.on_duty || typeof data.duty_token !== "string" || !/^[0-9A-F]{64}$/.test(data.duty_token) ||
                  !Number.isInteger(data.expires_in_seconds) || data.expires_in_seconds < 1 ||
                  data.expires_in_seconds > {{OperatorDutyLimits.MaximumLifetimeSeconds}}) throw new Error("Invalid duty session");
              forgetSession();
              token = data.duty_token;
              expiry = setTimeout(() => {
                forgetSession();
                showDuty(false);
                message.textContent = "The duty session expired.";
                updateControls();
              }, data.expires_in_seconds * 1000);
            }

            if (!data.on_duty) forgetSession();
            world.textContent = data.world_id;
            operator.textContent = data.operator_id;
            permitted = true;
            showDuty(data.on_duty && token !== null);
            message.textContent = command === "duty_on" ? "Duty started for this tab." :
              command === "duty_off" ? "Duty ended." : "Status refreshed.";
          } catch {
            permitted = false;
            showState("Status unavailable", "unavailable");
            message.textContent = "The world could not be reached or returned an unexpected response.";
          } finally {
            active = false;
            updateControls();
          }
        }

        enter.addEventListener("click", () => execute("duty_on"));
        leave.addEventListener("click", () => execute("duty_off"));
        refresh.addEventListener("click", () => execute("status"));
        if (approval && reference) approval.addEventListener("click", () => {
          const code = reference.value.trim().toUpperCase();
          if (/^[0-9A-F]{8}$/.test(code)) execute("approve_native_duty", code);
          else message.textContent = "Enter the eight-character reference shown in game.";
        });
        execute("status");
        """);
}
