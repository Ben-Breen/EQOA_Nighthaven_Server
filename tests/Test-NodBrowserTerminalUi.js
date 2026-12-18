"use strict";

const { strict: assert } = require("node:assert");
const test = require("node:test");
const { start, script, world, identity, off, on, token, maximum } = require("./fixtures/nod-console");

const id = "21f794bf-b9c4-4dc4-b886-dd23c7f54bd6";
const header = "X-Nighthaven-Gm-Session";
const grant = { ...identity, role: "game_master", capabilities: ["gm.duty"] };
const approved = { ...identity, on_duty: true };

test("typed and button commands share scoped HTTPS, authorization, duty and correlation", async () => {
  const ui = await start({ responses: [
    [200, off], [200, grant], [200, { ...on, remaining_seconds: 75, request_id: id }],
    [200, { ...approved, remaining_seconds: 99 }], [200, approved], [200, off], [200, off]
  ] });
  assert.match(await ui.submit("world status"), /grease_monkey.*World ready.*MySQL ready.*Directory registered/);
  assert.match(await ui.submit("gm authorization"), /GM authorization verified/);
  await ui.submit(" /GM  DUTY  ON ");
  assert.match(ui.output(), /Duty started.*1m 15s/);
  assert.ok(ui.output().includes(id));
  assert.equal(ui.element("leave").disabled, false);
  ui.tick(10000);
  assert.equal(ui.element("remaining").textContent, "1m 05s");
  await ui.submit("gm status");
  assert.equal(ui.element("remaining").textContent, "1m 39s");
  await ui.submit("gm approve 0badc0de");
  assert.match(ui.output(), /In-game duty approved/);
  assert.equal(ui.element("state").textContent, "On duty");
  assert.equal(ui.key("ArrowUp"), "status");
  await ui.submit("duty off");
  await ui.element("refresh").click();
  assert.equal(ui.element("state").textContent, "Off duty");
  assert.equal(ui.confirmations.length, 3);
  assert.ok(ui.confirmations.every(prompt => prompt.includes(identity.world_id)));
  const posts = ui.requests.filter(r => r.method === "POST");
  assert.deepEqual(posts.map(r => JSON.parse(r.body)), [
    { command: "status" }, { command: "duty_on" }, { command: "status" },
    { command: "approve_native_duty", reference: "0BADC0DE" }, { command: "duty_off" }, { command: "status" }
  ]);
  assert.deepEqual(posts.map(r => r.headers[header]), [undefined, undefined, token, token, token, undefined]);
  for (const call of ui.requests) {
    assert.equal(call.credentials, "same-origin");
    assert.equal(call.mode, "same-origin");
    assert.equal(call.redirect, "error");
    assert.equal(call.cache, "no-store");
    if (call.method === "POST") {
      assert.equal(call.path, "/internal/operator/gm/commands");
      assert.equal(call.headers["X-Nighthaven-Expected-World"], "grease_monkey");
      assert.equal(call.headers["X-Nighthaven-Operator-Action"], "gm-command");
    } else {
      assert.ok(["/internal/operator/status", "/internal/operator/gm/status"].includes(call.path));
      assert.equal(call.headers, undefined);
    }
  }
  assert.equal(ui.requests.filter(r => r.path.endsWith("/gm/status")).length, 1);
  assert.doesNotMatch(ui.output() + ui.confirmations.join(""), /0badc0de|[A-F0-9]{64}/i);
  assert.doesNotMatch(script(true), /localStorage|sessionStorage|innerHTML|document\.cookie|eval\(|new Function/);
  assert.equal(ui.context.token, undefined);
});

test("help, suggestions, keyboard history and clear stay local, bounded and argument-free", async () => {
  const ui = await start({ responses: [[200, off]] });
  assert.ok(ui.element("commands").children.some(item => item.value === "duty off"));
  assert.match(await ui.submit("help"), /world status/);
  assert.match(await ui.submit("help duty"), /Start browser duty/);
  for (const invalid of ["gm item grant", "gm goto Player", "/gm spawn x", "status extra", "duty on; status",
    "approve 0badc0de extra", "approve 123", token, "<img onerror=alert(1)>", "constructor", "status" + " ".repeat(129)])
    await ui.submit(invalid);
  assert.match(ui.output(), /Unknown or unavailable command/);
  assert.doesNotMatch(ui.output(), /onerror|0badc0de|123|Player|[A-F0-9]{64}/i);
  assert.equal(ui.key("ArrowUp"), "help duty");
  assert.equal(ui.key("ArrowUp"), "help");
  assert.equal(ui.key("ArrowDown"), "help duty");
  assert.equal(ui.key("Escape"), "");
  for (let i = 0; i < 60; i++) await ui.submit(i % 2 ? "help duty" : "help world");
  assert.equal(ui.element("terminal-output").childElementCount, 100);
  await ui.submit("clear");
  assert.equal(ui.output(), "");
  assert.equal(ui.key("ArrowUp"), "");
  assert.equal(ui.requests.length, 2);
});

test("disabled native approval, cancellation and duplicate submissions never dispatch", async () => {
  const ui = await start({ native: false, confirm: false, responses: [[200, off]] });
  assert.doesNotMatch(await ui.submit("help"), /approve/i);
  await ui.submit("gm approve 0badc0de");
  await ui.submit("gm duty off");
  assert.match(await ui.submit("duty on"), /Command cancelled/);
  assert.equal(ui.requests.length, 2);
  let finish;
  const pending = new Promise(resolve => { finish = resolve; });
  const busy = await start({ responses: [[200, off], pending] });
  const first = busy.submit("duty on");
  assert.equal(busy.element("enter").disabled, true);
  await busy.submit("duty on");
  await busy.element("refresh").click();
  finish([200, on]);
  await first;
  assert.equal(busy.requests.length, 3);
  await busy.submit("duty on");
  assert.equal(busy.requests.length, 3);
});

test("navigation, rejected approval and page exit never leak or resurrect duty", async () => {
  let finish;
  const late = new Promise(resolve => { finish = resolve; });
  const ui = await start({ responses: [[200, off], [409, { error: "invalid_duty_request" }], late, [200, off]] });
  ui.element("terminal-link").click();
  assert.ok(ui.element("terminal-input").focused);
  ui.element("help-link").click();
  assert.ok(ui.element("help").open);
  await ui.submit("/gm approve 0badc0de");
  assert.match(ui.output(), /Invalid in-game duty request/);
  assert.equal(ui.element("state").textContent, "Off duty");
  assert.equal(ui.key("ArrowUp"), "");
  const entry = ui.submit("duty on");
  ui.listeners.pagehide();
  finish([200, on]);
  await entry;
  assert.equal(ui.element("leave").disabled, true);
  await ui.submit("status");
  assert.equal(ui.requests.at(-1).headers[header], undefined);
  assert.doesNotMatch(ui.output(), /0badc0de|[A-F0-9]{64}/i);
});

for (const [http, body, label] of [
  [401, null, "Access denied"],
  [403, { error: "denied", reason: "account_not_associated" }, "Access denied"],
  [403, { error: "denied", reason: "no_active_world_grant" }, "Not authorized for this world"],
  [403, { error: "denied", reason: "missing_duty_capability" }, "Access denied"],
  [503, { error: "authority_unavailable" }, "GM authority unavailable"],
  [503, { error: "authority_unavailable", reason: "authority_tls_failed" }, "GM authority unavailable"],
  [503, { error: "audit_unavailable" }, "GM audit subsystem unavailable"],
  [404, new SyntaxError("html"), "GM command endpoint unavailable"],
  [409, { error: "invalid_duty_session" }, "Reauthentication or duty activation required"],
  [409, { error: "invalid_duty_session", reason: "duty_session_expired" }, "Duty session expired"],
  [409, { error: "command_in_progress" }, "Command in progress"],
  [429, {}, "Command rate limited"],
  [504, null, "Operator request timed out"],
  [200, new SyntaxError("password"), "Unexpected server response"],
  [200, { on_duty: false }, "Unexpected server response"],
  [200, { ...off, error: "denied" }, "Unexpected server response"],
  [200, { ...off, duty_token: token }, "Unexpected server response"],
  [200, { ...off, operator_id: token }, "Unexpected server response"],
  [200, { ...off, world_id: "nighthaven" }, "World changed"]
]) {
  test("HTTP " + http + " " + (body?.reason || body?.error || label) + " produces safe feedback", async () => {
    const ui = await start({ responses: [[200, off], [http, body, id]] });
    const output = await ui.submit("/gm status");
    assert.ok(output.includes(label) && output.includes("HTTP " + http) && output.includes(id));
    if (http === 200) assert.doesNotMatch(output, /\[denied\]/, "a contradictory success is malformed");
    else if (body?.reason || body?.error) assert.ok(output.includes("[" + (body.reason || body.error) + "]"));
    assert.equal(ui.element("terminal-output").children.at(-1).dataset.kind, "error");
    assert.doesNotMatch(output, /password|[A-F0-9]{64}/i);
    if ([401, 403, 503].includes(http)) {
      await ui.submit("gm duty on");
      assert.equal(ui.requests.length, 4);
      assert.equal(ui.element("enter").disabled, true);
    }
  });
}

test("a healthy world is distinct from unavailable authority or audit", async () => {
  const ui = await start({ responses: [
    [503, { error: "authority_unavailable", reason: "authority_tls_failed", request_id: id }],
    [503, null], [200, off], [503, { error: "audit_unavailable" }]
  ] });
  assert.match(ui.element("connection").textContent, /HTTPS connected.*World ready/);
  assert.match(ui.element("message").textContent, /MySQL certificate chain.*authority_tls_failed/);
  assert.match(await ui.submit("gm authorization"), /GM authority unavailable/);
  await ui.element("refresh").click();
  assert.match(await ui.submit("duty on"), /GM audit subsystem unavailable/);
  assert.equal(ui.element("leave").disabled, true);
});

test("invalid status, network failure, timeout and a malformed success cannot enable duty", async () => {
  for (const [result, label] of [
    [new TypeError("private"), "World connection unavailable"],
    [Object.assign(new Error("private"), { name: "TimeoutError" }), "Operator request timed out"],
    [[200, Object.assign(new Error("private"), { name: "TimeoutError" })], "Operator request timed out"],
    [[200, { ...world, status: "private" }], "Unexpected server response"]
  ]) {
    const ui = await start({ worlds: [result] });
    assert.equal(ui.element("state").textContent, label);
    assert.doesNotMatch(ui.element("message").textContent, /private/);
    await ui.submit("duty on");
    assert.equal(ui.requests.length, 1);
  }
  for (const bad of [{ ...on, duty_token: "bad" }, { ...on, expires_in_seconds: maximum + 1 },
    { ...on, remaining_seconds: -1 }, { ...on, on_duty: false }]) {
    const ui = await start({ responses: [[200, off], [200, bad]] });
    assert.match(await ui.submit("duty on"), /Unexpected server response/);
    assert.equal(ui.element("leave").disabled, true);
  }
});

test("role without duty, hostile error text and untrusted IDs are never echoed or used as permissions", async () => {
  const ui = await start({ responses: [[200, off], [200, { ...grant, capabilities: ["gm.display"] }],
    [503, { error: "private_secret", reason: token, request_id: "<script>", message: token }]] });
  assert.match(await ui.submit("authorization"), /lacks gm.duty/);
  assert.equal(ui.element("enter").disabled, true);
  await ui.submit("status");
  assert.doesNotMatch(ui.output(), /private_secret|<script>|[A-F0-9]{64}/i);
});

test("expiry, server restart, denial and revocation remove session proof before the next request", async () => {
  for (const [reply, pattern] of [
    [[200, off], /Reauthentication or duty activation required/],
    [[200, { ...off, reason: "duty_session_expired" }], /Duty session expired/],
    [[403, { error: "denied" }], /Access denied/],
    [[503, { error: "authority_unavailable" }], /GM authority unavailable/]
  ]) {
    const ui = await start({ responses: [[200, off], [200, on], reply, [200, off]] });
    await ui.submit("duty on");
    assert.match(await ui.submit("status"), pattern);
    assert.equal(ui.element("leave").disabled, true);
    await ui.submit("status");
    assert.equal(ui.requests.at(-1).headers[header], undefined);
  }

  const ui = await start({ responses: [[200, off], [200, { ...on, remaining_seconds: 5 }], [200, on], [200, off]] });
  await ui.submit("duty on");
  ui.tick(5000);
  assert.equal(ui.element("state").textContent, "Duty session expired");
  assert.equal(ui.element("leave").disabled, true);
  await ui.submit("duty on");
  ui.listeners.pagehide();
  await ui.submit("status");
  assert.equal(ui.requests.at(-1).headers[header], undefined);
});
