#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MySqlBin,
    [Parameter(Mandatory)][string]$ClientDefaultsFile,
    [Parameter(Mandatory)][string]$ServerHost,
    [Parameter(Mandatory)][ValidateRange(1, 65535)][int]$ServerPort,
    [Parameter(Mandatory)][guid]$ExpectedServerUuid,
    [Parameter(Mandatory)][string]$SnapshotDirectory
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MySqlSnapshot.Common.ps1')

$snapshot = Get-Item -LiteralPath $SnapshotDirectory
if (!$snapshot.PSIsContainer) { throw 'Specify the directory containing snapshot.json and world.sql.' }
$manifest = Get-Content -LiteralPath (Join-Path $snapshot.FullName 'snapshot.json') -Raw | ConvertFrom-Json -AsHashtable
if ($manifest -isnot [Collections.IDictionary] -or $manifest.formatVersion -ne 1 -or
    $manifest.schema -isnot [string] -or $manifest.schema -cnotin @('nighthaven_prod', 'nighthaven_test') -or
    $manifest.sha256 -isnot [string] -or $manifest.sha256 -notmatch '^[0-9a-f]{64}$' -or
    $manifest.bytes -isnot [long] -or $manifest.bytes -le 0 -or $manifest.containsEvents -isnot [bool] -or
    $manifest.characterSet -isnot [string] -or $manifest.characterSet -cnotmatch '^[a-z0-9_]+$' -or
    $manifest.collation -isnot [string] -or $manifest.collation -cnotmatch '^[a-z0-9_]+$') {
    throw 'Invalid Nighthaven snapshot manifest.'
}

$sqlFile = Join-Path $snapshot.FullName 'world.sql'
$stream = [IO.File]::Open($sqlFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    if ($stream.Length -ne $manifest.bytes -or
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $manifest.sha256) {
        throw 'The snapshot SQL did not match the recorded length or SHA-256 hash.'
    }
    $stream.Position = 0

    $client = Get-NighthavenMySqlClient $MySqlBin $ClientDefaultsFile $ServerHost $ServerPort $ExpectedServerUuid
    $schema = $manifest.schema
    $preflightSql = @"
SELECT (SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME = '$schema'), @@GLOBAL.event_scheduler;
"@
    $mysqlArgs = $client.Arguments + @('--batch', '--raw', '--skip-column-names', '--skip-reconnect', '--connect-timeout=5',
        "--init-command=$($client.IdentityGuard)")
    $preflight = (Invoke-NighthavenMySqlClient $client.Mysql ($mysqlArgs + "--execute=$preflightSql") 'recovery target check') -split "`t"
    if ($preflight.Count -ne 2 -or $preflight[0] -ne '0') {
        throw "Restore requires an absent schema. '$schema' already exists or the destination could not be validated."
    }
    if ($manifest.containsEvents -and $preflight[1] -notin @('OFF', 'DISABLED')) {
        throw 'Disable the event scheduler on the recovery server before restoring a snapshot that contains events.'
    }

    # CREATE DATABASE fails if another session creates the schema after preflight.
    # mysql runs the prefix and dump in the same session and stops on SQL errors.
    $prefix = "CREATE DATABASE $schema CHARACTER SET $($manifest.characterSet) COLLATE $($manifest.collation);`nUSE $schema;`n"
    if ($manifest.containsEvents) {
        $eventGuard = "SET @nighthaven_event_guard = JSON_EXTRACT('{}', IF(@@GLOBAL.event_scheduler IN ('OFF', 'DISABLED'), '$', 'event scheduler enabled'));`n"
        $prefix = $eventGuard + $prefix
    }
    $null = Invoke-NighthavenMySqlClient $client.Mysql ($mysqlArgs + '--binary-mode') "restore of $schema" -SqlPrefix $prefix -SqlStream $stream
    Write-Output "Restored $schema on MySQL server $ExpectedServerUuid."
}
finally { $stream.Dispose() }
