# Shared-IP admission and slot reuse

December 8, 2026, America/Chicago. The disposable Grease-Monkey discovery fixture uses real UDP sockets on loopback, eight concurrent client flows, and a ninth client with a distinct account and source port. Authentication and rosters are supplied by the fixture. No running world, production listener, database, or PCSX2 client participates.

| Scenario | Observed result |
| --- | --- |
| Eight connections on one IP | All eight reach world entry and receive movement acknowledgements. |
| Ninth with the eight earlier lobbies reset | It gets a shard offer. The full selected-world listener sends no reply to its startup. The eight existing clients continue acknowledging movement. |
| One client logs out with prior lobby cleanup | The ninth is blocked while the logout receipt is retained. At nine simulated seconds, an explicit retry enters and all eight occupants receive movement acknowledgements. The configured receipt retention is eight seconds. |
| One client logs out with lobbies retained | The ninth is blocked in discovery, even after the selected-world slot expires. At 301 simulated seconds, it can retry and enter while the seven remaining clients stay active. Lobby entries expire after five minutes. |

These results qualify the current Grease-Monkey implementation under synthetic client traffic. The bound is eight contexts per listener for the instance. The code does not apply a separate per-IP quota. This experiment did not run nine emulators, measure real authentication throughput, or establish what the stock client displays at capacity.

After building `tests/Nighthaven.Discovery.Smoke`, run its Release DLL with `--shared-ip-capacity`. The fixture creates its own ephemeral ports and advances its test clock for retention checks.
