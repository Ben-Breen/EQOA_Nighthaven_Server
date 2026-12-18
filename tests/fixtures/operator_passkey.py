"""Disposable WebAuthn client fixture for the certificate-protected Release host."""

from base64 import urlsafe_b64encode
from contextlib import closing
import hashlib
import http.client
import json
from pathlib import Path
import socket
import ssl
import struct
import sys

from Crypto.Hash import SHA256
from Crypto.PublicKey import ECC
from Crypto.Signature import DSS


PORT = int(sys.argv[1])
ORIGIN = f"https://localhost:{PORT}"
BASE = "/internal/operator/webauthn"
COMMAND = "/internal/operator/gm/commands"
KEY = ECC.construct(curve="P-256", d=123456789)
CREDENTIAL = b"nighthaven-disposable-operator-key"
RP_HASH = hashlib.sha256(b"localhost").digest()


def b64(value):
    return urlsafe_b64encode(value).rstrip(b"=").decode("ascii")


def cbor(value):
    def head(kind, length):
        if length < 24:
            return bytes((kind * 32 + length,))
        if length < 256:
            return bytes((kind * 32 + 24, length))
        return bytes((kind * 32 + 25,)) + struct.pack(">H", length)

    if isinstance(value, int):
        return head(0, value) if value >= 0 else head(1, -value - 1)
    if isinstance(value, bytes):
        return head(2, len(value)) + value
    if isinstance(value, str):
        encoded = value.encode("utf-8")
        return head(3, len(encoded)) + encoded
    return head(5, len(value)) + b"".join(cbor(k) + cbor(v) for k, v in value.items())


def request(path, method="GET", body=None, cert="approved", action="webauthn", extra=None, origin=ORIGIN):
    tls = ssl.create_default_context(cafile="operator-server.pem")
    tls.load_cert_chain(cert + ".pem", cert + ".key")
    headers = {"X-Nighthaven-Operator-Action": action, "Origin": origin}
    if body is not None:
        headers["Content-Type"] = "application/json"
    headers.update(extra or {})
    with closing(http.client.HTTPSConnection("localhost", PORT, context=tls, timeout=3)) as connection:
        connection.sock = tls.wrap_socket(socket.create_connection(("127.0.0.1", PORT), timeout=3), server_hostname="localhost")
        connection.request(method, path, None if body is None else json.dumps(body), headers)
        response = connection.getresponse()
        raw = response.read()
        content_type = response.getheader("Content-Type", "")
        return response.status, json.loads(raw) if raw and content_type.startswith("application/json") else raw, response.headers


def client_data(options, operation, origin=ORIGIN):
    return json.dumps({"type": "webauthn." + operation, "challenge": options["challenge"],
                       "origin": origin, "crossOrigin": False}, separators=(",", ":")).encode("utf-8")


def credential(response):
    return {"id": b64(CREDENTIAL), "rawId": b64(CREDENTIAL), "type": "public-key", "response": response,
            "clientExtensionResults": {}}


def attestation(options, origin=ORIGIN):
    cose = {1: 2, 3: -7, -1: 1, -2: int(KEY.pointQ.x).to_bytes(32, "big"), -3: int(KEY.pointQ.y).to_bytes(32, "big")}
    auth = RP_HASH + b"\x45" + struct.pack(">I", 0) + b"\0" * 16 + struct.pack(">H", len(CREDENTIAL)) + CREDENTIAL + cbor(cose)
    return credential({"clientDataJSON": b64(client_data(options, "create", origin)),
                       "attestationObject": b64(cbor({"fmt": "none", "authData": auth, "attStmt": {}})),
                       "transports": ["usb"]})


def assertion(options, counter, wrong_key=False):
    client = client_data(options, "get")
    auth = RP_HASH + b"\x05" + struct.pack(">I", counter)
    signer = DSS.new(ECC.construct(curve="P-256", d=47) if wrong_key else KEY, "fips-186-3", encoding="der")
    signature = signer.sign(SHA256.new(auth + hashlib.sha256(client).digest()))
    return credential({"clientDataJSON": b64(client), "authenticatorData": b64(auth), "signature": b64(signature)})


def begin(action):
    status, options, _ = request(f"{BASE}/{action}/begin", "POST")
    assert status == 200, (action, status)
    return options


def command(name, **headers):
    return request(COMMAND, "POST", {"command": name}, action="gm-command", extra=headers)


if "restart" in sys.argv:
    result = request(BASE + "/verify/finish", "POST", assertion(begin("verify"), 2))
    assert result[0] == 204, result[0]
    raise SystemExit(0)

