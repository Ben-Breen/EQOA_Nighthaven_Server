# Nighthaven operations tools

Build the Release projects for NOS, NOD, NCM and NDT under `tools`. NCM is a Windows desktop application and requires a Windows Desktop-capable .NET SDK. Run the Release DLLs with `dotnet`. Use `nighthaven-world --help` for the command list, or add `world`, `directory`, `services`, `operator`, or `discovery` for examples and prerequisites.

## Windows launcher

Build `tools/Nighthaven.Launcher` in Release and put `launcher.json` next to the executable. Set `repository` to the checkout containing the Release tools, `runtime_directory` to the local runtime folder, `power_shell` and `dotnet` to the installed executables, and `dashboard_port` to the local NOD port. The optional `worlds` list gives each instance a `world_id`, `display_name`, `start_script`, and `inventory`. Give each configured instance its own startup script and single-world inventory. The filenames resolve inside the runtime folder. Leave the script and inventory empty for a world that still needs setup. Existing launcher settings default to Grease-Monkey using `Start-GreaseMonkey.ps1` and `nos-inventory.yaml`.

The **World** picker controls startup, status, and **Inspect latest log**. It stays locked while the launcher supervises the selected world. **Start server** uses the selected script and **Stop server** shuts down its process. **Open dashboard** uses the shared `dashboard.json`, and **Open Client Manager** opens NCM.

## Operational states

| State | Color | Meaning |
| --- | --- | --- |
| Ready | Mint | The check passed. |
| Starting | Cyan | Startup, registration, or a retry is in progress. |
| Not Ready | Amber | The service responded with a readiness problem. |
| Unavailable | Coral | The service or a required dependency could not be reached or started. |
| Stopped | Gray | The process is shutting down or has stopped. |
| Unknown | Gray | A check is unconfigured or has no recognized result. |

Interactive command-line views use an ASCII banner and color on compatible terminals. Set `NO_COLOR=1` to suppress terminal color. Redirected output omits banners and escape sequences. Status labels are visible on the web and desktop regardless of color. Health JSON and diagnostic event codes remain suitable for automation.

## NOS — Orchestration

Use `nighthaven-nos validate inventory.yaml` to validate the inventory, `status inventory.yaml` to probe configured worlds, and `run inventory.yaml` to supervise them. `status` and `run` emit JSON lines with `--json` or when redirected. Send Ctrl+C or a line containing `stop` to stop the worlds NOS started. Release worlds launched by NOS stop when their input pipe closes. Each world inherits only the Nighthaven variables named in its inventory entry. Put secret values in the launching environment or an encrypted store.

```yaml
schema_version: 1
dotnet: 'C:/Program Files/dotnet/dotnet.exe'
world_dll: 'C:/Nighthaven/nighthaven-world.dll'
worlds:
  - world_id: grease_monkey
    config: 'C:/Nighthaven/config/worlds/grease-monkey.yaml'
    health_port: 10082
    environment: [GREASE_MONKEY_WORLD_DB_PASSWORD]
```

## NOD — Operations Dashboard

Run `nighthaven-nod --config dashboard.json --status` for one snapshot, `--watch` to watch changes, or `--web 10091` for a read-only loopback dashboard. NOD reads `/health/ready` and the bounded tail of the world's structured event log. `operator_port` adds a link to that world's certificate-protected console.

```json
{
  "worlds": [{ "world_id": "grease_monkey", "health_port": 10082, "operator_port": 10444,
    "event_log": "C:/Nighthaven/config/logs/grease_monkey/host.ndjson" }]
}
```

## NCM — Client Manager

Launch `Nighthaven.Ncm.dll` to manage local Windows profiles. Choose your own installed client executable and working directory. Set world ID `grease_monkey` and health port `10082` for the local test world. When the updater listens on a private IPv4 address assigned to the same PC, set **Updater address** to that address, **Updater port** to `7000`, and **Updater path** to `/patch/eqoa/eqoa-frontierslive-update.xml.gz`. A blank updater address uses `127.0.0.1`. Use **Check services** to verify the configured endpoints and **Launch client** to start the selected executable. Profiles are saved under the current user's local application data.

## NDT — Development Toolkit

Run `nighthaven-ndt inspect-events <host.ndjson>` to validate and summarize diagnostic records offline. Add `--json` for an automation-friendly summary. Use `nighthaven-ndt help inspect-events` for limits and exit codes.

## Operator diagnostics and GM authority

The existing operator TLS configuration protects `/internal/operator/diagnostics`. It returns recent events for the running instance, process uptime, working-set bytes, cumulative CPU time and sink-delivery counts. Use `after` for an event sequence cursor and `limit` for up to 256 events. Structured file and terminal sinks run independently.

