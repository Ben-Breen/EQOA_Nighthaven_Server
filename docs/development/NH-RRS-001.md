# NH-RRS-001 repository reconciliation

Open for owner review. The December 10, 2026 fetch of `origin/main` confirmed the starting local and remote HEAD at `bcb141cef459a0d61e1a2558118beb223f6c1146`, with zero commits ahead or behind. The working tree contained 25 modified paths, one tracked deletion, and 103 untracked files. The synchronization candidate covers the server repository. Production promotion and live interoperability acceptance require separate evidence.

## Experimental evidence

The detailed references and acceptance boundaries are in the [task completion checklist](../task-completion-checklist.md#experimental-milestones-and-scoped-acceptance).

| Milestone | Classification | Evidence and remaining boundary |
| --- | --- | --- |
| E00 baseline | Functionally validated within scope | N01 cold-start repeat. Hardware and full flow remain outside the baseline. |
| E01 bootstrap | Partially validated | A07 reached login. Updater acceptance and individual workaround necessity are incompletely established. |
| E02 DNAS | Partially validated | Resolver controls and startup observations bound what is known. General alternate-client behavior remains open. |
| E03 discovery | Functionally validated within scope | W16 two-world display and selection. |
| E04 authentication | Partially validated | L01 and C01–C09 capture and qualify the lab path. Managed Station and MySQL tests cover the implementation separately. |
| E05 session establishment | Functionally validated within scope | S01–S06 accepted replies through selected-world character handling. |
| E06 framing | Partially validated | Accepted frames and native decoder fixtures cover the exercised subset. |
| E07 sequencing | Partially validated | Sequential creation, acknowledgement tests, and E11-P01 one-loss recovery. |
| E08 character flow | Functionally validated within scope | S04, S06–S08 and managed roster regression fixtures. Pager has its own acceptance boundary. |
| E09 world entry | Functionally validated within scope | W06–W07 world, self avatar and HUD. Later NPC and coach observations cover specific runs. |
| E10 movement and replication | Partially validated | W07 local movement and subsequent acknowledgements. Remote-player visibility remains outstanding. |
| E11 recovery | Partially validated | W08 logout, I01 idle, P01 single reply loss, and R01 committed checkpoint recovery. Broader loss and reconnect scenarios remain open. |

## Feature inventory and defects

| Feature | Current classification and boundary |
| --- | --- |
| Authentication and accounts | Implemented with managed Station, shared MySQL accounts, Argon2id, and provisioning. Use disposable integration fixtures for authentication and permission failures. |
| Creation, deletion, persistence | Functionally validated in managed fixtures for ownership, slot limits, deletion rollback, and checkpoint recovery. Live observations are limited to the reviewed characters and routes. |
| World entry and movement | Functionally validated for self avatar, HUD and acknowledged movement. |
| Concurrent sessions | Partially validated. The [shared-IP fixture](../evidence/interpretations/shared-ip-capacity-20261208.md) reports eight simultaneous flows and admission after slot expiry. Multi-emulator gameplay remains open. |
| Say, Shout and Tell | Implemented and validated with synthetic UDP peers. Say is local, Shout spans the server instance, and Tell and Reply route privately. Live multiplayer delivery remains open. |
| Guild | Operator-managed membership and Guild chat implemented and validated using disposable MySQL and UDP fixtures. Live deployment depends on schema setup and membership provisioning. Full guild lifecycle is unimplemented. |
| GM administration | Provisioning, authorization, passkey-approved duty, audit and command dispatch implemented. Owner reported successful provisioning. The local GM nameplate has offline client evidence. Live rendering is pending. |
| NOD Operator API | Implemented with protected HTTPS, authorization, WebAuthn and audit. Operator transport and UI have separate regression paths. |
| Client pager | Server side implemented and validated with roster packet fixtures. Owner reported live paging. The PCSX2 patch belongs to the separate client workspace. |
| Player visibility and WHO | Outstanding defects for multiplayer acceptance. Local avatar and concurrent transport evidence establish neither remote avatar rendering nor a working WHO roster. No corresponding completed handler was identified in the server discovery code. |

## Source and publication review

- The earlier `sql_scripts` directory contains working operator copies. Ten same-named files match the canonical deployment copies byte for byte. The two PowerShell copies still require adjacent dependencies. Keep those files locally and exclude the directory's untracked files from commits. The metadata and reset SQL differ. Their execution dependencies and behavior need separate reconciliation.
- The candidate inventory checks for capture, key, certificate, credential-store, executable, disc and archive extensions, large files, and common secret markers. A scan is bounded to the inspected files and patterns. Fixture passwords must be verified as disposable before staging. Restricted raw evidence stays outside publication.
- Commit and test results are recorded below. The owner approval gate applies to publishing the exact reviewed tip. After approval, fetch again, confirm a fast-forward, and compare the local, tracking and GitHub HEAD identifiers.

## Next milestones

1. Qualify remote player visibility and WHO using two independently authenticated clients.
2. Verify multi-client chat, GM tags, and admission behavior with real Frontiers clients.
3. Expand E11 coverage to burst loss, interrupted transport, and recovery across a restart.

## Regression results

| Suite | Result |
| --- | --- |
| Release build | All 17 managed projects built with warnings treated as errors. The Accounts smoke build required a locked restore. |
| World configuration, directory, host and handoffs | Passed 61, 16, 22 and 21 checks respectively. |
| MySQL readiness with native discovery and NOD operator | Passed 76 isolated checks. |
| World account cleanup and GM provisioning | Passed 11 and 24 isolated checks respectively. |
| Discovery, GM commands and NOD Operator managed smoke | Passed. The operator smoke required local certificate access outside the sandbox. |
| Shared-IP capacity | Passed with eight concurrent synthetic clients. Ninth-client admission resumed after the retained lobby slot expired. |
| NDT, NOD dashboard and NOD console UI | Passed 4, 12 and 2 checks respectively. |
| Accounts standalone smoke | Built. Runtime acceptance is blocked on a disposable MySQL instance seeded with its specific account and grant fixtures. |
| Live PCSX2 interoperability | Existing evidence reviewed. No new live experiment performed. |

## Commit and publication manifest

| Commit | Scope | State |
| --- | --- | --- |
| 0dda09874d439a0c0c83def64c264d6700ec75d3 | MySQL schema, migration, cleanup and grants | Committed locally |
| 380ef4d9ad37b9e12cadc1808f866e6b96d7408f | Runtime, tools, world configuration and regression fixtures | Committed locally |
| Commit containing this report | Checklist, operations documentation and experimental summaries | Local synchronization candidate |

The destination is Ben-Breen/EQOA_Nighthaven_Server, branch `main`. Remote publication and parity verification are pending the owner's explicit pre-push approval. Final acceptance is a separate owner review after publication.