if "native" in sys.argv:
    reference = Path(sys.argv[2]).read_text(encoding="utf-8")
    payload = {"command": "approve_native_duty", "reference": reference}
    assert b"Approve in-game duty" in request("/internal/operator/console")[1]
    assert request(COMMAND, "POST", payload, action="gm-command", origin="https://untrusted.invalid")[0] == 400
    assert request(COMMAND, "POST", payload, cert="other-world", action="gm-command")[0] == 409
    status, result, _ = request(COMMAND, "POST", payload, action="gm-command")
    assert status == 403 and result["error"] == "passkey_required"
    assert request(BASE + "/register/finish", "POST", attestation(begin("register")))[0] == 204
    status, _, headers = request(BASE + "/verify/finish", "POST", assertion(begin("verify"), 1))
    assert status == 204
    proof = {"Cookie": headers["Set-Cookie"].split(";", 1)[0]}
    status, result, _ = request(COMMAND, "POST", payload, action="gm-command", extra=proof)
    assert status == 200 and result["on_duty"] is True and "duty_token" not in result
    assert request(COMMAND, "POST", payload, action="gm-command", extra=proof)[0] == 409
    assert command("status")[1]["on_duty"] is False
    raise SystemExit(0)

status, page, headers = request("/internal/operator/console")
assert status == 200 and b'id="terminal-input"' in page and b'id="security-key"' in page
assert b'id="approve-native"' not in page
assert "no-store" in headers["Cache-Control"] and headers["Cross-Origin-Resource-Policy"] == "same-origin"
assert {"default-src 'none'", "script-src 'self'", "connect-src 'self'", "form-action 'none'",
        "frame-ancestors 'none'"} <= set(headers["Content-Security-Policy"].split("; "))
assert request("/internal/operator/console/style.css")[0] == 200
status, script, headers = request("/internal/operator/console/commands.js")
assert status == 200 and b"bindTerminal" in script and b"{{" not in script
assert headers["X-Content-Type-Options"] == "nosniff" and "no-store" in headers["Cache-Control"]
assert request(BASE)[0] == 200
assert request(BASE + "/register/begin", "POST", origin="https://untrusted.invalid")[0] == 403
options = begin("register")
assert options["rp"]["id"] == "localhost" and options["authenticatorSelection"]["userVerification"] == "required"
assert request(BASE + "/register/finish", "POST", attestation(options, "https://untrusted.invalid"))[0] == 400
assert request(BASE + "/register/finish", "POST", attestation(options))[0] == 400
options = begin("register")
assert request(BASE + "/register/finish", "POST", attestation(options), cert="other-world")[0] == 400
completed, registration_data, _ = request(BASE + "/register/finish", "POST", attestation(options))
assert completed == 204, (completed, registration_data)
assert request(BASE + "/register/begin", "POST")[0] == 409
assert request(BASE + "/register/finish", "POST", attestation(options))[0] == 400
status, outcome, _ = command("duty_on")
assert status == 403 and outcome["error"] == "passkey_required"
status, outcome, _ = command("duty_on", **{"X-Nighthaven-Expected-World": "nighthaven"})
assert status == 400 and outcome["error"] == "unexpected_world"
assert request(BASE + "/verify/finish", "POST", assertion(begin("verify"), 1, wrong_key=True))[0] == 400
status, _, headers = request(BASE + "/verify/finish", "POST", assertion(begin("verify"), 1))
assert status == 204, status
cookie = headers["Set-Cookie"]
assert all(flag in cookie.lower() for flag in ("secure", "httponly", "samesite=strict"))
cookie = cookie.split(";", 1)[0]
status, active, _ = command("duty_on", Cookie=cookie)
assert status == 200 and active["on_duty"] and len(active["duty_token"]) == 64
assert 0 < active["remaining_seconds"] <= active["expires_in_seconds"]
token = {"X-Nighthaven-Gm-Session": active["duty_token"]}
assert command("status")[1]["on_duty"] is False
assert command("status", **token)[1]["on_duty"] is True
exited = command("duty_off", **token)[1]
assert exited["on_duty"] is False
assert command("duty_on", Cookie=cookie)[0] == 403

audit = Path(sys.argv[2]).read_text(encoding="utf-8")
assert active["duty_token"] not in audit and cookie.split("=", 1)[1] not in audit
rows = {row["request_id"]: row for row in map(json.loads, audit.splitlines())}
assert rows[active["request_id"]]["session_transition"] == "started"
assert rows[exited["request_id"]]["session_transition"] == "ended"