Add `account_ref` as a hexadecimal account reference to a pinned operator entry and add `gm_authority` to the same operator YAML. Use a dedicated MySQL user with `SELECT` on `nighthaven_accounts.active_gm_authorizations` and supply its password via the named environment variable. The world checks live permissions for the current operator and world on each GM command and denies unlinked, other-world and revoked accounts.

```yaml
gm_authority:
  port: 3306
  user: nighthaven_gm_reader
  server_uuid: '11111111-1111-4111-8111-111111111111'
  password_env: NIGHTHAVEN_GM_READER_PASSWORD
```

With the operator endpoint enabled, open `https://localhost:<operator_port>/internal/operator/console` with a pinned client certificate. The console explains **Refresh Status**, **Enter duty** and **Leave duty**. The default duty session lasts up to 15 minutes. Grease-Monkey configures a four-hour maximum for browser and in-game duty. Browser duty and in-game approval remain separate. Audit records are flushed to `gm-command-audit.ndjson` in the world log directory. Keep this directory writable only by the service identity and trusted system administrators. The journal omits duty tokens and passkey proofs. A missing or damaged audit destination prevents duty changes. The Grease-Monkey rehearsal can also approve a specific game session through the same console. [Native command setup and client qualification](../feature-requests/NH-FR-001.md)

Set top-level `webauthn: true` in operator YAML to require passkey verification for **Duty On**. Use a trusted server certificate with `localhost` in its DNS names. Open the console's security key link to enroll and verify. Enrollment starts with the pinned PIV certificate and allows one passkey per certificate. To recover a lost passkey, replace the old certificate pin with a separately issued operator certificate and enroll under the new pin. Verification grants one duty activation within two minutes. The world stores public-credential records in the protected `operator-passkeys.json` in its log directory. Preserve the file and its permissions when restoring service.

## Native UDP discovery rehearsal

Run `nighthaven-world --config config/worlds/grease-monkey.yaml --run-discovery --lobby-port 10071`. Discovery defaults to IPv4 loopback and requires exclusive use of its lobby and configured selected-world UDP ports. Stop the Grease-Monkey Release world first if it owns the selected port. Discovery uses Grease-Monkey's `nighthaven_test` schema.

For PCSX2 on the same Windows machine, add `--client-address 192.168.0.144` if that private IPv4 address is assigned to the host. Discovery binds both UDP ports on that address and advertises it in the world offer. It accepts same-host traffic only.

Use the Station reader configuration for `SELECT` on `nighthaven_accounts.accounts`, `account_credentials`, and `station_account_ids`. The world reader needs `SELECT` on `world_metadata` and `characters`. The character roster requires `character_id`, binary `account_ref`, and, for populated lists, `display_name` and `SELECT` on `character_creation_v4(character_id, creation_payload)`. The two character tables must use InnoDB. If the testing world is on a separate MySQL instance, set `NIGHTHAVEN_DISCOVERY_WORLD_DB_UUID` explicitly. For a separately configured world CA, set `NIGHTHAVEN_DISCOVERY_WORLD_DB_CA`.

The rehearsal covers lobby authentication, world offer, character roster, and entry into the private level-one test world. In the managed Grease-Monkey launch, the existing UDP lobby and selected-world ports carry the exchange. After the client acknowledges the roster, **Enter World** rechecks the selected character against the signed-in account and starts the initialization and avatar handoff. The host log records `world_entry` as starting on selection and ready after the client acknowledges the avatar and HUD. The handoff uses the packet layout confirmed in the [world load](../evidence/interpretations/e09-w06-world-rendered-self-entity-missing-20261121.md) and [avatar](../evidence/interpretations/e09-w07-avatar-hud-movement-20261121.md) rehearsals.

Grease-Monkey's existing test schema can also create characters and return the refreshed roster. Creation uses `SELECT` and `INSERT` on `characters`, shared binary ownership in `account_ref`, and the saved `client_*` and `creation_*_points` columns from the lab character migration. At character selection, choose Customize, then Play to submit the changed face, hairstyle, hair length, and hair color. An owned, valid change is saved before the world avatar loads. The next login reads the saved choices into the roster. Ordinary Play keeps the current saved appearance. If a change is rejected or cannot be saved, the world uses the committed look and reports the failure in chat. It uses temporary HUD values. The Gnome and Ogre test starting positions use their verified lab locations. Other races share the verified world-0 test location. Inventory, progression, and shared gameplay remain outside this rehearsal.

Build `tests/Nighthaven.Discovery.Smoke` in Release, then run `pwsh -NoProfile -File tests/Test-MySqlReadiness.ps1 -NativeDiscovery` to exercise discovery and the managed services against disposable MySQL.

### Grease-Monkey player chat

