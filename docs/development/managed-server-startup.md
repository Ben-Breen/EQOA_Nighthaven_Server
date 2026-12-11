# Managed Release startup

Launch a Release world with `--service-plan <absolute-path-to-services.json>` to make it own one updater and one Station authentication process. Run the shared services from one world process per host and choose separate ports if another world needs its own set. The world starts the updater first, waits for readiness, then starts Station and waits again. World readiness requires both services and its TLS MySQL identity check. Use `--directory-port` if the world should register with the separate Release directory. Dependency failures withdraw the registration. A startup failure stops any service already launched. On shutdown the world sends `stop` to Station and the updater in reverse order and bounds the wait. An exited child makes the world non-ready. Restart the owning world to start a fresh service pair.

Release startup writes human-readable console statuses and versioned JSON events to the resolved world log directory in `host.ndjson`. Each event supplies `schema_version`, `service`, `world_id`, `instance_id`, `process_id`, `subsystem`, `timestamp_utc` and `event`. Dependency results appear in the loopback `/health/ready` response. NOD can consume the structured records or the operator status endpoint without scraping terminal output. The server generates events from checked runtime state. Child console output stays out of server diagnostics.

If Station or the updater exits during startup, look for `startup_failed` in `host.ndjson`. The subsystem identifies the service, and the reason distinguishes a launch failure, an early exit, and a readiness timeout. Run standalone discovery from an open terminal so its startup error remains visible.

## Service and updater configuration

Use absolute paths for the executable and DLL. Resolve updater payload paths relative to the updater manifest. The supervisor starts the two C# workers directly with an argument list and lets each child inherit its declared Nighthaven settings and basic OS runtime variables. Keep passwords out of arguments and JSON.

```json
{
  "updater": {
    "executable": "C:/Program Files/dotnet/dotnet.exe",
    "arguments": ["C:/Nighthaven/nighthaven-world.dll", "--run-updater", "C:/Nighthaven/updater.json", "--updater-port", "7000"],
    "health_port": 10085,
    "environment": []
  },
  "authentication": {
    "executable": "C:/Program Files/dotnet/dotnet.exe",
    "arguments": ["C:/Nighthaven/nighthaven-world.dll", "--run-station", "9735"],
    "health_port": 10086,
    "environment": ["NIGHTHAVEN_STATION_DB_UUID", "NIGHTHAVEN_STATION_DB_CA", "NIGHTHAVEN_STATION_DB_PORT", "NIGHTHAVEN_STATION_REGISTER_PASSWORD", "NIGHTHAVEN_STATION_READER_PASSWORD"]
  }
}
```

The updater manifest lists exact HTTP GET paths and approved local payloads. The worker opens every listed file before reporting ready. It supports an optional `content_encoding` of `gzip` for files already compressed. Provide your own payloads for every path the client needs. The example serves only one news file.

```json
[
  { "path": "/patch/web/eqoa/motd/news.html", "file": "news.txt", "content_type": "text/plain" }
]
```

For a PCSX2 test on the same PC, Grease-Monkey can use a private IPv4 address assigned to that PC. Add a top-level `client_address` such as `"192.168.0.144"` to its service plan. This sets the world UDP and the updater and Station TCP addresses together. Health and operator listeners remain on loopback. Skip `--directory-port` for this private-address startup because the Release directory expects loopback worlds. The worker listeners admit traffic from this PC for the rehearsal.

Generate the private test manifest and Changes route with `tools/New-GreaseMonkeyUpdater.ps1 -OutputDirectory C:/Nighthaven/Grease-Monkey-Updater -ServerAddress 192.168.0.144 -ServerPort 7000 -NewsFile C:/Nighthaven/news.txt`. Point `--run-updater` in the service plan to the generated `updater.json`. The `.xml.gz` response is a gzip file without an HTTP `Content-Encoding` header. This fixture exercises the update handoff without distributing game files.

The C# Station service implements the v2 prototype's bounded TCP registration and login for private use. It uses the shared Argon2id accounts repository, stable Station IDs and separate MySQL reader and writer roles. Supply the verified MySQL UUID. Set `NIGHTHAVEN_STATION_DB_CA` for hostname-verified TLS with a certificate valid for `127.0.0.1`. When it is unset, Station requires TLS on loopback and checks the server UUID and runtime identity. The service checks MySQL before reporting ready and again while it runs. Both client-facing workers default to loopback. [Station schema and grants](../../deployment/mysql/README.md#prepare-shared-accounts-for-station)

