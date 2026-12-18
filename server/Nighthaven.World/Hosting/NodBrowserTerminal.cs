namespace Nighthaven.World.Hosting;

internal static class NodBrowserTerminal
{
    internal const string Markup = """
        <section id="terminal" aria-labelledby="terminal-title">
          <div class="section-title">
            <h2 id="terminal-title">Command terminal</h2>
            <button id="terminal-clear" type="button">Clear history</button>
          </div>
          <div id="terminal-output" role="log" aria-live="polite" aria-label="Command results" tabindex="0"></div>
          <form id="terminal-form" autocomplete="off">
            <label for="terminal-input">Command</label>
            <div class="terminal-entry">
              <span aria-hidden="true">gm&gt;</span>
              <input id="terminal-input" type="text" maxlength="128" list="commands" placeholder="Type help"
                     aria-describedby="terminal-hint" autocomplete="off" autocapitalize="off" spellcheck="false">
              <datalist id="commands"></datalist>
              <button id="terminal-run" type="submit">Run</button>
            </div>
            <p id="terminal-hint">Enter to run · ↑ ↓ for history · Escape to reset · Try <code>help duty</code></p>
          </form>
        </section>
        """;

    internal const string Styles = """
        .console { width: min(calc(100% - 2rem), 58rem); margin: clamp(1rem, 5vh, 3rem) auto; }
        .console header { align-items: end; }
        .console header small { color: var(--starting); letter-spacing: .14em; font-weight: 650; }
        nav { display: flex; gap: 1.2rem; padding: .4rem 0; }
        nav a { text-underline-offset: .3rem; }
        .console section { padding: clamp(1rem, 3vw, 1.5rem); scroll-margin-top: 1rem; }
        .console dl { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 11rem), 1fr)); gap: 1rem; margin: 1.25rem 0; }
        .console .wide { grid-column: 1 / -1; }
        .console dd { font-weight: 550; }
        .console .wide dd { font-size: .9rem; line-height: 1.6; font-weight: 400; }
        #remaining { font-variant-numeric: tabular-nums; }
        .state, #message, .console button, .console a { overflow-wrap: anywhere; }
        #message[data-kind="error"] { color: #ffa9b8; }
        #enter:enabled, #terminal-run { background: #77e9d4; border-color: #77e9d4; color: #07222d; font-weight: 650; }
        #enter:enabled:hover, #terminal-run:enabled:hover { background: #a9fff0; }
        .native-duty { border-top: 1px solid #2b3a50; padding-top: 1rem; }
        #duty-reference { width: 12ch; font-family: ui-monospace, monospace; }
        #terminal { margin-top: 1rem; }
        #terminal-clear { padding: .4rem .7rem; font-size: .9rem; }
        #terminal-output, .terminal-entry { font: .95rem/1.55 ui-monospace, Consolas, monospace; background: #080f19;
          border: 1px solid #35455d; border-radius: .4rem; }
        #terminal-output { height: clamp(10rem, 24vh, 18rem); overflow: auto; padding: .9rem; margin: 1rem 0;
          white-space: pre-wrap; overflow-wrap: anywhere; color: #d6e6ff; }
        #terminal-output [data-kind="error"] { color: #ffa9b8; }
        #terminal-output [data-kind="input"] { color: var(--ready); font-weight: 600; }
        #terminal-output [data-kind="input"]:not(:first-child) { margin-top: .8rem; }
        .terminal-entry { display: flex; align-items: center; gap: .5rem; margin-top: .4rem; padding: .3rem .3rem .3rem .8rem; }
        .terminal-entry span { color: var(--ready); }
        #terminal-input { min-width: 0; flex: 1; border: 0; background: transparent; font-size: 1rem; }
        #terminal-hint, #terminal-form label { font-size: .875rem; color: var(--quiet); }
        #terminal-hint { margin: .6rem 0 0; line-height: 1.6; }
        input:focus-visible, summary:focus-visible, #terminal-output:focus-visible { outline: 2px solid var(--starting); outline-offset: 2px; }
        @media (max-width: 32rem) {
          .console { margin: 1rem auto; }
          .console dl { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .console .section-title { gap: .6rem; }
          #terminal-title { font-size: 1.05rem; }
          .actions > *, .native-duty button { flex: 1 1 100%; text-align: center; }
          .terminal-entry { padding-left: .35rem; gap: .2rem; }
        }
        """;