Use `/say <message>` to reach players within 200 horizontal world units on the same map. Use `/shout <message>` to reach online players across all maps in the same server instance. The client's Shout mute applies to incoming shouts. Use `/tell <character> <message>` or `/t` to reach one online character on Grease-Monkey. The Tell recipient can use the client's Reply action or `/r`. Nighthaven slash commands and `!` aliases reply only to the sender.

To enable Guild chat, run [add_grease_monkey_guild_chat.sql](../../deployment/mysql/add_grease_monkey_guild_chat.sql) as the test schema administrator. Then create a guild and add the intended characters by ID. The world login has read-only access to these tables. Membership is checked when a Guild message is sent, and deleting a character removes its membership. These tables support operator-managed chat membership.

```sql
INSERT INTO nighthaven_test.guild_chat_guilds (guild_name, message_of_the_day)
VALUES ('Alpha Testers', 'Grease-Monkey test guild');

INSERT INTO nighthaven_test.guild_chat_members (character_id, guild_id)
SELECT c.character_id, g.guild_id
FROM nighthaven_test.characters AS c
CROSS JOIN nighthaven_test.guild_chat_guilds AS g
WHERE c.character_name IN ('TestPlayerOne', 'TestPlayerTwo')
  AND g.guild_name = 'Alpha Testers';
```

Replace the example names with your test characters. Guild members receive the guild name and message of the day when they enter the world. Use `/guild <message>` or `/gu` to talk to online members, including players on other maps. Guild chat honors the client's guild chat mute. The in-game guild creation, invitations, and rank controls have separate server handlers to implement.

