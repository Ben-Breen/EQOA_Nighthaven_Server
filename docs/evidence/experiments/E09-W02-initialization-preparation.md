# E09-W02 — complete candidate and offline preparation

November 16, 2026. **OFFLINE AND ACTUAL NO-GUEST SERVICE CHECKS PASSED; GUEST TEST NOT RUN.** The initial stopped-MySQL blocker was cleared on the subsequent read-only check. No W02 guest run, accepted initialization, visible world or safe spawn is claimed. W01 remains preserved as the transport-only control.

**Later November 16 update:** the subsequent W02 guest run closed/restored, but discovery keepalives were rejected before world initialization. The introductory no-guest statement is the preparation checkpoint only. See [W03 retry](E09-W03-operator-paced-retry.md) for the observed boundary and requested removal of operator-pacing expirations; no W02 world success is claimed.

## Test objective

Send one complete, independently decoded `0x000D` candidate after the acknowledged character list and owned `0x002A` selection for **Ellessar, level-one Elf Rogue**. Observe distinct outcomes: candidate bytes actually sent, transport acknowledgement, source-derived client readiness `0x0014`, visible world, ground placement and camera direction. Readiness alone does not establish a visible player, functioning movement or safe collision. Its absence does not identify the first failed operation without further evidence.

The [spawn candidate](../interpretations/e09-elf-rogue-spawn-candidate-20261116.md) is world `0`, position `(18216.6, 75.5557, 7294.82)`, HPR `(-2.91637, 0, 0)`. The [coordinate check](../interpretations/e09-coordinate-conventions-20261116.md) records the static media/table cross-check and analyzed axis conventions. Live validation at Tethelin's Rogue guild remains **UNKNOWN**.

## Explicit candidate values

These choices define a disposable parsing/world-load hypothesis, not original-service defaults or a production character state:

| Fields | Candidate and evidence |
| --- | --- |
| Mode/path | Mode zero, narrow `data\tunaria.esf`; normal original-disc path, not alternate-mode streaming bypass. **CONFIRMED — reference** behavior. |
| Player identity/name/class/race/level | Read from the verified account's acknowledged owned list. Only level-one Elf Rogue Ellessar is in scope. Persistent character ID remains distinct from transport self/source identity. |
| World/position/HPR | Narrow reference-derived transform above; **INFERRED** safe guild spawn, pending runtime check. |
| Experience/debt, training, cap, breath | `0/0`, `20`, `255`, `255`; **NIGHTHAVEN DECISION — synthetic lab hypothesis**. Field interpretations remain reference-derived. These are not copied progression data or values derived from creation allocations. |
| Carried/banked Tunar | Explicit synthetic first-load `0/0`, consistent with the operator's initial-currency policy. **Not** a stored-balance read, migration, reconnect reset or persistent currency milestone. Future loads must use durable balances; absence of those fields is not evidence of a stored zero. |
| Text sets/quests/items/auction pools/corpse/abilities | Empty, with the actual counted/flag encodings and fixed metadata retained. This tests syntax, not complete gameplay. |
| `p2BB60` / `p2BB0C` | `0` / `0xFFFFFFFF`, from analyzed construction; **CONFIRMED — reference**. |
| Inventory/bank metadata | Raw 32-bit zero, consistent with analyzed Clear; **CONFIRMED — reference**. |
| Movement/mastery speed | Binary32 `8.833333`, an analyzed construction value; acceptance still **UNKNOWN**. |
| Crafting/mastery tokens, 29 mastery stats, seven bonuses | Zero, consistent with the analyzed constructors; **CONFIRMED — reference** for those resets. These are the mastery section, not a verified initial HP/power replication block. |
| Six crafting slots / four mastery integers | All 24 raw slot words and the four packed integers explicitly zero. **NIGHTHAVEN DECISION — disposable neutral-value hypothesis**; original defaults remain **UNKNOWN**. There is no unnamed padding. |

