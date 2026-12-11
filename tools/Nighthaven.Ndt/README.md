# Nighthaven Development Toolkit

Use NDT to inspect the world's structured `host.ndjson` without starting a server or connecting to MySQL.

```powershell
dotnet build tools/Nighthaven.Ndt --configuration Release
dotnet tools/Nighthaven.Ndt/bin/Release/net10.0/nighthaven-ndt.dll --help
dotnet tools/Nighthaven.Ndt/bin/Release/net10.0/nighthaven-ndt.dll inspect-events config/logs/grease_monkey/host.ndjson --json
```

The inspector validates version 1 world events, including both earlier records and records with the newer sequence, elapsed time, and severity fields. It aggregates counts and reports the first invalid line number. It never prints raw records, credentials, or diagnostic message values. The result excludes an unfinished final line, which is common when inspecting a running world's log. The file limit is 64 MiB and each complete record is limited to 16 KiB. Exit code 0 means the completed records are valid, 1 means at least one is invalid, and 2 means there is a usage or input error.

```powershell
pwsh -NoProfile -File tests/Test-NdtDiagnostics.ps1
```
