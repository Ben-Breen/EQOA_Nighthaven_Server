# Requires PowerShell 7 and MySQL 8.4. All SQL runs against a disposable loopback server.
param(
    [string]$MySqlBin = 'C:/WAMP/bin/mysql/mysql8.4.7/bin',
    [switch]$MigrationOnly,
    [switch]$AuthenticationOnly,
    [string]$Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$smoke = Join-Path $PSScriptRoot 'Nighthaven.Accounts.Smoke/bin/Release/net10.0/Nighthaven.Accounts.Smoke.dll'
$world = Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll'
if ($MigrationOnly -and $AuthenticationOnly) { throw 'Select one test mode.' }
if ($AuthenticationOnly -and (![IO.File]::Exists($smoke) -or ![IO.File]::Exists($world))) {
    throw 'Build the account smoke runner and Nighthaven.World in Release before testing authentication.'
}
$tempBase = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$root = Join-Path $tempBase ('nighthaven-account-cleanup-' + [Guid]::NewGuid().ToString('N'))
$data = Join-Path $root 'data'
$options = Join-Path $root 'client.cnf'
$initFile = Join-Path $root 'root-init.sql'
$utf8 = [Text.UTF8Encoding]::new($false)
$mysqlBase = Split-Path -Parent (Resolve-Path -LiteralPath $MySqlBin).Path
$suffix = if ($IsWindows) { '.exe' } else { '' }
$mysqld = Join-Path $MySqlBin "mysqld$suffix"
$mysql = Join-Path $MySqlBin "mysql$suffix"
$mysqladmin = Join-Path $MySqlBin "mysqladmin$suffix"
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$passed = [Collections.Generic.List[string]]::new()

function Assert-CleanupCheck([string]$Label, [bool]$Condition) {
    if (!$Condition) { throw "Failed check: $Label" }
    $passed.Add($Label)
    Write-Host "PASS $Label"
}

function Start-CleanupProcess([string]$Binary, [string[]]$Arguments, [string]$InputText, [hashtable]$Environment = @{}) {
    $start = [Diagnostics.ProcessStartInfo]::new($Binary)
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardInputEncoding = $utf8
    foreach ($key in @($start.Environment.Keys)) {
        if ($key -like 'MYSQL_*' -or $key -like 'NIGHTHAVEN_ACCOUNTS_SMOKE_*') {
            $null = $start.Environment.Remove($key)
        }
    }
    foreach ($key in $Environment.Keys) { $start.Environment[$key] = $Environment[$key] }
    foreach ($arg in $Arguments) { $start.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($start)
    $children.Add($process)
    $output = $process.StandardOutput.ReadToEndAsync()
    $errors = $process.StandardError.ReadToEndAsync()
    if ($InputText) { $process.StandardInput.WriteLine($InputText) }
    $process.StandardInput.Close()
    return @{ Process = $process; Output = $output; Errors = $errors }
}

function Wait-CleanupProcess($Child, [int]$TimeoutMs = 15000) {
    if (!$Child.Process.WaitForExit($TimeoutMs)) { throw 'A disposable MySQL process timed out.' }
    return @{
        Code = $Child.Process.ExitCode
        Output = $Child.Output.GetAwaiter().GetResult().TrimEnd()
        Errors = $Child.Errors.GetAwaiter().GetResult()
    }
}

function Invoke-CleanupMysql([string]$Sql, [string]$Source, [string]$SessionSetup, [string]$ClientOptions = $options) {
    $arguments = @("--defaults-file=$ClientOptions", '--no-login-paths', '--batch', '--raw',
        '--skip-column-names', '--skip-reconnect', '--connect-timeout=1', '--default-character-set=utf8mb4')
    if ($SessionSetup) { $arguments += "--init-command=$SessionSetup" }
    if ($Source) { $arguments += "--execute=source $Source" }
    return (Wait-CleanupProcess (Start-CleanupProcess $mysql $arguments $Sql))
}

function Read-CleanupServerUuid {
    if ($server.Process.HasExited) { throw 'The disposable MySQL server exited.' }
    $probe = Invoke-CleanupMysql 'SELECT @@GLOBAL.server_uuid, @@port, @@datadir;'
    if ($probe.Code -ne 0) { return $null }
    $fields = $probe.Output -split '\t', 3
    if ($fields.Count -ne 3 -or $fields[0] -notmatch '^[0-9a-f-]{36}$' -or $fields[1] -ne "$port" -or
        [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($fields[2])) -ne $data) {
        throw 'The MySQL connection does not match the disposable test target.'
    }
    return $fields[0]
}

function Write-CleanupSql([string]$Sql, [string]$Source) {
    if ((Read-CleanupServerUuid) -ne $serverUuid) { throw 'Disposable MySQL UUID verification failed.' }
    $result = Invoke-CleanupMysql -Sql $Sql -Source $Source
    if ($result.Code -ne 0) {
        $code = [regex]::Match($result.Errors, '(?:ERROR\s+)([0-9]+)').Groups[1].Value
        throw "Disposable MySQL fixture operation failed (MySQL error $code)."
    }
    return $result.Output
}

function Run-WorldAccountCleanup(
    [string]$Schema, [string]$Confirmation, [string]$ExpectedUuid = $serverUuid, [string]$ClientOptions = $options
) {
    if ((Read-CleanupServerUuid) -ne $serverUuid) { throw 'Disposable MySQL UUID verification failed.' }
    $setup = "SET @expected_server_uuid='$ExpectedUuid', @cleanup_world_schema='$Schema', @cleanup_world_accounts='$Confirmation'"
    return (Invoke-CleanupMysql -Source 'cleanup.sql' -SessionSetup $setup -ClientOptions $ClientOptions)
}

function Run-WorldAccountMigration(
    [string]$Schema, [string]$ExpectedUuid = $serverUuid,
    [string]$ClientOptions = $options
) {
    if ((Read-CleanupServerUuid) -ne $serverUuid) { throw 'Disposable MySQL UUID verification failed.' }
    $setup = "SET @expected_server_uuid='$ExpectedUuid', @migration_world_schema='$Schema'"
    return (Invoke-CleanupMysql -Source 'migration.sql' -SessionSetup $setup -ClientOptions $ClientOptions)
}

function Test-MigrationRefusal($Result, [string]$Check, [string]$Diagnostic) {
    return ($Result.Code -ne 0 -and $Result.Errors.Contains('ERROR 3819') -and
        $Result.Errors.Contains("ck_nh_migration_$Check") -and $Result.Output.Contains($Diagnostic))
}

function Invoke-WorldAccountMigrationTests {
    $null = Write-CleanupSql -Source 'accounts.sql'
    $sharedCounts = @'
SELECT CONCAT_WS(':',
    (SELECT COUNT(*) FROM nighthaven_accounts.accounts),
    (SELECT COUNT(*) FROM nighthaven_accounts.account_credentials),
    (SELECT COUNT(*) FROM nighthaven_accounts.world_account_migration));
'@
    Assert-CleanupCheck 'Shared schema bootstraps empty and refuses to replace an existing schema' (
        (Write-CleanupSql $sharedCounts) -eq '0:0:0' -and
        (Invoke-CleanupMysql -Source 'accounts.sql').Code -ne 0 -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0'
    )
    $missingSetup = Invoke-CleanupMysql -Source 'migration.sql'
    Assert-CleanupCheck 'Missing session setup reports the UUID requirement' (
        (Test-MigrationRefusal $missingSetup 'set_server_uuid' 'Set @expected_server_uuid') -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0'
    )
    Assert-CleanupCheck 'Current production world with no legacy accounts is a no-op' (
        (Run-WorldAccountMigration 'nighthaven_prod').Code -eq 0 -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0'
    )
    $repeat = Invoke-CleanupMysql -Sql @"
SET @expected_server_uuid='$serverUuid', @migration_world_schema='nighthaven_prod';
source migration.sql
source migration.sql
"@
    $reports = @($repeat.Output -split '\r?\n')
    Assert-CleanupCheck 'The migration can run twice in one connection with only the UUID and schema' (
        $repeat.Code -eq 0 -and $reports.Count -eq 2 -and
        $reports[0] -ceq "nighthaven_prod`t0`t0`t0" -and $reports[1] -ceq $reports[0] -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0'
    )
    $null = Write-CleanupSql @'
INSERT INTO nighthaven_test.accounts (account_id, username, enabled, created_at_utc)
VALUES (41, 'migration_fixture', 1, '2023-02-03 04:05:06.123456'),
       (42, 'inactive_fixture', 0, '2023-02-03 04:05:06.123456');
INSERT INTO nighthaven_test.account_credentials (account_id, password_hash)
VALUES (41, 'synthetic-legacy-verifier');
INSERT INTO nighthaven_test.characters (character_id, account_id, character_name, race_key, class_key, updated_at_utc)
VALUES (401, 41, 'TestFixture', 'elf', 'rogue', '2023-03-04 05:06:07.654321'),
       (402, 42, 'OtherFixture', 'gnome', 'rogue', '2023-03-04 05:06:07.654321');
'@
    Assert-CleanupCheck 'Migration refuses legacy characters without a shared reference column' (
        (Test-MigrationRefusal (Run-WorldAccountMigration 'nighthaven_test') 'schema_layout' 'account_ref VARBINARY(128)') -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0'
    )
    $null = Write-CleanupSql -Source 'prepare-test-characters.sql'
    Assert-CleanupCheck 'Grease-Monkey preparation adds a nullable binary reference and preserves legacy ownership' (
        (Write-CleanupSql @'
SELECT CONCAT_WS(':', c.COLUMN_TYPE, c.IS_NULLABLE,
    (SELECT COUNT(*) FROM nighthaven_test.characters WHERE account_id IN (41, 42) AND account_ref IS NULL),
    (SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS
      WHERE CONSTRAINT_SCHEMA = 'nighthaven_test' AND TABLE_NAME = 'characters' AND CONSTRAINT_NAME = 'fk_characters_account'))
FROM information_schema.COLUMNS AS c
WHERE c.TABLE_SCHEMA = 'nighthaven_test' AND c.TABLE_NAME = 'characters' AND c.COLUMN_NAME = 'account_ref';
'@) -ceq 'varbinary(128):YES:2:1'
    )
    $wrongServer = Run-WorldAccountMigration 'nighthaven_test' -ExpectedUuid ([guid]::NewGuid().ToString())
    $wrongSchema = Run-WorldAccountMigration 'nighthaven_production'
    $disabledForeignKeys = Invoke-CleanupMysql -Source 'migration.sql' -SessionSetup "SET @expected_server_uuid='$serverUuid', @migration_world_schema='nighthaven_test', @@SESSION.foreign_key_checks=0"
    Assert-CleanupCheck 'Migration explains a wrong UUID, unsupported source, and disabled foreign keys' (
        (Test-MigrationRefusal $wrongServer 'match_server_uuid' 'does not match this MySQL server') -and
        (Test-MigrationRefusal $wrongSchema 'select_world_schema' 'Set @migration_world_schema') -and
        (Test-MigrationRefusal $disabledForeignKeys 'enable_foreign_keys' 'Enable foreign_key_checks') -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0'
    )
    $limitedPassword = [guid]::NewGuid().ToString('N')
    $limitedOptions = Join-Path $root 'migration-limited.cnf'
    [IO.File]::WriteAllLines($limitedOptions, @('[client]', 'host=127.0.0.1', "port=$port", 'protocol=TCP',
        'user=migration_limited', "password=$limitedPassword", 'ssl-mode=REQUIRED'), $utf8)
    $null = Write-CleanupSql @"
CREATE USER 'migration_limited'@'localhost' IDENTIFIED BY '$limitedPassword' REQUIRE SSL;
GRANT SELECT, INSERT, TRIGGER, CREATE TEMPORARY TABLES ON nighthaven_accounts.* TO 'migration_limited'@'localhost';
GRANT SELECT ON nighthaven_test.accounts TO 'migration_limited'@'localhost';
GRANT SELECT ON nighthaven_test.account_credentials TO 'migration_limited'@'localhost';
GRANT SELECT, DELETE, TRIGGER ON nighthaven_test.characters TO 'migration_limited'@'localhost';
"@
    $limited = Run-WorldAccountMigration 'nighthaven_test' -ClientOptions $limitedOptions
    $limitedError = [regex]::Match($limited.Errors, "(?m)ERROR (\d+) .*?\b(\w+) command denied.*table '([^']+)'")
    if (!$limitedError.Success -or $limitedError.Groups[1].Value -notin @('1142', '1143') -or
        $limitedError.Groups[2].Value -cne 'UPDATE' -or $limitedError.Groups[3].Value -cnotin @('characters', 'c')) {
        $code = [regex]::Match($limited.Errors, 'ERROR\s+(\d+)').Groups[1].Value
        throw "Expected a denied character UPDATE (MySQL error $code, command $($limitedError.Groups[2].Value), table $($limitedError.Groups[3].Value))."
    }
    Assert-CleanupCheck 'A failed character update rolls back the preceding shared inserts' (
        $limited.Code -ne 0 -and
        (Write-CleanupSql $sharedCounts) -eq '0:0:0' -and
        (Write-CleanupSql 'SELECT COUNT(*) FROM nighthaven_test.characters WHERE account_ref IS NULL;') -eq '2'
    )
    $first = Run-WorldAccountMigration 'nighthaven_test'
    if ($first.Code -ne 0) {
        $code = [regex]::Match($first.Errors, 'ERROR\s+(\d+)').Groups[1].Value
        throw "Test world migration failed (MySQL error $code)."
    }
    Assert-CleanupCheck 'Legacy identities become disabled shared accounts with no copied credentials' (
        (Write-CleanupSql $sharedCounts) -eq '2:0:2' -and
        (Write-CleanupSql @'
SELECT GROUP_CONCAT(CONCAT(username, ':', enabled) ORDER BY username)
FROM nighthaven_accounts.accounts;
'@) -ceq 'inactive_fixture:0,migration_fixture:0'
    )
    Assert-CleanupCheck 'Backfill preserves source characters, local verifier and foreign key' (
        (Write-CleanupSql @'
SELECT CONCAT_WS(':',
    (SELECT COUNT(*) FROM nighthaven_test.characters AS c
      JOIN nighthaven_accounts.world_account_migration AS m
        ON m.source_schema = 'nighthaven_test' AND c.account_id = m.legacy_account_id
      WHERE c.account_ref = m.shared_account_ref),
    (SELECT COUNT(*) FROM nighthaven_test.characters
      WHERE revision = 1 AND character_id IN (401, 402)),
    (SELECT COUNT(*) FROM nighthaven_test.accounts),
    (SELECT COUNT(*) FROM nighthaven_test.account_credentials
      WHERE account_id = 41 AND password_hash = 'synthetic-legacy-verifier'),
    (SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS
      WHERE CONSTRAINT_SCHEMA = 'nighthaven_test' AND CONSTRAINT_NAME = 'fk_characters_account'));
'@) -eq '2:2:2:1:1'
    )
    Assert-CleanupCheck 'Import retains legacy account creation and character update timestamps' (
        (Write-CleanupSql @'
SELECT CONCAT_WS(':',
    (SELECT COUNT(*) FROM nighthaven_accounts.accounts
      WHERE created_at_utc = '2023-02-03 04:05:06.123456'),
    (SELECT COUNT(*) FROM nighthaven_test.characters
      WHERE updated_at_utc = '2023-03-04 05:06:07.654321'));
'@) -eq '2:2'
    )
    $testIdSql = @'
SELECT shared_account_ref FROM nighthaven_accounts.world_account_migration
WHERE source_schema = 'nighthaven_test' AND legacy_account_id = 41;
'@
    $testId = Write-CleanupSql $testIdSql
    $parsedId = [guid]::Empty
    if (![guid]::TryParseExact($testId, 'D', [ref]$parsedId) -or $parsedId -eq [guid]::Empty) {
        throw 'Expected a generated shared UUID.'
    }
    Assert-CleanupCheck 'Retry preserves the original mappings and creates no duplicates' (
        (Run-WorldAccountMigration 'nighthaven_test').Code -eq 0 -and
        (Write-CleanupSql $testIdSql) -ceq $testId -and
        (Write-CleanupSql $sharedCounts) -eq '2:0:2'
    )

    $null = Write-CleanupSql @'
UPDATE nighthaven_accounts.accounts SET enabled = 1 WHERE username = 'migration_fixture';
INSERT INTO nighthaven_accounts.account_credentials (account_id, password_hash)
SELECT account_id, '$argon2id$v=19$m=19456,t=2,p=1$AQIDBAUGBwgJCgsMDQ4PEA$AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA'
FROM nighthaven_accounts.accounts WHERE username = 'migration_fixture';
CREATE TABLE nighthaven_prod.accounts LIKE nighthaven_test.accounts;
CREATE TABLE nighthaven_prod.account_credentials LIKE nighthaven_test.account_credentials;
ALTER TABLE nighthaven_prod.account_credentials
    ADD CONSTRAINT fk_credentials_account FOREIGN KEY (account_id) REFERENCES nighthaven_prod.accounts(account_id);
ALTER TABLE nighthaven_prod.characters MODIFY account_ref VARBINARY(128) NULL,
    ADD account_id BIGINT UNSIGNED NOT NULL,
    ADD CONSTRAINT fk_characters_account FOREIGN KEY (account_id) REFERENCES nighthaven_prod.accounts(account_id);
INSERT INTO nighthaven_prod.accounts (account_id, username, enabled)
VALUES (41, 'MIGRATION_FIXTURE', 1), (42, 'separate_prod_fixture', 1);
INSERT INTO nighthaven_prod.account_credentials (account_id, password_hash)
VALUES (41, 'production-fixture-verifier');
INSERT INTO nighthaven_prod.characters
    (character_id, account_id, display_name, name_key, race_key, class_key, origin_key)
VALUES (501, 41, 'ProdFixture', 'prodfixture', 'elf', 'rogue', 'default'),
       (502, 42, 'ProdOtherFixture', 'prodotherfixture', 'gnome', 'rogue', 'default');
'@
    $authoritativeSql = @'
SELECT CONCAT_WS(':', a.username, a.enabled, v.password_hash)
FROM nighthaven_accounts.accounts AS a
JOIN nighthaven_accounts.account_credentials AS v ON v.account_id = a.account_id
WHERE a.username = 'migration_fixture';
'@
    $authoritativeBefore = Write-CleanupSql $authoritativeSql
    $prodPending = 'SELECT COUNT(*) FROM nighthaven_prod.characters WHERE account_ref IS NULL;'
    Assert-CleanupCheck 'Case-insensitive username collision rolls back the entire production import' (
        (Test-MigrationRefusal (Run-WorldAccountMigration 'nighthaven_prod') 'username_collision' 'A username collides') -and
        (Write-CleanupSql $sharedCounts) -eq '2:1:2' -and
        (Write-CleanupSql $prodPending) -eq '2'
    )
    $null = Write-CleanupSql @'
INSERT INTO nighthaven_accounts.world_account_migration (source_schema, legacy_account_id, shared_account_ref)
SELECT 'nighthaven_prod', 41, shared_account_ref FROM nighthaven_accounts.world_account_migration
WHERE source_schema = 'nighthaven_test' AND legacy_account_id = 41;
UPDATE nighthaven_prod.accounts SET username = 'reviewed_production_alias' WHERE account_id = 41;
UPDATE nighthaven_prod.characters AS c
JOIN nighthaven_accounts.world_account_migration AS m
    ON m.source_schema = 'nighthaven_test' AND m.legacy_account_id = 42
SET c.account_ref = m.shared_account_ref WHERE c.account_id = 41;
'@
    Assert-CleanupCheck 'An existing conflicting character owner blocks even a reviewed account merge' (
        (Test-MigrationRefusal (Run-WorldAccountMigration 'nighthaven_prod') 'character_ownership' 'missing or conflicting account mapping') -and
        (Write-CleanupSql $sharedCounts) -eq '2:1:3' -and
        (Write-CleanupSql $prodPending) -eq '1'
    )
    $null = Write-CleanupSql 'UPDATE nighthaven_prod.characters SET account_ref = NULL WHERE account_id = 41;'
    $second = Run-WorldAccountMigration 'nighthaven_prod'
    if ($second.Code -ne 0) {
        $code = [regex]::Match($second.Errors, 'ERROR\s+(\d+)').Groups[1].Value
        throw "Legacy production migration failed (MySQL error $code)."
    }
    Assert-CleanupCheck 'Reviewed linkage shares the selected identity and keeps unrelated legacy IDs separate' (
        (Write-CleanupSql $sharedCounts) -eq '3:1:4' -and
        (Write-CleanupSql $prodPending) -eq '0' -and
        (Write-CleanupSql @'
SELECT COUNT(*) FROM nighthaven_accounts.world_account_migration p
JOIN nighthaven_accounts.world_account_migration t ON p.legacy_account_id = t.legacy_account_id
JOIN nighthaven_prod.characters c ON c.account_id = p.legacy_account_id
WHERE p.source_schema = 'nighthaven_prod' AND t.source_schema = 'nighthaven_test'
  AND c.account_ref = p.shared_account_ref
  AND ((p.legacy_account_id = 41 AND p.shared_account_ref = t.shared_account_ref)
    OR (p.legacy_account_id = 42 AND p.shared_account_ref <> t.shared_account_ref));
'@) -eq '2'
    )
    Assert-CleanupCheck 'Shared credentials and status remain authoritative on production retry' (
        (Run-WorldAccountMigration 'nighthaven_prod').Code -eq 0 -and
        (Write-CleanupSql $sharedCounts) -eq '3:1:4' -and
        (Write-CleanupSql $authoritativeSql) -ceq $authoritativeBefore -and
        (Write-CleanupSql @'
SELECT CONCAT_WS(':',
    (SELECT COUNT(*) FROM nighthaven_prod.accounts),
    (SELECT COUNT(*) FROM nighthaven_prod.account_credentials
      WHERE account_id = 41 AND password_hash = 'production-fixture-verifier'),
    (SELECT COUNT(*) FROM nighthaven_prod.characters
      WHERE character_id IN (501, 502) AND revision = 1));
'@) -eq '2:1:2'
    )
}

function Stop-CleanupServer {
    if ((Read-CleanupServerUuid) -ne $serverUuid) { throw 'Disposable MySQL UUID verification failed before shutdown.' }
    $result = Wait-CleanupProcess (Start-CleanupProcess $mysqladmin @("--defaults-file=$options", '--no-login-paths', 'shutdown'))
    if ($result.Code -ne 0 -or !$server.Process.WaitForExit(15000)) { throw 'Disposable MySQL did not shut down cleanly.' }
}

function Invoke-SharedAccountAuthenticationTests {
    $null = Write-CleanupSql -Source 'accounts.sql'
    $readerPassword = [guid]::NewGuid().ToString('N')
    $writerPassword = [guid]::NewGuid().ToString('N')
    $limitedPassword = [guid]::NewGuid().ToString('N')
    $null = Write-CleanupSql @"
CREATE USER 'nha_reader_fixture'@'localhost' IDENTIFIED BY '$readerPassword' REQUIRE SSL;
CREATE USER 'nha_writer_fixture'@'localhost' IDENTIFIED BY '$writerPassword' REQUIRE SSL;
CREATE USER 'nha_limited_fixture'@'localhost' IDENTIFIED BY '$limitedPassword' REQUIRE SSL;
GRANT SELECT ON nighthaven_accounts.accounts TO 'nha_reader_fixture'@'localhost';
GRANT SELECT ON nighthaven_accounts.account_credentials TO 'nha_reader_fixture'@'localhost';
GRANT SELECT, UPDATE (enabled, updated_at_utc) ON nighthaven_accounts.accounts TO 'nha_writer_fixture'@'localhost';
GRANT SELECT, INSERT ON nighthaven_accounts.account_credentials TO 'nha_writer_fixture'@'localhost';
GRANT SELECT, UPDATE (enabled, updated_at_utc) ON nighthaven_accounts.accounts TO 'nha_limited_fixture'@'localhost';
GRANT SELECT ON nighthaven_accounts.account_credentials TO 'nha_limited_fixture'@'localhost';
"@
    $null = Write-CleanupSql @'
INSERT INTO nighthaven_accounts.accounts (account_id, username, enabled)
VALUES (X'0080FF31000000000000000000000001', 'primary_fixture', FALSE),
       (X'0080FF31000000000000000000000002', 'concurrent_fixture', FALSE),
       (X'0080FF31000000000000000000000003', 'rollback_fixture', FALSE),
       (X'0080FF31000000000000000000000004', 'disabled_fixture', FALSE),
       (X'0080FF31000000000000000000000005', 'malformed_fixture', TRUE),
       (X'0080FF31000000000000000000000006', 'no_verifier_fixture', TRUE);
INSERT INTO nighthaven_accounts.account_credentials (account_id, password_hash)
VALUES (X'0080FF31000000000000000000000004',
        '$argon2id$v=19$m=19456,t=2,p=1$WllSL2txU2Q1bW15RzFKTQ$BypvCgGuUH4A1GoN4EowpGQRFSl6rs5nV3eJB3JUKHc'),
       (X'0080FF31000000000000000000000005', '$argon2id$malformed-fixture');
'@
    if ((Read-CleanupServerUuid) -ne $serverUuid) { throw 'Disposable MySQL UUID verification failed.' }
    $reservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $reservation.Start()
        $directoryPort = $reservation.LocalEndpoint.Port
    }
    finally { $reservation.Stop() }
    $loginToken = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $worldToken = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $worlds = Join-Path $repo 'config/local-development/worlds'
    $null = Start-CleanupProcess $Dotnet @($world, '--run-directory', $worlds, '--directory-port', "$directoryPort") -Environment @{
        NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN = $loginToken
        NIGHTHAVEN_DIRECTORY_TOKEN_NIGHTHAVEN_DEV = $worldToken
        NIGHTHAVEN_DIRECTORY_TOKEN_GREASE_MONKEY_DEV = [guid]::NewGuid().ToString('N')
        NIGHTHAVEN_LOG_LEVEL = 'Information'
    }
    $environment = @{
        NIGHTHAVEN_ACCOUNTS_SMOKE_READER_PASSWORD = $readerPassword
        NIGHTHAVEN_ACCOUNTS_SMOKE_WRITER_PASSWORD = $writerPassword
        NIGHTHAVEN_ACCOUNTS_SMOKE_LIMITED_PASSWORD = $limitedPassword
        NIGHTHAVEN_ACCOUNTS_SMOKE_DIRECTORY_PORT = "$directoryPort"
        NIGHTHAVEN_ACCOUNTS_SMOKE_LOGIN_TOKEN = $loginToken
        NIGHTHAVEN_ACCOUNTS_SMOKE_WORLD_TOKEN = $worldToken
    }
    $result = Wait-CleanupProcess (Start-CleanupProcess $Dotnet @($smoke, "$port", $serverUuid) -Environment $environment) 60000
    foreach ($line in ($result.Output -split '\r?\n')) {
        if ($line -match '^(PASS |[0-9]+ shared account authentication checks passed\.$)') { Write-Host $line }
    }
    if ($result.Code -ne 0) {
        $failure = [regex]::Match($result.Errors, '(?m)^FAIL [A-Za-z0-9 .()/-]+\r?$').Value.TrimEnd()
        throw "The disposable shared account runner exited with code $($result.Code). $failure"
    }
}

$testFailed = $true
try {
    $null = [IO.Directory]::CreateDirectory($root)
    $temp = [IO.Directory]::CreateDirectory((Join-Path $root 'mysql-temp')).FullName
    Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/create_nighthaven_prod.sql') -Destination (Join-Path $root 'prod.sql')
    Copy-Item -LiteralPath (Join-Path $repo 'tools/DatabaseLab/mysql/create_nighthaven_test.sql') -Destination (Join-Path $root 'test.sql')
    if ($MigrationOnly -or $AuthenticationOnly) {
        Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/create_nighthaven_accounts.sql') -Destination (Join-Path $root 'accounts.sql')
    }
    if ($MigrationOnly) {
        Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/add_grease_monkey_character_account_ref.sql') -Destination (Join-Path $root 'prepare-test-characters.sql')
        Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/migrate_world_accounts.sql') -Destination (Join-Path $root 'migration.sql')
    }
    elseif (!$AuthenticationOnly) {
        Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/remove_migrated_world_accounts.sql') -Destination (Join-Path $root 'cleanup.sql')
    }

    $socket = [Net.Sockets.Socket]::new([Net.Sockets.AddressFamily]::InterNetwork, [Net.Sockets.SocketType]::Stream,
        [Net.Sockets.ProtocolType]::Tcp)
    try {
        $socket.ExclusiveAddressUse = $true
        $socket.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, 0))
        $port = $socket.LocalEndPoint.Port
    }
    finally { $socket.Dispose() }

    $initArgs = @('--no-defaults', '--initialize-insecure', "--basedir=$mysqlBase", "--datadir=$data")
    if ($IsWindows) { $initArgs += '--console' }
    if ((Wait-CleanupProcess (Start-CleanupProcess $mysqld $initArgs) 45000).Code -ne 0) {
        throw 'Could not initialize the disposable MySQL data directory.'
    }
    $password = [Guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText($initFile, "ALTER USER 'root'@'localhost' IDENTIFIED BY '$password';", $utf8)
    [IO.File]::WriteAllLines($options, @('[client]', 'host=127.0.0.1', "port=$port", 'protocol=TCP',
        'user=root', "password=$password", 'ssl-mode=REQUIRED'), $utf8)
    $serverArgs = @('--no-defaults', "--basedir=$mysqlBase", "--datadir=$data", "--tmpdir=$temp",
        '--bind-address=127.0.0.1', "--port=$port", '--mysqlx=OFF', '--require-secure-transport=ON',
        '--skip-log-bin', '--event-scheduler=OFF', "--pid-file=$(Join-Path $root 'mysqld.pid')", "--init-file=$initFile")
    if ($IsWindows) { $serverArgs += '--console' }
    $server = Start-CleanupProcess $mysqld $serverArgs
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $serverUuid = Read-CleanupServerUuid
        if ($serverUuid) { break }
        Start-Sleep -Milliseconds 250
    } while ($clock.Elapsed.TotalSeconds -lt 25)
    if (!$serverUuid) { throw 'Disposable MySQL did not accept a verified TLS connection.' }
    Remove-Item -LiteralPath $initFile

    if ($AuthenticationOnly) {
        Invoke-SharedAccountAuthenticationTests
        Stop-CleanupServer
        $testFailed = $false
        return
    }

    $null = Write-CleanupSql -Source 'prod.sql'
    $null = Write-CleanupSql -Source 'test.sql'
    if ($MigrationOnly) {
        Invoke-WorldAccountMigrationTests
        Stop-CleanupServer
        $testFailed = $false
        Write-Host "$($passed.Count) world account migration checks passed."
        return
    }
    $confirmation = 'REMOVE_MIGRATED_WORLD_ACCOUNTS'
    Assert-CleanupCheck 'Current production schema requires no deletion' (
        (Run-WorldAccountCleanup 'nighthaven_prod' $confirmation).Code -eq 0
    )
    $null = Write-CleanupSql @'
CREATE DATABASE nighthaven_accounts CHARACTER SET utf8mb4;
CREATE TABLE nighthaven_accounts.accounts (
    account_id VARBINARY(128) PRIMARY KEY,
    username VARCHAR(64) NOT NULL UNIQUE,
    enabled BOOLEAN NOT NULL
) ENGINE=InnoDB;
CREATE TABLE nighthaven_accounts.account_credentials (
    account_id VARBINARY(128) PRIMARY KEY,
    password_hash VARCHAR(512) NOT NULL
) ENGINE=InnoDB;
CREATE TABLE nighthaven_accounts.world_account_migration (
    source_schema VARCHAR(64) COLLATE utf8mb4_bin NOT NULL,
    legacy_account_id BIGINT UNSIGNED NOT NULL,
    shared_account_ref VARBINARY(128) NOT NULL,
    PRIMARY KEY(source_schema, legacy_account_id),
    UNIQUE(source_schema, shared_account_ref)
) ENGINE=InnoDB;
INSERT INTO nighthaven_test.accounts(account_id, username, enabled)
VALUES (41, 'cleanup_fixture', TRUE), (42, 'inactive_fixture', FALSE);
INSERT INTO nighthaven_test.account_credentials(account_id, password_hash) VALUES (41, 'legacy-fixture-verifier');
INSERT INTO nighthaven_test.characters(account_id, character_name, race_key, class_key)
VALUES (41, 'Fixture', 'elf', 'rogue'), (42, 'SecondFixture', 'gnome', 'rogue');
ALTER TABLE nighthaven_test.characters ADD account_ref VARBINARY(128);
UPDATE nighthaven_test.characters SET account_ref = CONCAT('shared-', account_id);
INSERT INTO nighthaven_accounts.accounts(account_id, username, enabled)
VALUES ('shared-41', 'cleanup_fixture', TRUE), ('shared-42', 'inactive_fixture', FALSE);
INSERT INTO nighthaven_accounts.world_account_migration
VALUES ('nighthaven_test', 41, 'shared-41'), ('nighthaven_test', 42, 'shared-42');
INSERT INTO nighthaven_accounts.account_credentials VALUES
('shared-41', '$argon2id$v=19$m=19456,t=2,p=1$AQIDBAUGBwgJCgsMDQ4PEA$AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA');
INSERT INTO nighthaven_prod.characters(account_ref, display_name, name_key, race_key, class_key, origin_key)
VALUES ('shared-41', 'ProductionFixture', 'productionfixture', 'elf', 'rogue', 'default');
'@
    $counts = @'
SELECT CONCAT_WS(':',
  (SELECT COUNT(*) FROM nighthaven_test.accounts),
  (SELECT COUNT(*) FROM nighthaven_test.account_credentials),
  (SELECT COUNT(*) FROM nighthaven_test.characters),
  (SELECT COUNT(*) FROM nighthaven_prod.characters),
  (SELECT COUNT(*) FROM nighthaven_accounts.accounts),
  (SELECT COUNT(*) FROM nighthaven_accounts.account_credentials));
'@
    $characterOwners = @'
SELECT character_id, account_id, account_ref, character_name, revision
FROM nighthaven_test.characters ORDER BY character_id;
SELECT character_id, account_ref, display_name, revision FROM nighthaven_prod.characters;
'@
    $originalCharacterOwners = Write-CleanupSql $characterOwners
    $originalCounts = '2:1:2:1:2:1'

    Assert-CleanupCheck 'Missing confirmation preserves all rows' (
        (Run-WorldAccountCleanup 'nighthaven_test' '').Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    Assert-CleanupCheck 'Wrong server UUID preserves all rows' (
        (Run-WorldAccountCleanup 'nighthaven_test' $confirmation ([guid]::NewGuid().ToString())).Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    Assert-CleanupCheck 'Unexpected schema name preserves all rows' (
        (Run-WorldAccountCleanup 'nighthaven_production' $confirmation).Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    Assert-CleanupCheck 'Legacy character ownership foreign key prevents cleanup' (
        (Run-WorldAccountCleanup 'nighthaven_test' $confirmation).Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    $null = Write-CleanupSql 'ALTER TABLE nighthaven_test.characters DROP FOREIGN KEY fk_characters_account, MODIFY COLUMN account_ref VARBINARY(128) NOT NULL;'
    $null = Write-CleanupSql "DELETE FROM nighthaven_accounts.world_account_migration WHERE legacy_account_id = 42;"
    Assert-CleanupCheck 'An unmapped local account prevents cleanup' (
        (Run-WorldAccountCleanup 'nighthaven_test' $confirmation).Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    $null = Write-CleanupSql @'
INSERT INTO nighthaven_accounts.world_account_migration VALUES ('nighthaven_test', 42, 'shared-42');
UPDATE nighthaven_test.characters SET account_ref = 'shared-42' WHERE account_id = 41;
'@
    Assert-CleanupCheck 'A character linked to the wrong valid shared account prevents cleanup' (
        (Run-WorldAccountCleanup 'nighthaven_test' $confirmation).Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    $null = Write-CleanupSql @'
UPDATE nighthaven_test.characters SET account_ref = 'shared-41' WHERE account_id = 41;
UPDATE nighthaven_accounts.account_credentials SET password_hash = 'wrong-verifier-format' WHERE account_id = 'shared-41';
'@
    Assert-CleanupCheck 'A legacy-enabled account without an Argon2id marker prevents cleanup' (
        (Run-WorldAccountCleanup 'nighthaven_test' $confirmation).Code -ne 0 -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    $null = Write-CleanupSql @'
UPDATE nighthaven_accounts.account_credentials
SET password_hash = '$argon2id$v=19$m=19456,t=2,p=1$AQIDBAUGBwgJCgsMDQ4PEA$AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA'
WHERE account_id = 'shared-41';
CREATE TABLE nighthaven_prod.cleanup_fixture_dependency (
    account_id BIGINT UNSIGNED,
    FOREIGN KEY (account_id) REFERENCES nighthaven_test.accounts(account_id) ON DELETE CASCADE
) ENGINE=InnoDB;
INSERT INTO nighthaven_prod.cleanup_fixture_dependency VALUES (41);
'@
    Assert-CleanupCheck 'A cross-schema cascading dependency prevents cleanup' (
        (Run-WorldAccountCleanup 'nighthaven_test' $confirmation).Code -ne 0 -and
        (Write-CleanupSql 'SELECT COUNT(*) FROM nighthaven_prod.cleanup_fixture_dependency;') -eq '1' -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )
    $null = Write-CleanupSql 'DROP TABLE nighthaven_prod.cleanup_fixture_dependency;'

    $limitedPassword = [Guid]::NewGuid().ToString('N')
    $limitedOptions = Join-Path $root 'limited.cnf'
    [IO.File]::WriteAllLines($limitedOptions, @('[client]', 'host=127.0.0.1', "port=$port", 'protocol=TCP',
        'user=cleanup_limited', "password=$limitedPassword", 'ssl-mode=REQUIRED'), $utf8)
    $null = Write-CleanupSql @"
CREATE USER 'cleanup_limited'@'localhost' IDENTIFIED BY '$limitedPassword' REQUIRE SSL;
GRANT PROCESS ON *.* TO 'cleanup_limited'@'localhost';
GRANT SELECT, UPDATE, TRIGGER ON nighthaven_test.accounts TO 'cleanup_limited'@'localhost';
GRANT SELECT, DELETE, TRIGGER ON nighthaven_test.account_credentials TO 'cleanup_limited'@'localhost';
GRANT SELECT ON nighthaven_test.characters TO 'cleanup_limited'@'localhost';
GRANT SELECT ON nighthaven_accounts.* TO 'cleanup_limited'@'localhost';
"@
    $limited = Run-WorldAccountCleanup 'nighthaven_test' $confirmation -ClientOptions $limitedOptions
    Assert-CleanupCheck 'A failed account delete rolls back the preceding credential delete' (
        $limited.Code -ne 0 -and
        $limited.Errors -match "(?m)ERROR 1142 .*DELETE command denied.*table 'accounts'" -and
        (Write-CleanupSql $counts) -eq $originalCounts
    )

    $result = Run-WorldAccountCleanup 'nighthaven_test' $confirmation
    if ($result.Code -ne 0) {
        $code = [regex]::Match($result.Errors, 'ERROR\s+([0-9]+)').Groups[1].Value
        throw "Authorized cleanup failed (MySQL error $code)."
    }
    Assert-CleanupCheck 'Authorized cleanup clears only local accounts and credentials' (
        (Write-CleanupSql $counts) -eq '0:0:2:1:2:1' -and
        (Write-CleanupSql $characterOwners) -ceq $originalCharacterOwners
    )
    Stop-CleanupServer
    $testFailed = $false
}
finally {
    foreach ($child in $children) {
        try {
            if (!$child.HasExited) {
                $child.Kill($true)
                $null = $child.WaitForExit(5000)
            }
        }
        catch [InvalidOperationException] {
            if (!$child.HasExited) { throw }
        }
        finally { $child.Dispose() }
    }
    $resolved = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $tempBase -and
        (Split-Path -Leaf $resolved) -match '^nighthaven-account-cleanup-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $resolved -PathType Container)) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        do {
            try {
                Remove-Item -LiteralPath $resolved -Recurse -Force
                break
            }
            catch {
                if ($clock.Elapsed.TotalSeconds -ge 10) {
                    if (!$testFailed) { throw }
                    Write-Warning "Disposable MySQL test files remain at '$resolved'."
                    break
                }
                Start-Sleep -Milliseconds 250
            }
        } while (Test-Path -LiteralPath $resolved)
    }
}

Write-Host "$($passed.Count) world account cleanup checks passed."
