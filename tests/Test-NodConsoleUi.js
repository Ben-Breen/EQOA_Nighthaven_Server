"use strict";

const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const { runInNewContext } = require("node:vm");
const { strict: assert } = require("node:assert");
const test = require("node:test");

const source = readFileSync(join(__dirname, "../server/Nighthaven.World/Hosting/NodConsole.cs"), "utf8");
const limits = readFileSync(join(__dirname, "../server/Nighthaven.Diagnostics/OperatorDutyLimits.cs"), "utf8");
const maxLifetime = Number(limits.match(/MaximumLifetimeSeconds = (\d+);/)[1]);
const script = source.match(/private static readonly string Script = FormattableString\.Invariant\(\$\$"""([\s\S]*?)"""\);/)[1]
  .replace("{{OperatorDutyLimits.MaximumLifetimeSeconds}}", String(maxLifetime));

test("NOD status works before GM authority is configured", async () => {
  const statusScript = source.match(/private const string StatusScript = """([\s\S]*?)""";/)[1];
  const elements = new Map();
  const requests = [];
  function element(id) {
    if (!elements.has(id)) {
      elements.set(id, { dataset: {}, addEventListener(_type, callback) { this.click = callback; } });
    }
    return elements.get(id);
  }
  runInNewContext(statusScript, {
    document: { getElementById: element },
    fetch: async (path, options) => {
      requests.push({ path, options });
      return { ok: true, json: async () => ({ world_id: "grease_monkey", operator_id: "local_developer", status: "ready" }) };
    },
    AbortSignal
  });
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(element("world").textContent, "grease_monkey");
  assert.equal(element("operator").textContent, "local_developer");
  assert.equal(element("state").dataset.status, "ready");
  assert.equal(requests.length, 1);
  assert.equal(requests[0].path, "/internal/operator/status");
  assert.equal(requests[0].options.credentials, "same-origin");
});

test("NOD requests only its allowlisted API and retains duty proof in the active tab", async () => {
  const elements = new Map();
  const requests = [];
  const sessionToken = "A".repeat(64);
  const status = { on_duty: false, world_id: "grease_monkey", operator_id: "fixture" };
  const active = { ...status, on_duty: true, duty_token: sessionToken, expires_in_seconds: 14400 };
  const timeouts = [];
  const responses = [
    [200, status],
    [403, { error: "passkey_required" }],
    [200, active],
    [403, { error: "passkey_required" }],
    [200, { ...status, on_duty: true }],
    [409, { error: "command_in_progress" }],
    [200, status]
  ];

  function element(id) {
    if (!elements.has(id)) {
      elements.set(id, { dataset: {}, addEventListener(_type, callback) { this.click = callback; } });
    }
    return elements.get(id);
  }

  runInNewContext(script, {
    document: { getElementById: element },
    fetch: async (path, options) => {
      const [code, answer] = responses.shift();
      requests.push({ path, ...options });
      return { ok: code === 200, status: code, json: async () => answer };
    },
    setTimeout: (_callback, milliseconds) => timeouts.push(milliseconds),
    clearTimeout: () => {},
    AbortSignal
  });
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(element("state").textContent, "Off duty");
  assert.equal(element("state").dataset.status, "stopped");
  await element("enter").click();
  assert.equal(element("state").textContent, "Security key required");
  assert.equal(element("state").dataset.status, "not_ready");
  assert.equal(element("enter").disabled, false);
  await element("enter").click();
  assert.equal(element("state").textContent, "On duty");
  assert.equal(element("state").dataset.status, "ready");
  assert.deepEqual(timeouts, [14400000]);
  element("duty-reference").value = "0badc0de";
  element("approve-native").click();
  await new Promise(resolve => setImmediate(resolve));
  assert.match(element("message").textContent, /Verify security key/);
  element("approve-native").click();
  await new Promise(resolve => setImmediate(resolve));
  assert.match(element("message").textContent, /In-game duty approved/);
  assert.equal(element("state").textContent, "On duty");
  assert.equal(element("duty-reference").value, "");
  await element("leave").click();
  assert.equal(element("leave").disabled, false);
  assert.equal(element("state").dataset.status, "starting");
  await element("leave").click();
  assert.equal(element("state").textContent, "Off duty");

  assert.deepEqual(requests.map(request => JSON.parse(request.body).command),
    ["status", "duty_on", "duty_on", "approve_native_duty", "approve_native_duty", "duty_off", "duty_off"]);
  assert.equal(JSON.parse(requests[4].body).reference, "0BADC0DE");
  for (const request of requests) {
    assert.equal(request.path, "/internal/operator/gm/commands");
    assert.equal(request.method, "POST");
    assert.equal(request.headers["X-Nighthaven-Operator-Action"], "gm-command");
    assert.equal(request.credentials, "same-origin");
    assert.equal(request.redirect, "error");
  }
  assert.equal(requests[2].headers["X-Nighthaven-Gm-Session"], undefined);
  assert.equal(requests[3].headers["X-Nighthaven-Gm-Session"], sessionToken);
  assert.equal(requests[4].headers["X-Nighthaven-Gm-Session"], sessionToken);
  assert.ok(![...elements.values()].some(item => String(item.textContent).includes(sessionToken)));
});
