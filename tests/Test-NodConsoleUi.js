"use strict";

const { strict: assert } = require("node:assert");
const test = require("node:test");
const { start, world, off: status, on: active, token: sessionToken } = require("./fixtures/nod-console");

test("NOD status works before GM authority is configured", async () => {
  const { element, requests } = await start({ gm: false, worlds: [[200, { ...world, operator_id: "local_developer" }]] });
  assert.equal(element("world").textContent, "grease_monkey");
  assert.equal(element("operator").textContent, "local_developer");
  assert.equal(element("state").dataset.status, "ready");
  assert.equal(requests.length, 1);
  assert.equal(requests[0].path, "/internal/operator/status");
  assert.equal(requests[0].credentials, "same-origin");
});

test("NOD requests only its allowlisted API and retains duty proof in the active tab", async () => {
  const responses = [
    [200, status],
    [403, { error: "passkey_required" }],
    [200, active],
    [403, { error: "passkey_required" }],
    [200, { ...status, on_duty: true }],
    [409, { error: "command_in_progress" }],
    [200, status]
  ];

  const { elements, element, requests: all, tick } = await start({ responses });
  assert.equal(all[0].path, "/internal/operator/status");
  assert.equal(element("state").textContent, "Off duty");
  assert.equal(element("state").dataset.status, "stopped");
  await element("enter").click();
  assert.equal(element("state").textContent, "Security key required");
  assert.equal(element("state").dataset.status, "not_ready");
  assert.equal(element("enter").disabled, false);
  await element("enter").click();
  assert.equal(element("state").textContent, "On duty");
  assert.equal(element("state").dataset.status, "ready");
  assert.equal(element("remaining").textContent, "240m 00s");
  tick(14399000);
  assert.equal(element("remaining").textContent, "0m 01s");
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

  const requests = all.slice(1);
  assert.deepEqual(requests.map(request => JSON.parse(request.body).command),
    ["status", "duty_on", "duty_on", "approve_native_duty", "approve_native_duty", "duty_off", "duty_off"]);
  assert.equal(JSON.parse(requests[4].body).reference, "0BADC0DE");
  for (const request of requests) {
    assert.equal(request.path, "/internal/operator/gm/commands");
    assert.equal(request.method, "POST");
    assert.equal(request.headers["X-Nighthaven-Operator-Action"], "gm-command");
    assert.equal(request.headers["X-Nighthaven-Expected-World"], "grease_monkey");
    assert.equal(request.credentials, "same-origin");
    assert.equal(request.redirect, "error");
  }
  assert.equal(requests[2].headers["X-Nighthaven-Gm-Session"], undefined);
  assert.equal(requests[3].headers["X-Nighthaven-Gm-Session"], sessionToken);
  assert.equal(requests[4].headers["X-Nighthaven-Gm-Session"], sessionToken);
  assert.ok(![...elements.values()].some(item => String(item.textContent).includes(sessionToken)));
});
