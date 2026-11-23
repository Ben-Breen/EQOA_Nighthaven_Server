# Requires PowerShell 7 and MySQL 8.4. The readiness suite also requires a Release build.
param(
    [string]$Dotnet = 'dotnet',
    [string]$MySqlBin = 'C:/WAMP/bin/mysql/mysql8.4.7/bin',
    [switch]$RecoveryOnly
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cli = Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll'
$productionSchema = Join-Path $repo 'deployment/mysql/create_nighthaven_prod.sql'
$serverBinary = Join-Path $MySqlBin 'mysqld'
$clientBinary = Join-Path $MySqlBin 'mysql'
$adminBinary = Join-Path $MySqlBin 'mysqladmin'
if ($IsWindows) { $serverBinary += '.exe'; $clientBinary += '.exe'; $adminBinary += '.exe' }
$requiredFiles = @($serverBinary, $clientBinary, $adminBinary, $productionSchema)
if (!$RecoveryOnly) { $requiredFiles += $cli }
foreach ($required in $requiredFiles) {
    if (!(Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing test input: $required" }
}
$mysqlBase = Split-Path -Parent (Resolve-Path -LiteralPath $MySqlBin).Path
$tempBase = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$root = Join-Path $tempBase ('nighthaven-mysql-readiness-' + [Guid]::NewGuid().ToString('N'))
$dbTemp = Join-Path $root 'mysql-temp'
$worlds = Join-Path $root 'worlds'
$clientOptions = Join-Path $root 'client.cnf'
$initFile = Join-Path $root 'root-init.sql'
$loopback = [Net.IPAddress]::Loopback
$rootPassword = [Guid]::NewGuid().ToString('N')
$badPassword = [Guid]::NewGuid().ToString('N')
$ports = [Collections.Generic.HashSet[int]]::new()
$children = [Collections.Generic.List[object]]::new()
$checks = [Collections.Generic.List[string]]::new()
$handler = [Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$handler.AllowAutoRedirect = $false
$http = [Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(1)
$utf8 = [Text.UTF8Encoding]::new($false)

function Assert-Check([string]$Label, [bool]$Pass) {
    if (!$Pass) { throw "Failed check: $Label" }
    $checks.Add($Label)
    Write-Host "PASS $Label"
}

function Get-EphemeralPort([switch]$Udp) {
    $type = if ($Udp) { [Net.Sockets.SocketType]::Dgram } else { [Net.Sockets.SocketType]::Stream }
    $protocol = if ($Udp) { [Net.Sockets.ProtocolType]::Udp } else { [Net.Sockets.ProtocolType]::Tcp }
    do {
        $socket = [Net.Sockets.Socket]::new($loopback.AddressFamily, $type, $protocol)
        try {
            $socket.ExclusiveAddressUse = $true
            $socket.Bind([Net.IPEndPoint]::new($loopback, 0))
            $port = $socket.LocalEndPoint.Port
        }
        finally { $socket.Dispose() }
    } until ($ports.Add($port))
    return $port
}

function Start-TestProcess([string]$Binary, [string[]]$Arguments, [hashtable]$Variables = @{}) {
    $start = [Diagnostics.ProcessStartInfo]::new($Binary)
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardInputEncoding = $utf8
    foreach ($key in @($start.Environment.Keys)) {
        if ($key -like 'MYSQL_*' -or $key -like 'NH_MYSQL_READINESS_PASSWORD_*' -or
            $key -like 'NIGHTHAVEN_DIRECTORY_TOKEN_*' -or $key -eq 'NIGHTHAVEN_LOG_LEVEL') {
            $null = $start.Environment.Remove($key)
        }
    }
    foreach ($entry in $Variables.GetEnumerator()) { $start.Environment[$entry.Key] = $entry.Value }
    foreach ($arg in $Arguments) { $start.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($start)
    $child = @{
        Process = $process
        Output = $process.StandardOutput.ReadToEndAsync()
        Error = $process.StandardError.ReadToEndAsync()
    }
    $children.Add($child)
    return $child
}

function Wait-TestProcess($Child, [int]$TimeoutMs = 15000) {
    if (!$Child.Process.WaitForExit($TimeoutMs)) { throw 'Temporary child process timed out.' }
    return @{
        Code = $Child.Process.ExitCode
        Output = $Child.Output.GetAwaiter().GetResult()
        Error = $Child.Error.GetAwaiter().GetResult()
    }
}

function Invoke-MySql([string]$Sql, [string]$Execute, [string]$InitCommand, [switch]$ApplyProductionBootstrap) {
    $arguments = @("--defaults-file=$clientOptions", '--no-login-paths', '--batch', '--raw',
        '--skip-column-names', '--connect-timeout=1', '--skip-reconnect', '--default-character-set=utf8mb4')
    if ($ApplyProductionBootstrap) { $Execute = 'source nighthaven-prod.sql' }
    if ($InitCommand) { $arguments += "--init-command=$InitCommand" }
    if ($Execute) { $arguments += "--execute=$Execute" }
    $client = Start-TestProcess $clientBinary $arguments
    if ($Sql) { $client.Process.StandardInput.WriteLine($Sql) }
    $client.Process.StandardInput.Close()
    return (Wait-TestProcess $client)
}

function Assert-MySqlTarget($Server) {
    if ($Server.Process.HasExited) { throw 'Disposable MySQL process exited before target verification.' }
    $probe = Invoke-MySql 'SELECT @@port, @@datadir;'
    if ($probe.Code -ne 0) { return $false }
    $fields = $probe.Output.TrimEnd() -split '\t'
    if ($fields.Count -ne 2 -or $fields[0] -ne "$databasePort" -or
        [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($fields[1])) -ne $data) {
        throw 'Database target identity did not match the disposable instance.'
    }
    return $true
}

function Start-MySql([switch]$FirstBoot) {
    $arguments = @('--no-defaults', "--basedir=$mysqlBase", "--datadir=$data", "--tmpdir=$dbTemp",
        '--bind-address=127.0.0.1', "--port=$databasePort", '--mysqlx=OFF', '--require-secure-transport=ON',
        '--skip-log-bin', '--event-scheduler=OFF', "--pid-file=$(Join-Path $root 'mysqld.pid')")
    if ($IsWindows) { $arguments += '--console' }
    if ($FirstBoot) { $arguments += "--init-file=$initFile" }
    $mysqld = Start-TestProcess $serverBinary $arguments
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if (Assert-MySqlTarget $mysqld) { return $mysqld }
        Start-Sleep -Milliseconds 250
    } while ($deadline.Elapsed.TotalSeconds -lt 25)
    throw 'Disposable MySQL did not accept a verified TLS connection.'
}

function Start-NewMySql([string]$DataName) {
    $script:data = Join-Path $root $DataName
    $script:databasePort = Get-EphemeralPort
    $initArgs = @('--no-defaults', '--initialize-insecure', "--basedir=$mysqlBase", "--datadir=$data")
    if ($IsWindows) { $initArgs += '--console' }
    $init = Start-TestProcess $serverBinary $initArgs
    if ((Wait-TestProcess $init 45000).Code -ne 0) { throw 'Could not initialize disposable MySQL data directory.' }
    # No listener runs during initialization. The first loopback startup sets a random root password.
    [IO.File]::WriteAllText($initFile, "ALTER USER 'root'@'localhost' IDENTIFIED BY '$rootPassword';", $utf8)
    [IO.File]::WriteAllLines($clientOptions, @('[client]', 'host=127.0.0.1', "port=$databasePort", 'protocol=TCP',
        'user=root', "password=$rootPassword", 'ssl-mode=REQUIRED'), $utf8)
    $newServer = Start-MySql -FirstBoot
    Remove-Item -LiteralPath $initFile
    return $newServer
}

function Stop-MySql($Server) {
    if (!(Assert-MySqlTarget $Server)) { throw 'Disposable MySQL did not authenticate for shutdown.' }
    $admin = Start-TestProcess $adminBinary @("--defaults-file=$clientOptions", '--no-login-paths', 'shutdown')
    $admin.Process.StandardInput.Close()
    if ((Wait-TestProcess $admin).Code -ne 0 -or !$Server.Process.WaitForExit(15000)) {
        throw 'Disposable MySQL did not shut down cleanly.'
    }
}

function Write-MySql([string]$Sql) {
    if (!(Assert-MySqlTarget $script:server)) { throw 'Disposable MySQL target unavailable before fixture write.' }
    $result = Invoke-MySql $Sql
    if ($result.Code -ne 0) {
        $errorNumber = [regex]::Match($result.Error, 'ERROR [0-9]+').Value
        throw "Disposable MySQL fixture SQL failed ($errorNumber)."
    }
    return $result.Output.Trim()
}

function New-WorldFixture([string]$Id) {
    $fixture = @{
        Id = $Id
        Database = "readiness_$Id"
        User = "$($Id)_probe"
        Password = [Guid]::NewGuid().ToString('N')
        PasswordEnvironment = 'NH_MYSQL_READINESS_PASSWORD_' + $Id.ToUpperInvariant()
        Token = [Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N')
        TokenEnvironment = 'NIGHTHAVEN_DIRECTORY_TOKEN_' + $Id.ToUpperInvariant()
        Config = Join-Path $worlds "$Id.yaml"
        HealthPort = Get-EphemeralPort
        UdpPort = Get-EphemeralPort -Udp
        LogFile = Join-Path $root "logs/$Id/host.ndjson"
    }
    [IO.File]::WriteAllText($fixture.Config, @"
world_id: $Id
profile: development
advertised_name: World $Id
listener: { address: 127.0.0.1, port: $($fixture.UdpPort) }
database:
  host: 127.0.0.1
  port: $databasePort
  name: $($fixture.Database)
  user: $($fixture.User)
  password_env: $($fixture.PasswordEnvironment)
logging:
  directory: logs/$Id
"@, $utf8)
    return $fixture
}

function Start-World($Fixture, [string]$Password, [int]$DirectoryPort = 0) {
    $variables = @{}
    if ($Password) { $variables[$Fixture.PasswordEnvironment] = $Password }
    $arguments = @($cli, '--config', $Fixture.Config, '--run-development',
        '--health-port', "$($Fixture.HealthPort)", '--require-mysql')
    if ($DirectoryPort) {
        $arguments += @('--directory-port', "$DirectoryPort")
        $variables[$Fixture.TokenEnvironment] = $Fixture.Token
    }
    return (Start-TestProcess $Dotnet $arguments $variables)
}

function Stop-WithInput($Child) {
    $Child.Process.StandardInput.WriteLine('stop')
    $Child.Process.StandardInput.Flush()
    if ((Wait-TestProcess $Child).Code -ne 0) { throw 'Nighthaven process did not stop cleanly.' }
}

function Get-HttpJson([int]$Port, [string]$Path) {
    try { $response = $http.GetAsync("http://127.0.0.1:$Port/$Path").GetAwaiter().GetResult() }
    catch {
        if ($_.Exception.InnerException -is [Net.Http.HttpRequestException] -or
            $_.Exception.InnerException -is [OperationCanceledException]) { return $null }
        throw
    }
    try {
        $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        return @{
            Code = [int]$response.StatusCode
            Body = if ($content) { $content | ConvertFrom-Json -NoEnumerate }
        }
    }
    finally { $response.Dispose() }
}

function Wait-MySqlStatus($Child, $Fixture, [string]$Status) {
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Child.Process.HasExited) { throw "World '$($Fixture.Id)' exited before reporting '$Status'." }
        $readiness = Get-HttpJson $Fixture.HealthPort 'health/ready'
        if ($readiness -and $readiness.Body.mysql_status -ceq $Status) {
            $expectedCode = if ($Status -ceq 'ready') { 200 } else { 503 }
            $expectedStatus = if ($Status -ceq 'ready') { 'ready' } else { 'not_ready' }
            if ($readiness.Code -ne $expectedCode -or $readiness.Body.status -cne $expectedStatus -or
                $readiness.Body.world_id -cne $Fixture.Id) {
                throw "World '$($Fixture.Id)' returned inconsistent readiness for '$Status'."
            }
            $live = Get-HttpJson $Fixture.HealthPort 'health/live'
            return ($null -ne $live -and $live.Code -eq 200 -and $live.Body.world_id -ceq $Fixture.Id)
        }
        Start-Sleep -Milliseconds 150
    } while ($deadline.Elapsed.TotalSeconds -lt 18)
    $reported = if ($readiness) { $readiness.Body.mysql_status } else { '(no HTTP response)' }
    throw "World '$($Fixture.Id)' waited for '$Status' but last reported '$reported'."
}

function Wait-DirectoryListing([string[]]$ExpectedIds = @()) {
    $expected = ($ExpectedIds | Sort-Object) -join ','
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($directory.Process.HasExited) { throw 'World directory exited while checking registered worlds.' }
        $response = Get-HttpJson $directoryPort 'internal/worlds'
        if ($response -and $response.Code -eq 200) {
            $actual = ($response.Body | ForEach-Object { $_.world_id } | Sort-Object) -join ','
            if ($actual -ceq $expected) { return $true }
        }
        Start-Sleep -Milliseconds 150
    } while ($deadline.Elapsed.TotalSeconds -lt 18)
    throw "Expected directory listing [$expected], observed [$actual]."
}

function Test-Refusal([string]$Path, [hashtable]$Arguments, [string]$ErrorPattern) {
    try { $null = & $Path @Arguments }
    catch {
        if ($_.Exception.Message -match $ErrorPattern) { return $true }
        throw
    }
    return $false
}

function Invoke-RecoveryChecks {
    $deployment = Join-Path $repo 'deployment/mysql'
    $backupScript = Join-Path $deployment 'Backup-NighthavenMySql.ps1'
    $restoreScript = Join-Path $deployment 'Restore-NighthavenMySql.ps1'
    $resetScript = Join-Path $deployment 'reset_nighthaven_test.sql'
    Copy-Item -LiteralPath $resetScript -Destination (Join-Path $root 'reset-nighthaven-test.sql')
    Copy-Item -LiteralPath $productionSchema -Destination (Join-Path $root 'nighthaven-prod.sql')
    if (!(Assert-MySqlTarget $script:server)) { throw 'Cannot verify disposable backup source.' }
    Assert-Check 'Production bootstrap is complete for the current schema' (
        (Invoke-MySql -ApplyProductionBootstrap).Code -eq 0
    )
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'tools/DatabaseLab/mysql/create_nighthaven_test.sql')))
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'tools/DatabaseLab/mysql/extend_lab_character_creation.sql')))
    $null = Write-MySql @'
