# Requires PowerShell 7 and MySQL 8.4. The readiness suite also requires a Release build.
param(
    [string]$Dotnet = 'dotnet',
    [string]$MySqlBin = 'C:/WAMP/bin/mysql/mysql8.4.7/bin',
    [switch]$RecoveryOnly,
    [switch]$ManagedServices,
    [switch]$NativeDiscovery,
    [switch]$NodOperator,
    [string]$Python = 'python',
    [string]$WorldDll,
    [string]$DiscoveryProbeDll,
    [switch]$GmAuthorityRestart,
    [switch]$OutageOnly,
    [switch]$BackupRestoreOnly,
    [switch]$DisconnectRecoveryOnly
)

$ErrorActionPreference = 'Stop'
$rrtsModes = @($OutageOnly, $BackupRestoreOnly, $DisconnectRecoveryOnly).Where({ $_ })
if ($rrtsModes.Count -gt 1 -or ($rrtsModes.Count -ne 0 -and
    ($RecoveryOnly -or $ManagedServices -or $NativeDiscovery -or $NodOperator -or $GmAuthorityRestart))) {
    throw 'Run each RRTS MySQL scenario separately from other fixture modes.'
}
if ($GmAuthorityRestart -and ($RecoveryOnly -or $ManagedServices -or $NativeDiscovery -or $NodOperator)) {
    throw 'Run the focused GM authority restart fixture separately from other MySQL fixture modes.'
}
if ($NativeDiscovery -and $RecoveryOnly) { throw 'Native discovery needs the readiness and managed services fixture.' }
if ($NativeDiscovery -or $DisconnectRecoveryOnly) {
    . (Join-Path $PSScriptRoot 'Test-MySqlDiscovery.ps1')
}
$repo = Split-Path -Parent $PSScriptRoot
$cli = if ($WorldDll) { (Resolve-Path -LiteralPath $WorldDll).Path }
    else { Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll' }
$productionSchema = Join-Path $repo 'deployment/mysql/create_nighthaven_prod.sql'
$testingSchema = Join-Path $repo 'tools/DatabaseLab/mysql/create_nighthaven_test.sql'
$testingMetadata = Join-Path $repo 'deployment/mysql/add_grease_monkey_world_metadata.sql'
$binarySuffix = if ($IsWindows) { '.exe' } else { '' }
$serverBinary = Join-Path $MySqlBin "mysqld$binarySuffix"
$clientBinary = Join-Path $MySqlBin "mysql$binarySuffix"
$adminBinary = Join-Path $MySqlBin "mysqladmin$binarySuffix"
$requiredFiles = @($serverBinary, $clientBinary, $adminBinary, $testingSchema, $testingMetadata)
if (!$GmAuthorityRestart -and !$DisconnectRecoveryOnly) { $requiredFiles += $productionSchema }
if ($RecoveryOnly -or $BackupRestoreOnly) {
    $requiredFiles += Join-Path $MySqlBin "mysqldump$binarySuffix"
}
else { $requiredFiles += $cli }
foreach ($required in $requiredFiles) {
    if (!(Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing test input: $required" }
}
if ($DisconnectRecoveryOnly) { $recoveryProbe = Get-DiscoveryProbe }
$mysqlBase = Split-Path -Parent (Resolve-Path -LiteralPath $MySqlBin).Path
$tempBase = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$root = Join-Path $tempBase ('nh-mysql-' + [Guid]::NewGuid().ToString('N'))
$worlds = Join-Path $root 'worlds'
$loopback = [Net.IPAddress]::Loopback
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
            $key -like 'NIGHTHAVEN_DIRECTORY_TOKEN_*' -or
            $key -in @('NIGHTHAVEN_LOG_LEVEL', 'NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN')) {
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

function Invoke-MySql([string]$Sql, [string]$Execute, [string]$InitCommand, [switch]$ApplyProductionBootstrap, $Target = $script:server) {
    $arguments = @("--defaults-file=$($Target.MySql.ClientOptions)", '--no-login-paths', '--batch', '--raw',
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
    if (!$Server.MySql -or !$children.Contains($Server)) { throw 'MySQL target must belong to this disposable fixture.' }
    if ($Server.Process.HasExited) { throw 'Disposable MySQL process exited before target verification.' }
    $instance = $Server.MySql
    $probe = Invoke-MySql 'SELECT @@port, @@datadir, @@server_uuid;' -Target $Server
    if ($probe.Code -ne 0) { return $false }
    $fields = $probe.Output.TrimEnd() -split '\t'
    $uuid = [guid]::Empty
    if ($fields.Count -ne 3 -or $fields[0] -ne "$($instance.Port)" -or
        [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($fields[1])) -ne $instance.Data -or
        ![guid]::TryParse($fields[2], [ref]$uuid) -or $uuid -eq [guid]::Empty -or
        ($instance.Uuid -and $instance.Uuid -ne $uuid)) {
        throw 'Database target identity did not match the disposable instance.'
    }
    $instance.Uuid = $uuid
    return $true
}

function Start-MySql($Instance, [switch]$FirstBoot) {
    $arguments = @('--no-defaults', "--basedir=$mysqlBase", "--datadir=$($Instance.Data)", "--tmpdir=$($Instance.Temp)",
        '--bind-address=127.0.0.1', "--port=$($Instance.Port)", '--mysqlx=OFF', '--require-secure-transport=ON',
        '--skip-log-bin', '--event-scheduler=OFF', "--pid-file=$($Instance.PidFile)")
    if ($IsWindows) { $arguments += '--console' }
    else { $arguments += "--socket=$($Instance.Socket)" }
    if ($FirstBoot) { $arguments += "--init-file=$($Instance.InitFile)" }
    $mysqld = Start-TestProcess $serverBinary $arguments
    $mysqld.MySql = $Instance
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if (Assert-MySqlTarget $mysqld) { return $mysqld }
        Start-Sleep -Milliseconds 250
    } while ($deadline.Elapsed.TotalSeconds -lt 25)
    throw 'Disposable MySQL did not accept a verified TLS connection.'
}

function Start-NewMySql([string]$DataName) {
    $instance = @{
        Data = Join-Path $root $DataName
        Temp = Join-Path $root "$DataName-tmp"
        ClientOptions = Join-Path $root "$DataName.cnf"
        InitFile = Join-Path $root "$DataName-init.sql"
        PidFile = Join-Path $root "$DataName.pid"
        Socket = Join-Path $root "$DataName.sock"
        Port = Get-EphemeralPort
        RootPassword = [Guid]::NewGuid().ToString('N')
        Uuid = $null
    }
    $null = New-Item -ItemType Directory -Path $instance.Temp
    $initArgs = @('--no-defaults', '--initialize-insecure', "--basedir=$mysqlBase", "--datadir=$($instance.Data)", "--tmpdir=$($instance.Temp)")
    if ($IsWindows) { $initArgs += '--console' }
    $init = Start-TestProcess $serverBinary $initArgs
    if ((Wait-TestProcess $init 45000).Code -ne 0) { throw 'Could not initialize disposable MySQL data directory.' }
    # No listener runs during initialization. The first loopback startup sets a random root password.
    [IO.File]::WriteAllText($instance.InitFile, "ALTER USER 'root'@'localhost' IDENTIFIED BY '$($instance.RootPassword)';", $utf8)
    [IO.File]::WriteAllLines($instance.ClientOptions, @('[client]', 'host=127.0.0.1', "port=$($instance.Port)", 'protocol=TCP',
        'user=root', "password=$($instance.RootPassword)", 'ssl-mode=REQUIRED'), $utf8)
    $newServer = Start-MySql $instance -FirstBoot
    Remove-Item -LiteralPath $instance.InitFile
    return $newServer
}

function Stop-MySql($Server) {
    if (!(Assert-MySqlTarget $Server)) { throw 'Disposable MySQL did not authenticate for shutdown.' }
    $admin = Start-TestProcess $adminBinary @("--defaults-file=$($Server.MySql.ClientOptions)", '--no-login-paths', 'shutdown')
    $admin.Process.StandardInput.Close()
    if ((Wait-TestProcess $admin).Code -ne 0 -or !$Server.Process.WaitForExit(15000)) {
        throw 'Disposable MySQL did not shut down cleanly.'
    }
}

function Write-MySql([string]$Sql, $Target = $script:server) {
    if (!(Assert-MySqlTarget $Target)) { throw 'Disposable MySQL target unavailable before fixture write.' }
    $result = Invoke-MySql $Sql -Target $Target
    if ($result.Code -ne 0) {
        $errorNumber = [regex]::Match($result.Error, 'ERROR [0-9]+').Value
        throw "Disposable MySQL fixture SQL failed ($errorNumber)."
    }
    return $result.Output.Trim()
}

function New-WorldFixture([string]$Id, [string]$Profile = 'development', [string]$Database = "readiness_$Id",
    $Target = $script:server, [string]$User = "${Id}_probe", [string]$AdvertisedName = "World $Id") {
    $fixture = @{
        Id = $Id
        Profile = $Profile
        Database = $Database
        DatabasePort = $Target.MySql.Port
        User = $User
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
profile: $Profile
advertised_name: $AdvertisedName
listener: { address: 127.0.0.1, port: $($fixture.UdpPort) }
database:
  host: 127.0.0.1
  port: $($fixture.DatabasePort)
  name: $($fixture.Database)
  user: $($fixture.User)
  password_env: $($fixture.PasswordEnvironment)
logging:
  directory: logs/$Id
"@, $utf8)
    return $fixture
}

function Grant-WorldReadiness($Fixture, $Target = $script:server) {
    $null = Write-MySql -Target $Target -Sql @"
CREATE USER '$($Fixture.User)'@'localhost' IDENTIFIED BY '$($Fixture.Password)' REQUIRE SSL;
GRANT SELECT ON $($Fixture.Database).world_metadata TO '$($Fixture.User)'@'localhost';
"@
}

function Start-World($Fixture, [string]$Password, [int]$DirectoryPort = 0, [string[]]$Options = @(), [hashtable]$ExtraEnvironment = @{}) {
    $variables = @{}
    if ($Password) { $variables[$Fixture.PasswordEnvironment] = $Password }
    $arguments = @($cli, '--config', $Fixture.Config, '--health-port', "$($Fixture.HealthPort)")
    if ($Fixture.Profile -ceq 'development') { $arguments += @('--run-development', '--require-mysql') }
    else { $arguments += '--run-world' }
    if ($DirectoryPort) {
        $arguments += @('--directory-port', "$DirectoryPort")
        $variables[$Fixture.TokenEnvironment] = $Fixture.Token
    }
    foreach ($entry in $ExtraEnvironment.GetEnumerator()) { $variables[$entry.Key] = $entry.Value }
    return (Start-TestProcess $Dotnet ($arguments + $Options) $variables)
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

function Wait-MySqlStatus($Child, $Fixture, [string]$Status, [scriptblock]$Observe) {
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Observe) { & $Observe }
        if ($Child.Process.HasExited) {
            $exited = Wait-TestProcess $Child
            throw "World '$($Fixture.Id)' exited $($exited.Code) before reporting '$Status': $($exited.Error.Trim())"
        }
        $readiness = Get-HttpJson $Fixture.HealthPort 'health/ready'
        if ($readiness -and $readiness.Body.mysql_status -ceq $Status) {
            $expectedCode = if ($Status -ceq 'ready') { 200 } else { 503 }
            $expectedStatus = if ($Status -ceq 'ready') { 'ready' } else { 'not_ready' }
            $scope = if ($Fixture.Profile -ceq 'development') { 'development_host' } else { 'world_host' }
            if ($readiness.Code -ne $expectedCode -or $readiness.Body.status -cne $expectedStatus -or
                $readiness.Body.world_id -cne $Fixture.Id -or $readiness.Body.scope -cne $scope) {
                throw "World '$($Fixture.Id)' returned inconsistent readiness for '$Status'."
            }
            $live = Get-HttpJson $Fixture.HealthPort 'health/live'
            return ($null -ne $live -and $live.Code -eq 200 -and $live.Body.world_id -ceq $Fixture.Id -and
                $live.Body.scope -ceq $scope)
        }
        Start-Sleep -Milliseconds 150
    } while ($deadline.Elapsed.TotalSeconds -lt 18)
    $reported = if ($readiness) { $readiness.Body.mysql_status } else { '(no HTTP response)' }
    throw "World '$($Fixture.Id)' waited for '$Status' but last reported '$reported'."
}

function Wait-DirectoryListing([string[]]$ExpectedIds = @(), $DirectoryProcess = $directory, [int]$Port = $directoryPort, [scriptblock]$Observe) {
    $expected = ($ExpectedIds | Sort-Object) -join ','
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Observe) { & $Observe }
        if ($DirectoryProcess.Process.HasExited) { throw 'World directory exited while checking registered worlds.' }
        $response = Get-HttpJson $Port 'internal/worlds'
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

function Invoke-RecoveryChecks([switch]$IncludeResetChecks) {
    $deployment = Join-Path $repo 'deployment/mysql'
    $backupScript = Join-Path $deployment 'Backup-NighthavenMySql.ps1'
    $restoreScript = Join-Path $deployment 'Restore-NighthavenMySql.ps1'
    Copy-Item -LiteralPath $productionSchema -Destination (Join-Path $root 'nighthaven-prod.sql')
    Copy-Item -LiteralPath $testingMetadata -Destination (Join-Path $root 'test-metadata.sql')
    if (!(Assert-MySqlTarget $script:server)) { throw 'Cannot verify disposable backup source.' }
    Assert-Check 'Production bootstrap is complete for the current schema' (
        (Invoke-MySql -ApplyProductionBootstrap).Code -eq 0
    )
    $null = Write-MySql ([IO.File]::ReadAllText($testingSchema))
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
    $source = $script:server.MySql
    $sourceUuid = $source.Uuid.ToString('D')
    Assert-Check 'Testing world metadata is installed before the recovery drill' (
        (Invoke-MySql -Execute 'source test-metadata.sql' -InitCommand "SET @expected_server_uuid = '$sourceUuid'").Code -eq 0
    )
    $connection = @{
        MySqlBin = $MySqlBin
        ClientDefaultsFile = $source.ClientOptions
        ServerHost = '127.0.0.1'
        ServerPort = $source.Port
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
    $restore = $script:server.MySql
    $restoreUuid = $restore.Uuid.ToString('D')
    Assert-Check 'The restore drill uses a separate freshly initialized server' ($restoreUuid -ne $sourceUuid)
    $connection.ClientDefaultsFile = $restore.ClientOptions
    $connection.ServerPort = $restore.Port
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
    if (!$IncludeResetChecks) {
        Stop-MySql $script:server
        Assert-Check 'The backup source and restore target no longer accept connections' (
            !(Test-ListeningPort $source.Port) -and !(Test-ListeningPort $restore.Port)
        )
        return
    }

    Copy-Item -LiteralPath (Join-Path $deployment 'reset_nighthaven_test.sql') -Destination (Join-Path $root 'reset-nighthaven-test.sql')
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
    Assert-Check 'Approved test reset preserves world metadata, production data, grants, and counters' (
        $result.Code -eq 0 -and (Write-MySql $rowCount) -eq '0:0:0:1' -and
        (Write-MySql "SELECT CONCAT(world_id, ':', schema_version) FROM nighthaven_test.world_metadata;") -ceq 'grease_monkey:1' -and
        $counters -eq '2,2' -and (Write-MySql $counterSql) -eq $counters -and
        (Write-MySql $grantSql) -ceq $grants
    )
    Stop-MySql $script:server
}

function Test-ListeningPort([int]$Port) {
    $socket = [Net.Sockets.TcpClient]::new()
    try {
        $socket.ConnectAsync('127.0.0.1', $Port).WaitAsync([TimeSpan]::FromSeconds(1)).GetAwaiter().GetResult()
        return $true
    }
    catch { return $false }
    finally { $socket.Dispose() }
}

function Test-DirectoryEndpoint([int]$Port, $Fixture) {
    $lookup = Get-HttpJson $Port "internal/worlds/$($Fixture.Id)"
    return ($lookup.Code -eq 200 -and $lookup.Body.world_id -ceq $Fixture.Id -and
        $lookup.Body.listener.address -ceq '127.0.0.1' -and $lookup.Body.listener.port -eq $Fixture.UdpPort)
}

function Test-UdpPortReleased([int]$Port) {
    $socket = [Net.Sockets.Socket]::new($loopback.AddressFamily, 'Dgram', 'Udp')
    try {
        $socket.ExclusiveAddressUse = $true
        $socket.Bind([Net.IPEndPoint]::new($loopback, $Port))
        return $true
    }
    catch [Net.Sockets.SocketException] { return $false }
    finally { $socket.Dispose() }
}

function Invoke-MySqlOutageChecks($TargetDatabase) {
    $controlDatabase = Start-NewMySql 'control'
    $targetIdentity = $TargetDatabase.MySql
    $targetUuid = $targetIdentity.Uuid
    Assert-Check 'Target and control use separate verified disposable MySQL instances' (
        (Assert-MySqlTarget $TargetDatabase) -and (Assert-MySqlTarget $controlDatabase) -and
        $targetIdentity.Port -ne $controlDatabase.MySql.Port -and $targetUuid -ne $controlDatabase.MySql.Uuid
    )

    $null = Write-MySql ([IO.File]::ReadAllText($testingSchema)) -Target $TargetDatabase
    $null = Write-MySql ("SET @expected_server_uuid = '$targetUuid';`n" + [IO.File]::ReadAllText($testingMetadata)) -Target $TargetDatabase
    $null = Write-MySql ([IO.File]::ReadAllText($productionSchema)) -Target $controlDatabase
    $targetWorld = New-WorldFixture 'grease_monkey' 'testing' 'nighthaven_test' -Target $TargetDatabase
    $controlWorld = New-WorldFixture 'nighthaven' 'production' 'nighthaven_prod' -Target $controlDatabase
    Grant-WorldReadiness $targetWorld -Target $TargetDatabase
    Grant-WorldReadiness $controlWorld -Target $controlDatabase

    $directoryPort = Get-EphemeralPort
    $directoryVariables = @{}
    $directoryVariables[$targetWorld.TokenEnvironment] = $targetWorld.Token
    $directoryVariables[$controlWorld.TokenEnvironment] = $controlWorld.Token
    $directory = Start-TestProcess $Dotnet @($cli, '--run-directory', $worlds,
        '--directory-port', "$directoryPort", '--release-worlds') $directoryVariables
    Assert-Check 'The disposable Release directory starts empty' (Wait-DirectoryListing)
    $targetHost = Start-World $targetWorld $targetWorld.Password $directoryPort
    $controlHost = Start-World $controlWorld $controlWorld.Password $directoryPort
    Assert-Check 'Both worlds reach readiness against their independent MySQL instances' (
        (Wait-MySqlStatus $targetHost $targetWorld 'ready') -and (Wait-MySqlStatus $controlHost $controlWorld 'ready')
    )
    Assert-Check 'Both worlds register their expected loopback endpoints' (
        (Wait-DirectoryListing @($targetWorld.Id, $controlWorld.Id)) -and
        (Test-DirectoryEndpoint $directoryPort $targetWorld) -and (Test-DirectoryEndpoint $directoryPort $controlWorld)
    )
    $observeControl = {
        $ready = Get-HttpJson $controlWorld.HealthPort 'health/ready'
        $live = Get-HttpJson $controlWorld.HealthPort 'health/live'
        if ($controlHost.Process.HasExited -or $live.Code -ne 200 -or $ready.Code -ne 200 -or
            $ready.Body.world_id -cne $controlWorld.Id -or $ready.Body.mysql_status -cne 'ready' -or
            !(Test-DirectoryEndpoint $directoryPort $controlWorld)) {
            throw 'The independent Nighthaven control lost liveness, readiness, or its directory endpoint.'
        }
    }

    # Remove the verified target dependency while both Release world processes keep running.
    Stop-MySql $TargetDatabase
    Assert-Check 'The target MySQL listener closes while control MySQL remains available' (
        !(Test-ListeningPort $targetIdentity.Port) -and (Assert-MySqlTarget $controlDatabase)
    )
    Assert-Check 'Grease-Monkey stays live and reports HTTP 503 database_unavailable' (
        Wait-MySqlStatus $targetHost $targetWorld 'database_unavailable' -Observe $observeControl
    )
    Assert-Check 'Directory withdraws Grease-Monkey and its lookup returns HTTP 404' (
        (Wait-DirectoryListing @($controlWorld.Id) -Observe $observeControl) -and
        (Get-HttpJson $directoryPort "internal/worlds/$($targetWorld.Id)").Code -eq 404
    )
    & $observeControl
    Assert-Check 'Nighthaven stays live, ready, and registered during the target outage checks' $true

    $restarted = Start-MySql $targetIdentity
    Assert-Check 'MySQL restarts on the original disposable target with the same UUID' (
        (Assert-MySqlTarget $restarted) -and $restarted.MySql.Uuid -eq $targetUuid
    )
    Assert-Check 'The original Grease-Monkey process regains readiness' (
        Wait-MySqlStatus $targetHost $targetWorld 'ready' -Observe $observeControl
    )
    Assert-Check 'Grease-Monkey re-registers at its original loopback endpoint' (
        (Wait-DirectoryListing @($targetWorld.Id, $controlWorld.Id) -Observe $observeControl) -and
        (Test-DirectoryEndpoint $directoryPort $targetWorld)
    )

    Stop-WithInput $targetHost
    Stop-WithInput $controlHost
    Assert-Check 'Graceful world shutdown leaves the directory empty' (Wait-DirectoryListing)
    $directory.Process.Kill($true)
    $null = Wait-TestProcess $directory
    Stop-MySql $restarted
    Stop-MySql $controlDatabase
    Assert-Check 'The world, directory, and MySQL listeners are released' (
        !(Test-ListeningPort $targetWorld.HealthPort) -and !(Test-ListeningPort $controlWorld.HealthPort) -and
        !(Test-ListeningPort $directoryPort) -and !(Test-ListeningPort $targetIdentity.Port) -and
        !(Test-ListeningPort $controlDatabase.MySql.Port) -and (Test-UdpPortReleased $targetWorld.UdpPort) -and
        (Test-UdpPortReleased $controlWorld.UdpPort)
    )
}

function Wait-StationDegraded($Child, $Fixture) {
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Child.Process.HasExited) { return $false }
        $response = Get-HttpJson $Fixture.HealthPort 'health/ready'
        if ($response.Code -eq 503 -and $response.Body.mysql_status -ceq 'ready' -and
            $response.Body.updater_status -ceq 'ready' -and $response.Body.authentication_status -ceq 'unavailable') {
            return $true
        }
        Start-Sleep -Milliseconds 100
    } while ($elapsed.Elapsed.TotalSeconds -lt 15)
    return $false
}

function Initialize-TlsFixture([string]$Name, [string]$Usage, [string]$Password) {
    $rsa = [Security.Cryptography.RSA]::Create(2048)
    try {
        $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new("CN=$Name", $rsa,
            [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $usageOids = [Security.Cryptography.OidCollection]::new()
        $null = $usageOids.Add([Security.Cryptography.Oid]::new($Usage))
        $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($usageOids, $false))
        $san = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
        $san.AddIpAddress([Net.IPAddress]::Loopback)
        $san.AddDnsName('localhost')
        $request.CertificateExtensions.Add($san.Build())
        $cert = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-5), [DateTimeOffset]::UtcNow.AddHours(1))
        try {
            [IO.File]::WriteAllText((Join-Path $root "$Name.pem"), $cert.ExportCertificatePem(), $utf8)
            if ($Password) {
                [IO.File]::WriteAllBytes((Join-Path $root "$Name.pfx"), $cert.Export('Pfx', $Password))
            }
            else {
                [IO.File]::WriteAllText((Join-Path $root "$Name.key"), $rsa.ExportPkcs8PrivateKeyPem(), $utf8)
            }
            return $cert.GetCertHashString([Security.Cryptography.HashAlgorithmName]::SHA256)
        }
        finally { $cert.Dispose() }
    }
    finally { $rsa.Dispose() }
}

function Initialize-GmOperatorFixture([switch]$WebAuthn) {
    Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/add_gm_provisioning.sql') -Destination (Join-Path $root 'gm.sql')
    if (!(Assert-MySqlTarget $server)) { throw 'Disposable MySQL target unavailable before GM migration.' }
    Assert-Check 'The shared GM provisioning migration supplies the authority view' ((Invoke-MySql -Execute 'source gm.sql').Code -eq 0)
    $null = Write-MySql @'
INSERT INTO nighthaven_accounts.accounts (account_id, username, enabled)
VALUES (0xA1, 'managed_gm_fixture', TRUE), (0xA2, 'other_world_gm_fixture', TRUE);
INSERT INTO nighthaven_accounts.account_credentials (account_id, password_hash)
SELECT account_id, '$argon2id$v=19$m=19456,t=2,p=1$AQIDBAUGBwgJCgsMDQ4PEA$AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA'
FROM nighthaven_accounts.accounts WHERE account_id IN (0xA1, 0xA2);
INSERT INTO nighthaven_accounts.gm_authorizations (account_id, world_id, status, authorization_version)
VALUES (0xA1, 'grease_monkey', 'active', 7), (0xA2, 'nighthaven', 'active', 8);
'@
    $gmReaderPassword = [Guid]::NewGuid().ToString('N')
    $serverUuid = Write-MySql 'SELECT @@GLOBAL.server_uuid;'
    $null = Write-MySql @"
CREATE USER 'nh_gm_status_fixture'@'127.0.0.1' IDENTIFIED BY '$gmReaderPassword' REQUIRE SSL;
GRANT SELECT ON nighthaven_accounts.active_gm_authorizations TO 'nh_gm_status_fixture'@'127.0.0.1';
"@
    $operatorPort = Get-EphemeralPort
    $certificatePassword = [Guid]::NewGuid().ToString('N')
    $null = Initialize-TlsFixture 'operator-server' '1.3.6.1.5.5.7.3.1' $certificatePassword
    $pin = Initialize-TlsFixture 'approved' '1.3.6.1.5.5.7.3.2'
    $wrongWorldPin = Initialize-TlsFixture 'other-world' '1.3.6.1.5.5.7.3.2'
    $unlinkedPin = Initialize-TlsFixture 'unlinked' '1.3.6.1.5.5.7.3.2'
    $null = Initialize-TlsFixture 'unlisted' '1.3.6.1.5.5.7.3.2'
    $operatorPath = Join-Path $root 'operator.yaml'
    [IO.File]::WriteAllText($operatorPath, @"
method: piv_mtls
port: $operatorPort
server_certificate: operator-server.pfx
password_env: NIGHTHAVEN_OPERATOR_PFX_PASSWORD
webauthn: $($WebAuthn.IsPresent.ToString().ToLowerInvariant())
developer_console: true
operators:
  - id: test_operator
    certificate_sha256: '$pin'
    account_ref: 'A1'
    developer: true
  - id: other_world_operator
    certificate_sha256: '$wrongWorldPin'
    account_ref: 'A2'
    developer: true
  - id: observer
    certificate_sha256: '$unlinkedPin'
gm_authority:
  port: $($script:server.MySql.Port)
  user: nh_gm_status_fixture
  server_uuid: '$serverUuid'
  password_env: NIGHTHAVEN_GM_STATUS_FIXTURE_PASSWORD
"@, $utf8)
    return @{
        Port = $operatorPort
        Config = $operatorPath
        ServerUuid = $serverUuid
        Environment = @{
            NIGHTHAVEN_OPERATOR_PFX_PASSWORD = $certificatePassword
            NIGHTHAVEN_GM_STATUS_FIXTURE_PASSWORD = $gmReaderPassword
        }
    }
}

function Invoke-GmAuthorityRestartChecks {
    $pythonPath = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
    $null = Write-MySql ([IO.File]::ReadAllText($testingSchema))
    $uuid = Write-MySql 'SELECT @@GLOBAL.server_uuid;'
    $null = Write-MySql ("SET @expected_server_uuid = '$uuid';`n" + [IO.File]::ReadAllText($testingMetadata))
    $fixture = New-WorldFixture 'grease_monkey' 'testing' 'nighthaven_test'
    Grant-WorldReadiness $fixture
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'deployment/mysql/create_nighthaven_accounts.sql')))
    $operator = Initialize-GmOperatorFixture
    $options = @('--operator-auth', $operator.Config, '--stop-on-stdin-close')
    $probe = Join-Path $PSScriptRoot 'Test-GmOperatorCommands.py'
    $world = Start-World $fixture $fixture.Password -Options $options -ExtraEnvironment $operator.Environment
    Assert-Check 'Disposable Grease-Monkey is ready before the interruption' (Wait-MySqlStatus $world $fixture 'ready')
    $before = Start-TestProcess $pythonPath @('-I', '-B', $probe, "$($operator.Port)", 'restart-before', "$($world.Process.Id)")
    $before.Process.StandardInput.Close()
    $baseline = Wait-TestProcess $before
    if ($baseline.Code -ne 0) { throw "Pre-restart GM check failed: $($baseline.Error)" }
    Assert-Check 'The approved Grease-Monkey GM is on duty before the interruption' $true

    # Stop only the Release process this fixture started, leaving its MySQL instance running.
    $world.Process.Kill()
    $stopped = Wait-TestProcess $world
    Assert-Check 'The owned world stops unexpectedly while disposable MySQL stays available' (
        $stopped.Code -ne 0 -and !(Test-ListeningPort $fixture.HealthPort) -and
        !(Test-ListeningPort $operator.Port) -and (Assert-MySqlTarget $server)
    )

    $restarted = Start-World $fixture $fixture.Password -Options $options -ExtraEnvironment $operator.Environment
    Assert-Check 'Grease-Monkey reaches readiness in a fresh process' (Wait-MySqlStatus $restarted $fixture 'ready')
    $after = Start-TestProcess $pythonPath @('-I', '-B', $probe, "$($operator.Port)", 'restart-after', "$($restarted.Process.Id)")
    # The original token stays in memory and crosses only the private pipe to the fixture.
    $after.Process.StandardInput.Write($baseline.Output)
    $after.Process.StandardInput.Close()
    $result = Wait-TestProcess $after
    if ($result.Code -ne 0) { throw "Post-restart GM check failed: $($result.Error)" }
    Assert-Check 'The same world-scoped role, version and capabilities survive the unexpected restart' $true
    Assert-Check 'The old duty token is rejected and the approved GM can enter fresh duty' $true
    Assert-Check 'Wrong-world and unlinked accounts remain unable to enter duty' $true
    Stop-WithInput $restarted

    # Trust an unrelated test certificate for the GM reader only. World readiness must stay independent.
    Add-Content -LiteralPath $operator.Config -Value "`n  ca: 'operator-server.pem'"
    $badTls = Start-World $fixture $fixture.Password -Options $options -ExtraEnvironment $operator.Environment
    Assert-Check 'A mismatched GM reader CA leaves ordinary world readiness intact' (Wait-MySqlStatus $badTls $fixture 'ready')
    $probeTls = Start-TestProcess $pythonPath @('-I', '-B', $probe, "$($operator.Port)", 'tls-failure')
    $probeTls.Process.StandardInput.Close()
    $result = Wait-TestProcess $probeTls
    if ($result.Code -ne 0) { throw "GM TLS diagnostic failed: $($result.Error)" }
    Assert-Check 'Both GM endpoints fail closed with a sanitized TLS diagnostic' $true
    Stop-WithInput $badTls
    Stop-MySql $server
}

