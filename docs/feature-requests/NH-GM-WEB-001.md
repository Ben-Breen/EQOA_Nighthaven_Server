# NH-GM-WEB-001 — Interactive Browser-Based Game Master Console

**OPEN · High priority · Grease-Monkey first**

Parent [NH-EFR-001](NH-EFR-001.md) · [GM security requirements](NH-SEC-GM-001.md) · [In-game duty](NH-FR-001.md)

The browser implementation and disposable verification are complete for the initial command set. Installed-world qualification and owner acceptance remain open. Only the project owner may close either request.

## Objective and operator workflow

Let a certificate-authenticated operator check the world, verify GM access and manage browser or game duty from NOD. The read-only dashboard links to the world's separate loopback listener at `https://localhost:<operator_port>/internal/operator/console`. Keep the listener private. The world serves the page, CSS and one script with no-store, same-origin resource policy and restrictive CSP. Without a configured authority it serves only the operator status view.

1. Open the intended world with the pinned client certificate. Confirm the world and operator IDs. The connection panel reports the world and its dependencies independently of the GM grant.
2. Use **Refresh status** to check current GM access and this tab's duty. Use **Verify security key** when requested. Complete verification in the linked localhost tab and retry the original action.
3. Use the buttons or terminal. Confirm typed changes for the displayed world. End browser duty with **Leave duty** before closing the tab. For game duty, use the game session's own `/gm duty off`.

## Commands and dependencies

| Input | Operation | Effect |
| --- | --- | --- |
| `help`, `?`, `help duty` | Local | List supported commands or explain a topic. |
| `clear` | Local | Erase the visible transcript and recall history. |
| `world status` | GET `/internal/operator/status` | Show identity, readiness and reported dependencies. |
| `gm authorization` | GET `/internal/operator/gm/status` | Check the active world grant and `gm.duty`. This read does not activate duty. |
| `status`, `gm status`, `duty status` | World status followed by POST `status` | Audit the check and refresh inactivity for a matching session. |
| `gm duty on`, `gm duty off` | POST `duty_on` or `duty_off` | Start or end this tab's duty. The server determines the lifetime and idle limit. |
| `gm approve <reference>` | POST `approve_native_duty` | When enabled, submit eight hexadecimal digits within two minutes of the linked game's `/gm duty on`. This changes only game duty. |

The `gm` and `/gm` prefixes are optional. Enter runs a command, Up and Down recall up to 40 recognized commands, and Escape resets the input. Suggestions and help come from the command list. The transcript retains at most 100 entries. Invalid text and approval arguments never enter recall or output. The command log renders plain text.

[NodBrowserTerminal](../../server/Nighthaven.World/Hosting/NodBrowserTerminal.cs) parses input and calls the same controller as the buttons in [NodConsole](../../server/Nighthaven.World/Hosting/NodConsole.cs). [NodConsoleApi](../../server/Nighthaven.World/Hosting/NodConsoleApi.cs) accepts only registered operations. All POSTs use `/internal/operator/gm/commands` with the action and expected-world headers. No raw command, URL, SQL, shell or file operation is accepted. Add a typed server handler, capability checks, auditing and negative tests before extending the browser list. Location, travel, summon, zone, events, spawning, item grants and character edits remain outside this browser release.

## Security and lifecycle

The pinned certificate, associated account, verified MySQL server and live world grant determine authority. Display names, tags and colors confer no access. The server validates arguments, enforces per-certificate throttling and concurrency limits, checks authorization on each command and requires the configured single-use WebAuthn proof for entry and approval. The protected audit append precedes a successful duty change. Enrollment and verification remain in the existing WebAuthn flow.

The duty token stays inside the script closure and travels in the protected command header. GETs carry no duty header. No credential, proof or history is written to browser storage by the console. The countdown uses server-reported remaining time, with the entry lifetime as fallback. It makes no background requests. Refreshing can extend inactivity only within the server's absolute limit. A grant change, authority loss, restart, replacement or expiration can invalidate duty. Leaving the page discards local proof, including a late entry response. Only a successful exit or server-side invalidation ends server duty.

## Diagnosing duty failures

The previous browser grouped distinct 503 decisions into “Status unavailable,” conflated malformed JSON with connection failures, and used only the entry lifetime. A status response with `on_duty: false` after restart also looked like ordinary off-duty state. The updated console shows the HTTP result, recognized diagnostic code and validated request ID when available. Correlate audited decisions by request ID in the protected journal. Read-only requests and pre-dispatch failures may have no audit row. Never share headers, raw payloads, private files or account records.

