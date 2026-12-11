# Grand Unified Testing Suite

Run from the repository root with Git, the .NET SDK for the server's target framework, and PowerShell 7. The GM restart check also requires Python 3 and a MySQL 8.4 installation. On Windows the fixture loads a temporary TLS private key through the current user's Windows cryptography provider.

```powershell
dotnet build tools/Nighthaven.Guts --configuration Release --warnaserror
$guts = 'tools/Nighthaven.Guts/bin/Release/net10.0/nighthaven-guts.dll'
dotnet $guts list
dotnet $guts test
New-Item -ItemType Directory -Path TestResults -Force | Out-Null
dotnet $guts test --all --mysql-bin 'C:/WAMP/bin/mysql/mysql8.4.7/bin' > TestResults/guts.json
```

Use `test <check>` to run one named check. Supply `--mysql-bin <directory>` with `gm-authority-restart` or `--all`. Replace the example path with the directory containing `mysqld`, `mysql`, and `mysqladmin`.

| Check | Fixture |
| --- | --- |
| `world-configuration` | Runs the existing configuration tests using temporary YAML copies and the freshly built world CLI. |
| `discovery-smoke` | Runs the existing .NET smoke project with synthetic client traffic on loopback. |
| `gm-authority-restart` | Starts disposable MySQL and a loopback Grease-Monkey Release process with test certificates. It forcibly terminates that process, starts another against the same database, and verifies that the GM role, authorization version, and capabilities survive. It also verifies that the previous duty token is rejected, fresh duty works, and wrong-world and unlinked accounts still cannot enter duty. |

GUTS performs one locked Release build in a temporary directory for checks that exercise the server. The JSON report records the Git commit and dirty flag, hashes of the checked-out inputs and runtime files, tool versions, assertion labels, and check outcomes. Checks that use a server build reference its runtime bundle hash. Compare `source.inputs_sha256`, the runtime bundle hashes, and the assertion lists across runs to verify identical inputs, binaries, and outcomes. When NuGet cannot reach its audit feed, GUTS records the `NU1900` warning and can still build from the lock files and cached packages.

JSON goes to standard output and progress goes to standard error. Exit code `0` means all selected checks passed, `1` means a check failed, and `2` means the run was blocked or could not produce valid evidence. The GM check uses only generated credentials, ports, and a temporary database. Its result covers the certificate-authenticated operator API of the disposable world.

## RRTS scenarios

Select the Resilience and Recovery Testing Suite module explicitly. The outage, backup and restore, and unexpected disconnect scenarios use temporary MySQL 8.4 instances on loopback. The only MySQL argument is the binary directory. The backup and restore scenario also requires `mysqldump`.

```powershell
$mysqlBin = 'C:/WAMP/bin/mysql/mysql8.4.7/bin'
dotnet $guts test --module rrts --mysql-bin $mysqlBin > TestResults/rrts.json
dotnet $guts test --module rrts mysql-outage --mysql-bin $mysqlBin
dotnet $guts test --module rrts mysql-backup-restore --mysql-bin $mysqlBin
dotnet $guts test --module rrts session-qualification --mysql-bin $mysqlBin > TestResults/session-rrts.json
```

### MySQL outage and re-registration

The harness starts Grease-Monkey and an independent Nighthaven control on separate disposable MySQL instances. It verifies the target's port, data directory, and UUID before stopping it. It then checks that the original Grease-Monkey process stays live, reports HTTP 503 readiness, and drops out of the directory. It probes the Nighthaven control's readiness and advertised endpoint during the outage and recovery. After MySQL restarts on the same fixture, the original world regains readiness and re-registers at its original endpoint. The scenario verifies that both leases are gone, TCP and UDP listeners are released, and all owned processes and fixture files are cleaned up.

### MySQL backup and restore

The existing snapshot scripts capture both synthetic world schemas and restore them into a fresh disposable MySQL instance. The drill verifies snapshot checksums and source identity, rejects wrong-server UUIDs, existing schemas and altered snapshots, and checks restored rows and schema objects. It records script input hashes and the MySQL version. This scenario runs directly with the MySQL tools and PowerShell. The standalone harness's `-RecoveryOnly` mode also includes its existing test-schema reset checks.

### Unexpected disconnect and state recovery

`unexpected-disconnect` launches the Release discovery process on loopback with a disposable MySQL database and a synthetic client. It commits an owned character position through logout, enters again, moves to a different position, and closes the client sockets without a logout or reset. A fresh authenticated session on new client ports loads the committed position and accepts new movement. An independent query corroborates the stored coordinates, timestamp and entry revisions. This gives **NH-E11** evidence for last-committed position recovery. Recovery of unsaved movement and persistent HP and power remain open.

### Packet loss and reordering

`packet-loss-reordering` delivers synthetic datagrams to the discovery state machine in a fixed order. It drops a server reply, advances the test clock through the reliable retry deadline, then delivers reordered client requests and stale movement. Assertions cover original reply bytes and sequence, in-order recovery, duplicate suppression, preservation of newer position state, and the acknowledgement that clears retries. This contributes automated evidence to **NH-E11-STABILITY**.

### Extended idle and resumed play

`extended-idle-resume` advances the same state machine through 240 heartbeat exchanges over 12 simulated minutes with application input paused. It verifies movement and a reliable command on the original route after idle. Advancing past the transport deadline without even a heartbeat acknowledgement then verifies session expiry. This contributes automated evidence to **NH-E11-STABILITY**. The supported-client stability requirement also calls for a real-client run that exceeds the transport deadlines.

## Feature promotion review

Pass a version 1 RRTS report and the candidate Release world's runtime bundle SHA-256. For an initial review of the build exercised in your session report, use its `Nighthaven.World` bundle hash. When reviewing evidence for a different release candidate, use the hash recorded for that candidate.

```powershell
$rrts = 'TestResults/session-rrts.json'
$candidate = (Get-Content -LiteralPath $rrts -Raw | ConvertFrom-Json).runtime_bundles.'Nighthaven.World'.sha256
dotnet $guts review-promotion '<feature-id>' $rrts --candidate-world-sha256 $candidate > TestResults/promotion-review.json
```

The command checks the source and runtime manifests, the matching world assembly in the discovery probe, and all three mapped checks with their reported coverage. The review records the SHA-256 of the input report so the owner can trace it back to the assertions and build. A complete automated result returns exit `0` with `automated_evidence_ready`. A failing check returns `1`, and missing or invalid evidence returns `2`. Promotion stays at `owner_review_required` for supported-client qualification, dependency and configuration review, release approval and explicit activation, and tested rollback. [Controlled feature promotion](../../docs/multi-world-architecture.md#nh-feature-001--controlled-feature-promotion)
