# W04 — automatic initialization/load boundary trace

November 16, 2026. **PREPARING; no W04 game run yet.** This follows the [W03 loading stall](../interpretations/e09-w03-loading-boundary-20261116.md). The initialization response, transform, PNACH, source card, endpoints and news are unchanged. Operator-pacing expirations remain disabled as in W03.

**Preparation update:** the final host binary and actual-recompiler synthetic controls passed, and W04's package/database and offline regression checks passed. The automatic diagnostic is prepared for an operator-driven run; no W04 game execution or stall location is yet claimed. Operator availability was requested separately.

## Question and read-only instrumentation

Determine whether the original client's initialization stream completes without error, then identify the last completed stage and first stage/resource call without an observed return. Do not adjust coordinates or invent another server response before locating that boundary.

The private PCSX2 host logger traces calls/returns for the following pinned public-analysis labels. **CONFIRMED — reference:** each target's first three instruction words were cross-checked against the original CLIENT module (SHA-256 `ad8c8326059d36ae9dfa45c31c2acaed67945ec70c1b19655ad35d5a30d6c1e0`) at base `0x00BB4980`. Matching three entry words is a checkpoint guard, not independent verification of every function body or every provisional name.

| Analyzed label | Candidate EE address |
| --- | --- |
| Msg000D | `00BD0630` |
| Player Read | `00CBA850` |
| Mastery ReadState / parser tail | `00BF71A0` |
| ReleaseGame | `00BC0D80` |
| EnterGameLoad | `00BC0F28` |
| LoadModels | `00BD4E60` |
| LoadWorld | `00BD50E8` |
| EnterWorld | `00BD51C0` |
| LoadInvIcons | `00BD4FA0` |
| Msg0777 error/reset | `00BD89F0` |

The logger activates world diagnostics on a signature-matched initialization call. It records stream position/size/sticky error at stage returns, following the public `VIMemStream` layout (`+0x10/+0x0C/+0x14`) and a readable stream argument. It never dumps the stream contents. Argument/stream interpretations remain source-derived until corroborated in the actual run; unreadable arguments are marked rather than guessed.

Calls made inside the verified LoadModels, LoadWorld and EnterWorld address intervals receive bounded call/return logs. Filename-shaped printable arguments from argument registers are recorded without arbitrary buffer dumps. Pointer/integer return words are raw observations, not automatic success labels; return semantics depend on the actual callee. A missing return while the operator observes a stable loading screen identifies a candidate wait boundary, not proof of a crash. Deeper calls may require a narrower subsequent trace.

The host reads registers/memory only. It does not write guest memory, add breakpoints, pause emulation, modify game resources or bypass an error. Existing W03's card-trace executable remains preserved; the new executable has a separate `inittrace` name and must be independently pinned into W04's process-ownership checks. A signature mismatch, capacity exhaustion or missing checkpoint must be reported as incomplete instrumentation, not client failure.

## Validation gate

- Host-only C++ control passed: signature mismatch does not arm the logger; synthetic calls/returns record a known parser return, `pos=250,size=250,error=0`, filename and known return value. No emulator/game/network was used for this control.
- The rebuilt emulator's actual recompiler must also pass an independently authored synthetic ELF control with networking disabled and its original lab INI restored. No proprietary resource body belongs in that ELF or Git.
- Pin the final executable/source hashes; verify actual guest process identity rules use the new executable everywhere. Run W04's offline suite/package/database checks before handoff.
- Preserve the same isolated capture and production-DNS restoration envelope. No guest run is claimed while these checks are pending.

## One diagnostic game run, once ready

Operator drives the existing login/character flow to Ellessar -> Enter World. No manual pause/register inspection. Capture an F8 loading/world/error screen, leave it briefly for automatic trace collection, then close normally. Compare the initialization send/ACK and any readiness with parser error/consumption and stage/resource entry/return logs. Keep raw logs, card, captures and screenshots restricted outside Git. Verify restoration before interpretation. This is not a playable-world acceptance or a Grease Monkey/news test.

## Completed preparation evidence

**Live correction notice:** [W04 revealed a relocation defect](../interpretations/e09-w04-trace-relocation-defect-20261116.md): the fixed analysis-image addresses did not match the loaded CLIENT base. The controls below passed but did not test relocation. They do not validate W04's live world-stage coverage. A runtime-resolved logger and relocated synthetic control are being prepared; the stall remains unlocated.

- Separate executable: `pcsx2-qtx64-inittrace.exe`, SHA-256 `12854cb24fbf936b500cd4727522a7d0609a9a7d681c5cac46bafbe1c114b076`. Build metadata identifies PCSX2 v2.8.2, source `fd9d310ccbb6b8b62c976da8886a3c8fd3a10ff3`; scoped Git ownership configuration was used without global Git changes. The qualified W03 `cardtrace` executable was preserved.
- Protected synthetic-control artifact `E09-InitControl-20261117T003211268Z`: valid case records stage entry/return, stream `pos=250 size=250 error=0`, resource name and known return `0x1234`; invalid-registry case emits no world-stage trace. Both passed in the actual recompiler, guest networking disabled, no game started, INI restored byte-for-byte. The native control uses an explicitly bounded automated verification wait; this is not a timeout on the later operator-paced game run.
- W04 offline Python suite: 100 test executions passed (including imported cases); core synthetic PowerShell suite: 119 passed; DNS/live-envelope mocked recovery: eight passed. No live services were used for those tests.
- Final frozen package verification and read-only MySQL/character-schema readiness passed.
- W04 manifest SHA-256: `d1e2b12106348b9eb69aa2f7ac92418dc6601ff20c6891baaa5be21de4c3a0ae`.
- Synthetic initialization fixture remains unchanged: SHA-256 `da35fe24be7402dfdd68142cbaeb34a0202e4cfe56bf3fc61763e414285b28c0`.

The logger is validated; the game's actual parser/resource outcome remains **UNKNOWN** until the diagnostic run. No guest result, database/content change, commit or push is implied by successful instrumentation tests.