The C# `--run-discovery` mode exercises the v4 lobby, selected-world roster, and private level-one world entry on loopback. Give it exclusive use of both UDP ports. Existing characters need their binary owner reference and saved v4 creation metadata to appear in the roster. The Release directory continues to provide internal HTTP registration. [Discovery configuration](operations-tools.md#native-udp-discovery-rehearsal)

To run discovery alongside the updater and Station in one Grease-Monkey launch, add `"discovery": { "lobby_port": 10070, "selected_world_port": 10071 }` at the top level of the service plan. The world owns both UDP sockets and advertises the selected-world port. Readiness includes `discovery_status` when configured. Use the existing NOS inventory and leave directory registration unset for this test. [Discovery schema and reader grants](operations-tools.md#native-udp-discovery-rehearsal)

## Passwordless operator status

Pass `--operator-auth <absolute-path-to-operator.yaml>` to expose operator status over loopback HTTPS. The `piv_mtls` mode requires a current client-authentication certificate whose SHA-256 leaf fingerprint is listed in YAML. For a YubiKey 5C, enroll an on-device PIV Authentication key and use its public certificate fingerprint. Configure PIN or touch policy on the key. Use a browser that can access the key and trusts the server certificate. Set `webauthn: true` to require an enrolled passkey in addition to the client certificate for GM duty activation. [NOD console and passkey setup](operations-tools.md#operator-diagnostics-and-gm-authority) · [YubiKey PIV authentication](https://docs.yubico.com/hardware/yubikey/yk-tech-manual/yk5-apps-piv.html) · [Yubico TLS authentication](https://docs.yubico.com/software/yubikey/tools/authenticator/auth-guide/smartc-authenticating.html)

```yaml
method: piv_mtls
port: 10087
server_certificate: operator-server.pfx
password_env: NIGHTHAVEN_OPERATOR_PFX_PASSWORD
operators:
  - id: operator_name
    certificate_sha256: 'REPLACE_WITH_64_HEXADECIMAL_DIGITS'
```

## Windows secret provisioning

Create the credential file outside the repo under the Windows account that starts the service. `Read-Host -AsSecureString` shows asterisks while you type. PowerShell encrypts exported credentials with Windows DPAPI. Add directory tokens to the list when using registration, and use the database password variable configured by your world. The launcher decrypts credentials for the server process at runtime, then restores the caller's environment. The service plan controls which values each child receives. [Masked PowerShell input](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/read-host?view=powershell-7.5) · [DPAPI credential export](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/export-clixml?view=powershell-7.4)

```powershell
$secretFile = Join-Path $env:LOCALAPPDATA 'Nighthaven-world-secrets.clixml'
@('GREASE_MONKEY_WORLD_DB_PASSWORD', 'NIGHTHAVEN_STATION_REGISTER_PASSWORD',
  'NIGHTHAVEN_STATION_READER_PASSWORD', 'NIGHTHAVEN_OPERATOR_PFX_PASSWORD') | ForEach-Object {
    [pscredential]::new($_, (Read-Host $_ -AsSecureString))
} | Export-Clixml -LiteralPath $secretFile

$worldArgs = @('--config', 'config/worlds/grease-monkey.yaml', '--run-world', '--health-port', '10082',
    '--service-plan', 'C:/Nighthaven/services.json', '--operator-auth', 'C:/Nighthaven/operator.yaml')
& ./tools/Start-NighthavenWorld.ps1 -SecretFile $secretFile -WorldArguments $worldArgs
```

Set non-secret Station variables such as `NIGHTHAVEN_STATION_DB_UUID` and `NIGHTHAVEN_STATION_DB_CA` in the launching environment. The Account and GM provisioning CLIs show asterisks for their own interactive password prompts. Managed services require no password prompt after provisioning.

## Exercise startup on disposable services

Build the Release binary, then run `pwsh -NoProfile -File tests/Test-MySqlReadiness.ps1 -ManagedServices`. The integration fixture uses a disposable MySQL server, loopback ports, generated certificates and a Python client fixture with PyCryptodome for the Station wire bytes. The Release server itself runs both workers in C#.