    internal const string Script = """
        function bindTerminal(execute, nativeEnabled) {
          const input = document.getElementById("terminal-input");
          const output = document.getElementById("terminal-output");
          const run = document.getElementById("terminal-run");
          const history = [];
          let cursor = 0;

          // Only canonical, argument-free names enter history. References never enter the transcript.
          const commands = [
            ["help", "help", "List commands or use help duty for duty controls."],
            ["clear", "clear", "Erase this tab’s transcript and command history."],
            ["status", "status", "Check world and duty status. This logs an audit entry and resets the duty idle timer."],
            ["world status", "world_status", "Read world readiness and dependencies."],
            ["authorization", "authorization", "Check the current world grant and gm.duty capability."],
            ["duty on", "duty_on", "Start browser duty. Verify your security key first if required."],
            ["duty off", "duty_off", "End this tab’s duty session."]
          ];
          if (nativeEnabled) commands.push(["approve", "approve_native_duty",
            "Approve the linked game session with approve <8 hex digits>. Browser duty stays separate."]);
          for (const [name] of commands) {
            const option = document.createElement("option");
            option.value = name;
            document.getElementById("commands").appendChild(option);
          }

          function line(text, kind = "result") {
            const item = document.createElement("div");
            item.dataset.kind = kind;
            item.textContent = text;
            output.appendChild(item);
            while (output.childElementCount > 100) output.removeChild(output.firstChild);
            output.scrollTop = output.scrollHeight;
          }

          function clear() {
            output.replaceChildren();
            history.length = cursor = 0;
            input.value = "";
            input.focus();
          }

          async function submit(event) {
            event.preventDefault();
            if (run.disabled) return;
            const raw = input.value;
            input.value = "";
            input.focus();
            if (!raw.trim()) return;
            const text = raw.trim().toLowerCase().replace(/\s+/g, " ").replace(/^\/?gm /, "");
            const approval = /^approve ([0-9a-f]{8})$/.exec(text);
            const help = /^(?:help|\?)(?: (?:gm )?(duty|status|world|authorization|approve))?$/.exec(text);
            const name = approval ? "approve" : help ? "help" : text === "duty status" ? "status" : text;
            const entry = commands.find(([key]) => key === name);
            if (raw.length > 128 || !entry || (name === "approve" && !approval)) {
              line(nativeEnabled && /^approve\b/.test(text) ? "Use approve followed by eight hexadecimal digits." :
                "Unknown or unavailable command. Type help for supported commands.", "error");
              return;
            }
            if (name === "clear") return clear();
            const display = help?.[1] ? "help " + help[1] : name;
            line("gm> " + (approval ? "approve [reference withheld]" : display), "input");
            if (!approval && history.at(-1) !== display) {
              history.push(display);
              if (history.length > 40) history.shift();
            }
            cursor = history.length;
            if (help) {
              const matches = commands.filter(([key]) => key.startsWith(help[1] || ""));
              line(matches.map(([key, , info]) => key + " — " + info).join("\n") || "Unavailable on this world.");
              if (!help[1]) line("The gm and /gm prefixes are optional.");
              return;
            }
            const result = await execute(entry[1], approval ? approval[1].toUpperCase() : null, true);
            line(result.text, result.kind);
          }

          document.getElementById("terminal-form").addEventListener("submit", submit);
          document.getElementById("terminal-clear").addEventListener("click", clear);
          document.getElementById("terminal-link").addEventListener("click", () => input.focus());
          document.getElementById("help-link").addEventListener("click", () => {
            document.getElementById("help").open = true;
          });
          input.addEventListener("keydown", event => {
            if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return;
            if (event.key === "Escape") {
              input.value = "";
              cursor = history.length;
            } else if (history.length && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
              event.preventDefault();
              cursor = Math.max(0, Math.min(history.length, cursor + (event.key === "ArrowUp" ? -1 : 1)));
              input.value = history[cursor] ?? "";
            }
          });
          line("Type help for commands. Only this tab keeps history.");
        }
        """;
}
