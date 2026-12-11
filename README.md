# EQOA_Nighthaven_Server
Independent open-source server implementation for EverQuest Online Adventures, built from publicly available technical knowledge and interoperability research.

## World configuration

The first server milestone is an offline configuration CLI shared by Nighthaven and Grease-Monkey. Building it requires the .NET 10 SDK. [Microsoft downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

```powershell
dotnet restore server/Nighthaven.World --locked-mode
dotnet build server/Nighthaven.World --configuration Release --no-restore --warnaserror
dotnet run --project server/Nighthaven.World --configuration Release --no-build -- --validate-inventory config/worlds
dotnet run --project server/Nighthaven.World --configuration Release --no-build -- --config config/worlds/grease-monkey.yaml --print-effective-config
pwsh -File tests/Test-WorldConfiguration.ps1
```

The CLI applies built-in defaults, `config/defaults.yaml`, the named profile under `config/profiles`, and the selected world file under `config/worlds`. `NIGHTHAVEN_LOG_LEVEL` and then `--log-level` can override the log level. `--advertised-name "Grease Monkey"` selects the alternate display name while preserving the world ID. Relative log directories resolve from the directory containing `defaults.yaml`.

`--validate-config` checks a single world. `--validate-inventory` checks the `.yaml` documents in a worlds directory for configuration conflicts. Use `--print-effective-config` for redacted JSON output. [Multi-world architecture](docs/multi-world-architecture.md) · [Roadmap](docs/roadmap.md)

## Run the GUTS checks

The [Grand Unified Testing Suite](tools/Nighthaven.Guts/README.md) runs world configuration, discovery smoke, and an opt-in Grease-Monkey GM authority restart check. Each run reports the Git revision, input and Release binary hashes, and the assertions it exercised.

The [RRTS module](tools/Nighthaven.Guts/README.md#rrts-scenarios) adds separate disposable MySQL scenarios for outage and re-registration, and for backup and restore.

## Run a configured world from the Release build

Use `--run-world` to start a world with the `testing` or `production` profile. For a private Alpha rehearsal, prepare the existing `nighthaven_test` schema for readiness and set `GREASE_MONKEY_WORLD_DB_PASSWORD` in the server process environment. [Grease-Monkey database setup](deployment/mysql/README.md#prepare-grease-monkey-for-release-startup)

```powershell
dotnet server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll --config config/worlds/grease-monkey.yaml --run-world --health-port 10082
Invoke-RestMethod http://127.0.0.1:10082/health/ready
```

Nighthaven uses `config/worlds/nighthaven.yaml`, `nighthaven_prod`, and `NIGHTHAVEN_WORLD_DB_PASSWORD`. If both worlds run on the same host, give each a distinct health port. Use Ctrl+C to stop the process, or send `stop` on redirected input.

The host binds the configured loopback UDP port and serves loopback HTTP health endpoints. `/health/live` checks the process and `/health/ready` requires a successful TLS MySQL probe against the configured world schema and identity. Both report `world_host` as their scope. Add `--directory-port` to register a ready Release world with a directory started using `--run-directory config/worlds --directory-port <port> --release-worlds`. Supply separate `NIGHTHAVEN_DIRECTORY_TOKEN_<UPPER_WORLD_ID>` credentials to the directory and the corresponding worlds. The UDP listener reserves the port for future gameplay handling. [MySQL setup](deployment/mysql/README.md)

Use `--service-plan` to start and supervise the updater and private Station authentication service with the world. Use `--operator-auth` for the loopback HTTPS operator status endpoint. [Managed startup and operator authentication](docs/development/managed-server-startup.md)

NOS supervises local Release worlds, NOD shows readiness and opens the private operator console, NDT inspects diagnostic logs, and NCM manages Windows client launch profiles. Run `nighthaven-world --help` or `nighthaven-world --help operator` for command usage. [Operations tools](docs/development/operations-tools.md)

## Run both development worlds

Build the Release binary using the commands above. The executable uses the ASP.NET Core shared runtime included with the .NET 10 SDK. Run one line per terminal from the repository root.

```powershell
dotnet server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll --config config/local-development/worlds/nighthaven-dev.yaml --run-development --health-port 11081
dotnet server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll --config config/local-development/worlds/grease-monkey-dev.yaml --run-development --health-port 11082
```

Each development instance reserves its configured loopback UDP port and serves two loopback HTTP probes on its own TCP port. Probe results include the world ID and `scope: development_host`. The example commands exercise the host lifecycle using placeholder database settings.

```powershell
Invoke-RestMethod http://127.0.0.1:11081/health/ready
Invoke-RestMethod http://127.0.0.1:11082/health/ready
pwsh -File tests/Test-WorldHost.ps1
```

Use Ctrl+C to stop each foreground instance. Scripts that start the process with redirected stdin can send a line containing `stop`; leaving stdin closed lets the host run until it receives a shutdown signal. Lifecycle events append to `host.ndjson` in each world's configured log directory. Each directory belongs to a single world and is locked while that world runs.

## Qualify MySQL readiness and world registration

The integration test starts a disposable MySQL 8.4 process and disposable world instances. Set `-MySqlBin` to the directory containing `mysqld.exe` and `mysql.exe`.

```powershell
pwsh -File tests/Test-MySqlReadiness.ps1 -MySqlBin C:/WAMP/bin/mysql/mysql8.4.7/bin
pwsh -File tests/Test-WorldDirectory.ps1
```

To qualify your own isolated development databases, give each development world its own schema and MySQL account. Configure a loopback database host and set the environment variable referenced by `database.password_env`. Grant the runtime account `SELECT` on its `world_metadata` table. The table needs a singleton row with `singleton_id = 1`, the world's configured ID in `world_id`, and `schema_version = 1`. Add `--require-mysql` to the development host command. `/health/live` reports host liveness, while `/health/ready` returns HTTP 503 with a status code such as `missing_credentials` or `database_unavailable` until the probe succeeds.

For registration, set a distinct random token for each world in the directory process environment using `NIGHTHAVEN_DIRECTORY_TOKEN_<UPPER_WORLD_ID>`. Give each world its own token via the same environment variable in that world's process. Run the directory on a separate loopback TCP port.

```powershell
dotnet server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll --run-directory config/local-development/worlds --directory-port 11083
Invoke-RestMethod http://127.0.0.1:11083/internal/worlds
```

Add `--require-mysql --directory-port 11083` to each development world command and use the validated inventory for those same worlds. The directory lists active leases from ready worlds and supports lookup by world ID. A world withdraws when its database check fails or the host shuts down. A lost process drops out when its lease expires. This qualifies internal registration and lookup. Original-client server selection still needs an evidence-backed integration run.

Grease Monkey uses the existing `nighthaven_test` MySQL schema. The separate `nighthaven_prod` bootstrap creates Nighthaven's world metadata and character identity tables. [Production bootstrap](deployment/mysql/README.md)

### Qualify the development account handoff

Set `NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN` in the loopback directory process to enable these routes. Use a distinct random credential of at least 32 characters for the trusted login caller. The caller supplies an account reference after authenticating the account.

| Request | Required headers and result |
| --- | --- |
| `POST /internal/worlds/{worldId}/handoffs` | Use the login bearer credential and one account header. `X-Nighthaven-Account` takes 1 to 128 ASCII letters, digits, hyphens, or underscores. `X-Nighthaven-Account-Binary` takes the shared MySQL ID of 1 to 128 bytes as canonical unpadded base64url. For an active world lease, HTTP 201 returns `handoff_token` and `expires_in_seconds`. |
| `POST /internal/worlds/{worldId}/handoffs/redeem` | Use that world's bearer credential, its registered `X-Nighthaven-Instance` GUID, and the grant in `X-Nighthaven-Handoff`. HTTP 200 consumes the grant and returns `account_id` for a text reference or `account_ref_base64url` for a binary reference. |

Both requests have empty bodies. Grants expire after ten seconds and are tied to the continuous registration lease. A withdrawn or expired lease and a directory restart invalidate its outstanding grants. A world lookup reflects the last successful registration until its six-second lease expires. The private account CLI can request a grant after verifying MySQL credentials. EQOA client session handling remains a separate milestone. [Account CLI setup](deployment/mysql/README.md#enroll-and-verify-a-shared-account-privately) · [Client integration boundary](docs/multi-world-architecture.md#original-client-integration-boundary)

```powershell
pwsh -File tests/Test-WorldHandoffs.ps1
```
