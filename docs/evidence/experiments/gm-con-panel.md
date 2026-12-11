# GM duty label in the Frontiers Target panel

**CONFIRMED — client/protocol**, scoped to the installed Grease-Monkey build and PCSX2. In the December 7 Klick Anon survey screenshot, Gizmo is the selected target. The overhead label reads `[GM]Gizmo` and the Target panel reads `Gizmo` in the same frame. This is the current-build baseline.

**INFERRED.** The public Frontiers reference's `VIClient::GetTargetName` reads the selected creature entity's name into a 24-byte buffer. `GetTargetPlayerName` also reads the entity name and has a separate player check. The existing duty display patch updates the local actor's overhead sprite. Which call supplies the Target panel text in the running build remains **UNKNOWN**. [Frontiers client reference](https://github.com/DabDavis/eqoa-decomp/blob/main/modules/client/src/viclient.cpp)

## Focused client test

1. Use a disposable copy of the Grease-Monkey PCSX2 profile and the same Frontiers revision. Use a plain saved character name. Confirm what the roster shows before entering the world and keep the approved candidate scoped to self-targeting.
2. With duty off, target self, then select a nearby NPC, then target self again. Trace the target-name getters and record the call site, selected entity, output buffer length and rendered label. Compare with duty on and `/gm display gold`. Resolve module addresses in the running build before setting breakpoints.
3. After identifying the panel-specific caller, test a presentation-only prefix using the authorized duty display state. Keep the original entity name intact. Guard the panel's output length, including the terminator. Observe self on duty, self after `/gm display off`, self after `/gm duty off`, and the NPC in between. Verify that reselecting or refreshing the target clears stale text.
4. Log out and verify that the roster and saved name still match the plain baseline. Retain the screenshots and trace outside Git. Stop at a failed transition and restore the disposable profile.

Pass when the panel shows `[GM]<name>` only while the selected self-target is on duty with GM display enabled, and both the roster and database keep the plain name. Another player's client seeing the tag requires a separate replication test.
