# E05-S07 — sequential creation and persisted-list check

Prepared November 14, 2026. The operator authorized one isolated test after the [S06 review](../interpretations/e05-s06-character-save-20261114.md). The preparation record below is retained; the subsequent [S07 result](../interpretations/e05-s07-sequential-creation-20261114.md) verifies both new saves and the prior saved character's reload.

## Bounded correction

The separate private S07 bundle stages the next reliable creation after the previous creation committed. Exact repeats of the current creation retain duplicate suppression, and transport acknowledgement still precedes persistence. S06 and its evidence remain unchanged. General reordering, late older requests and sequence wrap remain open.

Thirty offline tests pass across handoff, game protocol, database adapter, character rendering and legal catalog; 119 mocked harness checks pass. The sequential test verifies two distinct writes, a two-entry refreshed-list candidate and no extra writes on ten repeats of the second request. Package identity/hash checks and read-only database/schema readiness pass. No new database privileges, migration, nonstandard combination unlock or gameplay behavior is included.

| Private package component | SHA-256 |
| --- | --- |
| Operator launcher | `442a2f54297a6bd95c9986223b41991de3bb9691a9e51b80817aedd144dd2381` |
| Entry point | `85dd6a61628c28606d405f29f0bf38e46218303fb6b05b54a1ea1ce01a09982c` |
| Bundle manifest | `fa05c9a1fb8f7a6d20e90e24507dfcef1b0fbaabbb05416deb9848832fb4bc2d` |

## Run and acceptance

Use the existing TAP-only containment, capture-before-Play, pinned original input and disposable working-card procedure. External networking is temporarily disconnected and restored by the harness. The unchanged original client menu determines legal race/class availability. Names must be distinct and within the existing 23-byte UTF-8 lab summary bound.

1. Log in to the same disposable account. Take F8 of the pre-existing Elf Rogue entry. This tests loading the prior run's saved character after a new guest start; merely connecting does not satisfy it.
2. Create two new standard characters in the same selected-server session. Take F8 after each refreshed list. Expect the prior entry plus two new entries if both complete.
3. Close normally after the two attempts, or at the first stable error. Do not delete characters or select a character to enter the world. There is no automatic second run.
4. Review each distinct request, acknowledgement, verified database input, refreshed-list response and client acknowledgement separately. Compare the initial inventory with the final inventory, retain screenshot hashes, verify artifact inventories and restoration, and preserve any overall failure status.

**Acceptance questions at preparation time, subsequently reviewed above.** Runtime acceptance of sequential creation, positive rendering of the prior saved character after a cold start, and persistence/display of both new creations. Reload of the two newly created characters would require a later separately authorized start; this run cannot prove that future observation. Deletion remains a separate preparation/test, and raw captures, card data, screenshots and credentials stay in restricted storage outside Git.
