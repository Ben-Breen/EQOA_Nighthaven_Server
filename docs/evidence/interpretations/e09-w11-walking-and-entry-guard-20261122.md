# W11 verified outdoor movement and exposed the lab entry restriction

November 22, 2026, America/Chicago. Session `E09-W11-20261122T163453845Z`.

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** Ellessar entered with only the Quest Guide visible indoors. Two later screenshots show Ellessar outdoors near a building with a horseshoe sign. TAP yielded 354 distinct position reports spanning 84.785 seconds, with coordinate changes between 340 consecutive pairs and a peak horizontal departure of about 132,626 quantized counts. The client acknowledged both the Guide baseline and its removal. The route did not show the Guide returning. The connection capture includes a world-reply gap of 44.902 seconds. Its cause and the connection behavior during idle or menu transitions remain open.

| Character | Owned list row | World entry |
| --- | --- | --- |
| Ellessar | Elf Rogue | World initialization sent, world rendered and movement captured |
| Gnomercy | Gnome Shadowknight | Lab rejected 27 copies of the entry request at the Ellessar-only guard |
| Scarymoe | Ogre Bard | Lab rejected 27 copies at the same guard |
| Gizmo | Gnome Rogue | Lab rejected 27 copies at the same guard |

The three rejected characters each appear at Connecting / Entering Game World in the screenshots. The captured requests are reliable `0x002A` and match owned list entries. For each, the lab decision was `W02 is scoped to Ellessar only` and no world initialization was sent. This is a known restriction in W11's test harness. The result leaves these characters' client world entry, starting transforms and faction compatibility untested. Gizmo provides a standard Gnome control for a comparison with Gnomercy.

The emulator closed normally. All 965 probe datagrams matched TAP, 2,090 artifact references matched, all six restoration flags passed, Technitium returned to Running, and all seven queried character rows matched the entry-time inventory.

| Restricted artifact | SHA-256 |
| --- | --- |
| TAP capture | `376f4ae169282aea284bed3506fd492a3bb4ac96073d422c12b8f0c7e5fc54a7` |
| World observation | `42d69e05bb605f3aff6f53412584e76f050a43d80319c15cd2ffb4f6d2051b67` |
| Session result | `5028b7890c8e56f69447ec92eabb65cf3e8c7ae1cfe185e8c37d4c918b572720` |
| Indoor Quest Guide | `5c921e11a4311cd6fd5c250d01b917f66ccb9feb34eef988e8b8b242c1f8cf82` |
| Outdoor waypoint | `4790c53bbf63595fa0fb0ce17eac941d6fa180e9a905c5dcdb55fe3a7131165d` |

All eight original screenshots remain in restricted lab storage. [Walking test](../experiments/E09-W11-quest-guide-and-walking.md)
