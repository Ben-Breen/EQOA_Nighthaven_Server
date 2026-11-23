# E09 W09 stationary NPC visibility and bulk placement

November 21, 2026, America/Chicago. The isolated Frontiers/PCSX2 lab uses Ellessar's verified W07 entry sequence and a disposable working card. The placement fixture contains five independently authored synthetic rows. It exercises quest, banker, coachman, merchant and Spirit Master roles as catalog entries. Each uses an existing client model already qualified in W07. No services or dialogue are attached. Eterin Nitegazer remains the proposed historical placement target pending verified placement and appearance evidence.

## Experimental candidate

- **CONFIRMED — reference.** The client entity-channel reader creates an entity from a kind, ID and type prefix and then reads its state. A received decoded length below five clears that channel. [Client reader](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L18083)
- **CONFIRMED — client/protocol, scoped W07.** The isolated client displayed Ellessar after a creature baseline on channel zero. Client position reports supplied a stable initial reference and measurable displacement. [W07 evidence](../interpretations/e09-w07-avatar-hud-movement-20261121.md)
- **NIGHTHAVEN DECISION, experiment only.** Activate one placement on channel 1 for the pilot. The five-row batch uses five distinct channels and entity IDs. Use a lab boundary measured from the first reported position, with reentry at 160 horizontal quantized counts and exit at 350. These thresholds isolate appear, clear and reappear during a short walk in the same room. They do not define final proximity rules. The pilot and bulk modes use the same authored data and encoder.
- **Offline qualification.** The package pins, 111 Python tests, 119 harness tests, eight recovery tests and the read-only database check passed. Synthetic wire tests decode the pilot's initial baseline, one-byte clear and same-identity recreation, and decode five records in the bulk response. Validation rejects duplicate IDs, duplicate channels, unsupported models and invalid offsets.

## Live checks

1. **Pilot.** Enter as Ellessar and look for `Lab Quest Guide`. Capture the actor and floor placement. Walk a few steps away and return to the initial spot. Capture the NPC leaving and returning. Compare screen observations against the channel update and exact-sequence acknowledgments.
2. **Bulk.** After the pilot establishes visibility, activate all five synthetic rows in one isolated session. Check that the expected set appears once each and returns without duplication. Use the observed terrain to review offsets individually. If the connection warning appears, capture it and compare its timing with the last client position report and server reply.
3. Close PCSX2 normally after each trial and review final restoration. Keep captures and screenshots in restricted local storage.

The [pilot result](../interpretations/e09-w09-npc-pilot-20261121.md) confirms one rendered, targetable actor and the channel clear/recreation behavior. Multiple actors and historical NPC placements remain **UNKNOWN** until observed.
