# Dot-source from the disposable MySQL readiness harness.
function Get-DiscoveryProbe {
    $probe = if ($DiscoveryProbeDll) { (Resolve-Path -LiteralPath $DiscoveryProbeDll).Path }
        else { Join-Path $repo 'tests/Nighthaven.Discovery.Smoke/bin/Release/net10.0/Nighthaven.Discovery.Smoke.dll' }
    if (!(Test-Path -LiteralPath $probe -PathType Leaf)) {
        throw 'Build tests/Nighthaven.Discovery.Smoke in Release before running the discovery readiness fixture.'
    }
    return $probe
}

function Invoke-DisconnectRecoveryChecks([string]$Probe) {
    $uuid = $script:server.MySql.Uuid.ToString('D')
    $fixture = New-WorldFixture 'grease_monkey' 'testing' 'nighthaven_test' -User 'grease_monkey_world' -AdvertisedName 'Grease-Monkey'
    $stationSecret = [Guid]::NewGuid().ToString('N')
    $readerSecret = [Guid]::NewGuid().ToString('N')
    $hashProcess = Start-TestProcess $Dotnet @($Probe, '--fixture-verifier')
    $hashProcess.Process.StandardInput.WriteLine($stationSecret)
    $hashProcess.Process.StandardInput.Close()
    $hashed = Wait-TestProcess $hashProcess
    $verifier = $hashed.Output.Trim()
    if ($hashed.Code -ne 0 -or $verifier -cnotmatch '^\$argon2id\$v=19\$m=19456,t=2,p=1\$[a-zA-Z0-9+/]{22}\$[a-zA-Z0-9+/]{43}$') {
        throw 'Could not generate a valid disposable Station credential.'
    }
    $null = Write-MySql ([IO.File]::ReadAllText($testingSchema))
    $null = Write-MySql ("SET @expected_server_uuid = '$uuid';`n" + [IO.File]::ReadAllText($testingMetadata))
    $deployment = Join-Path $repo 'deployment/mysql'
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $deployment 'create_nighthaven_accounts.sql')))
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $deployment 'add_station_account_ids.sql')))
    $null = Write-MySql @"
INSERT INTO nighthaven_accounts.accounts (account_id, username, enabled) VALUES (0xA101, 'RrtsFixture', TRUE);
INSERT INTO nighthaven_accounts.account_credentials (account_id, password_hash) VALUES (0xA101, '$verifier');
INSERT INTO nighthaven_accounts.station_account_ids (account_id) VALUES (0xA101);
CREATE USER 'nighthaven_accounts_reader'@'127.0.0.1' IDENTIFIED BY '$readerSecret' REQUIRE SSL;
GRANT SELECT ON nighthaven_accounts.accounts TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.account_credentials TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.station_account_ids TO 'nighthaven_accounts_reader'@'127.0.0.1';

ALTER TABLE nighthaven_test.characters ADD account_ref VARBINARY(128), ADD display_name VARCHAR(64);
CREATE TABLE nighthaven_test.character_creation_v4 (
    character_id BIGINT UNSIGNED PRIMARY KEY, creation_payload VARBINARY(128) NOT NULL
) ENGINE=InnoDB;
INSERT INTO nighthaven_test.accounts (account_id, username) VALUES (1, 'rrts_owner');
INSERT INTO nighthaven_test.characters
    (character_id, account_id, account_ref, character_name, display_name, race_key, class_key)
VALUES (19, 1, 0xA101, 'Gnomeling', 'Gnomeling', 'gnome', 'shadowknight');
INSERT INTO nighthaven_test.character_creation_v4 VALUES
    (19, CONCAT(UNHEX('09000000476E6F6D656C696E67020606000000000000'), REPEAT(CHAR(0), 28)));
