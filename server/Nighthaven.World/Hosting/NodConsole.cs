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
                .Replace("<!-- terminal -->", NodBrowserTerminal.Markup, StringComparison.Ordinal)
            : StatusPage;
        MapAsset(Path, page, "text/html");
        MapAsset(Path + "/style.css", hasGmAuthority ? Style + "\n" + NodBrowserTerminal.Styles : Style, "text/css");
        var script = string.Join("\n", "\"use strict\";", "(() => {", NodConsoleApi.Script,
            hasGmAuthority ? NodBrowserTerminal.Script : "", hasGmAuthority ? Script : StatusScript, "})();");
        MapAsset(Path + "/commands.js", script, "text/javascript");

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
        const refresh = document.getElementById("refresh");
        const state = document.getElementById("state");
        const message = document.getElementById("message");
        async function refreshStatus() {
          if (refresh.disabled) return;
          refresh.disabled = true;
          try {
            const { data: status } = await request("world_status");
            document.getElementById("world").textContent = status.world_id;
            document.getElementById("operator").textContent = status.operator_id;
            const ready = status.status === "ready";
            state.textContent = ready ? "Ready" : "Not ready";
            state.dataset.status = ready ? "ready" : "not_ready";
            message.textContent = "Operator certificate accepted.";
          } catch (error) {
            const failure = error instanceof OperatorError ? error : new OperatorError("malformed");
            state.textContent = failure.label;
            state.dataset.status = "unavailable";
            message.textContent = failure.message;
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
            <main class="console">
              <header>
                <div><small>NIGHTHAVEN · NOD</small><h1>GM Command Console</h1></div>
                <nav aria-label="Console sections">
                  <a href="#duty">GM duty</a><a href="#terminal" id="terminal-link">Terminal</a><a href="#help" id="help-link">Help</a>
                </nav>
              </header>
              <section id="duty" aria-labelledby="duty-title">
                <div class="section-title">
                  <h2 id="duty-title">GM duty</h2>
                  <output id="state" class="state" aria-label="Browser duty" data-status="starting">Checking access</output>
                </div>
                <dl>
                  <div><dt>World</dt><dd id="world">—</dd></div>
                  <div><dt>Operator</dt><dd id="operator">—</dd></div>
                  <div><dt>GM authorization</dt><dd id="authorization">Checking</dd></div>
                  <div><dt>Duty remaining</dt><dd id="remaining">—</dd></div>
                  <div class="wide"><dt>Connection and dependencies</dt><dd id="connection">Checking operator HTTPS…</dd></div>
                </dl>
                <div class="actions">
                  <!-- security-keys -->
                  <button id="enter" disabled>Enter duty</button>
                  <button id="leave" disabled>Leave duty</button>
                  <button id="refresh">Refresh status</button>
                </div>
                <p id="message" role="status"></p>
                <!-- native-duty -->
                <details id="help">
                  <summary>Command help</summary>
                  <ul>
                    <li><strong>Enter duty</strong> opens a temporary duty session for this tab. Verify your security key first if requested.</li>
                    <li><strong>Leave duty</strong> ends this tab’s session. Use it before closing the tab.</li>
                    <li><strong>Refresh status</strong> checks your current authorization and duty session.</li>
                    <li><strong>Terminal</strong> accepts <code>help</code> and <code>gm status</code>. Verify the world before confirming changes.</li>
                  </ul>
                </details>
              </section>
              <!-- terminal -->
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
        const byId = id => document.getElementById(id);
        const enter = byId("enter");
        const leave = byId("leave");
        const refresh = byId("refresh");
        const approval = byId("approve-native");
        const reference = byId("duty-reference");
        const state = byId("state");
        const message = byId("message");
        const authorization = byId("authorization");
        const connection = byId("connection");
        const remaining = byId("remaining");
        const maximum = {{OperatorDutyLimits.MaximumLifetimeSeconds}};
        let active = false;
        let permitted = false;
        let token = null;
        let deadline = 0;
        let timer;
        let pageVersion = 0;

        function updateControls() {
          enter.disabled = active || !permitted || token !== null;
          leave.disabled = active || token === null;
          refresh.disabled = byId("terminal-run").disabled = active;
          if (approval) approval.disabled = active || !permitted;
        }

        function showState(label, status) {
          state.textContent = label;
          state.dataset.status = status;
        }

        function report(text, kind = "result") {
          message.textContent = text;
          message.dataset.kind = kind;
          return { text, kind };
        }

        function forgetSession() {
          token = null;
          clearInterval(timer);
          remaining.textContent = "—";
        }

        function countdown() {
          if (!token) return;
          const seconds = Math.ceil((deadline - Date.now()) / 1000);
          if (seconds <= 0) {
            // An in-flight status request can refresh the server's inactivity window.
            if (active) return;
            forgetSession();
            showState("Duty session expired", "not_ready");
            report("Duty session expired. Enter duty again to continue.", "error");
            updateControls();
            return;
          }
          remaining.textContent = Math.floor(seconds / 60) + "m " + String(seconds % 60).padStart(2, "0") + "s";
        }

        function showWorld(data) {
          byId("world").textContent = identity.world;
          byId("operator").textContent = identity.operator;
          const states = ["HTTPS connected", data.status === "ready" ? "World ready" : "World not ready"];
          const dependencies = { mysql: "MySQL", directory: "Directory", updater: "Updater",
            authentication: "Authentication", discovery: "Discovery" };
          for (const [key, name] of Object.entries(dependencies)) {
            const value = data[key + "_status"];
            if (value != null) states.push(name + " " + (["ready", "registered", "pending"].includes(value) ? value : "unavailable"));
          }
          connection.textContent = states.join(" · ");
          return identity.world + " · " + connection.textContent;
        }

        function failed(error, command) {
          const failure = error instanceof OperatorError ? error : new OperatorError("malformed");
          const kind = failure.kind;
          const invalid = ["invalid_duty_session", "duty_session_expired"].includes(kind);
          const denied = ["denied", "no_active_world_grant", "account_not_associated", "missing_duty_capability"].includes(kind);
          const unavailable = kind.startsWith("authority_");
          if (["network", "timeout", "unexpected_world"].includes(kind) || command === "world_status" || !identity)
            connection.textContent = failure.label;
          if (invalid || denied || unavailable || kind === "unexpected_world") forgetSession();
          if (denied || unavailable || kind === "unexpected_world") {
            permitted = false;
            authorization.textContent = failure.label;
          } else if (kind === "passkey_required" && byId("security-key")) {
            if (command === "duty_on") showState(failure.label, "not_ready");
            return report(failure.message, "error");
          } else if (command === "approve_native_duty" || (kind === "command_rate_limited" && permitted)) {
            return report(failure.message, "error");
          } else if (!invalid && (kind !== "command_in_progress" || !permitted)) {
            permitted = false;
            authorization.textContent = "Unverified";
          }
          showState(failure.label, kind === "command_in_progress" ? "starting" : "unavailable");
          return report(failure.message, "error");
        }

        async function execute(command, code = null, typed = false) {
          if (active) return { text: "Wait for the previous command to finish.", kind: "error" };
          countdown();
          const changes = {
            duty_on: "Enter browser duty", duty_off: "Leave browser duty",
            approve_native_duty: "Approve in-game duty"
          };
          if (command === "approve_native_duty" && (!approval || !/^[0-9A-F]{8}$/.test(code)))
            return report("Enter the eight-character reference shown in game.", "error");
          if (command === "duty_off" && !token)
            return report("No duty session in this tab. Refresh status or enter duty.", "error");
          if (command === "duty_on" && token)
            return report("This tab already holds a duty session. Refresh status or leave duty.", "error");
          if ((command === "duty_on" || command === "approve_native_duty") && !permitted)
            return report("Refresh status to verify GM duty access first.", "error");
          if (typed && changes[command] && !window.confirm(changes[command] + " on " + identity.world + "?"))
            return report("Command cancelled.");

          active = true;
          const version = pageVersion;
          const stale = { text: "Page session ended. Refresh status.", kind: "error" };
          updateControls();
          report("Contacting world…");
          let operation = command;
          try {
            if (command === "world_status" || command === "status" || !identity) {
              operation = "world_status";
              const world = await request("world_status");
              if (pageVersion !== version) return stale;
              const summary = showWorld(world.data);
              if (command === "world_status") return report(summary + world.detail);
            }

            operation = command;
            const { data, detail, invalid } = await request(command, token, code);
            if (pageVersion !== version) return stale;
            if (command === "authorization") {
              authorization.textContent = "Verified · gm.duty";
              if (!permitted) showState("Refresh duty status", "not_ready");
              return report("GM authorization verified for " + identity.world + " · gm.duty." + detail);
            }
            if (command === "approve_native_duty") {
              reference.value = "";
              return report("In-game duty approved. Return to the game and check /gm status." + detail);
            }

            if (data.on_duty) {
              const lifetime = data.expires_in_seconds;
              const validSeconds = n => Number.isInteger(n) && n > 0 && n <= maximum;
              if (command === "duty_on" && (typeof data.duty_token !== "string" ||
                  !/^[0-9A-F]{64}$/.test(data.duty_token) || !validSeconds(lifetime))) throw invalid();
              const seconds = data.remaining_seconds ?? lifetime;
              if (!validSeconds(seconds) || (command === "duty_on" && seconds > lifetime)) throw invalid();
              if (command === "duty_on") token = data.duty_token;
              deadline = Date.now() + seconds * 1000;
              clearInterval(timer);
              timer = setInterval(countdown, 1000);
              countdown();
            }
            permitted = true;
            authorization.textContent = "Verified · gm.duty";
            if (!data.on_duty) {
              const lost = command === "status" && token !== null;
              forgetSession();
              if (lost) {
                const kind = data.reason === "duty_session_expired" ? "duty_session_expired" : "invalid_duty_session";
                const [label, action] = problems[kind];
                showState(label, "not_ready");
                return report(label + ". " + action + detail, "error");
              }
            }
            showState(token ? "On duty" : "Off duty", token ? "ready" : "stopped");
            const summary = command === "duty_on" ? "Duty started for this tab." :
              command === "duty_off" ? "Duty ended." : "GM verified · " + state.textContent + ".";
            return report(summary + (token ? " Remaining " + remaining.textContent + "." : "") + detail);
          } catch (error) {
            return pageVersion === version ? failed(error, operation) : stale;
          } finally {
            active = false;
            countdown();
            updateControls();
          }
        }

        enter.addEventListener("click", () => execute("duty_on"));
        leave.addEventListener("click", () => execute("duty_off"));
        refresh.addEventListener("click", () => execute("status"));
        if (approval) approval.addEventListener("click", () =>
          execute("approve_native_duty", reference.value.trim().toUpperCase()));
        bindTerminal(execute, !!approval);
        document.addEventListener("visibilitychange", countdown);
        window.addEventListener("pagehide", () => {
          pageVersion++;
          forgetSession();
          permitted = false;
          authorization.textContent = "Unverified";
          if (reference) reference.value = "";
          byId("terminal-input").value = "";
          updateControls();
          showState("Refresh status", "not_ready");
          report("Page session ended. Refresh status.");
        });
        execute("status");
        """);
}
