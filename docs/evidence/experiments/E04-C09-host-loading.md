# E04-C09 — lab host files on a disposable card

Prepared November 14, 2026, following the [C08 host-file failure](../interpretations/e04-c08-card-host-loop-20261111.md).

## Single experimental change

**NIGHTHAVEN DECISION.** Add independently authored `althosts.txt` and `eqahosts.txt` to `/BASLUS-20744EQONLINE/` on a new disposable prepared card. Each contains exactly `198.18.0.1:10070` followed by LF: 17 ASCII bytes, SHA-256 `81472e1923791a1212b2c0b57684189d0e72faad75f3fe5e8aaec7c847df6666`. The port is a reference-derived candidate, not a confirmed protocol requirement. No game listener is introduced. Preserve the patch, executable, account behavior and updater/news responses from C08.

## Offline delivery evidence

The private preparation uses the open-source [mymc++ card utility](https://github.com/Adubbz/mymcplusplus/tree/3247c9c0afac2b88b489f8d65f3e106176e0c859) as a local research tool, without installing it as a server dependency or copying it into this repository. A synthetic card control verified file addition, preservation of an existing sentinel, exact readback and refusal to overwrite existing host files.

**CONFIRMED — client/protocol**, scoped to the prepared card artifact rather than execution. The source SHA-256 remains `e859bee1de08dcaa861c1f29aca1396f4a3f7b0a847eadc1a1d7243779d4c393`. The prepared output SHA-256 is `191fff009276beae2837ea1bee46febc58e611b52b1ed0fb36b1dc88c81a00e4`. Independent inventory comparison found exactly two additions, with all 14 original file contents preserved. The card utility's filesystem checks and a reopened readback of both host files passed with ECC handling enabled. This does not claim verification of every unused page's ECC.

The output and preparation record reside under restricted `RawEvidence/E04-C09-PREP-20261114/`; the output has EFS encryption and inherits operator/SYSTEM access only. Original source cards remain unchanged. This is offline card provisioning, not proof of updater delivery.

## First attempt and correction

`E04-C09-20261114T135101810Z` failed before readiness: the observer retained a C08-only session-identity guard. The harness reported `Endpoint observer exited unexpectedly (Failed)` and closed the guest. The saved emulator log ends with orderly shutdown. This provides no host-loading result.

The session records all main restoration flags true and an observer cleanup error, `Invalid endpoint observer identity`. Preserve both. The observer job is disposed by its cleanup path; the failed session and bundle remain separate from the retry. The retry's elevated handoff must independently verify that no guest, active capture or lab listener remains and the emulator INI is fail-closed.

The separately prepared C09R02 bundle corrects the exact identity guard and adds a package-validation contract check against the actual session-ID producer before guest launch. Five identity cases and all 119 existing harness checks pass. The original C09 package checks passed but did not exercise that identity contract; those earlier checks did not establish observer startup readiness.

## Live acceptance

The operator drives EULA if prompted → Play → EQOA 2 → saved lab login → news Continue. The existing isolated harness owns capture, network containment and restoration. Capture starts before Play. The tracer runs without manual debugger pauses. Close PCSX2 at the next stable screen after capturing it.

Require a positive host-file read (expected candidate length 17), successful host-list loading or independently correlated progression beyond the prior loop, and the subsequent file/network operation. With a successful alternate read, a fallback read is not required. No-response behavior at the candidate game endpoint may be a later boundary; do not infer server-selection success from merely resolving this card gate.

At preparation time, runtime acceptance, the next transition and server-selection rendering were **UNKNOWN**. The [C09R02 result](../interpretations/e04-c09-host-loading-20261114.md) subsequently verified a 17-byte alternate-host read, an empty Server Selection screen and outgoing UDP/10070 traffic. A received shard list and selectable server remain unverified. Raw card images, captures, logs and screenshots remain outside Git.