CREATE USER 'grease_monkey_world'@'127.0.0.1' IDENTIFIED BY '$($fixture.Password)' REQUIRE SSL;
GRANT SELECT ON nighthaven_test.world_metadata TO 'grease_monkey_world'@'127.0.0.1';
GRANT SELECT ON nighthaven_test.characters TO 'grease_monkey_world'@'127.0.0.1';
GRANT SELECT ON nighthaven_test.character_creation_v4 TO 'grease_monkey_world'@'127.0.0.1';
"@
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $deployment 'add_grease_monkey_character_positions.sql')))
    $coachMigration = [IO.File]::ReadAllText((Join-Path $deployment 'add_grease_monkey_coach_registrations.sql'))
    $null = Write-MySql $coachMigration
    $null = Write-MySql $coachMigration
    $environment = @{
        NIGHTHAVEN_STATION_DB_UUID = $uuid
        NIGHTHAVEN_STATION_DB_PORT = "$($fixture.DatabasePort)"
        NIGHTHAVEN_STATION_DB_CA = ''
        NIGHTHAVEN_STATION_READER_PASSWORD = $readerSecret
        NIGHTHAVEN_DISCOVERY_WORLD_DB_UUID = $uuid
        NIGHTHAVEN_DISCOVERY_WORLD_DB_CA = ''
    }
    $environment[$fixture.PasswordEnvironment] = $fixture.Password

    $lobbyPort = Get-EphemeralPort -Udp
    $discovery = Start-TestProcess $Dotnet @($cli, '--config', $fixture.Config, '--run-discovery', '--lobby-port',
        "$lobbyPort", '--stop-on-stdin-close') $environment
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while ((Test-UdpPortReleased $lobbyPort) -or (Test-UdpPortReleased $fixture.UdpPort)) {
        if ($discovery.Process.HasExited) { throw (Wait-TestProcess $discovery).Error }
        if ($deadline.Elapsed.TotalSeconds -ge 10) { throw 'Discovery did not bind both disposable UDP endpoints.' }
        Start-Sleep -Milliseconds 100
    }
    $client = Start-TestProcess $Dotnet @($Probe, '--database-fixture', "$lobbyPort", "$($fixture.UdpPort)", 'disconnect-recovery') @{
        NIGHTHAVEN_DISCOVERY_TEST_USERNAME = 'RrtsFixture'
        NIGHTHAVEN_DISCOVERY_TEST_PASSWORD = $stationSecret
    }
    $client.Process.StandardInput.Close()
    $result = Wait-TestProcess $client 30000
    if ($result.Code -ne 0) {
        if ($discovery.Process.HasExited) {
            $serverResult = Wait-TestProcess $discovery
            throw "Disposable discovery stopped during the disconnect recovery probe (exit $($serverResult.Code)): $($serverResult.Error)"
        }
        throw "Disconnect recovery probe failed: $($result.Error)"
    }
    foreach ($line in ($result.Output -split '\r?\n')) {
        if ($line -cmatch '^PASS\s+(.+)$') { Assert-Check $Matches[1] $true }
    }
    Assert-Check 'MySQL corroborates the checkpoint and the three owner-bound entry revisions' (
        (Write-MySql @'
SELECT COUNT(*) FROM nighthaven_test.character_positions p
JOIN nighthaven_test.characters c USING (character_id)
WHERE p.character_id = 19 AND c.account_ref = 0xA101 AND p.session_revision = 3
AND p.world_index = 0 AND p.position_x = 23000 AND p.position_y = 125 AND p.position_z = 5000
AND ABS(p.heading - 1.5707963) < 0.000001 AND p.saved_at_utc IS NOT NULL;
'@) -eq '1'
    )
    $null = Write-MySql "GRANT UPDATE (creation_payload) ON nighthaven_test.character_creation_v4 TO 'grease_monkey_world'@'127.0.0.1';"
    $appearanceClient = Start-TestProcess $Dotnet @($Probe, '--database-fixture', "$lobbyPort", "$($fixture.UdpPort)", 'appearance-save') @{
        NIGHTHAVEN_DISCOVERY_TEST_USERNAME = 'RrtsFixture'
        NIGHTHAVEN_DISCOVERY_TEST_PASSWORD = $stationSecret
    }
    $appearanceClient.Process.StandardInput.Close()
    $appearanceResult = Wait-TestProcess $appearanceClient 30000
    if ($appearanceResult.Code -ne 0) {
        throw "Split appearance fixture failed: $($appearanceResult.Output) $($appearanceResult.Error)"
    }
    foreach ($line in ($appearanceResult.Output -split '\r?\n')) {
        if ($line -cmatch '^PASS\s+(.+)$') { Assert-Check $Matches[1] $true }
    }
    Assert-Check 'Split MySQL storage changed only the four appearance bytes in the existing character payload' (
        (Write-MySql 'SELECT HEX(creation_payload) FROM nighthaven_test.character_creation_v4 WHERE character_id=19;') -eq
        ('09000000476E6F6D656C696E67020606000A02040600' + ('00' * 28))
    )
    Stop-WithInput $discovery
    $null = Write-MySql @"
INSERT INTO nighthaven_test.characters
    (character_id, account_id, account_ref, character_name, display_name, race_key, class_key)
VALUES (20, 1, 0xA101, 'AnotherCoach', 'AnotherCoach', 'gnome', 'rogue');
"@
    $coachStore = Start-TestProcess $Dotnet @($Probe, '--coach-store-fixture', "$($fixture.DatabasePort)", $uuid) @{
        NIGHTHAVEN_DISCOVERY_TEST_COACH_PASSWORD = $fixture.Password
    }
    $coachStore.Process.StandardInput.Close()
    $coachResult = Wait-TestProcess $coachStore
    if ($coachResult.Code -ne 0) { throw "Coach ledger probe failed: $($coachResult.Error)" }
    foreach ($line in ($coachResult.Output -split '\r?\n')) {
        if ($line -cmatch '^PASS\s+(.+)$') { Assert-Check $Matches[1] $true }
    }
    $null = Write-MySql 'DELETE FROM nighthaven_test.characters WHERE character_id=19;'
    Assert-Check 'Deleting one character preserves the two account-wide registrations' (
        (Write-MySql 'SELECT COUNT(*) FROM nighthaven_test.character_coach_registrations WHERE account_ref=0xA101;') -eq '2'
    )
    Stop-MySql $script:server
    Assert-Check 'Both disposable discovery sockets and the MySQL listener are released' (
        (Test-UdpPortReleased $lobbyPort) -and (Test-UdpPortReleased $fixture.UdpPort) -and
        !(Test-ListeningPort $fixture.DatabasePort)
    )
}

