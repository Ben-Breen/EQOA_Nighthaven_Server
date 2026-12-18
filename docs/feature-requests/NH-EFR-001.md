# NH-EFR-001 NOD Operator API and Developer Console expansion

- **Status** OPEN
- **Priority** P0
- **Target** Grease-Monkey followed by Nighthaven with owner approval
- **Closure authority** Project owner
- **Implementation phase** Initial increment implemented. Live verification and additional requirements remain open.

NH-EFR-001 remains open until the owner explicitly closes it. Completion of a milestone, merge, or test pass does not close the request. Once the defined requirements are validated, mark the implementation phase **CURRENT SCOPE COMPLETE — OPEN FOR ADDITIONAL REQUIREMENTS** and keep the register open for owner changes.

Amendment A001 treats the HTTPS Operator API as an independent backend. Extend the existing NOD application with a native operator workflow and a transport adapter that owns authentication, request validation, session secrets, and response handling. Preserve the existing read-only dashboard and any browser workflows required for passkey ceremonies.

## Phase 0 baseline audit

Snapshot on 2026-12-02 before implementation. The audit uses source, current deployment configuration, and existing test evidence. The classifications describe the observed scope, including where a test fixture has exercised an endpoint but the installed Grease-Monkey configuration lacks the corresponding integration.

| Capability | Baseline classification | Source and gap |
| --- | --- | --- |
| Readiness, log tail, terminal watch, and read-only dashboard | Operational and validated | NOD polls world readiness and reads bounded diagnostic events. NOS manages child service lifecycle. NDT validates event logs offline. |
| Operator mTLS and certificate identity | Implemented but not operationally accessible in the inspected Grease-Monkey launcher configuration | World starts a separate loopback HTTPS listener through `operator_auth` and requires a current pinned client-auth certificate. `C:/Nighthaven/nos-inventory.yaml` lacks `operator_auth` and `C:/Nighthaven/dashboard.json` lacks `operator_port`. Disposable TLS fixtures cover the path. |
| Operator diagnostics and build metadata | Partially implemented | World status and diagnostic events expose world ID, process and instance IDs, uptime, resource use, and dependency state. The baseline surfaces neither structured build provenance nor a full identity, authorization, and readiness summary. |
| GM authorization and audited duty | Implemented but not operationally accessible in the inspected Grease-Monkey launcher configuration | Certificate-to-account mapping and the live authorization reader govern server-side access. NOD's dashboard can link to a world-hosted console with status, enter duty, leave duty, and conditional game-duty approval. Fixture tests exercise MySQL, WebAuthn, authorization changes, and audit failure. |
| Passkey management and status | Partially implemented | A dedicated browser workflow enrolls one passkey per certificate and issues one-use duty proofs. The baseline has no safe read-only registration or verification summary in the NOD terminal. Key storage and audit paths use private-file safeguards. |
| GM provisioning | Operational and validated for the account grant workflow | Provisioning records account and world grants in MySQL. It has a separate tool, credentials, and authority path from the Operator API's read-only authorization lookup. |
| Developer Console, API Explorer, and transport adapter | Not implemented | The terminal NOD application performs status monitoring. It lacks a native authenticated API client, endpoint catalog, structured request composition, safe replay, and session history. |
| Online player, character session, and authoritative NPC/position administration through HTTPS | Implemented but not integrated where an existing world service supports the operation | The Grease-Monkey native rehearsal has session-local coordinates, headings, static catalog validation, and staged capture. Operator-facing HTTPS inventory and safe target selection remain open. Original Frontiers slash forwarding requires its own qualification under NH-FR-001. |
| Operator API configuration and validation | Partially implemented | NOS supports optional per-world `operator_auth` and named environment variables. World authorization uses shared-account identity and world-scoped capabilities. The baseline lacks a Developer Console opt-in and developer identity policy. |

