[CmdletBinding()]
param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path -Parent $PSScriptRoot
$ndt = Join-Path $repo 'tools/Nighthaven.Ndt/bin/Release/net10.0/nighthaven-ndt.dll'
if (!(Test-Path -LiteralPath $ndt -PathType Leaf)) { throw 'Build Nighthaven.Ndt in Release first.' }

$private = 'synthetic-do-not-print'
$record = @{
    schema_version = 1; service = 'nighthaven-world'; world_id = 'grease_monkey'
    instance_id = '376fc1f3-5d1b-4fd5-9d49-c50f0dc948cd'; process_id = 42
    subsystem = 'world'; event = 'not_ready'; timestamp_utc = '2026-11-28T18:00:00Z'; reason = $private
    sequence = 1; severity = 'warning'; elapsed_milliseconds = 15
}
$warning = $record | ConvertTo-Json -Compress
$record.severity = 'error'
$record.sequence = 2
$errorRecord = $record | ConvertTo-Json -Compress
$old = $record.Clone()
$old.Remove('sequence')
$old.Remove('severity')
$old.Remove('elapsed_milliseconds')
$legacy = $old | ConvertTo-Json -Compress
$unversioned = @{
    timestamp_utc = '2026-11-28T17:00:00+00:00'; world_id = 'grease_monkey'; process_id = 42
    event = 'starting'; reason = $null; directory_status = $null
} | ConvertTo-Json -Compress
$old.Remove('schema_version')
$missingSchema = $old | ConvertTo-Json -Compress
$log = Join-Path ([IO.Path]::GetTempPath()) "nighthaven-ndt-$([Guid]::NewGuid().ToString('N')).ndjson"

try {
    $help = & $Dotnet $ndt help inspect-events
    if ($LASTEXITCODE -ne 0 -or ($help -join ' ') -notmatch 'Validate and summarize') { throw 'Missing NDT help.' }
    Write-Host 'PASS Built-in inspector help'

    $missing = & $Dotnet $ndt inspect-events $log --json 2>$null
    if ($LASTEXITCODE -ne 2 -or $missing) { throw 'An unreadable file should exit without a report.' }
    Write-Host 'PASS Missing diagnostic file has a distinct exit code'

    [IO.File]::WriteAllText($log, "$unversioned`r`n$warning`r`n$errorRecord`n$legacy`n{unfinished")
    $valid = & $Dotnet $ndt inspect-events $log --json
    if ($LASTEXITCODE -ne 0 -or ($valid -join ' ').Contains($private)) { throw 'Valid log failed or exposed an event value.' }
    $report = $valid | ConvertFrom-Json
    if ($report.valid_records -ne 4 -or $report.invalid_records -ne 0 -or $report.warnings -ne 1 -or
        $report.errors -ne 1 -or $report.worlds -ne 1 -or !$report.incomplete_tail) { throw 'Unexpected NDT summary.' }
    Write-Host 'PASS Versioned and earlier records are summarized without content, and partial writes are skipped'

    $duplicate = $warning.Substring(0, $warning.Length - 1) + ',"severity":"error"}'
    [IO.File]::WriteAllText($log, "$warning`n$duplicate`n$('x' * 85000)`n$missingSchema`n$errorRecord`n")
    $invalid = & $Dotnet $ndt inspect-events $log --json
    if ($LASTEXITCODE -ne 1 -or ($invalid -join ' ').Contains($private)) { throw 'Invalid log was accepted or exposed an event value.' }
    $report = $invalid | ConvertFrom-Json
    if ($report.valid_records -ne 2 -or $report.invalid_records -ne 3 -or $report.first_invalid_line -ne 2 -or
        $report.incomplete_tail) { throw 'Invalid record counts are inaccurate.' }
    Write-Host 'PASS Duplicate, oversized, and broken versioned records are rejected without losing later records'
}
finally { Remove-Item -LiteralPath $log -ErrorAction SilentlyContinue }
Write-Host '4 NDT checks passed.'
exit 0