function Invoke-NativeDiscoveryChecks($Fixture, [string]$ReaderPassword, [string]$ServerUuid,
    [string]$RegisterPassword, [string]$ServicePlanPath, [string]$OperatorPath, [int]$OperatorPort,
    [string]$CertificatePassword, [string]$GmReaderPassword, [string]$PythonPath) {
    $probe = Get-DiscoveryProbe
    if (!(Assert-MySqlTarget $script:server) -or $Fixture.Database -cne 'nighthaven_test') {
        throw 'Discovery checks require the verified disposable Grease-Monkey database.'
    }

    $lobbyPort = Get-EphemeralPort -Udp
    $selectedPort = Get-EphemeralPort -Udp
    $password = [Guid]::NewGuid().ToString('N')
    $configRoot = Join-Path $root 'discovery-config'
    $discoveryWorlds = Join-Path $configRoot 'worlds'
    $null = New-Item -ItemType Directory -Path $discoveryWorlds
    Copy-Item -LiteralPath (Join-Path $root 'defaults.yaml') -Destination $configRoot
    Copy-Item -LiteralPath (Join-Path $root 'profiles') -Destination $configRoot -Recurse
    $config = Join-Path $discoveryWorlds 'grease-monkey.yaml'
    [IO.File]::WriteAllText($config, @"
world_id: grease_monkey
profile: testing
advertised_name: Grease-Monkey
listener: { address: 127.0.0.1, port: $selectedPort }
database:
  host: 127.0.0.1
  port: $($Fixture.DatabasePort)
  name: nighthaven_test
  user: grease_monkey_world
  password_env: NH_MYSQL_READINESS_PASSWORD_DISCOVERY
logging:
  directory: logs/discovery
creation:
  policy: original_plus_allowlist
  client_pager: true
  experimental_allowlist:
    - { race: gnome, class: monk, origin: default }
"@, $utf8)
    $null = Write-MySql @"
ALTER TABLE nighthaven_test.characters ADD account_ref VARBINARY(128) NULL, ADD display_name VARCHAR(64) NULL;
CREATE TABLE nighthaven_test.character_creation_v4 (
    character_id BIGINT UNSIGNED PRIMARY KEY, creation_payload VARBINARY(128) NOT NULL
) ENGINE=InnoDB;
CREATE USER 'grease_monkey_world'@'127.0.0.1' IDENTIFIED BY '$password' REQUIRE SSL;
GRANT SELECT ON nighthaven_test.world_metadata TO 'grease_monkey_world'@'127.0.0.1';
GRANT SELECT ON nighthaven_test.characters TO 'grease_monkey_world'@'127.0.0.1';
GRANT SELECT ON nighthaven_test.character_creation_v4 TO 'grease_monkey_world'@'127.0.0.1';
"@
    $settings = @{
        NIGHTHAVEN_STATION_DB_UUID = $ServerUuid
        NIGHTHAVEN_STATION_DB_PORT = "$($Fixture.DatabasePort)"
        NIGHTHAVEN_STATION_DB_CA = ''
        NIGHTHAVEN_STATION_READER_PASSWORD = ''
        NIGHTHAVEN_DISCOVERY_WORLD_DB_UUID = $ServerUuid
        NIGHTHAVEN_DISCOVERY_WORLD_DB_CA = ''
        NH_MYSQL_READINESS_PASSWORD_DISCOVERY = $password
    }
    $arguments = @($cli, '--config', $config, '--run-discovery', '--lobby-port', "$lobbyPort", '--stop-on-stdin-close')
    $missing = Wait-TestProcess (Start-TestProcess $Dotnet $arguments $settings)
    Assert-Check 'Native discovery refuses missing Station credentials' (
        $missing.Code -eq 1 -and $missing.Error.Contains('NIGHTHAVEN_STATION_READER_PASSWORD')
    )
    $settings.NIGHTHAVEN_STATION_READER_PASSWORD = $ReaderPassword
    $settings.NIGHTHAVEN_DISCOVERY_WORLD_DB_UUID = [Guid]::NewGuid().ToString('D')
    $wrongTarget = Wait-TestProcess (Start-TestProcess $Dotnet $arguments $settings)
    Assert-Check 'Native discovery refuses a different world database identity' (
        $wrongTarget.Code -eq 1 -and $wrongTarget.Error.Contains('verify the Grease-Monkey roster')
    )
    $settings.NIGHTHAVEN_DISCOVERY_WORLD_DB_UUID = $ServerUuid
    $discovery = Start-TestProcess $Dotnet $arguments $settings
    function Invoke-DiscoveryPacketFixture([string]$Expected, [string]$Label, [int]$WorldPort = $selectedPort) {
        $fixtureVariables = @{
            NIGHTHAVEN_DISCOVERY_TEST_USERNAME = 'StationFixture'
            NIGHTHAVEN_DISCOVERY_TEST_PASSWORD = 'DisposableTest12345'
        }
        if ($Expected -cin @('spawn-reload', 'logout-save')) {
            $fixtureVariables.NIGHTHAVEN_DISCOVERY_TEST_REHEARSAL_DIR = Join-Path $configRoot 'logs/discovery'
        }
        $result = Wait-TestProcess (Start-TestProcess $Dotnet @(
            $probe, '--database-fixture', "$lobbyPort", "$WorldPort", $Expected
        ) $fixtureVariables)
        if ($result.Code -ne 0) {
            $hostLog = Join-Path $configRoot 'logs/discovery/host.ndjson'
            $entryReasons = if (Test-Path -LiteralPath $hostLog) {
                (Get-Content -LiteralPath $hostLog -Tail 12 | ConvertFrom-Json |
                    Where-Object { $_.subsystem -ceq 'world_entry' } | ForEach-Object reason) -join ', '
            }
            throw "Discovery fixture failed: $($result.Output) $($result.Error) World-entry events: $entryReasons"
        }
        Assert-Check $Label ($result.Code -eq 0)
    }
    try {
        $deadline = [Diagnostics.Stopwatch]::StartNew()
        while ($true) {
            if ($discovery.Process.HasExited) { throw (Wait-TestProcess $discovery).Error }
            $socket = [Net.Sockets.Socket]::new($loopback.AddressFamily, [Net.Sockets.SocketType]::Dgram, [Net.Sockets.ProtocolType]::Udp)
            try {
                $socket.ExclusiveAddressUse = $true
                $socket.Bind([Net.IPEndPoint]::new($loopback, $selectedPort))
            }
            catch [Net.Sockets.SocketException] { break }
            finally { $socket.Dispose() }
            if ($deadline.Elapsed.TotalSeconds -gt 6) { throw 'Discovery did not bind its disposable UDP endpoint.' }
            Start-Sleep -Milliseconds 100
        }
        Invoke-DiscoveryPacketFixture '0' 'Native UDP authenticates in both stages and returns a verified empty roster'
        $null = Write-MySql @'
INSERT INTO nighthaven_test.characters
    (character_id, account_id, account_ref, character_name, display_name, race_key, class_key)
SELECT 19, a.account_id, s.account_id, 'Gnomeling', 'Gnomeling', 'gnome', 'shadowknight'
FROM nighthaven_test.accounts AS a
CROSS JOIN nighthaven_accounts.accounts AS s
WHERE a.username='existing_fixture' AND s.username='StationFixture';
INSERT INTO nighthaven_test.character_creation_v4
VALUES (19, CONCAT(UNHEX('09000000476E6F6D656C696E67020606000000000000'), REPEAT(CHAR(0), 28)));
'@
        Invoke-DiscoveryPacketFixture '1' 'Native UDP returns a populated roster for the selected shared account'
        Invoke-DiscoveryPacketFixture 'pager-empty-page' 'The authenticated roster advertises the initial and empty pages with exact page numbers'
        Invoke-DiscoveryPacketFixture 'delete-denied' 'Without DELETE permission the refreshed roster retains the character'
        $null = Write-MySql @'
INSERT INTO nighthaven_test.characters
    (character_id, account_id, account_ref, character_name, display_name, race_key, class_key)
SELECT 18, account_id, account_ref, 'Splitling', 'Splitling', race_key, class_key
FROM nighthaven_test.characters WHERE character_id=19;
INSERT INTO nighthaven_test.character_creation_v4
SELECT 18, CONCAT(UNHEX('09000000'), 'Splitling', SUBSTRING(creation_payload, 14))
FROM nighthaven_test.character_creation_v4 WHERE character_id=19;
GRANT DELETE ON nighthaven_test.character_creation_v4 TO 'grease_monkey_world'@'127.0.0.1';
CREATE TABLE nighthaven_test.character_delete_blocker (
    character_id BIGINT UNSIGNED PRIMARY KEY,
    FOREIGN KEY (character_id) REFERENCES nighthaven_test.characters (character_id)
) ENGINE=InnoDB;
INSERT INTO nighthaven_test.character_delete_blocker VALUES (19);
'@
        $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'deployment/mysql/enable_grease_monkey_character_deletion.sql')))
        Invoke-DiscoveryPacketFixture 'delete-denied' 'A foreign-key restriction preserves the refreshed split-schema roster'
        Assert-Check 'Failed parent deletion rolls back the sidecar deletion' (
            (Write-MySql 'SELECT COUNT(*) FROM nighthaven_test.character_creation_v4 WHERE character_id=19;') -eq '1'
        )
        $null = Write-MySql 'DROP TABLE nighthaven_test.character_delete_blocker;'
        Invoke-DiscoveryPacketFixture 'delete-split' 'Native deletion removes the selected split-schema character'
        Assert-Check 'Split-schema deletion removes the selected row and its metadata' (
            (Write-MySql 'SELECT (SELECT COUNT(*) FROM nighthaven_test.characters WHERE character_id=18) + (SELECT COUNT(*) FROM nighthaven_test.character_creation_v4 WHERE character_id=18);') -eq '0'
        )
        $null = Write-MySql 'UPDATE nighthaven_test.characters SET account_ref = NULL WHERE character_id = 19;'
        Invoke-DiscoveryPacketFixture '255' 'Native UDP withholds the roster when legacy character ownership is unmapped'
        $null = Write-MySql "ALTER USER 'nighthaven_accounts_reader'@'127.0.0.1' ACCOUNT LOCK;"
        try { Invoke-DiscoveryPacketFixture 'unavailable' 'Native UDP suppresses replies when MySQL revokes reader access' }
        finally { $null = Write-MySql "ALTER USER 'nighthaven_accounts_reader'@'127.0.0.1' ACCOUNT UNLOCK;" }
    }
    finally {
        if (!$discovery.Process.HasExited) { Stop-WithInput $discovery }
    }

    $null = Write-MySql @'