Reviewed entry points include [WorldHost.cs](../../server/Nighthaven.World/Hosting/WorldHost.cs), [OperatorAuthentication.cs](../../server/Nighthaven.World/Hosting/OperatorAuthentication.cs), [NodConsole.cs](../../server/Nighthaven.World/Hosting/NodConsole.cs), [ServerCommandHelp.cs](../../server/Nighthaven.World/Hosting/ServerCommandHelp.cs), [ManagedServices.cs](../../server/Nighthaven.World/Hosting/ManagedServices.cs), [ManagedChildHealth.cs](../../server/Nighthaven.World/Hosting/ManagedChildHealth.cs), [GmAuthorizationRepository.cs](../../server/Nighthaven.Accounts/GmAuthorizationRepository.cs), [OperatorPasskeyStore.cs](../../server/Nighthaven.World/Hosting/OperatorPasskeyStore.cs), [OperatorPrivateFile.cs](../../server/Nighthaven.World/Hosting/OperatorPrivateFile.cs), and the [GM provisioning guide](../../tools/Nighthaven.GmProvisioning/README.md).

### Existing endpoint inventory

Operator routes use the configured world HTTPS loopback port and require the pinned client certificate. The separate health port serves read-only liveness and readiness. The pre-increment snapshot below describes route behavior. Server route declarations and the authorized catalog provide the current contract.

| ID | Method and route | Inputs and results | Authorization and effects |
| --- | --- | --- | --- |
| OP-STATUS | GET `/internal/operator/status` | No parameters. JSON contains world, operator, process ID, readiness and dependency states. | Certificate identity. Read-only and no GM audit entry. Wrong listener returns 404 if TLS allows the request. |
| OP-DIAGNOSTICS | GET `/internal/operator/diagnostics` | Optional `after` nonnegative sequence and `limit` 1–256, default 50. JSON reports process and instance IDs, uptime, resource use, delivery counters, and events. Invalid cursor or count returns 400. | Certificate identity. Read-only and no GM audit entry. |
| GM-AUTHORIZATION | GET `/internal/operator/gm/status` | No parameters. JSON reports world, operator, role, authorization version, and capabilities. 403 for an unlinked or unauthorized account. 503 when the authority cannot be read. | Configured authority and the certificate's current grant on the addressed world. Read-only. |
| GM-COMMAND | POST `/internal/operator/gm/commands` | JSON object with `command` of `status`, `duty_on`, or `duty_off`. When managed native commands are enabled, `approve_native_duty` accepts a separate eight-character uppercase hexadecimal `reference` field. Body limit 512 bytes. Requires `X-Nighthaven-Operator-Action: gm-command`. The optional `X-Nighthaven-Gm-Session` header carries the duty token. Success reports `request_id` and duty state. Duty entry returns the secret token directly to the invoking client. Errors use an `error` code and a request ID when the command reached the audited decision. | Valid loopback authority and same-origin if supplied. Live `gm.duty` and world grant. Configured WebAuthn proof gates entry and game-duty approval. Audited decisions fail closed when audit storage fails. Entry, exit, and approval mutate state. 400 invalid request, 403 denied or proof required, 409 conflict, 429 throttled, 503 unavailable. Limit 20 requests per 10 seconds per certificate, eight concurrent globally per endpoint instance, one in flight per certificate. |
| OP-CONSOLE | GET `/internal/operator/console`, `/style.css`, and `/commands.js` under the same prefix | HTML, stylesheet, and script assets for the browser command console. | Certificate identity and configured GM authority. Assets use restrictive content security and no-store policies. Console actions use GM-COMMAND. |
| OP-WEBAUTHN-UI | GET `/internal/operator/webauthn` and `/internal/operator/webauthn/client.js` | Browser enrollment and verification assets. | Feature enabled and pinned certificate at HTTPS `localhost`. |
| OP-WEBAUTHN | POST `/internal/operator/webauthn/{register\|verify}/{begin\|finish}` | Begin accepts an empty body and returns ceremony JSON. Finish accepts the bounded credential response JSON and returns 204 on success. Verification supplies a secure, HTTP-only, same-site proof cookie scoped to GM commands. | Enabled feature, pinned certificate, exact `localhost` origin and `X-Nighthaven-Operator-Action: webauthn`. Enrollment persists a public credential and verification creates a short-lived, single-use proof. 400 invalid ceremony, 403 incorrect origin or header, 409 enrollment conflict, 503 unavailable. |
| WORLD-HEALTH | GET `/health/live` and `/health/ready` on the world health listener | JSON world/process identity and readiness, including dependencies where applicable. Ready returns 200 or 503. | Loopback health monitoring. Public to the local health consumer, with no administrative authorization. |
| CHILD-HEALTH | GET `/health/ready` on a managed child health listener | HMAC proof of readiness with an ephemeral challenge. Ready returns 204, unavailable returns 503, missing or invalid challenge returns 404. | Supervisor-to-child protocol owned by NOS and the world host. Distinct from the Operator API. |
| NOD-STATUS | GET `/api/status` on the NOD dashboard listener | Read-only aggregate JSON from configured world health checks and event logs. | Local dashboard. The Operator API remains independently authenticated. |