The client uses separate wire messages for Say and Tell, Shout, and Guild. The packet fixtures cover those routes and delivery boundaries. Live Frontiers chat display remains to be verified. [Frontiers chat dispatch](https://github.com/DabDavis/eqoa-rust-client-vanilla/blob/master/crates/eqoa/src/play.rs#L7425) · [Frontiers guild command packets](https://github.com/DabDavis/eqoa-decomp/blob/main/modules/client/src/viclientpart2ef24.cpp#L253) · [Frontiers guild display](https://github.com/DabDavis/eqoa-decomp/blob/main/modules/client/src/viclientguild.cpp#L105)

### Grease-Monkey character deletion and paging

Run [enable_grease_monkey_character_deletion.sql](../../deployment/mysql/enable_grease_monkey_character_deletion.sql) as the schema administrator when enabling player deletion on Grease-Monkey. The grant is limited to the testing-world login and character table. Split schemas that still use `character_creation_v4` need the additional table grant shown in the script. The server removes only an owned character shown on the session's current page, then sends the refreshed list. Position rows are removed by the position table's cascading foreign key.

Set `creation.roster_pages` to a number from 1 to 5 in the world YAML. The default is 3, with eight characters per page. Restart that world to apply a change. A legacy client opens on page one and can create up to eight characters. A client with pager controls can start creation from any page with an open slot. The server fills the first available slot in the roster and returns the page containing the new character. Characters appear in ascending character ID order and move forward to fill gaps after deletion. Reducing the limit hides characters on later pages until the limit is raised again. Their rows are preserved. Creation failures appear under `character_creation` in `host.ndjson`.

Grease-Monkey's `creation.client_pager: true` adds an eight-byte footer after the counted entries in each `0x002C` roster. It contains the ASCII signature `NHPR`, version `1`, the configured page count, the zero-based page index, and a reserved zero byte. The regular Frontiers reader finishes at the end of the counted entries. The PCSX2 pager reads the footer before exposing Left and Right. The advertisement defaults off and is limited to the Grease-Monkey testing world.

The pager sends reliable `01 7F <page index>` on the authenticated character-selection connection after the initial roster. It waits for the requested page's reliable `0x002C` response before permitting another character action. The server's reliable `02 7F` limit query is also available to clients and test fixtures.

### Grease-Monkey spawn qualification

Create `entry-rehearsal.yaml` in the world's log directory, normally `config/logs/grease_monkey`. Set `capture_position: true` and enter with a test character. Once the avatar and HUD load, `entry-position.json` holds the latest reported world, character ID, position, heading in radians, and UTC timestamp. Walk to the proposed start, stop, and use a fresh sample with the client screenshot and location label.

To try a direct start, put the sample's `character_id` at the root of the YAML and copy its `world`, `x`, `y`, `z`, and `heading` into a `spawn` mapping. Return to server selection and enter with that character again. The running world reads the file on each new entry. The log records `spawn_candidate_applied` when it selects the point, and the client must still show safe footing and a clear walking route. Check the layout in both character models before qualifying a shared start.

The file supports world indices 0 and 1. X and Z can range from −4000 to 32000, Y from −1000 to 1000, and heading from −π to π. An absent, invalid, or unmatched candidate uses the built-in test start for a character without a saved position. A setting applies to one character when `character_id` is set. Clear the `spawn` mapping to restore the default and set `capture_position: false` to stop recording on the next entry.

### Grease-Monkey logout and return

Apply the [character-positions migration](../../deployment/mysql/add_grease_monkey_character_positions.sql) with a MySQL schema administrator for `nighthaven_test`. Normal in-game logout then stores the most recent position accepted from that character's session. The next entry restores the saved world, position, and heading. The world log records `logout_position_saved` and `saved_position_loaded`. If a rehearsal must use a different location, add `force_spawn: true` to its character-specific YAML. That trial uses the supplied position and preserves the existing logout checkpoint.

Spirit Master binding is a future death and respawn feature with its own binding location.

### Grease-Monkey stationary city staff

With authorized GM duty active, `/gm position` reports world, XYZ and heading after the character moves or turns. Record that output with a site label when surveying a passenger landing. To stage a coach NPC at the accepted player position, use `/gm npc capture <id> coach <race> <gender> <name>` with the capture capability. This saves a candidate to `city-staff-captures.yaml` for review. Standing and passenger landing positions are separate measurements.

The world reads `city-staff.yaml` from its log directory on each new entry. Add original Nighthaven coach attendants and Spirit Masters with measured standing positions. Each row gives a unique decimal ID from 3145728 to 4194303, a role, an ASCII display name of up to 23 characters, race and gender IDs, and the full world position. For example, this synthetic row is suitable for an isolated fixture.

```yaml
npcs:
  - { id: 3670017, role: coach, name: Coach Rowan, race: 3, gender: 0, world: 0, x: 23004, y: 0, z: 5000, heading: 0 }
```

Use `spirit_master` for a Spirit Master. The nearest five in the same world appear when the authenticated player approaches; a role leaves view after the player moves away. Both roles stand in place. Stationary placement covers visibility. The two-stop coach pilot adds travel for its configured actors. Spirit Master binding remains separate gameplay work.

The historical guide documents both services in the 13 starting settlements and lists 31 coach route origins. Survey each new site before adding its standing position and, for a travel stop, a separate passenger landing. [Frontiers guide, printed pp. 7–8](https://www.projectreturnhome.com/DownloadFiles/EverQuest-Online-Adventures-Frontiers-Prima.pdf#page=8) · [Placement evidence](../evidence/interpretations/e09-w10-news-and-bulk-rendering-20261121.md#placement-correction)

### Grease-Monkey coach travel

The Grease-Monkey world profile enables the surveyed coach network under `features.coach_travel`. Its nine stops are Tethelin, Fayspires, Klick Anon, Neriak, Bobble By Water, Freeport, Muriel's Tea Garden, Hazinak (Evil), and Hazinak (Good). The two Hazinak stops have separate registration keys. Each route stop defines an immutable ledger key, an independently named NPC, and a separate passenger landing. The configured actors take precedence over matching IDs in the optional city-staff catalog. An enabled pilot requires the managed discovery service to offer travel.

Apply [the coach registration migration](../../deployment/mysql/add_grease_monkey_coach_registrations.sql) to the verified Grease-Monkey MySQL instance as schema administrator before the rollout. The runtime account receives only SELECT and INSERT on the new table. Registrations are shared across characters on the same account within the world. Each coach reads the signed stops from that account's ledger. Deleting a character leaves the ledger intact. Back up the test schema before deployment. The lab marker files are evidence only. Sign the live test ledger at each stop to create entries in MySQL. Publish the updated world executable to a versioned folder, point the Grease-Monkey inventory at that build, and restart using the existing managed discovery plan. Keep the previous inventory and executable path for rollback.

Use a Grease-Monkey test character. Sign at the first stop, verify the route stays closed, then sign at the second stop. After a fresh login, check that a second character on the same account sees the unlocked route without signing. Ride once and check that the arrival coach immediately offers the return route. Verify ordinary logout and re-entry from the confirmed landing. The test network offers rides between any two signed stops. This temporary rule makes it possible to test every landing. A fidelity test needs an explicit list of allowed origin-to-destination routes and faction eligibility per stop. The menu shows up to three destinations at a time. Use **More destinations** to cycle through additional pages. The experimental network uses proximity and both signatures. Faction, alignment, and historical route rules need separate qualification.

An approved in-game GM can use `/gm coach register all` to fill the ledger for their own account on Grease-Monkey. It signs every configured stop in one transaction, preserves existing registrations, and takes no target account argument. The command can be run away from a coach. Normal player accounts continue to sign each stop in person.

To roll back, set `features.coach_travel.enabled: false` in the deployed Grease-Monkey profile and restart that world. The registrations remain available for later reactivation. Survey Klick Anon, Neriak, Bobble By Water, and Freeport in that order. Record a coach stand and passenger landing at each site with `/gm position`, then begin placement tests after all four surveys are complete.