No historical character/content database, proprietary resource payload or captured initialization blob was imported. The runtime reads existing character rows; character creation/deletion and world/currency SQL writes remain disabled. No persistence schema or Nighthaven application code was changed for this preparation.

## Independent fixture check

The private disposable bundle is `.nighthaven-e01-lab/E09-Runner-W02`, beside the independent Git repository. Its writer and separate reader have no shared field schema, packing helper or import between them. Both follow the pinned source contract in [W02 preparation](E09-W02-initialization-contract.md). The reader reports every consumed field span, rejects truncation/nonfinite transform values, and requires end-of-input. This is an engineering check of the candidate, not a guest parser execution or captured golden exchange.

Synthetic `LabElfRogue`, ID 7 fixture:

| Section | Byte interval, end exclusive | Length |
| --- | --- | --- |
| Opcode/source mode/world path | `[0,23)` | 23 |
| Player identity/state/world/transform | `[23,75)` | 52 |
| Text/quest counts and fixed words | `[75,88)` | 13 |
| Inventory and bank | `[88,101)` | 13 |
| Corpse flag and abilities count | `[101,103)` | 2 |
| Movement speed and crafting token | `[103,111)` | 8 |
| Six fixed crafting slots | `[111,207)` | 96 |
| Mastery token/integers/speed/stats/bonuses | `[207,255)` | 48 |

- Total encoded and independently consumed: **255 bytes**, no trailing bytes; SHA-256 `da35fe24be7402dfdd68142cbaeb34a0202e4cfe56bf3fc61763e414285b28c0`.
- Full synthetic fixture/decision/offset report SHA-256: `e4b46d9431ed7bcea6a6c503e59ecad50d959c78606ffda4ff9296dd4ca4ecff`.
- An ID-1/Ellessar-shaped offline candidate consumes **252 bytes** because its name is shorter. Runtime identity still comes from the current owned row; it is not forced to ID 1.
- The encoder stays below the existing **1100-byte application-body bound**. No new segmentation behavior is introduced.

Tests cover every byte truncation, trailing data, the independently recorded 24-byte transform, fixed-slot sentinel values, omitted slots, wrong bank-count width, nonempty out-of-profile counts and player/profile bounds. They do not establish client acceptance of empty gameplay collections.

## Disposable runtime behavior

- Reuse the W01/S15 updater, account, TAP containment, source-card and patch inputs. Host Wi-Fi stays enabled; no new client patch, ISO/card-source modification or endpoint change.
- Validate account ownership, acknowledged list and exact entry request before producing the candidate. Record it and independently decode it before transmission.
- Send entry transport receipt first; then reliable `0x000D` at server sequence **4** on the current master conversation. Permit acknowledgement 4 only after the initialization send is attempted. Receipt, initialization acknowledgement and readiness are separate records.
- A repeated entry request cannot choose another character or overwrite the first observation. Retries retain identical application bytes and sequence 4. A maximum of five transmissions with two-second retry opportunities on validated client traffic is an explicit **NIGHTHAVEN DECISION — experimental policy**, not a verified original requirement. There is no autonomous idle retransmission timer.
- Capture post-initialization reliable messages and known pings; transport receipts imply no application acceptance. Exact reliable `0x0014` with no body is recorded as the source-derived readiness candidate. Unknown application messages are recorded without invented gameplay responses. Unsupported channels remain captured raw and rejected by the bounded helper rather than guessed.
- The guest datagram budget is 8192 for this observation. No new wall-clock session timeout is introduced; close the lab normally after the first stable result. This is not a playable-session implementation.
- Private reports include the generated application payload, independent field ledger, send-attempt hashes, observed acknowledgement/readiness and read-only before/after character-list comparison. Actual sends must also be checked in saved response files/TAP capture. No initialization report sets rendering or ground placement to true automatically.

## Validation actually performed