Existing automated evidence covers world health, isolated TLS, invalid certificates and cross-origin requests, revoked or wrong-world authority, missing access, GM transitions, proof replay, and audit failure. Live qualification requires a provisioned Grease-Monkey operator listener. [MySQL readiness fixtures](../../tests/Test-MySqlReadiness.ps1) [Duty and audit smoke test](../../tests/Nighthaven.GmCommands.Smoke/Program.cs) [WebAuthn fixture](../../tests/fixtures/operator_passkey.py) [Dashboard test](../../tests/Test-NodDashboard.ps1)

## Initial increment contract

The NOD terminal presents registered operations and uses a typed, loopback-only HTTPS adapter. The server catalog describes the operations available to the caller under its current certificate and grant. The client sends requests through its compiled allowlist, using route constants shared with the server. Before a duty change, the terminal verifies the configured world's identity. Its `X-Nighthaven-Expected-World` header lets the GM command endpoint reject a mismatched world before dispatch. [DeveloperOperatorEndpoints.cs](../../server/Nighthaven.World/Hosting/DeveloperOperatorEndpoints.cs) [OperatorApiPaths.cs](../../server/Nighthaven.Diagnostics/OperatorApiPaths.cs) [OperatorClient.cs](../../tools/Nighthaven.Nod/OperatorClient.cs) [OperatorShell.cs](../../tools/Nighthaven.Nod/OperatorShell.cs)

| ID | Method and route | Contract |
| --- | --- | --- |
| OP-DEVELOPER-CATALOG | GET `/internal/operator/developer/catalog` | Requires Grease-Monkey testing, the enabled Developer Console, API discovery, and a pinned certificate with developer access. Accepts an empty body and zero query parameters. Returns `schema_version`, `request_id`, `world_id`, and `operations`. Each operation describes method, path, parameters, request schema and example where applicable, expected HTTP statuses, capability and session requirements, audit, rate limits, replay, effects, and world restrictions. Live authorization filters out GM operations the caller cannot exercise. |
| OP-DEVELOPER-STATUS | GET `/internal/operator/developer/status` | Same developer access, with discovery optional. Accepts an empty body and zero query parameters. Returns `schema_version` and `request_id`, world and instance identity, version, build ID, Git revision when embedded, startup information, uptime, API and world readiness, enabled capabilities, operator certificate validity and account association, passkey enrollment and proof-issuance status, and live GM grant status including its denial reason, capabilities and version. |

Both GET routes enforce the configured HTTPS loopback port, certificate, optional origin, and expected world when supplied. They return 404 when unavailable to the caller, 400 for invalid inputs, and 429 when throttled. A certificate may make up to 20 requests in 10 seconds across both routes, with up to four concurrent developer requests per instance. The success and authorized error responses correlate through `request_id` and `X-Nighthaven-Request-Id`. These two routes are read-only, require no duty session, and record no GM command decision. A proof-issuance status reports a server observation for the certificate. The protected browser retains the proof cookie.

