# E05-S07 — sequential creation and saved-character reload verified

Session `E05-S07-20261114T220717003Z`, reviewed November 14, 2026 (America/Chicago). The operator reports that the run worked flawlessly. The saved protocol events, two screenshots and read-only database comparison support the scoped results below. Preparation and package fingerprints are recorded in the [S07 run card](../experiments/E05-S07-sequential-creation.md).

## Verified observations

**CONFIRMED — client/protocol**, restricted to this isolated Frontiers/PCSX2 configuration:

| Stage | Saved evidence | Result |
| --- | --- | --- |
| Login after a new guest start | Initial list reply at event 7 contains the prior S06 character; client acknowledges at event 8; first screenshot shows the selected Elf with Level 1 / Rogue | Prior saved character reload and visible selected-character preview verified |
| First new creation: Gnome Rogue | Request event 10, reliable sequence 2, race/class IDs `3/6`; committed readback, two-entry refreshed list and client acknowledgement at event 11 | Saved and listed |
| Second new creation: Ogre Necromancer | Request event 13, reliable sequence 4, race/class IDs `9/11`; committed readback, three-entry refreshed list and client acknowledgement at event 14; final screenshot shows all three entries and the selected Ogre with Level 1 / Necromancer | Saved and listed in the same session |

The character-list responses use server reliable sequences **3, 4, 5**, with counts **1, 2, 3** respectively. Each response body equals the independently serialized corresponding prefix of the account's persisted inventory. Both newly submitted decoded inputs match exactly one database row each; the account has three character rows afterward. Character names and account/credential identifiers are omitted here.

**CONFIRMED — reference.** Race/class labels follow the pinned technical catalog used by the lab adapter. The positive visual observations corroborate Elf Rogue and Ogre Necromancer in this environment; the screenshot does not separately show the new Gnome selected. None of these observations proves every legal pairing, model/appearance option, authoritative gameplay stats or original-hardware compatibility.

The helper recorded **14 receives, 11 replies, zero rejected events**, closed its sockets and reported `STOPPED` with no error. The guest closed normally at the operator's request. The harness result remains the original **COLLECTED_PENDING_REVIEW**; this independent review accepts the named milestones without rewriting raw result files. No deletion, nonstandard creation or world entry was performed. Reloading the two new characters after another guest start remains unobserved; the cold-start result here concerns the prior S06 character.

## Integrity and restoration

All **190 file references** passed size/SHA-256 checks: eight input references, 72 run references and 110 session references. Counts include overlapping references. The two original ETLs and their derived pcapng conversions remain restricted outside Git with logs, cards, request bodies and screenshots.

All recorded restoration flags passed: guest stopped, INI fail-closed, DNS restored, owned listeners stopped, listener firewall rules removed and physical adapters restored. Final state also records shard shutdown, source-card preservation and unchanged ISO/patch inputs. No automatic second run was launched.

| Restricted artifact | SHA-256 |
| --- | --- |
| First converted capture | `b522a0c502d9a938923dab63d648d48b452a44e77fd6b3b5aeeb038f5af9b4ea` |
| Initial saved-character screenshot | `147c454b001b5b2f74d1fe98ef52e6731f5f52a92e0f5d9de558d8f069cdff4e` |
| Final three-character screenshot | `125f9374439a7c3a671ee3e68a660db504cc4d2c85dccb28e160ee17353b8470` |
| Shard helper result | `a00516776aeaf3e7ca07305bb455efffd82dc28283443a305459ca9292a337df` |
| Session result | `295b18fa00d7b1877eb8fc1a7280b9e79c119a7fc6553806ad8bbbbaa693cee2` |

Raw capture bytes remain authoritative; decoded labels, comparisons and explanations remain separately reviewable interpretations. Live duplicate suppression is not claimed from this run's zero-rejection outcome; the duplicate scenarios were tested offline, while general late/reordered retransmissions remain open.

## Next scope, confirmed with the operator

**NIGHTHAVEN DECISION.** Test deletion first, then one nonstandard creation, preferably Gnome Monk. Prepare deletion ownership/confirmation/request evidence and narrowly scoped persistence handling before launch. Acceptance requires the selected owned character to disappear from the client list and durable state while the other two remain unchanged, with safe duplicate handling and a later fresh-login check. Physical-versus-logical deletion policy and any additional lab-user privilege remain unselected; this review grants no database permissions.

Gnome Monk remains a separate disposable compatibility candidate after deletion. The present baseline rejects that nonstandard pair. Menu access, emitted IDs, server acceptance, persistence and rendering must be measured separately, with rollback to the known-good standard profile. This order does not authorize world loading or decide Classic/Regular/Chaos gameplay rules. No commit or push was performed during this review.
