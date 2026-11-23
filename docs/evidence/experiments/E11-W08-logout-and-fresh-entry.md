# E11 W08 logout and fresh entry

Use the [W07 world exchange](../interpretations/e09-w07-avatar-hud-movement-20261121.md) unchanged for the same owned Ellessar character. Capture the normal in-game logout action and the first visible result. Then start a fresh lab session, log into that account, and verify that Ellessar, the world and the HP/Power display return. Each boot gets a separate restricted capture and independent restoration record.

**CONFIRMED — reference.** The pinned client source suggests a reliable opcode candidate `0x09B0` before closing the game connection and returning to login. The capture must establish whether this action emits that message, a reset, or both, and which reliable/conversation identifiers they use. [Logout candidate](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L3076) · [Return-flow candidate](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L12448)

1. **Logout trial.** Enter the world as Ellessar, move briefly, then use the game's logout option. Capture the screen it reaches before closing PCSX2. Retain TAP through the transition and record client messages, transport receipts, and any reset.
2. **Fresh-entry control.** After the first run restores the lab, start another boot. Log into the same account, select the same character, and capture the restored list, avatar and HUD as available. Record the new session identities and initial position sample.
3. Verify the restricted artifacts, entry-time and final read-only character inventory, and restoration after each trial. The lab probe has one TCP login per boot. Fresh authentication and world reentry do not establish same-process relogin, retained session identity, or position/stat persistence.

Package verification, 108 Python checks, 119 harness checks, eight wrapper recovery checks, and the read-only MySQL readiness check passed before launch. The runner and raw captures remain outside Git. World-state recovery and transparent reconnect remain separate evidence targets.

The [logout trial result](../interpretations/e11-w08-logout-to-server-selection-20261121.md) confirms a return to server selection. The operator deferred same-client world reselection. The fresh-entry control remains unrun.
