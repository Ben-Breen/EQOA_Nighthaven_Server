# E05-S06 — legal race/class creation coverage

Prepared November 14, 2026. The preparation record below is retained; the later [S06 result](../interpretations/e05-s06-character-save-20261114.md) verifies the first Elf Rogue save and a separate second-creation failure. This separately pinned private runner preserves S05 and its failed Elf Rogue attempt.

## Why S05 did not save

The operator selected Elf Rogue. The saved creation request decodes to race one, class six; the operator confirmed the selection. The S05 adapter admitted only level-one Gnome Necromancer and rejected this request before reaching SQL. Read-only diagnostic replay reproduced that validation rejection with SQL writes blocked. The table remained empty. The probe sent its transport receipt, but no refreshed success list. Restoration flags and socket cleanup passed. This is not evidence of a MySQL write failure or a successful character creation.

## Coverage change

**CONFIRMED — reference.** The pinned public client analysis, revision `e803a6abd9b038c758603dc0f236561906d5530b`, defines race/class/origin compatibility in [src/virace.cpp](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/virace.cpp). S06 independently represents its technical class masks for ten playable races and fifteen class IDs, including the distinct human origin masks. The original client remains responsible for its unchanged expansion-entitlement/menu gates; this candidate does not bypass them or claim they were independently verified server-side.

**NIGHTHAVEN DECISION.** Accept level-one client-legal creation inputs in this lab profile instead of hard-coding one pairing. Derive domain labels, validate the pairing and origin, and calculate the corresponding male/female resource ID using the established hash. Preserve all captured creation choices in the existing lab schema. No historical templates, race-stat bonuses, starting inventories, assets or world data are imported. No additional database privileges or migration are needed.

The legality module is shared by input validation, persistence and rendering so one layer cannot accept a pair that another silently rejects. Pairing checks occur before staging the creation receipt/save. Nonstandard combinations remain a separate future experiment. A finite compatibility catalog in this experiment is not a permanent Nighthaven gameplay rule.

## Offline validation and live gate

Four catalog tests exercise every race/class entry against explicit expected sets, every legal origin/pair in both genders through storage validation and populated-list encoding, human origin differences, Elf Rogue, and rejection of nonstandard/out-of-range inputs. Twelve persistence tests, eight protocol tests, two ACK/save handoff tests, three client-record/render tests, 119 harness checks and package/hash checks pass. These controls establish readiness, not live acceptance of every combination.

Next run: choose any normal combination offered by the unchanged target client, create one character and verify durable readback and refreshed listing. Stop before world entry. After creation works, a separately scoped deletion test should verify target ownership, confirmation, refreshed list, persistent removal and a fresh-login check. The lab user currently has SELECT/INSERT; this document does not grant DELETE or select physical-versus-logical deletion policy.

At preparation time, S06 was local only; no experiment, commit, push, database write or client/reference change occurred to make that coverage update. The subsequent live result is recorded separately above; it does not verify every legal pairing at runtime.
