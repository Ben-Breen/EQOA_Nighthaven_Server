"use strict";

const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const { runInNewContext } = require("node:vm");

function source(file) {
  return readFileSync(join(__dirname, "../../server", file + ".cs"), "utf8");
}
const hosting = "Nighthaven.World/Hosting/";
const consoleSource = source(hosting + "NodConsole");
const maximum = Number(source("Nighthaven.Diagnostics/OperatorDutyLimits").match(/MaximumLifetimeSeconds = (\d+);/)[1]);
const duty = consoleSource.match(/private static readonly string Script = FormattableString\.Invariant\(\$\$"""([\s\S]*?)"""\);/)[1]
  .replace("{{OperatorDutyLimits.MaximumLifetimeSeconds}}", String(maximum));
const statusOnly = consoleSource.match(/private const string StatusScript = """([\s\S]*?)""";/)[1];
const embedded = file => source(hosting + file).match(/internal const string Script = """([\s\S]*?)""";/)[1];
const shared = embedded("NodConsoleApi");
const terminal = embedded("NodBrowserTerminal");
const script = gm => ['"use strict";', "(() => {", shared, gm ? terminal : "", gm ? duty : statusOnly, "})();"].join("\n");
const identity = { world_id: "grease_monkey", operator_id: "fixture" };
const world = { ...identity, status: "ready", mysql_status: "ready", directory_status: "registered" };
const off = { ...identity, on_duty: false };
const token = "A".repeat(64);
const on = { ...identity, on_duty: true, duty_token: token, expires_in_seconds: 14400 };
const flush = () => new Promise(resolve => setImmediate(resolve));

async function start({ gm = true, native = true, passkey = true, confirm = true, responses = [], worlds = [] } = {}) {
  const elements = new Map();
  const requests = [], confirmations = [];
  const listeners = {};
  const timers = new Map();
  let now = 0, serial = 0;
  function createElement() {
    return {
      dataset: {}, value: "", textContent: "", children: [],
      get childElementCount() { return this.children.length; },
      get firstChild() { return this.children[0]; },
      appendChild(child) { this.children.push(child); },
      removeChild(child) { this.children.splice(this.children.indexOf(child), 1); },
      replaceChildren() { this.children = []; },
      addEventListener(type, callback) { this[type] = callback; },
      focus() { this.focused = true; }
    };
  }
  function element(id) {
    if ((!native && ["approve-native", "duty-reference"].includes(id)) || (!passkey && id === "security-key")) return null;
    if (!elements.has(id)) elements.set(id, createElement());
    return elements.get(id);
  }

  const addEventListener = (type, callback) => { listeners[type] = callback; };
  const context = {
    document: { getElementById: element, createElement, addEventListener },
    window: { addEventListener, confirm(prompt) { confirmations.push(prompt); return confirm; } },
    async fetch(path, options) {
      requests.push({ path, ...options });
      const next = path === "/internal/operator/status" ? (worlds.shift() ?? [200, world]) : responses.shift();
      if (next instanceof Error) throw next;
      const [status, body, id] = await next;
      return { ok: status === 200, status, headers: { get: () => id },
        json: async () => { if (body instanceof Error) throw body; return body; } };
    },
    Date: { now: () => now },
    setInterval(callback, delay) { timers.set(++serial, { callback, delay }); return serial; },
    clearInterval(id) { timers.delete(id); },
    AbortSignal
  };
  runInNewContext(script(gm), context);
  await flush();
  const output = () => element("terminal-output").children.map(child => child.textContent).join("\n");
  return {
    element, elements, requests, confirmations, listeners, output, context,
    tick(ms) { now += ms; for (const timer of timers.values()) timer.callback(); },
    async submit(text) {
      element("terminal-input").value = text;
      await element("terminal-form").submit({ preventDefault() {} });
      return output();
    },
    key(key) {
      element("terminal-input").keydown({ key, preventDefault() {} });
      return element("terminal-input").value;
    }
  };
}
module.exports = { start, script, identity, world, off, on, token, maximum };