UPDATE nighthaven_test.characters AS c
JOIN nighthaven_accounts.accounts AS a ON a.username = 'StationFixture'
SET c.account_ref = a.account_id
WHERE c.character_id = 19;
ALTER TABLE nighthaven_test.characters DROP FOREIGN KEY fk_characters_account;
ALTER TABLE nighthaven_test.characters DROP COLUMN account_id;
GRANT INSERT ON nighthaven_test.characters TO 'grease_monkey_world'@'127.0.0.1';
'@
    $null = Write-MySql ([IO.File]::ReadAllText((Join-Path $repo 'tools/DatabaseLab/mysql/extend_lab_character_creation.sql')).Replace('(account_id, creation_request_sha256)', '(account_ref, creation_request_sha256)'))
    $null = Write-MySql @'
UPDATE nighthaven_test.characters SET client_level=1,client_race_id=3,client_class_id=3,client_gender_id=0,client_hair_color_id=0,
client_hair_length_id=0,client_hair_style_id=0,client_face_id=0,client_variant_id=0,
creation_strength_points=0,creation_stamina_points=0,creation_agility_points=0,creation_dexterity_points=0,
creation_wisdom_points=0,creation_intelligence_points=0,creation_charisma_points=0 WHERE character_id=19;
'@
    $null = Write-MySql @'