| Check | Result |
| --- | --- |
| Python offline suite | **90 passed**, including fixture, ownership, ACK-bound, duplicate/retry, readiness and failure-injection coverage |
| Core PowerShell synthetic regressions | **119 passed**, no guest/network actions |
| Host-online guard | **9 passed**, mocked boundaries |
| Shard startup / socket cleanup | **11 / 4 passed**, mocked boundaries |
| Service-qualification interpretation / DNS scope | **103 / 6 passed**, synthetic only |
| Frozen package hash validation | **PASSED**, no network queries or guest boot |
| Existing lab MySQL/schema check | **PASSED on recheck**: saved lab connection and read-only character-schema readiness verified. Initial error 2003 was observed while `wampmysqld64` was stopped; no credential/grant failure was established. |
| Actual service-only startup/capture/recovery qualification | **PASSED**, session `E09-W02-20261116T233623145Z`; see the qualification evidence below. |
| W02 guest/world/placement test | **NOT RUN** |

### Actual service qualification and startup-state handling

The first ordinary-token attempt refused before live changes. After operator-approved Windows elevation, the next attempt stopped before capture because production Technitium had restarted with the laptop, whereas the frozen inner harness requires a stopped initial DNS service. Neither refusal booted a guest. These are startup-context failures, not client/protocol results.

The private `Qualify-W02.ps1` envelope then recorded Technitium's actual **Running** state, temporarily stopped it under the existing stop/restore authorization, invoked the frozen W02 service-only path, and restored it to **Running** after the isolated DNS console stopped. It refuses to restart production DNS over a leftover console. Six mocked envelope success/failure tests passed. This outer service-state handling must also be preserved for the later guest run; the inner `Start-E09-W02.ps1` retains its explicit stopped-DNS prerequisite and must not simply be invoked against Running production DNS.

**CONFIRMED — reference, operational lab evidence:** session `E09-W02-20261116T233623145Z` finished with `SERVICE_READINESS_VERIFIED_NO_GUEST`, `services_ready=true` and `guest_started=false`. All six restoration flags are true; the shard stopped, containment guard was removed, host uplinks were unchanged, and ISO/patch/source-card preservation checks passed. All **58 session file references plus eight input references** matched their recorded hashes. Technitium was independently checked Running after the outer envelope completed. This establishes service readiness/recovery, not client interoperability or world loading.

- Restricted `service-qualification.json` SHA-256: `44dad72be384f10676973cd396454f180717fa8833d70fa3b8e0e68f38b1bd4f`.
- Session-status SHA-256 at review: `fdad9949a68e4124e68575ac86490f669febd04368f6c1c8354175927d8edeee`.
- Private outer-envelope result SHA-256: `ddc78e525025e815b1732073501e863dd8b3c51754ca717a35251cf016f3d6b0`; prior/after DNS state Running, restoration true, guest requested false.

## Handoff gate and observation procedure

1. Make the existing WAMP MySQL lab service available, then repeat the read-only database/schema check. Do not alter credentials, grants or schema to work around an unavailable service.
2. Qualify the **actual W02 bundle** with services only and no guest: verify TAP-bound listeners/capture, source inputs and complete restoration while host uplinks remain unchanged. Earlier W01 qualification and synthetic tests do not substitute for this.
3. Once qualified and the operator is ready, capture before Play, accept EULA if prompted and use the verified lab adapter/profile. Log into the existing test account, select Nighthaven and existing Ellessar, then Play/entry rather than Customize.
4. At the first visible world or stable loading/error result, take F8 **before moving**. If the world appears, inspect whether the player is above/on/below the floor and whether the scene is the intended guild vicinity. Note camera direction; do not equate camera orientation with a verified compass label. Do not begin combat, currency transactions or extended gameplay.
5. Close normally, verify recovery and inspect raw traffic/logs/screenshot before promoting any result. If no readiness is observed, preserve the failure boundary rather than assuming a collision or spawn defect.

**Next measurable action:** one operator-driven W02 guest run, retaining the qualified service inputs and DNS stop/restore envelope. Completion evidence is the generated initialization payload and independent decode, actual sends/ACKs/readiness in the capture, screenshot/operator observations of world/ground/camera, and the normal-close restoration report. A readiness packet alone cannot complete the ground-placement check. No guest run is claimed here.
