#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MySqlBin,
    [Parameter(Mandatory)][string]$ClientDefaultsFile,
    [Parameter(Mandatory)][string]$ServerHost,
    [Parameter(Mandatory)][ValidateRange(1, 65535)][int]$ServerPort,
    [Parameter(Mandatory)][guid]$ExpectedServerUuid,
    [Parameter(Mandatory)][ValidateSet('nighthaven_prod', 'nighthaven_test', IgnoreCase = $false)][string]$Schema,
    [Parameter(Mandatory)][string]$BackupDirectory
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MySqlSnapshot.Common.ps1')

$destination = Get-Item -LiteralPath $BackupDirectory
if (!$destination.PSIsContainer) { throw 'Specify an existing backup directory on protected storage.' }
$client = Get-NighthavenMySqlClient $MySqlBin $ClientDefaultsFile $ServerHost $ServerPort $ExpectedServerUuid
$catalogSql = @"
SELECT DEFAULT_CHARACTER_SET_NAME, DEFAULT_COLLATION_NAME,
    (SELECT COUNT(*) FROM information_schema.TABLES
        WHERE TABLE_SCHEMA = '$Schema' AND TABLE_TYPE = 'BASE TABLE'
            AND (ENGINE IS NULL OR ENGINE <> 'InnoDB')),
    (SELECT COUNT(*) FROM information_schema.EVENTS WHERE EVENT_SCHEMA = '$Schema')
FROM information_schema.SCHEMATA WHERE SCHEMA_NAME = '$Schema';
"@
$catalogArgs = $client.Arguments + @('--batch', '--raw', '--skip-column-names', '--skip-reconnect', '--connect-timeout=5',
    "--init-command=$($client.IdentityGuard)", "--execute=$catalogSql")
$catalog = (Invoke-NighthavenMySqlClient $client.Mysql $catalogArgs 'source catalog query') -split "`t"
if ($catalog.Count -ne 4 -or $catalog[0] -cnotmatch '^[a-z0-9_]+$' -or $catalog[1] -cnotmatch '^[a-z0-9_]+$' -or
    $catalog[2] -notmatch '^\d+$' -or $catalog[3] -notmatch '^\d+$') {
    throw 'The requested schema is absent or its metadata is inaccessible.'
}
if ($catalog[2] -ne '0') {
    throw 'The schema contains non-InnoDB base tables. A transaction-consistent snapshot requires InnoDB tables.'
}

$timestamp = [DateTimeOffset]::UtcNow
$nonce = [guid]::NewGuid().ToString('N')
$stage = Join-Path $destination.FullName ".pending-$nonce"
$published = Join-Path $destination.FullName "$Schema-$($timestamp.ToString('yyyyMMddTHHmmssZ'))-$nonce"
$null = [IO.Directory]::CreateDirectory($stage)
$sqlFile = Join-Path $stage 'world.sql'
$manifestFile = Join-Path $stage 'snapshot.json'
try {
    $dumpArgs = $client.Arguments + @("--init-command=$($client.IdentityGuard)", '--single-transaction', '--quick',
        '--hex-blob', '--no-tablespaces', '--set-gtid-purged=OFF', '--skip-add-drop-table', '--skip-add-locks',
        '--routines', '--triggers', '--events', "--result-file=$sqlFile", $Schema)
    $null = Invoke-NighthavenMySqlClient $client.Dump $dumpArgs 'logical snapshot' -FailOnWarnings
    $dump = Get-Item -LiteralPath $sqlFile
    if ($dump.Length -eq 0) { throw 'MySQL did not write a logical snapshot.' }
    $manifest = [ordered]@{
        formatVersion = 1
        schema = $Schema
        sourceServerUuid = $ExpectedServerUuid.ToString()
        capturedAtUtc = $timestamp.ToString('O')
        characterSet = $catalog[0]
        collation = $catalog[1]
        containsEvents = $catalog[3] -ne '0'
        bytes = $dump.Length
        sha256 = (Get-FileHash -LiteralPath $sqlFile -Algorithm SHA256).Hash
    }
    [IO.File]::WriteAllText($manifestFile, ($manifest | ConvertTo-Json))
    [IO.Directory]::Move($stage, $published)
    $published
}
finally {
    if ([IO.Directory]::Exists($stage)) {
        [IO.File]::Delete($sqlFile)
        [IO.File]::Delete($manifestFile)
        [IO.Directory]::Delete($stage)
    }
}
