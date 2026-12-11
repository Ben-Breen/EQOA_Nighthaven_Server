# Pass #5 — Client/Protocol Evidence Acquisition

This log starts at the October 25, 2026 checkpoint after documentation review `d63bea28`. See the [December 7 evidence closeout](#december-7-evidence-closeout) for the current status and remaining tests.

E00 review, 2026-11-08 (America/Chicago). The [N01 baseline closeout](evidence/interpretations/e00-n01-baseline-closeout-20261108.md) records three comparable unpatched cold starts with matching contained DNS observations and DNAS Error (-611). NH-E00 is complete for this PCSX2/TAP baseline. The earlier N02 clean-card comparison is complete in its separate scope, and the proposed online-host repetitions remain unrun. Earlier sections retain their dated checkpoint context.

## October 25 initial result

The first checkpoint registers static observations of the operator-supplied Frontiers ISO, PNACH, original STATION.PAK, and EQOA memory card. These observations inform the experiments; they are not packet captures or completed E00/E01 results. No original-client wire fact is promoted to CONFIRMED — client/protocol.

The inspected bootstrap has PCSX2 ELF checksum EEEE1FCC. Its export table identifies the patched entry as sceInetName2Address. The replacement writes a constant result without selecting a hostname. The original network library's address-to-text implementation identifies the numeric value as **5.161.217.188**. Earlier analysis reversed its raw memory bytes; that interpretation and the local generator were corrected. The card independently stores that same dotted address in eqahosts.txt, a Station endpoint record, and a NewsURL setting.

The archive on the disc has 25 records; the card's archive has the same 23 UI XML payloads and two modified configuration payloads. Those strings are configured candidates, not observed connections. Named DNAS exports support a strong static mapping of the bypass targets. The additional hook requests the memory-card path BASLUS-20744EQONLINE/SS; no such file or ENC name was found in the examined directory slots. Runtime card mounting and actual file selection are not established by those observations.

## Evidence and limits

- [Static artifact manifest](evidence/manifests/eqoa-frontiers-us-static-20261025.json): identities, hashes, offsets, verification methods, and storage limitations.
- [Interpretation ledger](evidence/interpretations/eqoa-frontiers-us-static-20261025.json): bounded hypotheses and required experiments.
- [Candidate profile](evidence/profiles/frontiers-us-eeee1fcc-pcsx2-lab.md): partial E00 provenance and explicit missing fields.
- [E00/E01 run card](evidence/experiments/E00-first-baseline.md): isolated setup, three baseline runs, stop conditions, and promotion rules.

No proprietary images, game bytes, memory-card files, patch code, generators derived from the external patch, BIOS files, credentials, raw captures, or account/session values are imported into this repository. These records contain independent technical descriptions and fingerprints only. Raw source availability/access/encryption is recorded honestly; this checkpoint does not certify a capture storage arrangement that has not been configured.

The operator selected an isolated copy of the PCSX2 setup, including separate settings and memory card. The original ISO remains the unchanged input. The modified supplied card must not be described as a pristine card merely because cheats are disabled. The initial copied-card profile and a clean-card control must remain separately identified. Capture readiness and actual runtime outcomes are recorded separately from setup readiness.

MOTD page-format compatibility is deferred. No database, architecture, gameplay, DNAS service, or wire implementation decision is made by this checkpoint. Sandstorm remains external research context, not a Nighthaven endpoint or dependency.

## Offline readiness observation

The isolated PCSX2 2.8.2 UI was opened, and the operator selected and started the game. A frozen local log snapshot identifies SLUS-20744/EEEE1FCC, the cloned EQOA-working-copy.ps2 card, bootstrap execution, local DNAS crypto initialization, memory-card ENC path attempts, and a WORDS.TXT read from the card. This is one offline readiness/control observation with networking and patches disabled in the selected configuration. It is not a packet capture, completed E00, successful online DNAS authentication, or proof of Station archive selection. Metadata and log fingerprint are in [P00 observation](evidence/manifests/eqoa-frontiers-us-p00-offline-20261025-001.json); raw log bytes remain outside Git. Controller setup was handled separately by the operator.

## Private capture adapter installed

The operator approved installation of a verified signed TAP driver. TAP-Windows 9.27.0.0 is installed as Nighthaven E00 TAP, using the isolated host address 198.18.0.1/24. At the recorded 2026-10-25 setup checkpoint, DHCP, forwarding, default routing, DNS, bridging, and Internet Connection Sharing were checked; the relevant adapter isolation checks passed. These historical checks do not certify current guest containment or capture coverage; recheck both before each run. The unavailable native NAT provider was handled by separately verifying WinNat stopped, rather than assuming a missing provider means zero NATs. The virtual link is Always Connected so Windows can apply its active static configuration. Existing physical adapters and source emulator/card/BIOS files were not modified by the setup.

[Setup metadata](evidence/manifests/eqoa-frontiers-us-tap-lab-20261025.json) records this environment change. Exact device/package removal details and administrative logs remain in the local lab receipt. Retain the driver for upcoming captures; removal is deferred until the operator requests it. PCSX2 networking remains disabled, no capture has started, and E00 stays partial.

## 2026-10-27 E00 preparation update

The exact portable profile and configuration hashes are now identified in the [candidate profile](evidence/profiles/frontiers-us-eeee1fcc-pcsx2-lab.md). Operator execution verified an elevated capture context, TAP component enumeration, and a separate EFS-encrypted raw directory with operator/SYSTEM-only access. An initial helper overstated NAT verification after an unavailable query; the original output is retained with a correction and independent stopped-driver/service observations. A preparation boot without capture was closed normally and is excluded from R01–R03; the approved original card is still available for fresh clones.

The [run card](evidence/experiments/E00-first-baseline.md#tap-capture-boundary--source-evidence-runtime-result-still-unknown) records a new PCSX2 source finding: internal DNS can use the host resolver before TAP output, and intercepted DHCP/DNS can be invisible to TAP capture. Stopping the wildcard Technitium listener is authorized, including restoration, but does not by itself close the host-resolver path. A bounded fully offline operator session is being prepared; temporary host-network interruption requires separate authorization. No baseline capture or network-disconnection action has occurred. E00 remains incomplete and E01 has not started.

## 2026-10-28 E00 collection review

The operator collected session `E00-20261028T010947216Z`: R01–R03, all explicitly **fully offline modified-card controls**, with capture before boot, fresh frozen inputs and normal closure. [Sanitized manifest](evidence/manifests/eqoa-frontiers-us-e00-offline-20261028-001.json) and [review](evidence/interpretations/eqoa-frontiers-us-e00-offline-20261028-001.md) register raw hashes and 14 reviewed screenshots. All 135 manifest references match actual sizes/hashes; all 73 raw files report EFS encryption and operator/SYSTEM-only Allow ACLs. No raw bytes, logs, screenshots, card/BIOS content or credentials were added to Git.

All three show EULA, the saved PS2 network configuration **EQOA 2** and a later failure/disconnected result. Twenty host-source UDP frames appear in R01; one non-host-source ARP request appears in each run. Guest origin is INFERRED, full guest/DNS visibility is UNKNOWN, and no EQOA opcode or endpoint requirement is established. This is a TAP-component capture with host traffic, not proven guest-only coverage. Exact button-input timing and some intermediate screenshots were not collected.

The helper recorded full restoration at `01:20:20Z`; the later recovery attempt made no changes and incorrectly threw on an already-restored state. That reporting bug was corrected locally and isolated branch/syntax checks passed; no guest rerun is needed for it. The latest review confirms PCSX2 closed, fail-closed INI and administratively enabled physical adapters. Technitium now reports Stopped, differing from the earlier restoration observation; the intervening cause is UNKNOWN. No current network/service state was changed during this review.

## N01 corrected-address/DNS result — 2026-10-28 local time

[N01 result](evidence/interpretations/eqoa-frontiers-us-e00-n01-20261029-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e00-n01-20261029-001.json) register session `E00-N01-20261029T004029603Z`. The run closed normally with five screenshots; all 84 manifest file references match hashes/sizes and all 58 raw files report EFS encryption. Guest IPv4 `198.18.0.2` and bidirectional local DNS are established for this emulator profile. The capture also shows queries to the legacy DNS address, with no external reply; the effective selection mechanism is UNKNOWN. Local DNAS-associated hostname queries received REFUSED, and the client displayed DNAS Error (-611). This identifies an E01 research target, not a successful DNAS exchange or a proven bypass requirement. Temporary DNS, capture, INI and adapter states were restored. Earlier failed attempts remain separate and do not count as repetitions.

## 2026-10-29 online-host containment qualification

The operator requested two unattended repetitions while keeping the laptop online. A [synthetic host-resolver test](evidence/interpretations/e00-online-host-resolver-boundary-20261029.md) first checked the proposed executable-only firewall boundary: both positive controls produced five TAP-local DNS queries, and the firewall-blocked phase also produced five. This is a host-runtime counterexample to that boundary, not a client/protocol fact or an external-delivery observation. Cleanup was recorded and checked; Wi-Fi remains up, PCSX2 is closed with networking disabled, and the temporary rules were removed. N02/N03 were not started. Stronger online-host containment remains a prerequisite; no DNAS/game implementation or architectural change follows from this result.

## 2026-10-30 earlier N02 clean-card collection

[Earlier N02 result](evidence/interpretations/eqoa-frontiers-us-e00-n02-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e00-n02-20261031-001.json) register `E00-N02-20261031T025049800Z`. The clean seed was cloned to the disposable working card; the source remained unchanged and the mount stayed stable. Six F8 images, guest IPv4, seven PTR questions and three local REFUSED replies are recorded. Queries went to `192.18.0.1` as well as intended `198.18.0.1`. The operator reports running the EQOA Frontiers in-game network configuration tool during capture, entering settings from memory. The exact saved DNS field is not decoded. The first-DHCP timer therefore cannot be equated to the later Play/profile activation.

The 90-second network-phase limit closed the guest normally. All 85 top-level manifest references (106 checks including embedded run references) match; all 58 session raw files remain EFS encrypted with restricted Allow ACLs. All 416 adapter samples during capture show both physical adapters Down; capture preceded launch and restoration passed. Prior pre-boot failures and the interrupted card-switch attempt remain separate. This is a scoped collection, not a same-profile N01 repetition, successful DNAS exchange or completed E01. No further run was started.

## Later October 30 N02 — corrected DNS and comparison

The later [manifest](evidence/manifests/eqoa-frontiers-us-e00-n02-20261031-002.json) registers `E00-N02-20261031T031431295Z`. The operator requested a five-minute window or earlier normal close. A separate v3 lab bundle passed 74 offline regression tests and removed the DHCP-based stop condition; existing isolation/recovery checks were retained. This run closed normally before the 300-second maximum. Eight screenshots, 30 frames, 89 top-level reference checks (112 including embedded run references), 60 encrypted restricted raw files and 350 safe capture-interval adapter samples are reviewed.

The [N01/N02 comparison](evidence/interpretations/e00-n01-n02-comparison-20261030.md) shows the latest N02 queried only `198.18.0.1`, asking both the PTR and DNAS-associated A question; N01 also queried the legacy resolver. Both received eight local REFUSED replies and reached DNAS Error (-611). The corrected-DNS run does not establish a successful DNAS exchange or a single-variable cause. The earlier N02 control is preserved, the seed remains unchanged, the mount stayed stable and restoration passed. No additional live run followed.

## October 31 E01 — lab PNACH and update-stage observation

The operator authorized a scoped E01 handoff using the existing N01/N02 evidence, retaining full E00's repeatability/provenance limitations and declining a third network baseline. The newer supplied PNACH matches the published artifact already registered in the static evidence. An independently encoded, guarded lab candidate omits the resource rewrite, memory-card loader and graphics changes; its source-informed provenance and unproven per-stub necessity remain explicit.

The [E01 review](evidence/interpretations/eqoa-frontiers-us-e01-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-20261031-001.json) register one authorized session, `E01-20261031T115857739Z`. Nine screenshots show DNAS **Status: Done**, update connection and an update error. The 21-frame TAP capture includes five SYN attempts to `198.18.0.1:7000`, with no TCP reply or application payload. HTTP and the missing-response cause remain UNKNOWN. This is scoped client/emulator evidence, not Sony authentication, a working service or proof that every patch write executed.

Seven bounded candidate checks and 82 offline harness tests passed before elevated readiness and the captured run. The prepared corrected-DNS N02 output was copied to a distinct disposable card. All 92 manifest-reference checks pass; 62 session files and three authorization/observer files remain restricted and EFS encrypted outside Git. Normal closure and a separate elevated read-only check verify rollback: original INI restored byte-for-byte, cheats/networking disabled, capture stopped, original DNS state and physical adapters restored, source ISO/cards/PNACH files unchanged. No additional unpatched boot occurred. Patch code, assets and raw captures remain outside the repository.

## October 31 E01 — receive-only TCP/7000 observation

After explicit new-run approval, session `E01-TCP-20261031T122522344Z` used the same prepared input and PNACH with one TAP-bound, guest-only receive tool. Its [result](evidence/interpretations/eqoa-frontiers-us-e01-tcp7000-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-tcp7000-20261031-001.json) record a completed TCP handshake and a 104-byte HTTP/1.1 GET for `/patch/eqoa/eqoa-frontierslive-update.xml.gz`. The socket destination is `198.18.0.1:7000`; the legacy domain remains only in the observed Host field. Listener bytes match the raw TCP payload. No application response was sent; an acceptable empty body or update manifest remains UNKNOWN.

Four screenshots, 26 frames, 92 reference checks, source preservation and normal closure are reviewed. All raw artifacts remain restricted/EFS outside Git. The listener/rule were removed before restoring uplinks; a separate elevated read-only check verifies their absence, idle capture and exact original-profile rollback. Ten receiver checks and 103 offline integration tests preceded the run. This is a completed bounded observation, not an updater or playable server. News/greeting behavior remains optional and deferred.

## October 31 E01-U01 — empty update response

The explicitly approved [E01-U01 result](evidence/interpretations/eqoa-frontiers-us-e01-u01-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-u01-20261031-001.json) record one 104-byte request, a pinned 57-byte HTTP200 response with zero body, TCP acknowledgment and a subsequent update-error screenshot. Account login was not reached. **INFERRED:** this exact response is insufficient in this client/emulator environment. Application parsing and the rejection cause remain UNKNOWN; this does not reject every empty-body variant. All 88 file-reference checks pass, restricted EFS raw storage and source preservation are verified, and separate elevated read-only rollback verification passes. No second run was started; news remains deferred.

## October 31 E01 — external online reference

The separately authorized [reference capture](evidence/interpretations/eqoa-frontiers-us-e01-reference-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-reference-20261031-001.json) record 27 TCP frames: the same initial request, HTTP200 with 463 gzip bytes decompressing to XML, then two plain-text Changes.txt exchanges. The operator reports account login; no screenshot independently verifies that screen. This is scoped patched-client/external-service evidence, not proof of a minimal Nighthaven contract. Raw content remains private. Capture/filter cleanup and unchanged Nighthaven profile are recorded; Box1's active card changed normally. A future manifest/Changes generator was suggested but explicitly deferred without implementation.

## October 31 E01-U02 — independent responder, post-update black screen

The [independent lab responder](../tools/ProtocolEvidenceLab/E01BootstrapResponder.ps1), [result](evidence/interpretations/eqoa-frontiers-us-e01-u02-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-u02-20261031-001.json) record an explicitly approved candidate implementation and isolated run. One authored gzip/XML response and two Changes responses were delivered/acknowledged. Eight images show Writing game data, then black screen; **account login is not confirmed** and no subsequent account-service connection was captured. The missing-authentication-service explanation remains UNKNOWN.110 harness checks,19 offline response checks,112 artifact references and independent elevated rollback verification pass. The standalone generator remains deferred; no broad server/account implementation was added.

## Current gate state

| Gate or experiment | State | Reason |
|---|---|---|
| Architecture Gate #2 | PASS carried forward | No architecture changes in this checkpoint. |
| Evidence Acquisition Gate | OPEN | Static evidence and reviewed offline-control collection registered; further targeted observation remains necessary. |
| E00 offline control R01–R03 | COMPLETE, scoped control only | Repetitions, integrity and screen/packet review complete; normal online startup and all-flow visibility are not established. |
| E00-N01 network qualification | PASS, one run | Guest address adoption and DNS exchange captured; client reaches the DNAS screen. Internal DHCP remains semantic-log evidence. |
| October 29 proposed online-host N02/N03 | NOT RUN / BLOCKED | Separate from the later offline clean-card N02. Executable-only resolver containment failed; a stronger boundary is required for an online host. |
| E00-N02 offline clean-card collection/comparison | COMPLETE, scoped observations only | Earlier setup control plus corrected-DNS run retained separately; latest run has stable working card, eight images and DNAS-stage DNS/error. No DNAS success or causal proof. |
| E00 | COMPLETE, contained N01 baseline | Three comparable cold starts and capture review complete. Pre-TAP visibility, normal online startup and hardware behavior remain unverified. |
| E01 | PARTIAL; account-login goal unresolved | Independent updater reaches the post-update loading stage. R01 does not establish that its resource change applied; no lab account-service connection observed. |
| E02–E11 | NOT RUN | Existing sequence and prerequisites remain in force. |
| Protocol Implementation Gate | CLOSED | No capture-backed framing/authentication/session evidence yet. |

Next: identify the post-update program/resource selection and transition failure from existing artifacts, then focused loader evidence if needed. U02 advances to Writing game data but does not establish account login or an authentication-service cause; manifest minimums remain open. Any further live response experiment requires new authorization. The November 8 E00 closeout accepts only the contained N01 baseline. The existing E01 limitations and implementation gate still apply.

## October 31 loader tracing preparation — no launch

[Box1 tracing plan](evidence/experiments/E01-Box1-loader-tracing.md) registers private EFS staging and a disabled debugger recipe. Console/file logging and targeted pause checkpoints replace reliance on developer-only trace channels or the empty memory-log handler. 16 private artifacts, unchanged source fingerprints and five synthetic preparation checks are verified. Active profiles remain unchanged; no emulator or capture was started. Actual breakpoint import/hits remain NOT RUN. The next separately approved guided comparison must validate tracing at entry before Play; no new lab run or broader implementation is authorized. Gate states above are unchanged.

## October31 operator-driven Box1 observation

[Result](evidence/interpretations/eqoa-frontiers-us-box1-trace-20261031-001.md): after a stopped UI-helper attempt, the operator drove a separately authorized run without a session timer and reports account login. Three updater exchanges match the prior reference semantically. The emulator log records a later TCP9735 connection attempt, outside the TCP7000 capture filter. Actual loader checkpoints/filenames remain unverified. Capture stopped; deferred INI restoration was completed and all ten original source fingerprints match. No further lab run occurred; E01 remains PARTIAL.

## October31 P01 — ready9735 probe receives no connection

[Result](evidence/interpretations/eqoa-frontiers-us-e01-p01-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-p01-20261031-001.json): unchanged updater plus guest-only receive-only9735 probe; operator-close run without a guest timer. Updater responses delivered; probe reports NO_CLIENT/zero bytes; all30 captured TCP frames use7000. Operator reports Loading without login, with no images. All102 references and independent two-port rollback verification pass. Cause remains UNKNOWN; next action is client loading/transition mapping, not speculative authentication. No retry occurred; existing broad gates remain unchanged.

## October 31 R01 — offline comparison and resource-only hypothesis

[Review](evidence/interpretations/eqoa-frontiers-us-e01-r01-20261031-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-r01-20261031-001.json): original bootstrap distinguishes Station and Client calls; the published loader hook is at the Client wrapper. Allocated card-directory inspection confirms replacement files in the frozen reference environment and their absence in the lab comparison baseline. One explicitly requested resource-only candidate adds three guarded data writes, retaining the prior DNAS/resolver instructions and updater/probe behavior. No loader or resource was imported.

The operator reports Loading followed by a memory-card loading box; login is not established. The capture has56 frames/31 TCP frames, all server7000; account probe NO_CLIENT.441 bounded emulator samples observe neither the assumed old filename nor its replacement: candidate effect INCONCLUSIVE, not a negative applied-patch result. Unknown bytes were hash-only; future private instrumentation preparation corrects that limitation while preserving the tested runner.95 references, restricted EFS storage and independent three-port/profile rollback verify. No automatic second run. Next: resolve the actual Station resource address/token before another candidate; broad gates stay unchanged.

## November 1 D01 — diagnostic channel works; intended stage not reached

[Review](evidence/interpretations/eqoa-frontiers-us-e01-d01-20261101-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-e01-d01-20261101-001.json): original loader diagnostics and33 call substitutions are observed; SUPPORT/MCERR/SETUP initialize, but Station/Client loading is not observed. Operator reports DNAS Connecting and a manual debugger pause/resume before normal close. Eight unanswered lab TCP443 SYNs were captured; updater/account listeners receive no client. The post-update target is BLOCKED, not complete; the harness INVALID_OR_BLOCKED label is retained.

An early diagnostic substitution precedes UTIL allocation; allocation/timing effects on fixed-address DNAS compatibility are a hypothesis, not a proved cause. DNAS replacement words were not sampled. Before any further run, preserve pre-UTIL startup and verify the working DNAS path before activating tracing.85 references and independent profile/three-port rollback verify. No further launch or operator prompt follows this review; broad gates are unchanged.

## November 1 offline account-endpoint path — no experiment

[Static investigation](evidence/interpretations/eqoa-frontiers-us-account-endpoint-static-20261101-001.md) and [manifest](evidence/manifests/eqoa-frontiers-us-account-endpoint-static-20261101-001.json) map alternate/live/fallback selection through the account API and socket to `sceInetName2Address`. The public matching-decomp reference sends numeric hosts through that function too. Original bootstrap inspection confirms no numeric fast path before our replacement. The numeric host entry alone therefore does not justify another endpoint patch; actual Station binding/execution remains UNKNOWN.

The matched reference reports connected after TCP open, without waiting for application data. The native rewrite's saved-server override and first-data readiness are adaptations. An account greeting remains a later protocol lead, not an established first-screen fix. Host-file priority is presence-based, so an unreachable/empty alternate must not be assumed to select live hosts automatically. Broader alternate/live/fallback coverage remains planned; Box1 versus lab results retain all environment differences.

Original bootstrap registry routines provide a bounded way to locate actual loaded modules; runtime snapshots remain uncollected. Seven local decoder tests pass. A separate uninstalled D02 preparation preserves the v1 prefix exactly and gates diagnostics behind all28 replacement words plus fingerprints; eight offline checks pass. No new launcher, profile change, guest, listener, capture or network change. The operator's hold on running remains in force. Next readiness evidence is actual UTIL identity/placement and all28 words before any diagnostic network transition. E01 stays PARTIAL; broad gates are unchanged.

## November 8 A01 — Station binding observed; no account connection

The [A01 review](evidence/interpretations/e01-a01-station-binding-20261108.md) records the isolated run with the unchanged v1 patch and passive observer. UTIL and all 28 words were verified before Play. The updater exchanged the prior response bytes, and Station loaded and linked its expected resolver/socket calls. The final screenshot is black. The TAP capture contains no TCP/9735 attempt and the account probe reports NO_CLIENT. A shutdown race left the harness result INVALID_OR_BLOCKED, with intact partial evidence and verified restoration. The v9 fix passed offline tests. E01 remains PARTIAL. Next isolate Station entry and the login-resource open/return path before changing endpoint or response behavior.

## November 8 A03 — live Station return points verified

The [A03 review](evidence/interpretations/e01-a03-station-checkpoints-20261108.md) records the loaded Init and login-resource return PCs, including `0x002B6C98` for Init at the observed Station base. Two manual pauses left no recorded EE PC or register value. The resource outcome remains UNKNOWN. TAP again showed only the updater TCP traffic. Normal closure and restoration verified. The next measurement is an automatic pause at the live-validated Init return with EE PC and `v0` captured together.

## November 8 A04 — automatic pause did not yield a return value

In `E01-A04-20261108T180211602Z`, the passive observer again derived Station base `0x002B6A80` and Init return `0x002B6C98` from the loaded client. The operator reported no automatic pause. The run captured neither an execution hit nor `v0`. Whether Init returned remains UNKNOWN. The capture contained 30 TCP frames, all on the updater path, and the account probe reported NO_CLIENT. The first converted capture SHA-256 is `b3859e192d24c9087fb15386216304a2852f5e0dfdb715b2f553a08afff2ea7f`. Raw artifacts remain in the restricted local evidence store. The runner reported normal restoration and the fail-closed INI hash matched.

**NIGHTHAVEN DECISION.** Retire the operator-visible pause as the evidence mechanism for this question. Prepare a lab-only host-side execution trace that records the EE PC and low 32 bits of `v0` at the verified return. Record whether that checkpoint is reached and correlate the trace with TAP. If Init succeeds, extend the same trace to the verified login-page parser returns. Keep the known patch and updater responses fixed. NH-E01 remains PARTIAL.

## November 8 A05 — Station passes Init; login-page parse returns null

The [A05 review](evidence/interpretations/e01-a05-login-parser-20261108.md) records a synthetic known-value control followed by a captured isolated Frontiers run. Station Init returned zero. The loose-file parser returned null for the login-page request. TAP showed TCP/7000 only and the account probe saw no client. The lab was restored before the separate Box1 comparison. Next isolate the archive open and lookup result.

The [Box1 comparison](evidence/interpretations/e01-box1-server-selection-20261108.md) reached server selection by operator report. Process-attributed network metadata shows TCP/9735 with receive activity before the first observed send, followed later by bidirectional UDP/10071. These event sizes do not establish message boundaries. Box1 closed normally and its original INI and source-card hashes matched afterward.

## November 8 A06 — archive lookup miss observed

The [A06 review](evidence/interpretations/e01-a06-station-archive-miss-20261108.md) records successful Station Init, a null archive lookup, a null loose login-page parse and a black screen. The exact-token guard did not match at the proposed data address, so the candidate made no guest change. The account probe saw no client, and the lab was restored. Move the next guard to the actual file-open call and retain its return.

## November 8 A07 — login form verified in two isolated runs

Both traces recorded the live `/station.pak` argument, an applied basename guard, archive registration and a nonzero login-page parser return. A06 recorded a fixed-address guard miss and null parser return. The actual A06 call argument remains unknown. Both A07 sessions passed their artifact inventory and restoration checks.

- [Run 1](evidence/interpretations/e01-a07-login-screen-20261108-001.md) shows the blank login form. TCP/9735 connected before credential input and carried zero application bytes.
- [Run 2](evidence/interpretations/e01-a07-login-submission-20261108-002.md) shows “Connecting to server…” after the reported disposable submission. The guest sent one 148-byte TCP segment after the receive-only probe timed out. The host reset the connection.

The visible login milestone is verified for this lab configuration. Authentication, account creation and the account message format remain unverified. NH-E01 remains PARTIAL. The next account evidence gap is a capture with the receive-only probe open through submission.

## November 10 E04-L01 — login request captured

The [L01 review](evidence/interpretations/e04-l01-login-request-20261110.md) verifies a 148-byte TCP/9735 login request about 28.4 seconds after connection. The TAP payload and receive-only probe file match byte-for-byte. The declared big-endian length and `0x24` type also match the earlier A07 submission. The client displayed a request timeout after receiving zero application bytes. Authentication and credential encoding remain unverified. **Create User Name** remains a separate capture. Both the integrity and restoration checks passed.

## November 10 E04-C01 — Create User Name submission captured

The [C01 review](evidence/interpretations/e04-c01-create-user-name-20261110.md) records the operator's two-form flow and a 476-byte `0x38` submission on TCP/9735. The TAP and probe bytes match. The host sent zero application bytes. The accepted response and successful account creation remain unverified. The fields displayed by the client are separate from Nighthaven's storage requirements. Integrity and restoration checks passed.

## November 10 E04-C02 — creation reply accepted and login request followed

The [C02 review](evidence/interpretations/e04-c02-create-reply-20261110.md) verifies `0x38` → synthetic `0x29` → `0x24` on one TCP/9735 connection. The operator reported acceptance, and the client sent a login request with matching candidate username and credential slots. The next test must verify account persistence and a client-accepted login response. All 121 artifact checks and restoration checks passed.

## November 10 E04-C03/C04 — persistence verified; cold-start login unresolved

The [C03/C04 review](evidence/interpretations/e04-c03-c04-persistence-login-20261110.md) records account persistence and successful immediate credential verification in C03, followed by a news-page request that the updater rejected. C04's saved-account login used different credential bytes and received no reply. The operator reported forgetting the original password and trying variations, so credential stability across equal-input cold starts remains unknown. The probe also rejected a second standalone login because of its test sequence limit. Both runs restored the lab. Next use a known recorded disposable password and correct login-retry handling before testing the saved account again. Server selection and character creation remain unverified.

The later C04 creation and C05 cold-login comparison resolves the full-field mismatch for that account. Offline decoding verified identical password bytes before the first NUL with different bytes afterward. The lab's opaque-field verifier was unsuitable. C06 corrects the verifier input and passed offline checks, including equality against both saved fields. A fresh C06 account or explicit verifier migration is required before the next live check. [Follow-up review](evidence/interpretations/e04-c03-c04-persistence-login-20261110.md#c05--correct-password-rejected-by-the-opaque-field-verifier)

C06 then verified persistence and two logins with the corrected verifier. The operator reached “Getting news.” One news reply was sent, but a second request exceeded the HTTP listener's four-request processing limit. C07 removes that limit and passed a nine-request loopback test plus the existing harness checks. Client acceptance of the news body and server-selection rendering remain open. [C06 review](evidence/interpretations/e04-c03-c04-persistence-login-20261110.md#c06--verification-works-repeated-news-request-unanswered)

## November 10 E04-C07 — cold-start login verified; memory-card transition open

The [C07 review](evidence/interpretations/e04-c07-cold-login-news-memcard-20261110.md) verifies login against the saved C06 account and complete delivery of two news responses. Screenshots show news text with literal HTML tags, followed by a memory-card check. The operator reported a hang at that check. No guest game-UDP exchange was captured at TAP. All 130 artifact checks and restoration flags passed. The bounded lab account creation, persistence and cold-login milestone is complete. Server selection remains unverified. Next inspect the client/card transition using saved evidence.

The [saved-card investigation](evidence/interpretations/e04-c07-post-news-card-review-20261110.md) found readable allocation chains, unchanged EQOA files apart from `session.id`, and no shard-host file. Public client analysis places a card-status/session check before word, option and host-list loading. The existing log cannot identify the runtime wait. Next trace the card-status return and session-completion callback before treating the missing host file as the cause of the displayed dialog. Original cards, raw evidence and source repositories were preserved.

[C08](evidence/experiments/E04-C08-card-transition.md) used an automatic passive execution trace for the post-news card operations. Network-disabled synthetic controls verified the call/return, file-read and callback logging and invalid-registry handling. The original Station guard controls, package, harness, account and news tests passed.

## November 11 E04-C08 — host-file failure identified

The [C08 review](evidence/interpretations/e04-c08-card-host-loop-20261111.md) records card status zero, matching session result one and completed owner callbacks. Options loading returned 1,024 bytes; both `althosts.txt` and `eqahosts.txt` then returned −2, followed by repeated card-check cycles. The operator reported the memory-card message. All 124 inventory references passed validation and restoration records passed. The trace later exhausted its budget, so subsequent execution is unobserved. Original lab-only host files have been prepared privately for `198.18.0.1:10070`, using a reference-derived candidate port. Guest delivery and successful host loading remain unverified. No new listener or live run was started; server selection and character creation remain open.

## November 14 E04-C09 — host loading and empty Server Selection verified

The [C09R02 review](evidence/interpretations/e04-c09-host-loading-20261114.md) verifies a 17-byte `althosts.txt` read from the disposable card, followed by an empty Server Selection screen and unavailable dialog. TAP captured ten outgoing UDP datagrams to `198.18.0.1:10070`, with 93- and 19-byte payloads and no replies on that endpoint. The prior C09 attempt closed because of a stale observer identity guard; its failure is preserved separately. All 126 retry inventory references and restoration flags passed. The card-loading and screen-rendering milestones are complete for this configuration; populated server selection, game-session establishment and character creation remain open. Next decode the saved UDP exchange against reference handlers before preparing a response candidate.

## November 14 E05-S01 — selectable Nighthaven entry verified

The [S01 review](evidence/interpretations/e05-s01-nighthaven-listed-20261114.md) verifies **Nighthaven / Recommended** in Server Selection. The bounded lab helper replied to the 93-byte startup with a 35-byte version/ack candidate, then to the 22-byte follow-up with a 60-byte one-entry list. The operator selected Nighthaven; TAP captured requests to its advertised `198.18.0.1:10071`, which had no listener or replies, and the client displayed unavailable `(2)`. All 148 artifact references and restoration flags passed. Listing/selectability is complete for this lab configuration. Next inspect the saved selected-server exchange to establish the game-session handshake and empty character-list requirements. Character creation remains open and must be client-driven.

## November 14 E05-S02/S03 — master acknowledgement observed; empty list not sent

The [separate S02/S03 results](evidence/interpretations/e05-s02-s03-selected-handshake-20261114.md) identify two lab-probe defects. S02 incorrectly acknowledged predecessor packets on a new master conversation and rejected predecessor pings. S03 corrected that packet and captured an acknowledgement of both initialization messages, but its predecessor-reset handler deleted the new master context. The following valid master acknowledgement and pings were rejected; no empty character list was sent. All 274 S02 and 219 S03 artifact references and restoration flags passed. A separate S04 correction preserves master state on predecessor close and passes an offline replay of all 32 recorded S03 game-port requests. Client acceptance of the empty list and character creation remain unverified; no further live run occurred during that replay/review.

## November 14 E05-S04 — empty character screen and Gnome Necromancer input verified

The [S04 review](evidence/interpretations/e05-s04-character-input-20261114.md) verifies the empty Character Selection screenshot and a captured `0x002B` submission matching the operator's Gnome Necromancer choice. S04 sent no creation acceptance and wrote no characters. It recorded 118 repeat transmissions of one creation payload, then exceeded its receive budget and ended INVALID_OR_BLOCKED. All 402 inventory references and restoration flags passed. Character saving, refreshed listing and selection remain open. A lab-only SQL extension has been prepared, not executed, to retain captured choices and support duplicate-safe persistence; reliable-message acknowledgement also needs correction before the next save test.

## November 14 S05/S06 — Elf Rogue rejection identified; legal catalog prepared

S05 captured Elf Rogue input but rejected it before SQL because the adapter was scoped to Gnome Necromancer. The operator confirmed the pair; read-only replay reproduced the validation failure. No character row was saved. [S06 preparation](evidence/experiments/E05-S06-legal-creation.md) replaced that restriction with the client-derived legal race/class/origin catalog and corresponding model-ID calculations, with offline coverage of every legal pair and both genders. The subsequent live result is recorded below. After creation succeeds, the operator wants a separate deletion test, followed by nonstandard-combination research before world loading.

## November 14 E05-S06 — Elf Rogue saved; second creation exposed a session defect

The [S06 review](evidence/interpretations/e05-s06-character-save-20261114.md) verifies the first Elf Rogue's durable input readback, acknowledged refreshed list and saved entry in the screenshot. The second Gnome Rogue submission remained at **Creating Character**, with no second row: the lab engine rejected a new creation as a mismatch against the first committed request. Repeated rejections exhausted its datagram budget, so the overall run remains **INVALID_OR_BLOCKED**. All 398 inventory references and recorded restoration checks passed. The first scoped save/list milestone is complete; sequential creation, fresh-login populated listing, deletion and world entry remain open. A separate private correction passes 30 offline tests, including two sequential creations with duplicate suppression; its package remains unfinished and no new run occurred. Broad implementation gates are unchanged.

## November 14 E05-S07 — two sequential saves and prior-character reload verified

The [S07 review](evidence/interpretations/e05-s07-sequential-creation-20261114.md) verifies the prior S06 Elf Rogue after a new guest start, followed by new Gnome Rogue and Ogre Necromancer saves in one session. The client acknowledged all three lists, whose counts grew 1 → 2 → 3 and whose bodies match the persisted inventory. Two screenshots show the initial selected Elf and final three-entry list with selected Ogre. Both new inputs match their database rows. The helper recorded 14 receives, 11 replies, zero rejections and normal closure; all 190 inventory references and restoration checks passed. Reload of the two new characters, general reliability, deletion and world entry remain unverified. The operator confirmed **deletion first, then a separately scoped nonstandard creation, preferably Gnome Monk**. Preparation does not authorize another live run, additional database privileges or world loading. Broad implementation gates remain unchanged; nothing was committed or pushed.

## November 14 E05-S08 — one selected deletion verified; cold-start absence open

The [S08 review](evidence/interpretations/e05-s08-character-deletion-20261114.md) verifies the selected Ogre Necromancer's deletion after a captured confirmation. The `0x002D` request was acknowledged, one owned row was removed, and independent readback matches the private before-image with that row alone excluded. The client acknowledged the exact two-entry refreshed list and the final screenshot retains Elf Rogue and Gnome Rogue. The initial three-entry screen additionally verifies reload of S07's two new entries. The operator supplied a table-scoped DELETE grant; runtime used the lab login and one-deletion budget. Ten receives, seven replies, zero rejected events, all 176 inventory references and recorded restoration checks passed. The scoped round trip is complete; later client absence, general failure/retry cases and production deletion policy remain open. First verify the two survivors and deleted character's absence on the next authorized guest start, then attempt the separately prepared Gnome Monk candidate. No further run, commit or push followed this review.

## November 14 E05-S09 — deletion reload verified; standard Gnome Monk restriction observed

The [S09 review](evidence/interpretations/e05-s09-gnome-menu-control-20261114.md) verifies two survivors after a fresh guest start, the Ogre absent, unchanged database survivor rows, and Monk greyed out in the operator-selected Gnome menu. All 166 evidence references and recorded restoration flags passed. No character mutations or nonstandard patch were applied. Actual mask placement remains UNKNOWN; a separate read-only locator has two passing synthetic tests but no live finding yet. The next observation must record and corroborate the table before a guarded Gnome-only Monk-bit candidate. No further run, commit or push is implied by this result.

## November 14 E05-S10 — mask location unknown; recovery verified

The [S10 record](evidence/interpretations/e05-s10-mask-reader-inconclusive-20261114.md) preserves the reader's UNKNOWN result with no candidates and a RuntimeError before a verified scan extent. Initial socket cleanup held external links; the existing recovery completed and all restoration flags passed, with Wi-Fi Up afterward. The final run remains INVALID_AFTER_EMERGENCY_RECOVERY. No unlock patch or character mutation was applied. Exact reader/cleanup causes and full artifact-inventory review remain open. Diagnose the reader before another live attempt; do not infer a mask address or Gnome Monk compatibility.

**Subsequent correction and offline finding, November 14.** The operator had to reset Wi-Fi manually, so enabled/Up flags did not prove usable connectivity recovery. Unattended recovery remains unverified. Offline inspection found a reader defect: PCSX2 returns lowercase CRC text, which the frozen Python reader incorrectly rejected. The standalone fix passes four synthetic tests but has no live validation. Preserve S10's failed status and unknown mask placement. The operator's next progression is one verified Gnome Monk unlock/create/save/reload, then a separate global race/class unlock candidate; see the roadmap clarification. No further live run, commit or push occurred in this follow-up.

## November 14 E05-S11 — matching race table observed; host-online runner required next

The [S11 review](evidence/interpretations/e05-s11-race-table-candidate-20261114.md) records a completed read-only scan and one ten-race fingerprint match: table `0x004F3FE0`, Gnome mask `0x004F40CC`, value `0x7E41`. The proposed Monk-bit value is `0x7E51`; no write, unlock or submission occurred. The operator re-enabled Wi-Fi and triggered the old offline harness's containment stop, so the overall run remains INVALID_OR_BLOCKED. All 162 evidence references and recorded restoration flags passed; full internet readiness is not inferred from adapter state. The operator wants the host to remain online. No more offline-host runs: qualify a separate TAP-contained host-online path and a guarded Gnome-only candidate before another launch. Runtime mask placement across loads and actual application remain open; preserve the successful scoped finding separately from the run outcome.

## November 14 E05-S12R05 — actual host-online services qualified; guest unlock still untested

After preserving S12–R04 startup failures, the [R05 no-guest qualification](evidence/interpretations/e05-s12r05-service-qualification-20261114.md) ran the actual egress guard → UDP → DNS → TAP capture → updater/account startup chain and normal cleanup. Final result SERVICE_READINESS_VERIFIED_NO_GUEST: zero guest boots or application traffic, closed services/capture, removed owned rules, verified source/DNS/INI preservation and unchanged physical-adapter administrative states with Wi-Fi Up. All 67 evidence references passed verification. This satisfies the service-startup handoff gate under the measured host-online configuration; it does not verify mask application, Gnome Monk submission or saving. The next guest run uses the same pinned startup/cleanup path. No further guest run, commit or push occurred in this qualification review.

## S12R05 guest review and November 15 S13 preparation

The [R05 guest review](evidence/interpretations/e05-s12r05-gnome-monk-input-20261115.md) verifies live mask `0x7E51`, a Level 1 Monk Gnome preview and captured race/class `3/4`. The capture-only responder saved nothing; 118 retransmissions of one request exhausted the packet budget, leaving the overall run INVALID_OR_BLOCKED. All 400 evidence references and recorded restoration checks passed; the original two database rows remain unchanged. The scoped unlock/selection/transmission milestone is complete, while persistence and reload are open.

The operator next authorized Gnome/all 15 classes, matching write-enabled validation, save, refreshed list and reload, with other races retaining standard restrictions. [S13](evidence/experiments/E05-S13-gnome-all-classes.md) is prepared with experimental profile tagging and restricted before/after snapshots, without schema or naming changes. Its actual no-guest service qualification passed in `E05-S13-20261115T121710845Z`, with 67 matching evidence references and unchanged baseline characters. S13 guest results remain unobserved. Global unlocking follows that hurdle; a fixed three-race count is not proof of universal compatibility. No guest launch, commit or push occurred during S13 preparation/qualification.

## November 15 S13 — nonstandard Gnome save/list/reload milestone complete

The [two-run review](evidence/interpretations/e05-s13-gnome-save-reload-20261115.md) verifies Gnome Shadowknight save and selected-character rendering in `E05-S13-20261115T124516310Z`, then its acknowledged list and visible selected preview after a fresh guest start in `E05-S13-20261115T125004268Z`. The latter run also saves a Gnome Druid and shows it in the acknowledged four-entry refreshed list. Snapshots retain the prior rows unchanged; both new rows use the experimental Gnome profile. Live masks are `0x7FFF`; the operator reports all 15 classes available, corroborated by the class-menu screenshot. Menu availability does not prove all 15 save/world paths.

Both runs closed normally with 11 receives, eight replies, zero rejections and all recorded restoration flags passing. All 184 and 188 inventory references respectively match size/SHA-256. The operator accepts the Shadowknight's save/reload as sufficient; no extra Druid reload run is required, and its individual reload remains untested. Other races retain standard restrictions. Global unlocking and world entry remain separate, unverified scopes. No new run, database write, runtime change, commit or push occurred during this review.

## November 15 S14 — broader table-mask candidate qualified for a focused run

[S14](evidence/experiments/E05-S14-race-table-unlock.md) preserves S13 and changes all ten race-table class masks behind the same complete fingerprint. Matching private validation/persistence preserves prior profiles and tags new nonstandard non-Gnome rows separately. Human East/West immediate restrictions and expansion checks remain unchanged: this does not establish universal availability. Sixty-six Python tests, 119 harness checks and focused lifecycle checks pass. Actual service-only qualification in `E05-S14-20261115T131203275Z` passes with 67 matching evidence references, all restoration flags true and unchanged host uplinks. One operator-authorized Troll/Ogre Bard save/list run is next; no live result is implied by qualification.

The subsequent [world-entry handoff](evidence/experiments/E09-world-entry-handoff.md) targets the actual character-entry request and minimal initialization sequence. Reference `0x002A`/`0x000D` code is a research lead, not an accepted wire contract or reason to fabricate world state. World loading remains unimplemented/unverified; no production architecture or database-backend decision changed.

## November 15 S14 result — Ogre Bard save and refreshed display verified

The [S14 result](evidence/interpretations/e05-s14-ogre-bard-save-20261115.md) verifies all ten runtime masks at `0x7FFF`, the Ogre Bard's race/class `9/5` creation input and exact committed readback, four prior rows unchanged, and an acknowledged five-entry refreshed list. The screenshot shows the selected Ogre as Level 1 Bard. The initial four-entry list and refreshed five-entry list match their snapshot inventories; client acknowledgements cover reliable sequences 3 and 4. Eleven receives, eight replies, zero rejections, normal operator closure, all 180 inventory references verified and all final restoration flags true. Host uplinks and source inputs were preserved.

The bounded broader-unlock save/list milestone is complete. Individual Ogre fresh-login reload, Human East/West immediate restrictions and universal/world compatibility remain unverified. No extra unlock repetition is required before preparing the actual character-entry capture described in the world-entry handoff. No new experiment, database mutation, runtime implementation, commit or push occurred during this review.

## November 15 S15 preparation — Human East/West before world entry

The operator requested Human East/West next, followed by world entry and compatibility tests. [S15](evidence/experiments/E05-S15-human-east-west.md) derives two mask-load instruction replacements from protected original-disc SUPPORT evidence, correlates GetRace relocation with the previously observed table, and guards the complete relocated GetRace/validation/expansion window plus all ten race records. Branches, delay-slot placement, bounds and expansion code remain unchanged. Offline checks pass 936 interpreted function cases, 218 emitted-patch guard cases, 70 Python tests and 119 harness checks plus the focused lifecycle checks. Matching private validation admits Human origins 0/1/2 and preserves earlier persistence profiles; new nonstandard Human origins have a separate S15 tag. No schema/grant, naming or world-state change.

Actual service qualification and live Human acceptance are separate gates. The intended focused run creates Eastern Human Paladin and Western Human Shadowknight before world entry; original masks reject those respective pairs. Source-informed placement and synthetic success are not live client confirmation. The public unpacker is a private offline research tool only, with pinned provenance; no tool/client source, original module binary or proprietary content is imported into the server repository.

S15 actual service qualification subsequently passed in `E05-S15-20261115T172919326Z`: all 66 inventory references match, no guest boot/application traffic, all six restoration flags true, owned guard removed and host uplinks unchanged. This clears the handoff to the requested Human guest run, not client acceptance or world entry.

## November 15 S15 result — Human East/West scoped milestone complete

The [S15 review](evidence/interpretations/e05-s15-human-origins-save-20261115.md) verifies both Human mask replacements and the exact complete 78-word instruction window, with the other 76 words unchanged; all ten table masks are `0x7FFF`. Eastern Human Paladin input (race/origin/class 0/1/2) and Western Human Shadowknight input (0/2/3) match complete committed readbacks and their new S15 profiles. Prior rows remain unchanged; list bodies match five-, six- and seven-entry inventories, acknowledged at reliable sequences 3/4/5. Two screenshots show the selected Paladin and Shadowknight. There are no class-menu screenshots, so visual coverage of all 15 classes per city is unobserved.

Sixteen receives, 13 replies, zero rejected events, normal operator closure, all 210 inventory references verified and all final restoration flags true. Host uplinks and source inputs were preserved. The focused Human milestone is complete; no extra menu-only or per-character reload repetition is required before preparing actual character-entry capture. World initialization, movement and gameplay compatibility remain unverified. This review made no new run, SQL query/write or runtime change, and performed no commit or push.

## November 15 E09-W01 — first entry observation prepared and services qualified

The operator authorized world-entry testing. [W01](evidence/experiments/E09-W01-entry-observation.md) retains the working S15 inputs and existing TAP-only ports. It captures one owned, acknowledged-list `0x002A` entry confirmation with a source-derived exact22-byte decoder and sends transport receipts only. Character creation/deletion callbacks are disabled, appearance differences are recorded without writes, and a final read-only inventory comparison is saved. No world initialization, spawn state or new conversation/port is invented. Seventy-nine Python tests, 119 harness checks and focused lifecycle checks pass. Actual no-guest qualification `E09-W01-20261115T175747161Z` passes with 66 matching evidence references, complete restoration and unchanged host uplinks. The authorized guest run is next; world loading remains unverified.

## November 15 W01 result — entry request confirmed, world initialization next

The [W01 review](evidence/interpretations/e09-w01-entry-confirmation-20261115.md) verifies an exact22-byte reliable `0x002A` for owned, listed Ellessar at sequence 1 and a transport-only receipt, followed by four recognized keepalives. All 23 helper datagrams match TAP payloads; the screenshot shows Connecting / Entering Game World. W01 sent no initialization application data, so this is not world-load success or proof of an initialization parser failure. All seven character rows remain unchanged. The helper records 13 receives, ten replies, zero rejections, normal operator closure, all 188 inventory references verified and all final restoration flags true, with preserved sources and unchanged host uplinks.

The bounded entry-confirmation milestone is complete. Source-derived appearance labels/order are consistent with the values but not independently disambiguated by them. Next derive the minimal original `0x000D` initialization contract, missing player/world state and offline fixtures, then separately test parser/resource/world readiness. No unchanged W01 repetition is needed. Session handoff, segmentation, auxiliary messages and `0x0014` readiness remain unverified. No new run, SQL operation, runtime change, commit or push occurred during review.

## November 15 W02 state requirements clarified

The operator specifies Ellessar's initial destination as Tethelin's Rogue guild; exact world index, position/elevation and facing remain to be verified. Newly created characters start with zero carried Tunar and zero banked Tunar, initialized once; subsequent loads use the stored balances. The [W02 contract](evidence/experiments/E09-W02-initialization-contract.md), persistence notes and checklist record these as Nighthaven decisions, not confirmed historical/protocol defaults. No coordinates were invented, balances reset, schema changed or guest run launched by recording the requirements. W02 remains in preparation.

## November 16 W03 initialization delivery; world entry incomplete

The [W03 review](evidence/interpretations/e09-w03-loading-boundary-20261116.md) records the 252-byte initialization candidate and client reliable-sequence-4 ACK, corroborated against the TAP capture. No `0x0014` readiness was observed; the screenshot shows Loading, please wait. All 17 helper datagrams correlate, all 114 file references verify, and normal-close restoration passed including host uplinks and production DNS. This is transport delivery, not confirmed application parsing, a loaded zone or a validated spawn. Next is targeted automatic parser/resource-boundary instrumentation; no new run, gameplay implementation, database reset or promotion of the Grease Monkey follow-up is claimed.

## November 21 W07 world entry, avatar, HUD and movement

[W06](evidence/interpretations/e09-w06-world-rendered-self-entity-missing-20261121.md) rendered the world but showed a connection warning and no visible character. [W07](evidence/interpretations/e09-w07-avatar-hud-movement-20261121.md) displayed Ellessar in Tethelin (W) and both HUD bars, without a connection warning in the world screenshot. The menu reads HP 60/80 and Power 15/40, matching the test fixtures. Acknowledgments for both state channels and horizontal movement are recorded in the packet trace. All 148 shard probe datagrams correlate with TAP and all restoration checks pass. This completes the bounded E09 avatar/initialization evidence goal and provides the first E10 local movement observation. Exact guild placement, authoritative movement, replication and world-state save/reload remain open. Existing implementation gates remain in effect.

## November 21 W08 logout — back at server selection

[W08](evidence/interpretations/e11-w08-logout-to-server-selection-20261121.md) repeated the world entry, then captured reliable `0x09B0`, its transport receipt and a new directory conversation. The screenshot shows Nighthaven Ready at Server Selection. There was no post-logout account exchange before closure. All 78 helper datagrams match TAP, the queried inventory matched, and restoration passed. E11 has bounded logout evidence. Same-client world reselection is deferred by operator decision. Fresh login and saved-state recovery remain open.

## November 21 W09 NPC visibility pilot

[W09](evidence/interpretations/e09-w09-npc-pilot-20261121.md) verified one stationary, targetable synthetic NPC, with a screenshot after it returned and a second screenshot after removal. The client acknowledged all four entity states on channel `0x01`. All 302 helper datagrams matched TAP, the queried inventory matched and restoration passed. The operator reported a connection warning and closed PCSX2 normally without an in-game logout. The single-actor prerequisite is complete. The five-row bulk fixture passed offline checks and awaits a live run with connection monitoring.

## November 21 W10 bulk rendering and News

[W10](evidence/interpretations/e09-w10-news-and-bulk-rendering-20261121.md) confirmed tag-free News in a screenshot and five concurrently visible synthetic NPCs. The operator clarified that only the Quest Guide belongs in the entry room. The other four remain staged for verified locations. The operator reported movement and a warning that cleared after opening Start, while the captured position reports stayed at the same coordinates. Sustained movement and multi-site placement remain open. All 77 helper datagrams matched TAP and the lab restored cleanly.

## November 22 W11 sustained walking and entry scope

[W11](evidence/interpretations/e09-w11-walking-and-entry-guard-20261122.md) verified the one-Guide room and Ellessar's indoor-to-outdoor movement across 354 distinct position reports. W11 rejected Gizmo, Gnomercy and Scarymoe at the Ellessar-only guard before world initialization. The lab restored cleanly. Gizmo is the standard Gnome control for the next starting-location test.

## November 23 W12 Gizmo control and Rogue Guild waypoint

[W12 Gizmo](evidence/interpretations/e09-w12-gizmo-rogue-guild-waypoint-20261123.md) verified Gnome Rogue world entry and a walked route to the point the operator identified as the Klick Anon Rogue Guild. Stable position reports bracket the final screenshot. Direct spawn at that point, facing and faction behavior remain open. The lab restored cleanly and all queried character rows matched.

[W12 Gnomercy](evidence/interpretations/e09-w12-gnomercy-necromancer-guild-waypoint-20261123.md) verified Gnome Shadowknight world entry and movement. The operator selected the final waypoint near the Necromancer guild as the candidate experimental start. Direct spawn, facing and faction behavior remain open. The lab restored cleanly and all queried character rows matched.

## November 23 W13 Ogre Bard and idle warning

[W13 Scarymoe](evidence/interpretations/e09-w13-scarymoe-oggok-and-idle-warning-20261123.md) verified Ogre Bard entry and movement in Oggok (SE). The warning recurred after a quiet world connection, consistent with the analyzed client's eight-second arrival threshold. A controlled idle test is needed to verify liveness behavior. The lab restored cleanly and all queried character rows matched.

[W14](evidence/interpretations/e09-w14-idle-heartbeat-20261123.md) observed no warning with idle transport receipts and fixed HP/Power. All 13 idle sends matched TAP, the longest measured reply gap was 3.095 seconds, and movement plus in-game logout still worked. Longer idle and recovery under loss remain open.

## December 7 evidence closeout

**CONFIRMED — client/protocol**, scoped to Frontiers US `EEEE1FCC` in the W16 PCSX2 lab. Both shard selections reached their intended UDP endpoints and acknowledged distinct character lists in the same boot. S04 through S09 also establish the observed empty-list, creation, refresh and fresh-start deletion outcomes. This closes the contained discovery and initial game-session observations in NH-E03 and NH-E05. The W16 recheck matched the capture and three screenshot hashes. Its staged PNACH manifest entry now differs, leaving exact input replay open. [W16 record](evidence/experiments/post-w02-test-service-plan.md) · [S09 fresh-start control](evidence/interpretations/e05-s09-gnome-menu-control-20261114.md)

The current native Release discovery smoke passed on loopback. RRTS `session-qualification` passed all 33 assertions on the December 7 working tree based on `bcb141c`. The report is `nighthaven-session-qualified-20261207-060158.json`, SHA-256 `8233300715e2c9e1892fb3fc882593318e55fa6e8d012e48f1ec1ff4933651f1`. The report records the Nighthaven.World runtime bundle SHA-256 `d45086ea12c71e42f7937f99cd47245751c4b184e84b70fc13ad250bdef13a54`. The initial restricted run failed during the disposable Station reader connection. The completed run used loopback outside that restriction and verified fixture cleanup. [Reproduction instructions](../tools/Nighthaven.Guts/README.md#rrts-scenarios)

| Automated check | Passed assertions | Verified boundary |
| --- | ---: | --- |
| Unexpected disconnect | 17 | After an ungraceful UDP close, a fresh authenticated connection reloads the last committed position from disposable MySQL and accepts movement. The independent SQL check corroborates the checkpoint and entry revisions. |
| Packet loss and reordering | 10 | Deterministic server-side retry, ordered reliable delivery, duplicate suppression and rejection of stale movement. |
| Extended idle and resume | 6 | One route survives 12 simulated minutes and 240 heartbeat exchanges, then accepts movement and a reliable command. A silent route expires past the transport deadline. |

### Live E11 idle closeout

**CONFIRMED — client/protocol**, scoped to the installed Grease-Monkey Release and PCSX2 2.8.2.0 test profile. E11-I01 records 12 minutes of idle traffic on one world route, followed by acknowledged movement and normal logout. The server acknowledged all 26 client arrivals during idle, and the longest server packet gap was 3.264 seconds. The operator reported no connection warning. This closes the supported-client idle/resume leg. [E11-I01 result and capture hashes](evidence/interpretations/e11-i01-idle-resume-20261207.md)

### Live E11 checkpoint recovery closeout

**CONFIRMED — client/protocol**, scoped to the same Grease-Monkey and PCSX2 profile. E11-R01 verified three distinct world instances for one character. Normal logout committed a checkpoint. A second login loaded it, received movement away, and then lost the client without an in-game logout. A third login restored the exact checkpoint position and heading. MySQL corroborated revisions 1, 2, and 3 with the same saved position and timestamp before the final normal logout. The operator saw the same saved spot. [E11-R01 result and capture hashes](evidence/interpretations/e11-r01-checkpoint-recovery-20261207.md)

### Live E11 single-reply loss closeout

**CONFIRMED — client/protocol**, scoped to one intentionally suppressed reliable help reply on the scratch Grease-Monkey build. E11-P01 records an identical reliable frame on the wire 2.185 seconds after the suppression, its client acknowledgement, and later acknowledged movement on the same world route. The scratch instance stopped and the installed runtime hashes were unchanged. [E11-P01 result and capture hashes](evidence/interpretations/e11-p01-single-reply-loss-20261207.md)

### Remaining evidence in collection order

1. **Tethelin → Fayspires coach pilot.** The current coach role supports placement and visibility. Establish the Tethelin Coachman interaction and destination selection, and verify the Tethelin coach stand and a separate safe passenger arrival point in Fayspires. Qualify one direction on Grease-Monkey. Record the selected destination, the client transition, the measured landing point and the first accepted movement in Fayspires. The W07 location display already named both settlements before any coach travel, so use the landing position and a recognizable Fayspires landmark to confirm the city. Ledger or eligibility behavior remains open. [Placement and visibility scope](development/operations-tools.md#grease-monkey-stationary-city-staff) · [W07 location display](evidence/interpretations/e09-w07-avatar-hud-movement-20261121.md)
   C01 recorded both waypoints, C02 verified the talk request, and C03 verified the Fayspires selection. C04 and C05 confirmed travel to Fayspires and walking at the adjusted landing. C06 confirmed the reverse trip and walking at the original Tethelin stables point. C07 landed at the adjusted passenger marker and the operator approved it. C08 verified two signatures for one character and walking from the adjusted Tethelin spot. In the corrected retest, the operator saw Fayspires after a fresh login and Tethelin after the ride in the same session. The scratch two-stop Grease-Monkey pilot passed its client check. The shared server now has a Grease-Monkey-only implementation with a world-scoped, account-wide MySQL ledger. The coach build was activated on the installed Grease-Monkey world on December 7, 2026. Readiness and runtime ledger read and insert access were verified. A live coach ride on the deployed build and broader eligibility remain open. [C08 coach ledger and retest](evidence/interpretations/c08-coach-ledger-20261207.md) · [C05 adjusted landing](evidence/interpretations/c05-fayspires-adjusted-landing-20261207.md) · [C06 reverse ride](evidence/interpretations/c06-fayspires-tethelin-ride-20261207.md) · [C07 adjusted landing](evidence/interpretations/c07-tethelin-adjusted-landing-20261207.md)
2. **NH-E11-STABILITY.** Use a separate supported-client run for packet reordering and broader loss patterns. Durable stats and transparent session reattachment require independent coverage under NH-E11.
3. **NH-E06 and NH-E07.** Extend framing and reliability fixtures for boundary sizes, sequence wrap and older retransmits. Collect client observations only for cases where the acceptance or recovery decision depends on the client. Keep the build and profile fixed between the baseline and perturbation.
4. **NH-E04 and remaining session negatives.** Use a disposable test account to capture the visible wrong-password and retry behavior. Existing synthetic wrong-credential, expired-offer and single-use offer checks qualify only the implementation. A cold positive playthrough covers account and character creation separately.
5. **NH-E10.** Use two contained clients to compare accepted movement, correction and what the observer sees across visibility range. Single-client movement and synthetic checks provide a baseline.
6. **Compatibility follow-ups.** Scope E00–E02 to the validated lab profile until physical hardware, broader client revisions or a smaller bootstrap profile are required. E08 experimental pairing coverage, safe starting locations and factions are separate from the standard creation baseline. Progression, Tunar and banking have their own gameplay and persistence prerequisites.
