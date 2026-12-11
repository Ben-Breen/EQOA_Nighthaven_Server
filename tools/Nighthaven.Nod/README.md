# Nighthaven Operations Dashboard

Build with `dotnet build tools/Nighthaven.Nod --configuration Release`. Run the resulting `nighthaven-nod.dll --help` for the terminal and web dashboard options.

Each world in the dashboard JSON needs `world_id`, `health_port`, and `event_log`. Add `operator_port` if that world has a command console configured. The dashboard links to `https://localhost:<operator_port>/internal/operator/console`. It reads ordinary readiness and diagnostic events over its existing connections. The browser opens the operator console directly over the world's separate HTTPS listener.

The operator console uses the world's pinned client certificate and GM authority configuration. Enter duty, leave duty, and refresh status are the available actions. When the world requires passkey verification, use **Verify security key** and return to the console to retry. Use the `localhost` address and trust the world operator HTTPS certificate. The duty session stays in the active tab's memory. Use **Leave duty** before closing the tab.

## Native operator and developer console

Use the same dashboard configuration with `operator_port` set for the selected world. For API Explorer and combined identity diagnostics, enable `developer_console` on Grease-Monkey and mark the authorized pinned entry with `developer: true`. [Operator YAML and test workflow](../../docs/feature-requests/NH-EFR-001.md)

```powershell
$thumbprint = Read-Host 'Operator certificate thumbprint'
dotnet tools/Nighthaven.Nod/bin/Release/net10.0/nighthaven-nod.dll --config C:/Nighthaven/dashboard.json --operator grease_monkey --certificate $thumbprint
```

Use the SHA-1 thumbprint or SHA-256 fingerprint of a client certificate with its private key in your Windows user store. You can also use `--client-pfx <path>` for a private bundle with a masked password prompt. Add `--server-ca <pem>` if the operator HTTPS endpoint uses a dedicated trust root.

Start with `status`, `identity`, and `explore`. Use `describe diagnostics` for its supported parameters, `preview diagnostics limit=5` to inspect a request, and `call diagnostics limit=5` to execute it. Review your last 20 exchanges with `history` and `show <n>`. The `copy <n>` command copies sanitized output on Windows and prints it on other platforms. Duty changes require an explicit confirmation and are excluded from replay.

Use `help gm` for GM authorization and duty commands. Checking duty writes an audit decision and can refresh inactivity for the active session. For a world requiring WebAuthn, complete duty in the existing secure web console. Native passkey ceremonies are tracked in NH-EFR-001.

```powershell
pwsh -NoProfile -File tests/Test-NodDashboard.ps1
node --test tests/Test-NodConsoleUi.js
pwsh -NoProfile -File tests/Test-MySqlReadiness.ps1 -NativeDiscovery -NodOperator
```