GRANT UPDATE (client_hair_color_id, client_hair_length_id, client_hair_style_id, client_face_id)
ON nighthaven_test.characters TO 'grease_monkey_world'@'127.0.0.1';
'@
    $managedSelectedPort = Get-EphemeralPort -Udp
    $plan = Get-Content -LiteralPath $ServicePlanPath -Raw | ConvertFrom-Json -AsHashtable
    $plan.client_address = '127.0.0.1'
    $plan.discovery = @{ lobby_port = $lobbyPort; selected_world_port = $managedSelectedPort }
    $managedPlanPath = Join-Path $root 'services-with-discovery.json'
    $plan | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $managedPlanPath
    $settings.NIGHTHAVEN_STATION_REGISTER_PASSWORD = $RegisterPassword
    $healthPort = Get-EphemeralPort
    $managedArguments = @($cli, '--config', $config, '--run-world', '--health-port', "$healthPort",
        '--service-plan', $managedPlanPath, '--stop-on-stdin-close')
    $managed = Start-TestProcess $Dotnet $managedArguments $settings
    function Wait-ManagedDiscoveryStatus([string]$DiscoveryStatus, [int]$HttpStatus) {
        $deadline = [Diagnostics.Stopwatch]::StartNew()
        do {
            if ($managed.Process.HasExited) { throw (Wait-TestProcess $managed).Error }
            $status = Get-HttpJson $healthPort 'health/ready'
            if ($status.Code -eq $HttpStatus -and $status.Body.discovery_status -ceq $DiscoveryStatus -and
                $status.Body.world_id -ceq 'grease_monkey' -and $status.Body.mysql_status -ceq 'ready' -and
                $status.Body.updater_status -ceq 'ready' -and $status.Body.authentication_status -ceq 'ready') {
                return $true
            }
            Start-Sleep -Milliseconds 150
        } while ($deadline.Elapsed.TotalSeconds -lt 25)
        return $false
    }
    try {
        Assert-Check 'Managed Release reports ready only with updater, Station, and UDP discovery ready' (
            Wait-ManagedDiscoveryStatus 'ready' 200
        )
        Invoke-DiscoveryPacketFixture 'create' 'Managed discovery creates a character and completes world entry, movement receipt, and logout' $managedSelectedPort
        Invoke-DiscoveryPacketFixture 'spawn-reload' 'Managed discovery reloads targeted spawn edits on reentry and exports confirmed positions' $managedSelectedPort
        # Give checkpoint tests their own instance and lobby session budget.
        Stop-WithInput $managed
        $positionMigration = Join-Path $repo 'deployment/mysql/add_grease_monkey_character_positions.sql'
        $null = Write-MySql ([IO.File]::ReadAllText($positionMigration))
        $managed = Start-TestProcess $Dotnet $managedArguments $settings
        Assert-Check 'Managed Release starts with the migrated position table' (Wait-ManagedDiscoveryStatus 'ready' 200)
        Invoke-DiscoveryPacketFixture 'logout-save' 'Managed discovery saves and reloads an owned logout position from MySQL' $managedSelectedPort
        Assert-Check 'The saved checkpoint contains the selected position' (
            (Write-MySql "SELECT CONCAT(world_index,':',position_x,':',position_y,':',position_z) FROM nighthaven_test.character_positions WHERE character_id=19 AND saved_at_utc IS NOT NULL;") -eq '0:23000:125:5000'
        )
        Assert-Check 'Only one character was inserted with the selected appearance and stat points' (
            (Write-MySql "SELECT CONCAT(COUNT(*),':',MIN(client_race_id),':',MIN(client_class_id),':',MIN(creation_stamina_points),':',MIN(client_hair_color_id)) FROM nighthaven_test.characters WHERE character_name='TestMonk';") -eq '1:3:4:4:2'
        )
        Invoke-DiscoveryPacketFixture 'appearance-save' 'Managed discovery saves customization and reloads the roster and avatar' $managedSelectedPort
        Assert-Check 'Legacy MySQL storage changes only the four appearance fields for the selected character' (
            (Write-MySql @'
SELECT CONCAT_WS(':', client_hair_color_id, client_hair_length_id, client_hair_style_id, client_face_id,
                 character_name, client_race_id, client_class_id, client_gender_id, client_level,
                 client_variant_id, creation_stamina_points)
FROM nighthaven_test.characters WHERE character_id=19;
'@) -eq '5:1:2:3:Gnomeling:3:3:0:1:0:0'
        )
        # The appearance probe opened three separate sessions. Give the roster boundary fixtures a clean world.
        Stop-WithInput $managed
        $managed = Start-TestProcess $Dotnet $managedArguments $settings
        Assert-Check 'Managed Release restarts before the roster boundary fixtures' (Wait-ManagedDiscoveryStatus 'ready' 200)
        $seedRoster = @'
INSERT INTO nighthaven_test.characters (character_id, account_ref, character_name, race_key, class_key,
    client_level,client_race_id,client_class_id,client_gender_id,client_hair_color_id,
    client_hair_length_id,client_hair_style_id,client_face_id,client_variant_id,
    creation_strength_points,creation_stamina_points,creation_agility_points,creation_dexterity_points,
    creation_wisdom_points,creation_intelligence_points,creation_charisma_points)
WITH RECURSIVE pages (id) AS (
    SELECT {0} UNION ALL SELECT id+1 FROM pages WHERE id<{1}
)
SELECT id, c.account_ref, CONCAT('Roster', CHAR(65+id-100)), 'gnome', 'monk',
    1,3,4,0,0,0,0,0,0,0,0,0,0,0,0,0
FROM pages CROSS JOIN nighthaven_test.characters AS c WHERE c.character_id=19;
'@
        $null = Write-MySql ($seedRoster -f 100, 104)
        Invoke-DiscoveryPacketFixture 'create-boundary' 'Managed discovery creates characters eight through ten across pages and handles retries' $managedSelectedPort
        Assert-Check 'Characters eight through ten were each saved once' (
            (Write-MySql "SELECT CONCAT(SUM(character_name='EighthMonk'),':',SUM(character_name='NinthMonk'),':',SUM(character_name='TenthMonk')) FROM nighthaven_test.characters;") -eq '1:1:1'
        )
        $null = Write-MySql "DELETE FROM nighthaven_test.characters WHERE character_name IN ('EighthMonk','NinthMonk','TenthMonk');"
        $null = Write-MySql ($seedRoster -f 105, 120)
        $null = Write-MySql @'
INSERT INTO nighthaven_test.characters (character_id, account_ref, character_name, race_key, class_key,
    client_level,client_race_id,client_class_id,client_gender_id,client_hair_color_id,
    client_hair_length_id,client_hair_style_id,client_face_id,client_variant_id,
    creation_strength_points,creation_stamina_points,creation_agility_points,creation_dexterity_points,
    creation_wisdom_points,creation_intelligence_points,creation_charisma_points)
VALUES (900, UNHEX('C0FFEE'), 'OtherRoster', 'gnome', 'monk',
    1,3,4,0,0,0,0,0,0,0,0,0,0,0,0,0);
INSERT INTO nighthaven_test.character_positions (character_id) VALUES (120);
'@
        Invoke-DiscoveryPacketFixture 'character-pages' 'Managed discovery supports three pages, enforces 24 slots, and refreshes after deletion' $managedSelectedPort
        Assert-Check 'Deletion persisted, cascaded to the saved position, and preserved other characters' (
            (Write-MySql "SELECT CONCAT((SELECT COUNT(*) FROM nighthaven_test.characters WHERE character_id IN (19,900)),':',(SELECT COUNT(*) FROM nighthaven_test.characters WHERE character_id=120 OR character_name='OverflowMonk'),':',(SELECT COUNT(*) FROM nighthaven_test.character_positions WHERE character_id=120),':',(SELECT COUNT(*) FROM nighthaven_test.characters WHERE character_name='PagerMonk'));") -eq '2:0:0:1'
        )
        $guildMigration = Join-Path $repo 'deployment/mysql/add_grease_monkey_guild_chat.sql'
        $null = Write-MySql ([IO.File]::ReadAllText($guildMigration))
        $null = Write-MySql @'
INSERT INTO nighthaven_test.guild_chat_guilds (guild_id, guild_name, message_of_the_day) VALUES (1, 'Test Guild', 'Welcome');
INSERT INTO nighthaven_test.guild_chat_members (character_id, guild_id) VALUES (19, 1), (900, 1);
'@
        Invoke-DiscoveryPacketFixture 'guild-chat' 'Managed world delivers guild chat for an operator-provisioned MySQL member' $managedSelectedPort
        $null = Write-MySql 'DELETE FROM nighthaven_test.characters WHERE character_id=900;'
        Assert-Check 'Guild membership is removed when a character is deleted' (
            (Write-MySql 'SELECT COUNT(*) FROM nighthaven_test.guild_chat_members WHERE character_id=900;') -eq '0'
        )
        $null = Write-MySql 'DELETE FROM nighthaven_test.guild_chat_guilds WHERE guild_id=1;'
        $null = Write-MySql "REVOKE SELECT ON nighthaven_test.characters FROM 'grease_monkey_world'@'127.0.0.1';"
        try {
            Assert-Check 'Loss of roster access withdraws discovery readiness while the TCP workers remain ready' (
                Wait-ManagedDiscoveryStatus 'unavailable' 503
            )
        }
        finally { $null = Write-MySql "GRANT SELECT ON nighthaven_test.characters TO 'grease_monkey_world'@'127.0.0.1';" }
        Assert-Check 'Managed discovery readiness recovers when roster access returns' (Wait-ManagedDiscoveryStatus 'ready' 200)
    }
    finally {
        if (!$managed.Process.HasExited) { Stop-WithInput $managed }
    }
    $null = Write-MySql @'
ALTER USER 'nh_gm_status_fixture'@'127.0.0.1' ACCOUNT UNLOCK;
INSERT INTO nighthaven_accounts.gm_authorizations (account_id, world_id, status, authorization_version)
SELECT account_id, 'grease_monkey', 'active', 9 FROM nighthaven_accounts.accounts WHERE username='StationFixture';
INSERT INTO nighthaven_accounts.gm_role_capabilities (capability) VALUES ('gm.npc.capture');
'@
    $accountRef = Write-MySql "SELECT HEX(account_id) FROM nighthaven_accounts.accounts WHERE username='StationFixture';"
    $nativeOperator = Join-Path $root 'native-operator.yaml'
    [IO.File]::WriteAllText($nativeOperator, [IO.File]::ReadAllText($OperatorPath).Replace("account_ref: 'A1'", "account_ref: '$accountRef'"))
    Add-Content -LiteralPath $config -Value "`nfeatures: { native_commands: { enabled: true, gm_enabled: true } }"
    $settings.NIGHTHAVEN_OPERATOR_PFX_PASSWORD = $CertificatePassword
    $settings.NIGHTHAVEN_GM_STATUS_FIXTURE_PASSWORD = $GmReaderPassword
    $managedArguments += @('--operator-auth', $nativeOperator)
    $managed = Start-TestProcess $Dotnet $managedArguments $settings
    try {
        if (!(Wait-ManagedDiscoveryStatus 'ready' 200)) { throw 'The managed native command world did not become ready.' }
        $marker = Join-Path $root 'native-duty-request.txt'
        $game = Start-TestProcess $Dotnet @($probe, '--database-fixture', "$lobbyPort", "$managedSelectedPort", 'native-gm') @{
            NIGHTHAVEN_DISCOVERY_TEST_USERNAME = 'StationFixture'
            NIGHTHAVEN_DISCOVERY_TEST_PASSWORD = 'DisposableTest12345'
            NIGHTHAVEN_DISCOVERY_TEST_NATIVE_APPROVAL = $marker
        }
        $wait = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path -LiteralPath $marker)) {
            if ($game.Process.HasExited -or $wait.Elapsed.TotalSeconds -gt 8) {
                if ($game.Process.HasExited) { throw "Native GM UDP fixture failed: $((Wait-TestProcess $game).Error)" }
                throw 'Timed out waiting for a native duty request.'
            }
            Start-Sleep -Milliseconds 50
        }
        $passkeyFixture = Join-Path $repo 'tests/fixtures/operator_passkey.py'
        $approval = Wait-TestProcess (Start-TestProcess $PythonPath @('-B', $passkeyFixture, "$OperatorPort", $marker, 'native'))
        if ($approval.Code -ne 0) { throw "Native GM approval fixture failed: $($approval.Error)" }
        [IO.File]::WriteAllText("$marker.approved", '')
        $gameResult = Wait-TestProcess $game
        if ($gameResult.Code -ne 0) { throw "Native GM UDP fixture failed: $($gameResult.Error)" }
        Assert-Check 'Managed native GM commands require account-matched HTTPS and WebAuthn approval for this game session' (
            $gameResult.Output.Contains('stages validated city staff')
        )
    }
    finally {
        if (!$managed.Process.HasExited) { Stop-WithInput $managed }
    }
    foreach ($port in @($lobbyPort, $managedSelectedPort)) {
        $socket = [Net.Sockets.Socket]::new($loopback.AddressFamily, [Net.Sockets.SocketType]::Dgram, [Net.Sockets.ProtocolType]::Udp)
        try {
            $socket.ExclusiveAddressUse = $true
            $socket.Bind([Net.IPEndPoint]::new($loopback, $port))
        }
        finally { $socket.Dispose() }
    }
    Assert-Check 'Stopping managed Release releases both discovery UDP sockets' ($managed.Process.HasExited)
}
