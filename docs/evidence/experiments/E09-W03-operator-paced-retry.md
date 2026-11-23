# E09-W03 — operator-paced initialization retry

November 16, 2026. **Prepared and offline-checked; live result pending.** W03 preserves W02's synthetic initialization candidate, patch, source card, endpoints, advertised Nighthaven label and news body. The Grease Monkey/news follow-up remains deferred until a successful world-entry review.

**Result update:** the [W03 loading-boundary review](../interpretations/e09-w03-loading-boundary-20261116.md) records initialization delivery/ACK, a loading screenshot and no readiness/world placement. Closure/restoration passed. The opening pending statement describes preparation only.

## W02 boundary motivating the retry

**CONFIRMED — reference, restricted lab records:** W02 session `E09-W02-20261116T235317641Z` closed normally and restored all six recorded states, removed its containment guard and retained unchanged host uplinks. The outer envelope restored Technitium from Running to Running. This is not a successful client world-entry result.

The shard helper recorded 156 received datagrams and two responses. Its first two events sent the discovery version and server-list candidates. Events 3–155 were rejected as `Continuation outside profile`; the captured shape is an F9 keepalive with sequence 3 and body `12` on discovery UDP/10070. The last event was a reset. This failure occurred before selected-server/world initialization; it does not test the initialization transform or demonstrate a world-load timeout. Full capture correlation remains a separate result-review task.

## W03 changes and limits

- Remove the discovery context's 120-second expiration and selected-server context's 240-second inactivity expiration. Context identity, ownership and sequence checks remain.
- Remove the 150-second menu/endpoint-readiness deadline. The readiness marker remains mandatory before Play/network activation; taking time at EULA/menu no longer expires that wait.
- Keep listener accept, request-read, request-idle, whole-session and network-phase lifetimes disabled. Correct stale manifest values which still said 20/3 seconds despite zero/unlimited runtime receiver defaults.
- Acknowledge only the observed discovery F9/sequence-3/body-12 keepalive shape, including identical retries, with received reliable sequence 3. This is a transport receipt, not application acceptance or a changed server advertisement.
- Preserve short I/O polling and bounded startup/recovery operations so a stopped process or operator Close can be detected and cleanup can finish. These are not operator pacing limits. Retain framing, byte/datagram/resource bounds and the existing initialization retransmission policy. Built-in game-client timeouts are not disabled by this runner change.

**NIGHTHAVEN DECISION:** the guest experiment stays open until the operator closes the lab, unless an actual containment/process/protocol/resource failure requires stopping. “No timeouts” here means no harness session, menu-readiness, listener or conversation-inactivity expiry; it is not a claim that every OS operation or the original client waits forever.

## Checks performed

- 100 Python test executions passed, including delayed-conversation tests with a synthetic clock advanced by days, strict keepalive/duplicate checks, and the unchanged initialization fixture tests. Discovery also includes imported WorldTests, so this execution count is not a claim of 100 distinct test definitions.
- 119 synthetic PowerShell core checks and eight mocked live-envelope recovery checks passed.
- Frozen W03 package validation and read-only MySQL/character-schema readiness passed.
- Replayed the first four saved W02 discovery requests offline: the startup/list requests were handled and both previously rejected keepalive requests received transport receipts. No credentials or startup payloads are included in this document.
- Initialization fixture remains 255 synthetic bytes, SHA-256 `da35fe24be7402dfdd68142cbaeb34a0202e4cfe56bf3fc61763e414285b28c0`; exact independent consumption remains checked. W03 manifest SHA-256 at preparation: `30aab6389b08319753be9ce9ea6d461cb800bcdaa67de4bd253f83ea0742d213`.

Private operator entry: `.nighthaven-e01-lab/Run-W03.ps1`, using the same production-DNS stop/restore envelope and qualified inner service path. No frozen W02 source was edited. No database reset, gameplay persistence or new content was introduced. No commit or push is part of this retry.

## Live acceptance remains open

Capture before Play. Select the verified lab profile, log in, select Nighthaven and existing Ellessar, then Play/entry. Take F8 at the first stable world/loading/error result before moving; close normally. Review actual initialization sends, acknowledgements, readiness, visible guild vicinity, ground/camera observations and restoration separately. Client rendering, placement and application success remain **UNKNOWN** until observed; an ACK alone cannot complete them.
