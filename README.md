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
