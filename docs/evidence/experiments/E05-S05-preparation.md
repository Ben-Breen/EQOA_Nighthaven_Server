# E05-S05 — creation persistence preparation (not launched)

Resumed November 14 after an interrupted preparation. S04 and its pinned runner remain preserved. The initial checkpoint below preceded final integration; the later readiness section records what was subsequently completed.

## Verified preparation

- Read-only checks confirm the character migration's 19 fields and unique account/request digest index are present. The recovered adapter's schema/identity check passes.
- The private character adapter passes 12 offline tests for transactional insertion, independent readback, duplicate recovery and failure handling. It uses the saved scoped MySQL login and SELECT/INSERT only. Its initial lab profile is level-one Gnome Necromancer, not a gameplay restriction for future Nighthaven.
- Eight recovered protocol tests and two new creation-handoff tests pass. Creation receipt produces a transport acknowledgement before the application persistence callback. Simulating 118 identical retransmissions produces one persistence action. A failed save produces no success list or blind repeated write. Acknowledged refreshed lists stop generating replies.
- The separate character-list serializer requires an explicit rendering profile for populated lists. No historical default-character data or proprietary resources were imported.

These are preparation/control results, not proof that a live client can save or reload a character. Schema checks were read-only and the adapter tests used mocked SQL.

## Readiness work at the initial checkpoint

1. Complete the runtime wiring so the transport invokes persistence only after successfully sending the receipt acknowledgement, preserves each reply artifact separately, and reports sanitized save/readback results.
2. Establish the populated-list rendering inputs, including model/equipment representation. Those values are absent from the captured creation request; the serializer must not silently invent a correct avatar. Any deliberately minimal rendering candidate needs explicit provenance and acceptance limits.
3. Freeze/hash the S05 package and launcher, run the existing isolation/recovery checks and refreshed-list tests, then arrange one operator-driven isolated run.

Acceptance requires one durable row for the submitted request, matching decoded fields/JSON, a client-accepted refreshed list, and later cold-start readback without another insert. World loading and all-race/class research do not occur in this save test. No commit or push is authorized by this preparation record.

## Completed integration and source checks before the approved run

**CONFIRMED — reference**, scoped to public client analysis revision `e803a6abd9b038c758603dc0f236561906d5530b`: `VIClient::CharacterList` in [viclient.cpp](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp) reads the name and nine signed packed fields, then raw robe (four bytes), robe tint (one), three weapons (12), attack selectors (three), armor selectors (six) and tints (six). The raw tail is 32 bytes; the historical server's longer template is not adopted. `VICharRecord` in `game.h` supplies the measured field sizes. `ReadString` in `vimemstream.cpp` uses a four-byte length and a 24-byte destination including NUL, so this profile bounds names to 23 UTF-8 bytes.

The Gnome male/female resource identifiers are independently calculated from their technical names using `VIHashResourceID`'s multiply-by-131 recurrence and 32-bit wrap, as described in `src/vihash.cpp` and the Gnome references in `src/virace.cpp`. The client's `CreateCharacter` initializes its preview record to zero, sets the selected model/appearance and robe −1. S05 uses that unequipped preview shape: no robe, zero weapon/armor/tint selectors. No historical character templates, equipment, resource bytes or assets were imported. These source checks justify a response candidate, not a claim of runtime rendering success.

Runtime integration sends the transport receipt before invoking persistence. Each receipt/application reply has a distinct restricted artifact. A successful durable row/readback precedes the refreshed reliable list; failures produce no creation-success list. Duplicate requests do not repeat the insert. Acknowledged lists stop generating redundant responses. The selected account is bound to the prior verified TCP login; this still does not independently establish game-credential authentication.

Final checks passed: 12 adapter tests; eight protocol tests; two ACK/save handoff tests, including 118 duplicates and a failed write; three independent client-record/hash/bounds tests; 119 harness checks; account/news controls; scoped cleanup controls; package pinning and live read-only schema readiness. The migration is present. The operator approved one isolated S05 creation test. The live result remains pending review; no further run is automatically authorized.
