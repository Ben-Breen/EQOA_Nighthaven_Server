# NH-FR-001 Native slash commands

The Grease-Monkey rehearsal implements server-side dispatch and uses the Frontiers chat transport. The feature is enabled in the Grease-Monkey configuration and can only be configured on that world during this rehearsal.

## Command behavior

| Command | Requirement and result |
| --- | --- |
| `/help [command]`, `/commands` | Authenticated player. Shows player command help. |
| `/gm`, `/gm help [command]`, `/gm status` | Live `gm.duty` capability on this world. Shows permitted GM commands, authorization, or current duty state. |
| `/gm duty on` | Live `gm.duty` and an operator certificate entry for the same account. Requests NOD approval for this game session. |
| `/gm duty off` | Live `gm.duty`. Ends the game session's pending request and duty. |
| `/gm position`, `/gm pos` | Duty plus `gm.duty`. Reads the session's latest accepted map, XYZ, and heading in radians. |
| `/gm display [gold\|blue\|purple\|off]` | Duty plus `gm.display`. Sets the session's `[GM]` tag in chat and the color of its own overhead nameplate with the Grease-Monkey client patch. |
| `/gm npc capture <id> <role> <race> <gender> <name>` | Duty plus `gm.npc.capture`. Stages a valid, distinct placement in `city-staff-captures.yaml`. |
| `/gm npc list [page]` | Duty plus `gm.npc.list`. Lists the active catalog four entries per page. |
| `/gm npc reload` | Duty plus `gm.npc.reload`. Validates `city-staff.yaml` and applies it to current and subsequent sessions. |

NPC capture accepts decimal IDs 3145728–4194303, roles `coach` and `spirit_master`, race IDs 0–9, gender IDs 0–1, and printable ASCII names up to 23 characters. Move or turn before taking a sample. Quote multiword names for clarity. Review staged placements and copy approved entries into `city-staff.yaml` before reloading. An invalid reload preserves the active catalog.

## Grease-Monkey configuration

Start with an observation-only world configuration. Use the managed Discovery service plan in the NOS launcher.

```yaml
features:
  native_commands:
    observe_chat: true
```

After the client chat route is observed, enable the command rehearsal with the confirmed route. `text_aliases: true` lets the same dispatcher accept `!help`, `!gm status`, and other commands with `!` in place of `/`.

```yaml
features:
  native_commands:
    enabled: true
    observe_chat: true
    text_aliases: true
    gm_enabled: true
    duty:
      duration_seconds: 900
      inactivity_seconds: 300
      absolute_lifetime_seconds: 900
    audit_retention_days: 0
    commands:
      gm_npc_capture: { enabled: true, cooldown_ms: 2000 }
      gm_npc_reload: { enabled: true, cooldown_ms: 5000, required_capability: gm.npc.reload }
```

When enabling GM commands, add `operator_auth` to the Grease-Monkey entry in the NOS inventory. Use a protected operator YAML with the HTTPS server certificate, a pinned operator client certificate, `account_ref`, and the read-only `gm_authority` reader. Station and the GM reader must point to the same MySQL port and verified server UUID. Keep the HTTPS server certificate and MySQL reader passwords in their configured environment variables. See the [operator setup](../development/operations-tools.md#operator-diagnostics-and-gm-authority).

From a MySQL administrator connection, find a verified account's binary reference for its pinned certificate entry.

```sql
SELECT HEX(a.account_id) AS account_ref, g.capability
FROM nighthaven_accounts.accounts AS a
JOIN nighthaven_accounts.active_gm_authorizations AS g USING (account_id)
WHERE a.username = 'YOUR_GM_ACCOUNT' AND g.world_id = 'grease_monkey'
ORDER BY g.capability;
```

NPC capabilities are optional additions to the shared GM role. To authorize NPC work for that role, run the following on the shared account database as an administrator. World scope and the separate native feature gate apply to every request.

```sql
INSERT IGNORE INTO nighthaven_accounts.gm_role_capabilities (capability)
VALUES ('gm.npc.capture'), ('gm.npc.list'), ('gm.npc.reload');
```

For a duty check, log into Grease-Monkey as the verified GM and issue `/gm status` followed by `/gm duty on`. Open NOD with the pinned certificate mapped to that same account, verify your security key if enabled, and enter the eight-character **In-game duty reference**. Select **Approve in-game duty**. Return to the same game session, move or turn, and issue `/gm position`. End duty with `/gm duty off`. An ordinary NOD **Enter duty** action opens its own browser session.

The in-game reference identifies one pending request and expires after two minutes. Privileged commands check live account, world, capabilities and applicable duty on every execution. The audit journal in the world log directory records authorization decisions using the account reference, character ID, and request ID. The journal excludes chat contents, duty tokens, and approval references. A positive `audit_retention_days` rolls the active journal on the next UTC day with activity and removes older protected archives. The default `0` retains the journal indefinitely.

### GM display

After approving in-game duty, use `/gm display blue`, `/gm display gold`, or `/gm display purple`. The private confirmation shows the selected color and the full name, for example `[GM]CodeMonkey`. The matched PCSX2 patch uses that color for your character's own overhead nameplate in third person. Other players see the prefix in Say, Shout, Guild, and received Tells. Tell delivery and Reply use the canonical character name.

Use `/gm display off` to clear identification while staying on duty. Ending duty, duty expiry, and loss of display authorization clear the tag. The server checks the grant before using the tag in chat and periodically checks it while the display is active. Each game session starts with display off.

## Frontiers protocol qualification

Frontiers handles slash commands locally. On a world advertising the Nighthaven pager, the updated **Nighthaven Character Pager** PCSX2 patch forwards `/help`, `/commands`, and `/gm` through the game's world chat route. Use **Say** for `!help` and other `!` aliases. The server decodes opcode `0x000b` as a UTF-16 string followed by the four-byte target field. It answers using the private `0x0a7b` text envelope that rendered during Grease-Monkey world-entry experiments.

The PCSX2 patch reads a Nighthaven display footer on that private envelope and uses the existing sprite name routine for the local actor. The decoder checks the world message source, and the hook checks the relocated call and palette before changing the local name sprite. The offline PCSX2 tests cover the name, all three colors, and clearing the nameplate. The live rendering check is pending. Overhead nameplates on other players' screens depend on remote player rendering. The Target panel has its own [baseline and qualification test](../evidence/experiments/gm-con-panel.md). [Frontiers self-name suppression](https://github.com/DabDavis/eqoa-decomp/blob/main/modules/client/src/viclient.cpp#L2949) · [Frontiers sprite name implementation](https://github.com/DabDavis/eqoa-decomp/blob/main/src/vicsprite.cpp#L1334)

For a controlled run, enter a stationary Grease-Monkey session and submit `nh-chat-probe`, `/help`, and `!help` in that order, pausing a second between them. Record the client revision and on-screen result of each submission. Check the `native_commands` events in `host.ndjson` for `native_plain_chat_observed`, `native_literal_slash_observed`, and `native_text_alias_observed`. Events record fixed classifications after the candidate frame passes route, CRC, session, and payload validation. A positive plain-chat control with no literal slash event leaves slash forwarding unresolved. Qualify the observed text alias independently before using it for GM operations.
