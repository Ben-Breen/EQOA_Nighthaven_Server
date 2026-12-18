"""Exercise the GM console API from Test-MySqlReadiness's disposable TLS fixture."""

from contextlib import closing
import http.client
import json
import pathlib
import re
import ssl
import sys


port = int(sys.argv[1])
mode = sys.argv[2]
path = "/internal/operator/gm/commands"
world_id = "grease_monkey"

if not __debug__:
    raise RuntimeError("The GM fixture requires Python assertions.")


def request(name, method, route, body=None, headers=None):
    tls = ssl.create_default_context(cafile="operator-server.pem")
    tls.load_cert_chain(f"{name}.pem", f"{name}.key")
    with closing(http.client.HTTPSConnection("127.0.0.1", port, context=tls, timeout=4)) as connection:
        connection.request(method, route, body=body, headers=headers or {})
        response = connection.getresponse()
        content = response.read()
        return response.status, json.loads(content) if content else None


def command(name, action, token=None, origin=None, with_header=True, body=None):
    headers = {"Content-Type": "application/json"}
    if with_header:
        headers["X-Nighthaven-Operator-Action"] = "gm-command"
    if token is not None:
        headers["X-Nighthaven-Gm-Session"] = token
    if origin is not None:
        headers["Origin"] = origin
    body = json.dumps({"command": action}) if body is None else body
    return request(name, "POST", path, body, headers)


def restart_state():
    status, diagnostics = request("approved", "GET", "/internal/operator/diagnostics?limit=1")
    assert status == 200 and diagnostics["world_id"] == world_id, "Expected Grease-Monkey diagnostics"
    assert diagnostics["process_id"] == int(sys.argv[3]), "Operator TLS reached a different process"
    assert diagnostics["instance_id"], "Missing world instance ID"
    status, grant = request("approved", "GET", "/internal/operator/gm/status")
    assert status == 200 and grant["world_id"] == world_id, "Expected a Grease-Monkey GM grant"
    assert grant["operator_id"] == "test_operator" and grant["role"] == "game_master"
    assert grant["authorization_version"] == 7 and {"gm.duty", "gm.display"} <= set(grant["capabilities"])
    for name, reason in (("other-world", "no_active_world_grant"), ("unlinked", "account_not_associated")):
        for code, denial in (request(name, "GET", "/internal/operator/gm/status"), command(name, "duty_on")):
            assert code == 403 and denial["error"] == "denied" and denial["reason"] == reason
            assert denial["request_id"] and set(denial) == {"error", "reason", "request_id"}
    return {"instance_id": diagnostics["instance_id"], "grant": grant}


if mode == "revoked":
    assert command("approved", "duty_on")[0] == 403
elif mode == "tls-failure":
    for status, failure in (request("approved", "GET", "/internal/operator/gm/status"), command("approved", "status")):
        assert status == 503 and failure["error"] == "authority_unavailable"
        assert failure["reason"] == "authority_tls_failed" and failure["request_id"]
        assert set(failure) == {"error", "reason", "request_id"}
elif mode == "unavailable":
    status, result = request("approved", "GET", "/internal/operator/gm/status")
    assert status == 503 and result["error"] == "authority_unavailable" and result["request_id"]
    status, result = command("approved", "status")
    assert status == 503 and result["error"] == "authority_unavailable" and result["request_id"]
elif mode == "restart-before":
    snapshot = restart_state()
    assert command("approved", "status", with_header=False)[0] == 400
    assert command("approved", "status", body='{"command":"status","extra":true}')[0] == 400
    assert command("approved", "unexpected")[0] == 400
    # Throttle a separate fixture certificate without running any mutations.
    for _ in range(21):
        code, result = command("unlinked", "status")
        if code == 429:
            assert result == {"error": "command_rate_limited"}
            break
        assert code == 403
    else:
        raise AssertionError("GM command rate limit was not enforced")
    status, entered = command("approved", "duty_on")
    assert status == 200 and entered["on_duty"] is True, "Approved GM could not enter duty before restart"
    token = entered["duty_token"]
    assert re.fullmatch(r"[0-9A-F]{64}", token)
    status, duty = command("approved", "status", token=token)
    assert status == 200 and duty["on_duty"] is True, "Expected an active duty token before restart"
    # The harness captures this result and passes it to restart-after over stdin.
    print(json.dumps({**snapshot, "token": token}))
elif mode == "restart-after":
    before = json.load(sys.stdin)
    after = restart_state()
    assert after["instance_id"] != before["instance_id"], "Expected a new world instance"
    assert after["grant"] == before["grant"], "The stored GM grant changed across the restart"
    status, duty = command("approved", "status", token=before["token"])
    assert status == 200 and duty["on_duty"] is False, "Pre-restart token kept active duty"
    assert duty.get("reason") != "duty_session_expired", "A restart is not a timed expiry"
    status, rejected = command("approved", "duty_off", token=before["token"])
    assert status == 409 and rejected["error"] == "invalid_duty_session", "Pre-restart token was accepted"
    status, entered = command("approved", "duty_on")
    assert status == 200 and entered["on_duty"] is True, "Approved GM could not re-enter duty"
    token = entered["duty_token"]
    assert re.fullmatch(r"[0-9A-F]{64}", token) and token != before["token"]
    status, duty = command("approved", "status", token=token)
    assert status == 200 and duty["on_duty"] is True, "Expected an active new duty token"
    status, exited = command("approved", "duty_off", token=token)
    assert status == 200 and exited["on_duty"] is False, "Approved GM could not leave fresh duty"
else:
    assert mode == "active", "Unknown fixture mode"
    status, baseline = command("approved", "status")
    assert status == 200 and baseline["on_duty"] is False
    assert command("other-world", "duty_on")[0] == 403
    assert command("unlinked", "duty_on")[0] == 403
    assert command("approved", "status", with_header=False)[0] == 400
    assert command("approved", "status", origin="https://different.invalid")[0] == 400
    assert command("approved", "status", body='{"command":"status","extra":true}')[0] == 400
    assert command("approved", "unexpected")[0] == 400
    status, entered = command("approved", "duty_on", origin=f"https://127.0.0.1:{port}")
    assert status == 200 and entered["on_duty"] is True
    token = entered["duty_token"]
    assert re.fullmatch(r"[0-9A-F]{64}", token)
    assert command("approved", "status", token=token)[1]["on_duty"] is True
    assert command("approved", "duty_off")[0] == 409
    status, exited = command("approved", "duty_off", token=token)
    assert status == 200 and exited["on_duty"] is False
    assert command("approved", "status", token=token)[1]["on_duty"] is False

    audit = pathlib.Path(sys.argv[3]).read_text(encoding="utf-8")
    assert token not in audit
    rows = {row["request_id"]: row for row in map(json.loads, audit.splitlines())}
    started = rows[entered["request_id"]]
    ended = rows[exited["request_id"]]
    assert started["session_transition"] == "started" and ended["session_transition"] == "ended"
    assert started["world_id"] == "grease_monkey" and started["operator_id"] == "test_operator"