The catalog covers the terminal's registered operations. The protected browser owns the WebAuthn ceremony workflow. The existing GM command endpoint also reports `remaining_seconds` when an HTTPS duty session is active. Its `status` operation writes an audit entry and refreshes inactivity for a matching active session. Performing status again can repeat these effects. Duty entry, exit and in-game approval require a separate terminal confirmation for every execution.

## Grease-Monkey setup and walkthrough

Use an owner-approved client certificate with a client-authentication purpose and access to its private key. Configure a server certificate trusted by the terminal and valid for `localhost`. Use the certificate's SHA-256 leaf fingerprint for the server pin, and the shared account's hexadecimal reference to associate the operator with their provisioned GM grant. The Developer Console can inspect identity without a GM grant. [Operator certificate setup and Windows secret provisioning](../development/managed-server-startup.md) [Operator diagnostics and GM authority](../development/operations-tools.md#operator-diagnostics-and-gm-authority)

In the protected local operator YAML, configure the following alongside the existing server certificate and GM reader. Replace the pin and account-reference placeholders.

```yaml
method: piv_mtls
port: 10087
server_certificate: operator-server.pfx
password_env: NIGHTHAVEN_OPERATOR_PFX_PASSWORD
webauthn: true
developer_console:
  enabled: true
  api_discovery: true
  diagnostics: true
operators:
  - id: developer_operator
    certificate_sha256: 'REPLACE_WITH_64_HEXADECIMAL_DIGITS'
    account_ref: 'REPLACE_WITH_HEX_SHARED_ACCOUNT_ID'
    developer: true
```

Add the local `operator_auth` YAML path to the existing Grease-Monkey NOS inventory entry. Add the operator certificate password variable and the configured GM reader password variable to that entry's environment allowlist. Provide their values through the protected launching environment and keep the reader limited to the shared GM authorization view. Add `"operator_port": 10087` to the matching world in the local NOD dashboard configuration. The operator port must be unique and separate from health ports. `api_discovery: false` disables the catalog and explorer. `diagnostics: false` omits diagnostics from the developer catalog and preserves the existing certificate-protected diagnostics route.

Build NOD and open the operator terminal with the SHA-1 or SHA-256 thumbprint of the certificate in your Windows Personal store.

```powershell
dotnet build tools/Nighthaven.Nod --configuration Release
dotnet tools/Nighthaven.Nod/bin/Release/net10.0/nighthaven-nod.dll --config C:/Nighthaven/dashboard.json --operator grease_monkey --certificate YOUR_THUMBPRINT
```

For an approved file-based client certificate, use `--client-pfx <path>`. The terminal masks the PFX password prompt. Append `--server-ca <pem>` to select a dedicated trust root for the world HTTPS connection.

1. Run `identity`, `status`, and `explore` to verify the certificate, world readiness, and scope of the catalog.
2. Run `describe diagnostics`, `preview diagnostics limit=5`, then `call diagnostics limit=5`. Inspect the HTTP status, elapsed time and JSON. Use `history`, `show <n>` and `copy <n>` to review or copy a sanitized exchange. `replay <n>` repeats a replayable operation.
3. Run `gm authorization` and `gm status` to confirm the world grant and duty separately. For a controlled duty test, enter `gm on`, confirm, check the remaining time with `gm status`, then use `gm off` and verify the resulting request IDs in the world GM audit journal. When the instance requires WebAuthn, use the existing HTTPS browser console for passkey verification and duty activation during this increment. Its duty session stays in that console. [Passkey and duty workflow](../development/operations-tools.md#operator-diagnostics-and-gm-authority)

Use disposable tests for invalid bodies, missing headers, cross-origin attempts, revocation, concurrency, and throttling. Leave live negative mutation testing and Nighthaven promotion for owner-approved sessions.

## Related browser console

[NH-GM-WEB-001 — Interactive Browser-Based Game Master Console](NH-GM-WEB-001.md)
adds a typed terminal beside the world-hosted duty controls. It shares the existing
Operator API, reports GM authority separately from world readiness, and keeps
WebAuthn verification in the protected browser. Both requests remain open for
owner acceptance and installed Grease-Monkey verification.

## Persistent requirements register

The parent priority is P0. Individual rows distinguish implementation, operational integration, validation, and owner acceptance. **Pending** in the owner column is a status only the owner can change. Consider a fixture pass evidence for its validation row and a live Grease-Monkey run evidence for deployment.

| ID | Priority | Requirement and acceptance evidence needed | Dependencies and relevant sources or tests | Implementation | Operational integration | Validation | Owner |
| --- | --- | --- | --- | --- | --- | --- | --- |
| NH-EFR-001-R0001 | P0 | Establish audited endpoint and capability baseline with evidence-based status and gaps. | WorldHost, NOD, NOS, NDT, GM Provisioning, account and authorization services, existing fixtures. | Implemented | Register in repository | Source/configuration reviewed | Pending |
| NH-EFR-001-R0002 | P0 | Preserve lifecycle and provide a requirements register, milestone history, and owner-only closure. | This document and owner decisions. | Implemented | Register in repository | Lifecycle recorded | Pending |
| NH-EFR-001-R0003 | P0 | Authorized machine-readable discovery lists registered API method, purpose, authorization, parameters, headers, body schema, examples, errors, audit, and effects. Verify denied and wrong-world visibility. | DeveloperOperatorEndpoints, OperatorAuthentication, live GM authority, HTTPS integration tests. | Implemented for registered operations | World host integration and Grease-Monkey opt-in | Increment verification pending | Pending |
| NH-EFR-001-R0004 | P0 | Deliver a usable native NOD Developer Console with interactive commands, structured operations, explorer and diagnostics. Verify the intended entry point and contextual help. | NOD Program, OperatorShell, authorized endpoint catalog and terminal workflow tests. | Implemented for current operations | `nighthaven-nod --operator` | Increment verification pending | Pending |
| NH-EFR-001-R0005 | P0 | Compose requests from the catalog, validate inputs, preview safe requests, inspect structured status and errors, display duration and correlation, copy sanitized results, maintain session-local history and support safe replay. | OperatorShell, OperatorClient, request validation, redaction and history tests. | Implemented for registered inputs and JSON shapes | Terminal provides 20-entry session-local history | Increment verification pending | Pending |
| NH-EFR-001-R0006 | P0 | Separate the presentation from one HTTPS transport adapter for certificate selection and validation, session secret handling, health, request serialization, and errors. Verify direct API clients share the same endpoint controls. | OperatorClient, OperatorShell, OperatorAuthentication, GmCommandEndpoints, TLS and transport tests. | Implemented for native NOD operations | Native client uses world Operator API directly | Increment verification pending | Pending |
| NH-EFR-001-R0007 | P0 | Display server build and runtime identifiers, startup and uptime, capabilities and events, operator identity, certificate state, account linkage, authorization, passkey state, duty and readiness as distinct facts. Verify diagnostic redaction. | DeveloperOperatorEndpoints, OperatorPasskeyStore, GmAuthorizationRepository, diagnostic assertions. | Implemented through identity, status, diagnostics and GM status | Developer certificate policy and terminal UI | Increment verification pending | Pending |
| NH-EFR-001-R0008 | P0 | Expose status, duty entry and exit, passkey completion, expiry, error and audit correlation in NOD. Consequential actions require explicit confirmation. Verify secrets stay out of previews, history, and logs. | GmCommandEndpoints, GmDutyCommands, GmCommandAudit, OperatorPasskeyEndpoints, GM smoke and API/UI tests. | Partial while native passkey completion is open | Terminal actions and in-memory session with separate protected browser flow for WebAuthn | Baseline fixtures passed, increment verification pending | Pending |
| NH-EFR-001-R0009 | P0 | Exercise failure cases in disposable tests covering authentication, capability and world denials, invalid body/operation/headers, expiry, revocation, concurrency, throttling, correlation, readiness and structured errors. | Test-MySqlReadiness.ps1, Test-GmOperatorCommands.py, WebAuthn fixture, duty smoke tests. | Partial | Existing test harness | Baseline protections exercised, new test matrix pending | Pending |
| NH-EFR-001-R0010 | P0 | Expose authorized online player, authenticated character-session, world/map, position, and heading inspection with trustworthy evidence of data freshness. | DiscoverySession, position services, capability design, native protocol qualification where needed. | Under investigation | World-side primitives only | Scope-specific validation pending | Pending |
| NH-EFR-001-R0011 | P0 | Expose world-scoped static NPC inspection, placement validation and capture, with durable staging and targeted tests. | CityStaffRuntime, NativeSlashCommands, NH-FR-001, world capability design. | Under investigation | Native rehearsal only | Existing synthetic fixture evidence, HTTPS pending | Pending |
| NH-EFR-001-R0012 | P0 | Provide per-instance console and discovery configuration, diagnostic level, command restrictions, rate and session policy, audit retention, capability isolation, and secure usable provisioning. Verify startup, disabled defaults, and independent worlds. | OperatorAuthentication, WorldHost, world YAML, NOS inventory, protected audit data, configuration tests. | Partial. Developer, discovery and catalog diagnostics settings added. Dedicated console and API policy controls remain open. | Existing per-world mechanisms and developer certificate policy | Baseline fixtures passed, increment verification pending | Pending |
| NH-EFR-001-R0013 | P0 | Keep the independent native slash and HTTPS adapters on shared authorization/duty/audit services. Preserve existing trusted ingress and world isolation in regression tests. | NativeSlashCommands, GmDutyCommands, GmCommandAudit, Test-MySqlDiscovery.ps1, NH-FR-001. | Partial | Existing shared duty and audit services | Candidate native transport tested with fixtures | Pending |
| NH-EFR-001-R0014 | P0 | Run the authorized NOD workflow on a provisioned Grease-Monkey instance, confirm read-only defaults and trusted credentials end to end, and record owner acceptance before any Nighthaven promotion. | NOS operator configuration, trusted server and operator certificates, least-privilege authorization reader and optional passkey registration. | Planned | Blocked on installed deployment prerequisites | Pending live walkthrough | Pending |

## Outstanding work

- Complete native passkey-backed duty activation without exposing or transferring browser proof material. For now, the existing secured browser ceremony completes passkey-protected duty in the browser session.
- Add authorized online player and character inspection, plus privileged NPC placement validation and capture through shared world services. Confirm position and heading freshness for managed sessions. Track unresolved real-client behavior under [NH-FR-001](NH-FR-001.md).
- Complete independent Operator and GM Console availability controls and API policy tuning, along with dedicated regression checks for rate limits and concurrent requests against the real world endpoint.
- Provision the installed Grease-Monkey operator listener and matching NOD entry, then complete the live walkthrough with the owner's intended certificate provider. Keep the fixture result and live rollout evidence separate.

## Implementation history

| Date | Milestone | Outcome |
| --- | --- | --- |
| 2026-12-02 | Phase 0 audit and requirements register | Recorded source-level routes, enforcement and fixture evidence, identified the missing native frontend and deployment configuration, and left the parent request OPEN. |
| 2026-12-02 | Baseline regression | Existing built artifacts passed 12 NOD dashboard checks, the browser console UI test, and 18 GM duty and audit smoke assertions. |
| 2026-12-02 | Initial Developer Console | Added the authenticated catalog and status routes, typed HTTPS adapter and world guard, native terminal workflows and Grease-Monkey setup. World and NOD Release builds completed with zero warnings. The disposable Grease-Monkey suite passed 61 MySQL and HTTPS integration checks, including authorization-filtered discovery, native terminal diagnostics, confirmation, sanitized history and replay, existing WebAuthn, and native game duty. Installed-instance verification and owner acceptance remain pending. |