INSERT INTO nighthaven_prod.characters (account_ref, display_name, name_key, race_key, class_key, origin_key)
VALUES (0x00FF07, CONVERT(0xC3896F77796E USING utf8mb4), 0x0061FF, 'elf', 'rogue', 'default');
CREATE VIEW nighthaven_prod.recovery_fixture_view AS SELECT character_id FROM nighthaven_prod.characters;
CREATE PROCEDURE nighthaven_prod.recovery_fixture_proc() SELECT 1;
CREATE TRIGGER nighthaven_prod.recovery_fixture_trigger AFTER INSERT ON nighthaven_prod.characters
FOR EACH ROW SET @recovery_fixture = NEW.character_id;
CREATE EVENT nighthaven_prod.recovery_fixture_event ON SCHEDULE AT CURRENT_TIMESTAMP + INTERVAL 1 DAY
DISABLE DO SET @recovery_event = 1;
INSERT INTO nighthaven_test.accounts (username, enabled) VALUES ('recovery_fixture', TRUE);
SET @fixture_account = LAST_INSERT_ID();
INSERT INTO nighthaven_test.account_credentials (account_id, password_hash) VALUES (@fixture_account, 'synthetic-hash');
INSERT INTO nighthaven_test.characters (account_id, character_name, race_key, class_key, client_level, creation_input_json)
VALUES (@fixture_account, 'Recovery Character', 'elf', 'rogue', 1, JSON_OBJECT('mode', 'recovery-fixture'));
'@

    $backupRoot = Join-Path $root 'snapshots'
    $null = New-Item -ItemType Directory -Path $backupRoot
    $sourceUuid = Write-MySql 'SELECT @@server_uuid;'
    $connection = @{
        MySqlBin = $MySqlBin
        ClientDefaultsFile = $clientOptions
        ServerHost = '127.0.0.1'
        ServerPort = $databasePort
        ExpectedServerUuid = $sourceUuid
    }
    $snapshots = @{}
    foreach ($schema in @('nighthaven_prod', 'nighthaven_test')) {
        $snapshot = & $backupScript @connection -Schema $schema -BackupDirectory $backupRoot
        $metadata = Get-Content -LiteralPath (Join-Path $snapshot 'snapshot.json') -Raw | ConvertFrom-Json
        $hash = (Get-FileHash -LiteralPath (Join-Path $snapshot 'world.sql') -Algorithm SHA256).Hash
        Assert-Check "$schema snapshot matches its checksum and source identity" (
            $metadata.schema -ceq $schema -and $metadata.sourceServerUuid -eq $sourceUuid -and $metadata.sha256 -eq $hash
        )
        $snapshots[$schema] = [string]$snapshot
    }

    $restoreArguments = $connection.Clone()
    $restoreArguments.SnapshotDirectory = $snapshots.nighthaven_test
    Assert-Check 'Restore refuses to overwrite an existing schema' (
        Test-Refusal $restoreScript $restoreArguments 'exist'
    )
    $restoreArguments.ExpectedServerUuid = [Guid]::NewGuid().ToString()
    Assert-Check 'Restore rejects an unexpected MySQL server UUID' (
        Test-Refusal $restoreScript $restoreArguments 'uuid|identity'
    )

    Stop-MySql $script:server
    $script:server = Start-NewMySql 'restore-data'
    $restoreUuid = Write-MySql 'SELECT @@server_uuid;'
    Assert-Check 'The restore drill uses a separate freshly initialized server' ($restoreUuid -ne $sourceUuid)
    $connection.ServerPort = $databasePort
    $connection.ExpectedServerUuid = $restoreUuid
    $damaged = Join-Path $root 'invalid-snapshot'
    Copy-Item -LiteralPath $snapshots.nighthaven_test -Destination $damaged -Recurse
    Add-Content -LiteralPath (Join-Path $damaged 'world.sql') -Value '-- modified fixture'
    $restoreArguments = $connection.Clone()
    $restoreArguments.SnapshotDirectory = $damaged
    Assert-Check 'Restore rejects a modified snapshot before creating a schema' (
        (Test-Refusal $restoreScript $restoreArguments 'hash|integrity|checksum|size|length') -and
        (Write-MySql "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = 'nighthaven_test';") -eq '0'
    )
    foreach ($schema in @('nighthaven_prod', 'nighthaven_test')) {
        $null = & $restoreScript @connection -SnapshotDirectory $snapshots[$schema]
    }
    Assert-Check 'Restored production metadata, character data, UTF-8, and binary identity match' (
        (Write-MySql @'
SELECT CONCAT(world_id, ':', schema_version) FROM nighthaven_prod.world_metadata;
SELECT CONCAT_WS(':', HEX(account_ref), HEX(display_name), HEX(name_key)) FROM nighthaven_prod.characters;
'@) -match '^nighthaven:1\r?\n00FF07:C3896F77796E:0061FF$'
    )
    Assert-Check 'The restore preserves views, routines, triggers, and events' (
        (Write-MySql @'
SELECT COUNT(*) FROM nighthaven_prod.recovery_fixture_view;
CALL nighthaven_prod.recovery_fixture_proc();
SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = 'nighthaven_prod';
SELECT COUNT(*) FROM information_schema.EVENTS WHERE EVENT_SCHEMA = 'nighthaven_prod';
'@) -match '^1\r?\n1\r?\n1\r?\n1$'
    )
    $rowCount = @'
SELECT CONCAT_WS(':', (SELECT COUNT(*) FROM nighthaven_test.accounts),
 (SELECT COUNT(*) FROM nighthaven_test.account_credentials), (SELECT COUNT(*) FROM nighthaven_test.characters),
 (SELECT COUNT(*) FROM nighthaven_prod.characters));
'@
    Assert-Check 'Restored test relationships and production rows match the snapshots' (
        (Write-MySql $rowCount) -eq '1:1:1:1' -and
        (Write-MySql @'
SELECT CONCAT_WS(':', a.username, cr.password_hash, ch.character_name, ch.client_level,
    JSON_UNQUOTE(JSON_EXTRACT(ch.creation_input_json, '$.mode')))
FROM nighthaven_test.accounts a JOIN nighthaven_test.account_credentials cr USING (account_id)
JOIN nighthaven_test.characters ch USING (account_id);
'@) -ceq 'recovery_fixture:synthetic-hash:Recovery Character:1:recovery-fixture'
    )
    $sourceLine = 'source reset-nighthaven-test.sql'
    $reset = "SET @expected_server_uuid = '$restoreUuid', @reset_nighthaven_test = 'ERASE_nighthaven_test'"
    if (!(Assert-MySqlTarget $script:server)) { throw 'Cannot verify disposable reset target.' }
    Assert-Check 'Reset requires explicit confirmation and preserves records without it' (
        (Invoke-MySql -Execute $sourceLine -InitCommand "SET @expected_server_uuid = '$restoreUuid'").Code -ne 0 -and
        (Write-MySql $rowCount) -eq '1:1:1:1'
    )
    Assert-Check 'Reset rejects a different server UUID' (
        (Invoke-MySql -Execute $sourceLine -InitCommand ($reset.Replace($restoreUuid, $sourceUuid))).Code -ne 0 -and
        (Write-MySql $rowCount) -eq '1:1:1:1'
    )
    $null = Write-MySql 'CREATE TABLE nighthaven_prod.recovery_fk (account_id BIGINT UNSIGNED, FOREIGN KEY (account_id) REFERENCES nighthaven_test.accounts(account_id));'
    Assert-Check 'Reset rejects inbound dependencies from another schema' (
        (Invoke-MySql -Execute $sourceLine -InitCommand $reset).Code -ne 0 -and (Write-MySql $rowCount) -eq '1:1:1:1'
    )
    $null = Write-MySql 'DROP TABLE nighthaven_prod.recovery_fk;'
    $null = Write-MySql 'CREATE TABLE nighthaven_test.recovery_unexpected (id INT PRIMARY KEY);'
    Assert-Check 'Reset refuses schema drift before deleting test records' (
        (Invoke-MySql -Execute $sourceLine -InitCommand $reset).Code -ne 0 -and (Write-MySql $rowCount) -eq '1:1:1:1'
    )
    $null = Write-MySql 'DROP TABLE nighthaven_test.recovery_unexpected;'
    $null = Write-MySql "CREATE USER 'restore_probe'@'localhost' IDENTIFIED BY '$badPassword' REQUIRE SSL;
GRANT SELECT ON nighthaven_test.characters TO 'restore_probe'@'localhost';"
    $grantSql = "SHOW GRANTS FOR 'restore_probe'@'localhost';"
    $grants = Write-MySql $grantSql
    $counterSql = @'
SET SESSION information_schema_stats_expiry = 0;
SELECT GROUP_CONCAT(AUTO_INCREMENT ORDER BY TABLE_NAME) FROM information_schema.TABLES
WHERE TABLE_SCHEMA = 'nighthaven_test' AND TABLE_NAME IN ('accounts', 'characters');
'@
    $counters = Write-MySql $counterSql
    $result = Invoke-MySql -Execute $sourceLine -InitCommand $reset
    Assert-Check 'Approved test reset empties its three tables and preserves production data, grants, and counters' (
        $result.Code -eq 0 -and (Write-MySql $rowCount) -eq '0:0:0:1' -and
        $counters -eq '2,2' -and (Write-MySql $counterSql) -eq $counters -and
        (Write-MySql $grantSql) -ceq $grants
    )
    Stop-MySql $script:server
}

$testFailed = $false
try {
    $null = New-Item -ItemType Directory -Path $worlds, $dbTemp
    Copy-Item -LiteralPath (Join-Path $repo 'config/defaults.yaml') -Destination $root
    Copy-Item -LiteralPath (Join-Path $repo 'config/profiles') -Destination $root -Recurse
    $server = Start-NewMySql 'data'
    if ($RecoveryOnly) {
        Invoke-RecoveryChecks
        Write-Host "$($checks.Count) MySQL recovery checks passed."
        return
    }

    $alpha = New-WorldFixture 'alpha'
    $beta = New-WorldFixture 'beta'
    $absent = New-WorldFixture 'absent'
    foreach ($fixture in @($alpha, $beta, $absent)) {
        $database = $fixture.Database
        $user = $fixture.User
        $password = $fixture.Password
        if ($fixture.Id -eq $absent.Id) {
            $null = Write-MySql "CREATE USER '$user'@'localhost' IDENTIFIED BY '$password' REQUIRE SSL; GRANT SELECT ON $database.* TO '$user'@'localhost';"
        }
        else {
            $null = Write-MySql @"
CREATE DATABASE $database;
CREATE TABLE $database.world_metadata (
    singleton_id TINYINT UNSIGNED PRIMARY KEY,
    world_id VARCHAR(64) NOT NULL,
    schema_version INT UNSIGNED NOT NULL
);
INSERT INTO $database.world_metadata VALUES (1, '$($fixture.Id)', 1);
CREATE USER '$user'@'localhost' IDENTIFIED BY '$password' REQUIRE SSL;
GRANT SELECT ON $database.world_metadata TO '$user'@'localhost';
"@
        }
    }

    $leastPrivilege = $true
    foreach ($fixture in @($alpha, $beta)) {
        $grants = (Write-MySql "SHOW GRANTS FOR '$($fixture.User)'@'localhost';") -split '\r?\n'
        $tableGrant = 'GRANT SELECT ON `{0}`.`world_metadata` TO ' -f $fixture.Database
        if ($grants.Count -ne 2 -or !$grants[0].StartsWith('GRANT USAGE ON *.* TO ') -or
            !$grants[1].StartsWith($tableGrant)) { $leastPrivilege = $false }
    }
    Assert-Check 'Runtime credentials can read only their own readiness table' $leastPrivilege

    $noSecret = Start-World $alpha
    Assert-Check 'Missing password keeps the host live but non-ready' (Wait-MySqlStatus $noSecret $alpha 'missing_credentials')
    Stop-WithInput $noSecret
    $badSecret = Start-World $alpha $badPassword
    Assert-Check 'Rejected password keeps the host live but non-ready' (Wait-MySqlStatus $badSecret $alpha 'authentication_failed')
    Stop-WithInput $badSecret
    $missingDb = Start-World $absent $absent.Password
    Assert-Check 'Missing database keeps the host live but non-ready' (Wait-MySqlStatus $missingDb $absent 'database_unavailable')
    Stop-WithInput $missingDb
    Remove-Item -LiteralPath $absent.Config

    $directoryPort = Get-EphemeralPort
    $directoryVariables = @{}
    $directoryVariables[$alpha.TokenEnvironment] = $alpha.Token
    $directoryVariables[$beta.TokenEnvironment] = $beta.Token
    $directory = Start-TestProcess $Dotnet @($cli, '--run-directory', $worlds, '--directory-port', "$directoryPort") $directoryVariables
    Assert-Check 'Fresh directory lists no worlds' (Wait-DirectoryListing)

    $first = Start-World $alpha $alpha.Password $directoryPort
    $second = Start-World $beta $beta.Password $directoryPort
    Assert-Check 'Two world hosts are ready with separate schema-level credentials' (
        (Wait-MySqlStatus $first $alpha 'ready') -and (Wait-MySqlStatus $second $beta 'ready')
    )
    Assert-Check 'Ready worlds register separately in the directory' (Wait-DirectoryListing @('alpha', 'beta'))
    $lookup = Get-HttpJson $directoryPort 'internal/worlds/alpha'
    Assert-Check 'Directory lookup selects the expected world endpoint' (
        $lookup.Code -eq 200 -and $lookup.Body.world_id -ceq 'alpha' -and
        $lookup.Body.listener.address -ceq '127.0.0.1' -and $lookup.Body.listener.port -eq $alpha.UdpPort
    )
    $null = Write-MySql "UPDATE $($alpha.Database).world_metadata SET schema_version = 2 WHERE singleton_id = 1;"
    Assert-Check 'Schema version mismatch affects only the incorrect database' (
        (Wait-MySqlStatus $first $alpha 'schema_mismatch') -and (Wait-MySqlStatus $second $beta 'ready')
    )
    Assert-Check 'Directory withdraws the non-ready world while the sibling remains' (Wait-DirectoryListing @('beta'))
    $null = Write-MySql "UPDATE $($alpha.Database).world_metadata SET schema_version = 1, world_id = 'beta' WHERE singleton_id = 1;"
    Assert-Check 'Wrong world identity keeps the affected host non-ready' (
        (Wait-MySqlStatus $first $alpha 'identity_mismatch') -and (Wait-MySqlStatus $second $beta 'ready')
    )
    $null = Write-MySql "UPDATE $($alpha.Database).world_metadata SET world_id = 'alpha' WHERE singleton_id = 1;"
    Assert-Check 'Fixing world identity restores readiness and directory registration' (
        (Wait-MySqlStatus $first $alpha 'ready') -and (Wait-DirectoryListing @('alpha', 'beta'))
    )
    Copy-Item -LiteralPath $productionSchema -Destination (Join-Path $root 'nighthaven-prod.sql')
    if (!(Assert-MySqlTarget $server)) { throw 'Disposable MySQL target unavailable before bootstrap.' }
    Assert-Check 'Documented source command applies the production bootstrap' (
        (Invoke-MySql -ApplyProductionBootstrap).Code -eq 0
    )
    $productionIdentity = Write-MySql 'SELECT CONCAT(world_id, CHAR(58), schema_version) FROM nighthaven_prod.world_metadata WHERE singleton_id = 1;'
    $productionTables = (Write-MySql 'SHOW TABLES FROM nighthaven_prod;') -split '\r?\n'
    Assert-Check 'Production bootstrap establishes the expected identity and tables in disposable MySQL' (
        $productionIdentity -ceq 'nighthaven:1' -and ($productionTables -join ',') -ceq 'characters,world_metadata'
    )
    if (!(Assert-MySqlTarget $server)) { throw 'Disposable MySQL target unavailable before bootstrap retry.' }
    $retry = Invoke-MySql -ApplyProductionBootstrap
    Assert-Check 'Production bootstrap fails closed on schema reuse and preserves the version row' (
        $retry.Code -ne 0 -and $retry.Error.Contains('ERROR 1007') -and
        (Write-MySql "SELECT CONCAT(COUNT(*), ':', MAX(world_id), ':', MAX(schema_version)) FROM nighthaven_prod.world_metadata;") -ceq '1:nighthaven:1'
    )

    Stop-MySql $server
    Assert-Check 'MySQL shutdown withdraws readiness without killing either world' (
        (Wait-MySqlStatus $first $alpha 'database_unavailable') -and (Wait-MySqlStatus $second $beta 'database_unavailable')
    )
    Assert-Check 'Directory becomes empty during a shared MySQL outage' (Wait-DirectoryListing)
    $server = Start-MySql
    Assert-Check 'Both worlds regain readiness and registration after MySQL restarts' (
        (Wait-MySqlStatus $first $alpha 'ready') -and (Wait-MySqlStatus $second $beta 'ready') -and
        (Wait-DirectoryListing @('alpha', 'beta'))
    )
    Stop-WithInput $first
    Assert-Check 'Graceful world shutdown removes only its directory entry' (Wait-DirectoryListing @('beta'))
    Stop-WithInput $second
    $directory.Process.Kill($true)
    $null = Wait-TestProcess $directory
    Stop-MySql $server

    $worldLogs = Get-Content -LiteralPath @($alpha.LogFile, $beta.LogFile, $absent.LogFile) -Raw
    $diagnostics = @($noSecret, $badSecret, $missingDb, $first, $second, $directory) | ForEach-Object {
        $result = Wait-TestProcess $_
        $result.Output + $result.Error
    }
    $combined = ($worldLogs + $diagnostics) -join ' '
    $redacted = $true
    foreach ($secret in @($rootPassword, $badPassword, $alpha.Password, $beta.Password, $absent.Password,
        'NH_MYSQL_READINESS_PASSWORD_', 'NIGHTHAVEN_DIRECTORY_TOKEN_', $alpha.Token, $beta.Token,
        $alpha.User, $beta.User, $absent.User, $alpha.Database, $beta.Database, $absent.Database)) {
        if ($combined.Contains($secret)) { $redacted = $false }
    }
    Assert-Check 'World and directory diagnostics redact credentials and database details' $redacted
}
catch {
    $testFailed = $true
    throw
}
finally {
    foreach ($child in $children) {
        try {
            if (!$child.Process.HasExited) {
                $child.Process.Kill($true)
                $null = $child.Process.WaitForExit(5000)
            }
        }
        catch [InvalidOperationException] {
            if (!$child.Process.HasExited) { throw }
        }
        finally { $child.Process.Dispose() }
    }
    $http.Dispose()
    $resolved = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $tempBase -and
        (Split-Path -Leaf $resolved) -match '^nighthaven-mysql-readiness-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $resolved -PathType Container)) {
        $cleanup = [Diagnostics.Stopwatch]::StartNew()
        do {
            try {
                if (Test-Path -LiteralPath $resolved -PathType Container) {
                    Remove-Item -LiteralPath $resolved -Recurse -Force
                }
                break
            }
            catch {
                if ($cleanup.Elapsed.TotalSeconds -ge 10) {
                    if (!$testFailed) { throw }
                    Write-Warning "Could not remove the disposable MySQL test directory at '$resolved'."
                    break
                }
                Start-Sleep -Milliseconds 250
            }
        } while ($true)
    }
}

Write-Host "$($checks.Count) MySQL and directory integration checks passed."