function Invoke-ManagedStartupChecks($Fixture) {
    $pythonPath = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'deployment/mysql/create_nighthaven_accounts.sql')))
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'deployment/mysql/add_station_account_ids.sql')))
    $operator = Initialize-GmOperatorFixture -WebAuthn
    $operatorPort = $operator.Port
    $operatorPath = $operator.Config
    $serverUuid = $operator.ServerUuid
    $registerPassword = [Guid]::NewGuid().ToString('N')
    $readerPassword = [Guid]::NewGuid().ToString('N')
    $null = Write-MySql @"
CREATE USER 'nighthaven_accounts_register'@'127.0.0.1' IDENTIFIED BY '$registerPassword' REQUIRE SSL;
CREATE USER 'nighthaven_accounts_reader'@'127.0.0.1' IDENTIFIED BY '$readerPassword' REQUIRE SSL;
GRANT INSERT ON nighthaven_accounts.accounts TO 'nighthaven_accounts_register'@'127.0.0.1';
GRANT INSERT ON nighthaven_accounts.account_credentials TO 'nighthaven_accounts_register'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.accounts TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.account_credentials TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.station_account_ids TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT INSERT ON nighthaven_accounts.station_account_ids TO 'nighthaven_accounts_register'@'127.0.0.1';
"@
    $updaterPort = Get-EphemeralPort
    $stationPort = Get-EphemeralPort
    $updaterHealth = Get-EphemeralPort
    $stationHealth = Get-EphemeralPort
    $manifest = Join-Path $root 'patch.json'
    [IO.File]::WriteAllText((Join-Path $root 'news.txt'), 'Synthetic Nighthaven news', $utf8)
    [IO.File]::WriteAllText($manifest, '[{"path":"/patch/news","file":"news.txt","content_type":"text/plain"}]', $utf8)
    $planPath = Join-Path $root 'services.json'
    $runtimePath = (Get-Command $Dotnet -CommandType Application | Select-Object -First 1).Source
    @{
        updater = @{ executable = $runtimePath;
            arguments = @($cli, '--run-updater', $manifest, '--updater-port', "$updaterPort");
            health_port = $updaterHealth; environment = @() }
        authentication = @{ executable = $runtimePath; arguments = @($cli, '--run-station', "$stationPort"); health_port = $stationHealth;
            environment = @('NIGHTHAVEN_STATION_REGISTER_PASSWORD', 'NIGHTHAVEN_STATION_READER_PASSWORD',
                'NIGHTHAVEN_STATION_DB_PORT', 'NIGHTHAVEN_STATION_DB_UUID') }
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $planPath

    $options = @('--service-plan', $planPath, '--operator-auth', $operatorPath, '--stop-on-stdin-close')
    $variables = $operator.Environment.Clone()
    $variables.NIGHTHAVEN_STATION_REGISTER_PASSWORD = $registerPassword
    $variables.NIGHTHAVEN_STATION_READER_PASSWORD = [Guid]::NewGuid().ToString('N')
    $variables.NIGHTHAVEN_STATION_DB_PORT = "$($Fixture.DatabasePort)"
    $variables.NIGHTHAVEN_STATION_DB_UUID = $serverUuid
    $failedHost = Start-World $Fixture $Fixture.Password -Options $options -ExtraEnvironment $variables
    $failed = Wait-TestProcess $failedHost 25000
    if ($failed.Code -ne 1 -or !$failed.Error.Contains('authentication service exited before readiness')) {
        throw "Unexpected managed startup result (exit $($failed.Code)): $($failed.Error)"
    }
    Assert-Check 'Failed Station startup closes the updater and the world' (
        !(Test-ListeningPort $updaterPort) -and !(Test-ListeningPort $stationPort)
    )
    $startupEvents = @(Get-Content -LiteralPath $Fixture.LogFile | ConvertFrom-Json)
    Assert-Check 'A child startup failure records the service and a safe reason' (
        @($startupEvents | Where-Object { $_.subsystem -ceq 'authentication' -and $_.event -ceq 'startup_failed' -and
            $_.reason -ceq 'child_exited' }).Count -eq 1
    )
    $variables.NIGHTHAVEN_STATION_READER_PASSWORD = $readerPassword
    $hostProcess = Start-World $Fixture $Fixture.Password -Options $options -ExtraEnvironment $variables
    Assert-Check 'The Release world starts the native updater and Station host before readiness' (
        (Wait-MySqlStatus $hostProcess $Fixture 'ready') -and (Test-ListeningPort $stationPort) -and
        ($http.GetStringAsync("http://127.0.0.1:$updaterPort/patch/news").GetAwaiter().GetResult() -ceq 'Synthetic Nighthaven news')
    )
    $probe = Join-Path $root 'check-operator.py'
    [IO.File]::WriteAllText($probe, @'
from contextlib import closing
import http.client, json, ssl, sys

def get(name, path):
    tls = ssl.create_default_context(cafile='operator-server.pem')
    if name:
        tls.load_cert_chain(name + '.pem', name + '.key')
    with closing(http.client.HTTPSConnection('127.0.0.1', int(sys.argv[1]), context=tls, timeout=2)) as connection:
        connection.request('GET', path)
        response = connection.getresponse()
        body = response.read()
        return response.status, json.loads(body) if body else None

gm_path = '/internal/operator/gm/status'
catalog_path = '/internal/operator/developer/catalog'
developer_path = '/internal/operator/developer/status'
if len(sys.argv) > 2:
    assert get('approved', gm_path)[0] == int(sys.argv[2])
    status, data = get('approved', developer_path)
    assert status == 200 and data['gm']['status'] == ('denied' if sys.argv[2] == '403' else 'unavailable')
    raise SystemExit(0)

assert get('approved', '/internal/operator/status')[1]['operator_id'] == 'test_operator'
for name in ('unlisted', None):
    try:
        get(name, '/internal/operator/status')
    except OSError:
        pass
    else:
        raise AssertionError('Unexpected TLS access')

status, data = get('approved', '/internal/operator/diagnostics?limit=2')
assert status == 200 and data['schema_version'] == 1 and data['working_set_bytes'] > 0 and data['cpu_time_ms'] >= 0
previous, current = data['events']
assert previous['sequence'] < current['sequence'] and current['instance_id'] == data['instance_id']
assert all(event['sequence'] > current['sequence'] for event in get('approved', '/internal/operator/diagnostics?after=' + str(current['sequence']))[1]['events'])
assert get('approved', '/internal/operator/diagnostics?limit=257')[0] == 400

status, gm = get('approved', gm_path)
assert status == 200 and gm['authorization_version'] == 7 and 'gm.duty' in gm['capabilities']
assert gm['world_id'] == 'grease_monkey' and 'account_ref' not in gm
assert get('other-world', gm_path)[0] == 403
assert get('unlinked', gm_path)[0] == 403
status, catalog = get('approved', catalog_path)
assert status == 200 and catalog['schema_version'] == 1 and catalog['world_id'] == 'grease_monkey'
assert {'catalog', 'developer_status', 'world_status', 'diagnostics', 'gm_status', 'duty_status', 'duty_on', 'duty_off'} <= {
    item['id'] for item in catalog['operations']}
status, restricted = get('other-world', catalog_path)
assert status == 200 and not {'duty_on', 'duty_off'} & {item['id'] for item in restricted['operations']}
status, diagnostics = get('approved', developer_path)
assert status == 200 and diagnostics['operator']['id'] == 'test_operator'
assert diagnostics['operator']['account_ref'] == 'A1' and diagnostics['gm']['status'] == 'verified'
assert diagnostics['gm']['duty_eligible'] and diagnostics['instance_id'] and diagnostics['request_id']
'@, $utf8)
    $client = Start-TestProcess $pythonPath @('-B', $probe, "$operatorPort")
    $client.Process.StandardInput.Close()
    $result = Wait-TestProcess $client
    if ($result.Code -ne 0) { throw "Operator certificate fixture failed: $($result.Error)" }
    Assert-Check 'Operator TLS protects status, diagnostic events, and world-scoped GM authority' (
        (Get-HttpJson $Fixture.HealthPort 'internal/operator/status').Code -eq 404 -and
        (Get-HttpJson $Fixture.HealthPort 'internal/operator/diagnostics').Code -eq 404 -and
        (Get-HttpJson $Fixture.HealthPort 'internal/operator/gm/status').Code -eq 404 -and
        (Get-HttpJson $Fixture.HealthPort 'internal/operator/console').Code -eq 404 -and
        (Get-HttpJson $Fixture.HealthPort 'internal/operator/developer/catalog').Code -eq 404
    )
    if ($NodOperator) {
        $nod = Join-Path $repo 'tools/Nighthaven.Nod/bin/Release/net10.0/nighthaven-nod.dll'
        if (!(Test-Path -LiteralPath $nod)) { throw 'Build the NOD Release tool for -NodOperator.' }
        $dashboard = Join-Path $root 'operator-dashboard.json'
        @{ worlds = @(@{ world_id = 'grease_monkey'; health_port = $Fixture.HealthPort;
            event_log = $Fixture.LogFile; operator_port = $operatorPort }) } |
            ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $dashboard
        $nodPassword = [Guid]::NewGuid().ToString('N')
        $nodBundle = Join-Path $root 'terminal-operator.pfx'
        $certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::CreateFromPemFile(
            (Join-Path $root 'approved.pem'), (Join-Path $root 'approved.key'))
        try { [IO.File]::WriteAllBytes($nodBundle, $certificate.Export('Pfx', $nodPassword)) }
        finally { $certificate.Dispose() }
        $terminal = Start-TestProcess $Dotnet @($nod, '--config', $dashboard, '--operator', 'grease_monkey',
            '--client-pfx', $nodBundle, '--server-ca', (Join-Path $root 'operator-server.pem')) @{
            NIGHTHAVEN_NOD_PFX_PASSWORD = $nodPassword
        }
        foreach ($line in @('identity', 'describe diagnostics', 'preview diagnostics limit=1', 'call diagnostics limit=1',
            'gm on', 'no', 'gm on', 'yes', 'history', 'show 3', 'replay 3', 'replay 2', 'exit')) {
            $terminal.Process.StandardInput.WriteLine($line)
        }
        $terminal.Process.StandardInput.Close()
        $result = Wait-TestProcess $terminal 25000
        Assert-Check 'Native NOD uses pinned HTTPS for discovery, diagnostics, confirmation, and sanitized session history' (
            $result.Code -eq 0 -and $result.Output.Contains('test_operator') -and
            $result.Output.Contains('/internal/operator/diagnostics?limit=1') -and $result.Output.Contains('Cancelled.') -and
            $result.Output.Contains('passkey_required') -and $result.Output.Contains('Duty changes require a new command') -and
            !$result.Output.Contains($nodPassword)
        )
    }
    $passkeyProbe = Join-Path $repo 'tests/fixtures/operator_passkey.py'
    $auditPath = Join-Path (Split-Path -Parent $Fixture.LogFile) 'gm-command-audit.ndjson'
    $passkey = Start-TestProcess $pythonPath @('-B', $passkeyProbe, "$operatorPort", $auditPath)
    $passkey.Process.StandardInput.Close()
    $result = Wait-TestProcess $passkey 30000
    if ($result.Code -ne 0) { throw "Operator WebAuthn fixture failed: $($result.Error)" }
    Assert-Check 'WebAuthn enrolls and verifies a key, gates GM duty, and leaves a redacted audit trail' ($result.Code -eq 0)
    $commands = Join-Path $repo 'tests/Test-GmOperatorCommands.py'
    $null = Write-MySql "UPDATE nighthaven_accounts.gm_authorizations SET status='revoked' WHERE account_id=0xA1;"
    $revocation = Start-TestProcess $pythonPath @('-B', $probe, "$operatorPort", '403')
    $revocation.Process.StandardInput.Close()
    $revokedCommand = Start-TestProcess $pythonPath @('-B', $commands, "$operatorPort", 'revoked')
    $revokedCommand.Process.StandardInput.Close()
    Assert-Check 'An already trusted operator loses GM authority immediately after revocation' (
        (Wait-TestProcess $revocation).Code -eq 0 -and (Wait-TestProcess $revokedCommand).Code -eq 0
    )
    $null = Write-MySql "ALTER USER 'nh_gm_status_fixture'@'127.0.0.1' ACCOUNT LOCK;"
    $unavailable = Start-TestProcess $pythonPath @('-B', $probe, "$operatorPort", '503')
    $unavailable.Process.StandardInput.Close()
    $unavailableCommand = Start-TestProcess $pythonPath @('-B', $commands, "$operatorPort", 'unavailable')
    $unavailableCommand.Process.StandardInput.Close()
    Assert-Check 'Unavailable GM authority fails closed without blocking ordinary world readiness' (
        (Wait-TestProcess $unavailable).Code -eq 0 -and (Wait-TestProcess $unavailableCommand).Code -eq 0 -and
        (Get-HttpJson $Fixture.HealthPort 'health/ready').Code -eq 200
    )
    $stationProbe = Join-Path $root 'check-station.py'
    [IO.File]::WriteAllText($stationProbe, @'
import socket, struct, sys
from Crypto.Cipher import DES

key = bytes.fromhex('dfc2046b4983fd6b')
username = b'StationFixture'
password = b'DisposableTest12345'

def frame(opcode, size, offset, secret):
    payload = bytearray(size - 8)
    payload[offset:offset + len(username)] = username
    encrypted = DES.new(key, DES.MODE_CBC, iv=key).encrypt(secret.ljust(32, b'\0'))
    payload[offset + 32:offset + 64] = encrypted
    return struct.pack('>II', size, opcode) + payload

with socket.create_connection(('127.0.0.1', int(sys.argv[1])), timeout=5) as client, client.makefile('rb') as reader:
    hello = reader.read(40)
    assert struct.unpack_from('>II', hello) == (40, 4)
    client.sendall(frame(0x38, 476, 4, password))
    assert struct.unpack_from('>I', reader.read(276), 12)[0] == 1
    client.sendall(frame(0x24, 148, 8, password))
    response = reader.read(168)
    assert struct.unpack_from('>III', response) == (168, 0x25, 0)
    assert struct.unpack_from('>I', response, 80)[0] > 0
    client.sendall(frame(0x24, 148, 8, b'WrongPassword12345'))
    assert struct.unpack_from('>III', reader.read(168)) == (168, 0x25, 1)
'@, $utf8)
    $login = Start-TestProcess $pythonPath @('-B', $stationProbe, "$stationPort")
    $login.Process.StandardInput.Close()
    $result = Wait-TestProcess $login
    if ($result.Code -ne 0) { throw "Station protocol fixture failed: $($result.Error)" }
    Assert-Check 'Station registers and verifies a disposable account through native TCP' (
        (Write-MySql "SELECT COUNT(*) FROM nighthaven_accounts.accounts JOIN nighthaven_accounts.account_credentials USING (account_id) JOIN nighthaven_accounts.station_account_ids USING (account_id) WHERE username='StationFixture' AND enabled;") -eq '1'
    )
    $null = Write-MySql "ALTER USER 'nighthaven_accounts_reader'@'127.0.0.1' ACCOUNT LOCK;"
    Assert-Check 'Losing Station database access withdraws Release readiness while the updater stays ready' (
        Wait-StationDegraded $hostProcess $Fixture
    )
    $null = Write-MySql "ALTER USER 'nighthaven_accounts_reader'@'127.0.0.1' ACCOUNT UNLOCK;"
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($hostProcess.Process.HasExited) { throw 'Managed world exited while waiting for Station recovery.' }
        $recovered = Get-HttpJson $Fixture.HealthPort 'health/ready'
        if ($recovered.Code -eq 200) { break }
        Start-Sleep -Milliseconds 100
    } while ($elapsed.Elapsed.TotalSeconds -lt 15)
    Assert-Check 'The same Release process regains readiness after Station database access returns' (
        $recovered.Code -eq 200 -and $recovered.Body.authentication_status -ceq 'ready'
    )
    $hostProcess.Process.StandardInput.Close()
    Assert-Check 'A Release world owned by NOS shuts down cleanly when its input closes' ((Wait-TestProcess $hostProcess).Code -eq 0)
    Assert-Check 'Stopping the Release world closes both managed service endpoints' (
        !(Test-ListeningPort $updaterPort) -and !(Test-ListeningPort $stationPort)
    )
    $events = @(Get-Content -LiteralPath $Fixture.LogFile | ConvertFrom-Json)
    Assert-Check 'Versioned diagnostics describe each child without emitting a credential' (
        @($events | Where-Object { $_.schema_version -eq 1 -and $_.event -ceq 'ready' -and $_.subsystem -in @('updater', 'authentication') }).Count -eq 4 -and
        !(Get-Content -LiteralPath $Fixture.LogFile -Raw).Contains($readerPassword)
    )
    $restartedHost = Start-World $Fixture $Fixture.Password -Options $options -ExtraEnvironment $variables
    Assert-Check 'The managed Release world restarts against the same diagnostic directory' (
        Wait-MySqlStatus $restartedHost $Fixture 'ready'
    )
    $persisted = Start-TestProcess $pythonPath @('-B', $passkeyProbe, "$operatorPort", 'restart')
    $persisted.Process.StandardInput.Close()
    $result = Wait-TestProcess $persisted
    if ($result.Code -ne 0) { throw "Persisted WebAuthn fixture failed: $($result.Error)" }
    $restartedHost.Process.StandardInput.Close()
    Assert-Check 'The enrolled passkey verifies after a server restart' ((Wait-TestProcess $restartedHost).Code -eq 0)
    if ($NativeDiscovery) {
        Invoke-NativeDiscoveryChecks $Fixture $readerPassword $serverUuid $registerPassword $planPath `
            $operatorPath $operatorPort $variables.NIGHTHAVEN_OPERATOR_PFX_PASSWORD `
            $variables.NIGHTHAVEN_GM_STATUS_FIXTURE_PASSWORD $pythonPath
    }
}

$testFailed = $false
try {
    $null = New-Item -ItemType Directory -Path $worlds
    Copy-Item -LiteralPath (Join-Path $repo 'config/defaults.yaml') -Destination $root
    Copy-Item -LiteralPath (Join-Path $repo 'config/profiles') -Destination $root -Recurse
    $server = Start-NewMySql 'data'
    if ($OutageOnly) {
        Invoke-MySqlOutageChecks $server
        return
    }
    if ($DisconnectRecoveryOnly) {
        Invoke-DisconnectRecoveryChecks $recoveryProbe
        return
    }
    if ($GmAuthorityRestart) {
        Invoke-GmAuthorityRestartChecks
        Write-Host "$($checks.Count) GM authority restart checks passed."
        return
    }
    if ($RecoveryOnly -or $BackupRestoreOnly) {
        Invoke-RecoveryChecks -IncludeResetChecks:$RecoveryOnly
        if ($RecoveryOnly) { Write-Host "$($checks.Count) MySQL recovery checks passed." }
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
    Assert-Check 'Directory lookup selects the expected world endpoint' (Test-DirectoryEndpoint $directoryPort $alpha)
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

    $null = Write-MySql ([IO.File]::ReadAllText($testingSchema))
    $null = Write-MySql "INSERT INTO nighthaven_test.accounts (username) VALUES ('existing_fixture');"
    Copy-Item -LiteralPath $testingMetadata -Destination (Join-Path $root 'test-metadata.sql')
    $metadataMissing = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'nighthaven_test' AND table_name = 'world_metadata';"
    $missingUuid = Invoke-MySql -Execute 'source test-metadata.sql'
    Assert-Check 'Testing metadata migration explains a missing UUID and leaves no table' (
        $missingUuid.Code -ne 0 -and $missingUuid.Output.Contains('Set @expected_server_uuid') -and
        $missingUuid.Error.Contains('ERROR 3819') -and (Write-MySql $metadataMissing) -eq '0'
    )
    $wrongUuid = Invoke-MySql -Execute 'source test-metadata.sql' -InitCommand "SET @expected_server_uuid = '$([Guid]::NewGuid())'"
    Assert-Check 'Testing metadata migration explains a different UUID and leaves no table' (
        $wrongUuid.Code -ne 0 -and $wrongUuid.Output.Contains('does not match this MySQL server') -and
        $wrongUuid.Error.Contains('ERROR 3819') -and (Write-MySql $metadataMissing) -eq '0'
    )
    $uuid = Write-MySql 'SELECT @@GLOBAL.server_uuid;'
    $setup = "SET @expected_server_uuid = '$uuid'"
    Assert-Check 'Testing metadata migration preserves existing data and refuses to replace its identity' (
        (Invoke-MySql -Execute 'source test-metadata.sql' -InitCommand $setup).Code -eq 0 -and
        (Invoke-MySql -Execute 'source test-metadata.sql' -InitCommand $setup).Code -ne 0 -and
        (Write-MySql 'SELECT username FROM nighthaven_test.accounts;') -ceq 'existing_fixture'
    )
    $releaseTesting = New-WorldFixture 'grease_monkey' 'testing' 'nighthaven_test'
    $releaseProduction = New-WorldFixture 'nighthaven' 'production' 'nighthaven_prod'
    foreach ($fixture in @($releaseTesting, $releaseProduction)) {
        Grant-WorldReadiness $fixture
    }
    $releaseMissing = Start-World $releaseTesting
    Assert-Check 'Release world remains non-ready with missing credentials by default' (
        Wait-MySqlStatus $releaseMissing $releaseTesting 'missing_credentials'
    )
    Stop-WithInput $releaseMissing
    $releaseRoot = Join-Path $root 'release'
    $releaseInventory = Join-Path $releaseRoot 'worlds'
    $null = New-Item -ItemType Directory -Path $releaseInventory
    Copy-Item -LiteralPath (Join-Path $root 'defaults.yaml') -Destination $releaseRoot
    Copy-Item -LiteralPath (Join-Path $root 'profiles') -Destination $releaseRoot -Recurse
    Copy-Item -LiteralPath @($releaseTesting.Config, $releaseProduction.Config) -Destination $releaseInventory
    $releaseDirectoryPort = Get-EphemeralPort
    $directoryVariables = @{}
    $directoryVariables[$releaseTesting.TokenEnvironment] = $releaseTesting.Token
    $directoryVariables[$releaseProduction.TokenEnvironment] = $releaseProduction.Token
    $releaseDirectory = Start-TestProcess $Dotnet @($cli, '--run-directory', $releaseInventory,
        '--directory-port', "$releaseDirectoryPort", '--release-worlds') $directoryVariables
    $testingHost = Start-World $releaseTesting $releaseTesting.Password $releaseDirectoryPort
    $productionHost = Start-World $releaseProduction $releaseProduction.Password $releaseDirectoryPort
    Assert-Check 'Release starts testing and production worlds against separate databases' (
        (Wait-MySqlStatus $testingHost $releaseTesting 'ready') -and
        (Wait-MySqlStatus $productionHost $releaseProduction 'ready') -and
        (Wait-DirectoryListing @('grease_monkey', 'nighthaven') $releaseDirectory $releaseDirectoryPort)
    )

    Stop-MySql $server
    Assert-Check 'Release hosts stay live but non-ready when MySQL stops' (
        (Wait-MySqlStatus $testingHost $releaseTesting 'database_unavailable') -and
        (Wait-MySqlStatus $productionHost $releaseProduction 'database_unavailable') -and
        (Wait-DirectoryListing @() $releaseDirectory $releaseDirectoryPort)
    )
    Assert-Check 'MySQL shutdown withdraws readiness without killing either world' (
        (Wait-MySqlStatus $first $alpha 'database_unavailable') -and (Wait-MySqlStatus $second $beta 'database_unavailable')
    )
    Assert-Check 'Directory becomes empty during a shared MySQL outage' (Wait-DirectoryListing)
    $server = Start-MySql $server.MySql
    Assert-Check 'Release hosts regain readiness after MySQL restarts' (
        (Wait-MySqlStatus $testingHost $releaseTesting 'ready') -and
        (Wait-MySqlStatus $productionHost $releaseProduction 'ready') -and
        (Wait-DirectoryListing @('grease_monkey', 'nighthaven') $releaseDirectory $releaseDirectoryPort)
    )
    Stop-WithInput $testingHost
    Stop-WithInput $productionHost
    $releaseDirectory.Process.Kill($true)
    $null = Wait-TestProcess $releaseDirectory
    if ($ManagedServices -or $NativeDiscovery -or $NodOperator) { Invoke-ManagedStartupChecks $releaseTesting }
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

    $worldLogs = Get-Content -LiteralPath @($alpha.LogFile, $beta.LogFile, $absent.LogFile,
        $releaseTesting.LogFile, $releaseProduction.LogFile) -Raw
    $diagnostics = @($noSecret, $badSecret, $missingDb, $first, $second, $directory,
        $releaseMissing, $testingHost, $productionHost) | ForEach-Object {
        $result = Wait-TestProcess $_
        $result.Output + $result.Error
    }
    $combined = ($worldLogs + $diagnostics) -join ' '
    $redacted = $true
    foreach ($secret in @($server.MySql.RootPassword, $badPassword, $alpha.Password, $beta.Password, $absent.Password,
        'NH_MYSQL_READINESS_PASSWORD_', 'NIGHTHAVEN_DIRECTORY_TOKEN_', $alpha.Token, $beta.Token,
        $alpha.User, $beta.User, $absent.User, $alpha.Database, $beta.Database, $absent.Database,
        $releaseTesting.Password, $releaseTesting.User, $releaseTesting.Database,
        $releaseProduction.Password, $releaseProduction.User, $releaseProduction.Database)) {
        if ($combined.Contains($secret)) { $redacted = $false }
    }
    Assert-Check 'World and directory diagnostics redact credentials and database details' $redacted
}
catch {
    $testFailed = $true
    throw
}
finally {
    $cleanupErrors = [Collections.Generic.List[string]]::new()
    foreach ($child in $children) {
        try {
            if (!$child.Process.HasExited) {
                $child.Process.Kill($true)
                if (!$child.Process.WaitForExit(5000)) {
                    $cleanupErrors.Add("Fixture process $($child.Process.Id) did not exit.")
                }
            }
        }
        catch [InvalidOperationException] {
            if (!$child.Process.HasExited) { $cleanupErrors.Add($_.Exception.Message) }
        }
        catch { $cleanupErrors.Add($_.Exception.Message) }
        finally { $child.Process.Dispose() }
    }
    $http.Dispose()
    $resolved = [IO.Path]::GetFullPath($root)
    if (Test-Path -LiteralPath $resolved) {
        $item = Get-Item -LiteralPath $resolved -Force
        if ($item.PSIsContainer -and $item.Parent.FullName -eq $tempBase -and
            $item.Name -cmatch '^nh-mysql-[0-9a-f]{32}$' -and
            !($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $cleanup = [Diagnostics.Stopwatch]::StartNew()
            do {
                try {
                    Remove-Item -LiteralPath $resolved -Recurse -Force
                    break
                }
                catch {
                    if (!(Test-Path -LiteralPath $resolved)) { break }
                    if ($cleanup.Elapsed.TotalSeconds -ge 10) { break }
                    Start-Sleep -Milliseconds 250
                }
            } while ($true)
        }
        if (Test-Path -LiteralPath $resolved) {
            $cleanupErrors.Add("The disposable MySQL test directory still exists at '$resolved'.")
        }
    }
    if ($cleanupErrors.Count) {
        $message = 'Fixture cleanup failed. ' + ($cleanupErrors -join ' ')
        if (!$testFailed) { throw $message }
        Write-Warning $message
    }
    if (!$testFailed -and $rrtsModes.Count -ne 0) {
        Assert-Check 'All owned fixture processes exited and temporary data was removed' ($cleanupErrors.Count -eq 0)
        $scenario = if ($OutageOnly) { 'MySQL outage and re-registration' }
            elseif ($BackupRestoreOnly) { 'MySQL backup and restore' }
            else { 'Unexpected disconnect and position recovery' }
        Write-Host "$($checks.Count) $scenario checks passed."
    }
}

Write-Host "$($checks.Count) MySQL and directory integration checks passed."