| Observation | Recovery |
| --- | --- |
| Access denied · 401/403 | Check certificate association and `gm.duty`. A missing active grant reports **Not authorized for this world**. Verify the selected world. |
| Security key required | Verify on localhost and retry the intended action with a fresh proof. |
| Duty session expired | Enter duty again. The server identifies a timed expiry only for the matching token. |
| Reauthentication or duty activation required | Refresh after a restart, replacement or invalid session. Verify access before re-entry. |
| GM authority unavailable · 503 | Check reader availability, TLS chain and loopback address, expected MySQL UUID, schema identity and read access to the active authorization view. |
| GM audit subsystem unavailable · 503 | Check protected owner and permissions, free space and the final complete journal record. Preserve the journal for review. |
| GM command endpoint unavailable · 404/405 | Check the operator port, authority configuration and server version. |
| Command in progress or rate limited · 409/429 | Wait for the other request or the ten-second rate window. Invalid game references require a fresh request. |
| Operator request timed out | Check the listener and refresh status before retrying. Each request has an eight-second deadline. |
| Unexpected server response | Reload the console and check the deployed API version. |
| World connection unavailable | Check the private HTTPS listener, trust chain and client certificate. |

### Installed Grease-Monkey observation on 2026-12-17

Read-only mTLS checks returned HTTP 200 for world status and the existing script, and HTTP 503 for GM authorization. The associated certificate matched. The journal parsed, ended in a newline and had the expected private access rules, including write permission. It contained 27 `authority_unavailable` decisions. No live write test was performed.

The configured reader failed during TLS authentication. The presented MySQL certificate was within its validity dates but failed the configured CA chain check and the `127.0.0.1` address check. This explains the observed reader failure. The reason for the certificate change, the grant behind the failed TLS connection and the cause of every historical occurrence remain unverified. An isolated mismatched-CA test reproduced healthy world readiness and both GM endpoints failing closed.

**Next milestone** — Restore the intended MySQL server certificate and chain for the GM reader's loopback address in a controlled maintenance window. Keep full verification enabled. Require a successful read-only grant check before a supervised Grease-Monkey duty cycle with the installed key. See [operator setup](../development/operations-tools.md#operator-diagnostics-and-gm-authority). No database, certificate, launcher or deployment settings changed in this increment.

## Milestones and verification

| Milestone | Evidence on 2026-12-17 |
| --- | --- |
| Inspect baseline and package | PASS. Installer dry run matched `main`. Adapted the proposal directly to use one request handler, validated identity and redacted history. |
| Distinguish authority, audit and session failures | PASS. 20 GM command smoke checks and 10 disposable restart and TLS checks, including rejection of old tokens, invalid bodies, wrong-world and unlinked accounts, and command throttling. |
| Preserve the controls and add a typed terminal | PASS. Two button and status tests and 27 terminal tests cover dispatch, confirmation, expiry, denial, recovery, secrecy and malformed replies. |
| Build and integrate | PASS. Release World and NOD builds, NOD operator client and Discovery smoke tests, 12 dashboard checks and 76 disposable MySQL and directory checks including WebAuthn, revocation and game approval. |
| Browser exercise | PASS. One-off automated headless Chrome session against disposable mTLS worlds. Checked typed and button duty cycles, history, help, rejected commands, layout at 320–1280 CSS pixels and the TLS failure display. |
| Installed rollout, physical key and PCSX2 | NOT RUN. The installed grant check failed with 503. No deployment or gameplay compatibility claim. |

Run from the repository root with the .NET SDK, Node, PowerShell 7, MySQL 8.4 and the repository's Python fixture dependencies. Use only disposable environments for negative tests.

```powershell
dotnet build server/Nighthaven.World --configuration Release
dotnet build tools/Nighthaven.Nod --configuration Release
node --test tests/Test-NodConsoleUi.js
node --test tests/Test-NodBrowserTerminalUi.js
dotnet run --project tests/Nighthaven.GmCommands.Smoke --configuration Release
dotnet run --project tests/Nighthaven.NodOperator.Smoke --configuration Release
dotnet run --project tests/Nighthaven.Discovery.Smoke --configuration Release
./tests/Test-NodDashboard.ps1
./tests/Test-MySqlReadiness.ps1 -GmAuthorityRestart
./tests/Test-MySqlReadiness.ps1 -NodOperator -NativeDiscovery
git diff --check
```
