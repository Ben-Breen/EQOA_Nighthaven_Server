#Requires -Version 7.2
param(
    [string]$Dotnet = 'dotnet',
    [string]$MySqlBin = 'C:/WAMP/bin/mysql/mysql8.4.7/bin',
    [switch]$InteractiveCreate
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cli = Join-Path $repo 'tools/Nighthaven.GmProvisioning/bin/Release/net10.0/nighthaven-gm.dll'
$accountCli = Join-Path $repo 'tools/Nighthaven.Accounts.Cli/bin/Release/net10.0/nighthaven-accounts.dll'
$mysqlBase = Split-Path -Parent (Resolve-Path -LiteralPath $MySqlBin).Path
$exe = if ($IsWindows) { '.exe' } else { '' }
$mysqld = Join-Path $MySqlBin "mysqld$exe"
$mysql = Join-Path $MySqlBin "mysql$exe"
$mysqladmin = Join-Path $MySqlBin "mysqladmin$exe"
foreach ($file in @($cli, $mysqld, $mysql, $mysqladmin)) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing test input: $file" }
}
if ($InteractiveCreate -and !(Test-Path -LiteralPath $accountCli -PathType Leaf)) {
    throw 'Build Nighthaven.Accounts.Cli in Release before the interactive check.'
}

$tempBase = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$root = Join-Path $tempBase ('nighthaven-gm-tests-' + [Guid]::NewGuid().ToString('N'))
$data = Join-Path $root 'data'
$caFile = Join-Path $root 'ca.pem'
$certFile = Join-Path $root 'server.pem'
$keyFile = Join-Path $root 'server-key.pem'
$clientPfx = Join-Path $root 'operator.pfx'
$rootOptions = Join-Path $root 'root.cnf'
$operatorOptions = Join-Path $root 'operator.cnf'
$initFile = Join-Path $root 'root-init.sql'
$utf8 = [Text.UTF8Encoding]::new($false)
$rootPassword = [Guid]::NewGuid().ToString('N')
$operatorPassword = [Guid]::NewGuid().ToString('N')
$operator = 'nh_gm_ops'
$otherOperator = 'nh_gm_beta'
$checks = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()

function Assert-Check([string]$Label, [bool]$Passed) {
    if (!$Passed) { throw "Failed check: $Label" }
    $checks.Add($Label)
    Write-Host "PASS $Label"
}

function Start-Child([string]$Binary, [string[]]$Arguments, [string]$InputText, [hashtable]$Environment = @{}) {
    $start = [Diagnostics.ProcessStartInfo]::new($Binary)
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardInputEncoding = $utf8
    $start.StandardOutputEncoding = $utf8
    $start.StandardErrorEncoding = $utf8
    foreach ($name in @($start.Environment.Keys)) {
        if ($name -like 'MYSQL_*' -or $name -like 'NIGHTHAVEN_GM_DB_*') {
            $null = $start.Environment.Remove($name)
        }
    }
    foreach ($entry in $Environment.GetEnumerator()) { $start.Environment[$entry.Key] = $entry.Value }
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($start)
    $children.Add($process)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if ($InputText) { $process.StandardInput.WriteLine($InputText) }
    $process.StandardInput.Close()
    return @{ Process = $process; Output = $stdout; Error = $stderr }
}

function Wait-Child($Child, [int]$TimeoutMs = 15000) {
    if (!$Child.Process.WaitForExit($TimeoutMs)) { throw 'A test process timed out.' }
    return @{
        Code = $Child.Process.ExitCode
        Output = $Child.Output.GetAwaiter().GetResult().TrimEnd()
        Error = $Child.Error.GetAwaiter().GetResult().TrimEnd()
    }
}

function New-TestCertificate {
    $caKey = [Security.Cryptography.RSA]::Create(2048)
    $serverKey = [Security.Cryptography.RSA]::Create(2048)
    $clientKey = [Security.Cryptography.RSA]::Create(2048)
    $sha256 = [Security.Cryptography.HashAlgorithmName]::SHA256
    $pkcs1 = [Security.Cryptography.RSASignaturePadding]::Pkcs1
    $now = [DateTimeOffset]::UtcNow
    try {
        $caRequest = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
            'CN=Nighthaven GM test CA', $caKey, $sha256, $pkcs1)
        $caRequest.CertificateExtensions.Add(
            [Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($true, $false, 0, $true))
        $caRequest.CertificateExtensions.Add(
            [Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new('KeyCertSign', $true))
        $ca = $caRequest.CreateSelfSigned($now.AddHours(-1), $now.AddDays(1))
        $serverRequest = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
            'CN=Nighthaven GM test MySQL', $serverKey, $sha256, $pkcs1)
        $names = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
        $names.AddIPAddress([Net.IPAddress]::Loopback)
        $serverRequest.CertificateExtensions.Add($names.Build())
        $certificate = $serverRequest.Create($ca, $now.AddMinutes(-5), $now.AddHours(1), [byte[]]@(1))
        [IO.File]::WriteAllText($caFile, $ca.ExportCertificatePem(), $utf8)
        [IO.File]::WriteAllText($certFile, $certificate.ExportCertificatePem(), $utf8)
        [IO.File]::WriteAllText($keyFile, $serverKey.ExportRSAPrivateKeyPem(), $utf8)
        $clientRequest = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
            'CN=Nighthaven GM certificate operator', $clientKey, $sha256, $pkcs1)
        $clientCert = $clientRequest.Create($ca, $now.AddMinutes(-5), $now.AddHours(1), [byte[]]@(2))
        $clientWithKey = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::CopyWithPrivateKey($clientCert, $clientKey)
        [IO.File]::WriteAllBytes($clientPfx, $clientWithKey.Export('Pfx', $operatorPassword))
    }
    finally {
        if ($certificate) { $certificate.Dispose() }
        if ($ca) { $ca.Dispose() }
        if ($clientWithKey) { $clientWithKey.Dispose() }
        if ($clientCert) { $clientCert.Dispose() }
        $clientKey.Dispose()
        $caKey.Dispose()
        $serverKey.Dispose()
    }
}

function Write-ClientOptions([string]$Path, [string]$Username, [string]$Password) {
    [IO.File]::WriteAllLines($Path, @('[client]', 'host=127.0.0.1', "port=$port", 'protocol=TCP',
        "user=$Username", "password=$Password", 'ssl-mode=VERIFY_IDENTITY', ('ssl-ca=' + ($caFile -replace '\\', '/'))), $utf8)
}

function Invoke-MySql([string]$Sql, [string]$Source, [string]$Options = $rootOptions) {
    $arguments = @("--defaults-file=$Options", '--no-login-paths', '--batch', '--raw', '--skip-column-names',
        '--skip-reconnect', '--connect-timeout=2', '--default-character-set=utf8mb4')
    if ($Source) { $arguments += "--execute=source $Source" }
    return (Wait-Child (Start-Child $mysql $arguments $Sql))
}

function Write-MySql([string]$Sql, [string]$Source) {
    $result = Invoke-MySql -Sql $Sql -Source $Source
    if ($result.Code -ne 0) {
        $errorNumber = [regex]::Match($result.Error, 'ERROR \d+').Value
        throw "Disposable MySQL fixture failed ($errorNumber)."
    }
    return $result.Output
}

function Invoke-Tool([string]$InputText, [hashtable]$Overrides = @{}) {
    $variables = $toolEnvironment.Clone()
    foreach ($entry in $Overrides.GetEnumerator()) { $variables[$entry.Key] = $entry.Value }
    $result = Wait-Child (Start-Child $Dotnet @($cli) $InputText $variables)
    if (($result.Output + $result.Error).Contains($operatorPassword)) { throw 'The CLI echoed an operator secret.' }
    return $result
}

function Invoke-Grant([string]$Username, [string]$World = 'nighthaven', [hashtable]$Overrides = @{}) {
    return (Invoke-Tool "1`n$World`n$Username`nNH-100`nyes" $Overrides)
}

function Invoke-CreateCall([string]$Username, [string]$RequestId, [string]$Verifier) {
    $statement = "CALL nighthaven_accounts.provision_verified_gm(" +
        "'$serverUuid', UNHEX('$RequestId'), 'create', '$Username', 'nighthaven', 'NH-200', '$Verifier');"
    return (Invoke-MySql -Sql $statement -Options $operatorOptions)
}

function Stop-TestServer {
    $shutdown = Wait-Child (Start-Child $mysqladmin @("--defaults-file=$rootOptions", '--no-login-paths', 'shutdown'))
    if ($shutdown.Code -ne 0 -or !$server.Process.WaitForExit(15000)) { throw 'Disposable MySQL did not shut down cleanly.' }
}

try {
    $null = New-Item -ItemType Directory -Path $root
    New-TestCertificate
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $listener.Start()
        $port = $listener.LocalEndpoint.Port
    }
    finally { $listener.Stop() }

    $initialize = @('--no-defaults', '--initialize-insecure', "--basedir=$mysqlBase", "--datadir=$data")
    if ($IsWindows) { $initialize += '--console' }
    $initial = Wait-Child (Start-Child $mysqld $initialize) 45000
    if ($initial.Code -ne 0) { throw 'MySQL failed to initialize the disposable data directory.' }

    [IO.File]::WriteAllText($initFile, "ALTER USER 'root'@'localhost' IDENTIFIED BY '$rootPassword';", $utf8)
    Write-ClientOptions $rootOptions 'root' $rootPassword
    Write-ClientOptions $operatorOptions $operator $operatorPassword
    $arguments = @('--no-defaults', "--basedir=$mysqlBase", "--datadir=$data", '--bind-address=127.0.0.1',
        "--port=$port", '--mysqlx=OFF', '--require-secure-transport=ON', '--skip-log-bin', '--event-scheduler=OFF',
        "--ssl-ca=$caFile", "--ssl-cert=$certFile", "--ssl-key=$keyFile", "--init-file=$initFile")
    if ($IsWindows) { $arguments += '--console' }
    $server = Start-Child $mysqld $arguments
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($server.Process.HasExited) { throw 'The disposable MySQL server exited before becoming ready.' }
        $probe = Invoke-MySql 'SELECT @@server_uuid, @@port, @@datadir;'
        if ($probe.Code -eq 0) { break }
        Start-Sleep -Milliseconds 250
    } while ($deadline.Elapsed.TotalSeconds -lt 25)
    if ($probe.Code -ne 0) {
        $errorNumber = [regex]::Match($probe.Error, 'ERROR \d+').Value
        throw "The disposable MySQL server did not accept a verified TLS connection ($errorNumber)."
    }
    $serverUuid, $actualPort, $actualData = $probe.Output -split '\t', 3
    if ($serverUuid -notmatch '^[0-9a-f-]{36}$' -or $actualPort -ne $port -or
        [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($actualData)) -ne $data) {
        throw 'The MySQL connection does not match the disposable test target.'
    }
    $verifiedTestTarget = $true
    Remove-Item -LiteralPath $initFile

    Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/create_nighthaven_accounts.sql') -Destination (Join-Path $root 'accounts.sql')
    Copy-Item -LiteralPath (Join-Path $repo 'deployment/mysql/add_gm_provisioning.sql') -Destination (Join-Path $root 'gm.sql')
    $null = Write-MySql -Source 'accounts.sql'
    $null = Write-MySql -Source 'gm.sql'
    $verifier = '$argon2id$v=19$m=19456,t=2,p=1$AQIDBAUGBwgJCgsMDQ4PEA$AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA'
    $null = Write-MySql @"
USE nighthaven_accounts;
INSERT INTO accounts (account_id, username, enabled) VALUES
    (_binary'operator-one', 'Existing Operator', TRUE),
    (_binary'operator-two', 'Beta Operator', TRUE),
    (_binary'get-gm', ' Ålpha GM ', TRUE),
    (_binary'other-player', ' Alpha GM ', TRUE),
    (_binary'disabled', 'Disabled Account', FALSE),
    (_binary'unenrolled', 'Unenrolled Account', TRUE);
INSERT INTO account_credentials (account_id, password_hash) VALUES
    (_binary'get-gm', '$verifier'), (_binary'other-player', '$verifier'), (_binary'disabled', '$verifier');
INSERT INTO gm_provisioning_operators (mysql_username, account_id) VALUES
    ('$operator', _binary'operator-one'), ('$otherOperator', _binary'operator-two');
INSERT INTO gm_provisioning_scopes (mysql_username, world_id) VALUES
    ('$operator', 'nighthaven'), ('$otherOperator', 'grease_monkey');
CREATE USER '$operator'@'localhost' IDENTIFIED BY '$operatorPassword',
    '$otherOperator'@'localhost' IDENTIFIED BY '$operatorPassword',
    '$operator@alias'@'localhost' IDENTIFIED BY '$operatorPassword',
    'nh_gm_reader'@'localhost' IDENTIFIED BY '$operatorPassword' REQUIRE SSL;
GRANT EXECUTE ON PROCEDURE provision_verified_gm
    TO '$operator'@'localhost', '$otherOperator'@'localhost', '$operator@alias'@'localhost';
GRANT EXECUTE ON PROCEDURE get_gm_provisioning_receipt
    TO '$operator'@'localhost', '$otherOperator'@'localhost';
GRANT SELECT ON active_gm_authorizations TO 'nh_gm_reader'@'localhost';
"@
    $null = Write-MySql @"
CREATE USER 'nighthaven_gm_provisioning'@'127.0.0.1'
    IDENTIFIED BY '$operatorPassword' REQUIRE SSL;
"@
    $greaseScript = [IO.File]::ReadAllText((Join-Path $repo 'deployment/mysql/grant_grease_monkey_gm_provisioning.sql'))
    $withoutMapping = Write-MySql $greaseScript
    $alreadyMapped = Write-MySql ($greaseScript.Replace('SET @gm_operator_username = NULL;', "SET @gm_operator_username = 'Existing Operator';"))
    Assert-Check 'The Grease-Monkey setup explains missing and conflicting operator mappings' (
        $withoutMapping -match '(?m)^SET_OPERATOR_USERNAME\s' -and
        $alreadyMapped -match '(?m)^SHARED_ACCOUNT_MAPPED_TO_ANOTHER_LOGIN\s'
    )
    $greaseScript = $greaseScript.Replace('SET @gm_operator_username = NULL;', "SET @gm_operator_username = 'Grease Operator';")
    $missingOperator = Write-MySql $greaseScript
    Assert-Check 'A missing Grease-Monkey operator is created only after explicit opt-in' (
        $missingOperator -match '(?m)^SHARED_ACCOUNT_NOT_FOUND\s'
    )
    $greaseScript = $greaseScript.Replace('SET @gm_create_operator_identity = FALSE;', 'SET @gm_create_operator_identity = TRUE;')
    $greaseGrants = Write-MySql $greaseScript
    $null = Write-MySql $greaseScript
    Assert-Check 'The bootstrap creates one operator identity with neither a game credential nor a GM grant' (
        (Write-MySql @'
SELECT CONCAT_WS(':', COUNT(*), COUNT(c.account_id), COUNT(g.account_id))
FROM nighthaven_accounts.accounts AS a
LEFT JOIN nighthaven_accounts.account_credentials AS c USING (account_id)
LEFT JOIN nighthaven_accounts.gm_authorizations AS g USING (account_id)
WHERE a.username = 'Grease Operator' AND a.enabled = TRUE;
'@) -eq '1:0:0'
    )
    Assert-Check 'The local provisioning script grants both routines and only the Grease-Monkey world scope' (
        $greaseGrants -match 'GRANT EXECUTE ON PROCEDURE.*provision_verified_gm' -and
        $greaseGrants -match 'GRANT EXECUTE ON PROCEDURE.*get_gm_provisioning_receipt' -and
        $greaseGrants -match '(?m)^READY\s' -and
        (Write-MySql "SELECT world_id FROM nighthaven_accounts.gm_provisioning_scopes WHERE mysql_username='nighthaven_gm_provisioning';") -eq 'grease_monkey'
    )
    $toolEnvironment = @{
        NIGHTHAVEN_GM_DB_HOST = '127.0.0.1'
        NIGHTHAVEN_GM_DB_PORT = "$port"
        NIGHTHAVEN_GM_DB_CA = $caFile
        NIGHTHAVEN_GM_DB_SERVER_UUID = $serverUuid
        NIGHTHAVEN_GM_DB_USER = $operator
        NIGHTHAVEN_GM_DB_PASSWORD = $operatorPassword
    }
    $beta = @{ NIGHTHAVEN_GM_DB_USER = $otherOperator }
    $auditCount = 'SELECT COUNT(*) FROM nighthaven_accounts.gm_provisioning_audit;'
    $playerGm = @'
SELECT CONCAT_WS(':', COUNT(*), COUNT(DISTINCT world_id), MIN(world_id),
    MIN(role), MIN(authorization_version))
FROM nighthaven_accounts.active_gm_authorizations WHERE account_id = _binary'get-gm';
'@

    $cancel = Invoke-Tool "1`nnighthaven`n Ålpha GM `nNH-100`nno"
    Assert-Check 'Cancellation writes no audit receipt' ($cancel.Code -eq 1 -and (Write-MySql $auditCount) -eq '0')

    $grant = Invoke-Tool "?`n1`nunknown`nnighthaven`n åLPHA gm `nNH-100`nyes"
    $requestId = [regex]::Match($grant.Output, 'Request ID: ([0-9a-f]{32})').Groups[1].Value
    if ($grant.Code -ne 0) { throw "CLI grant failed with exit $($grant.Code): $($grant.Error)" }
    Assert-Check 'The CLI re-prompts and grants the matching existing account' (
        $grant.Output -match 'Invalid answer' -and $grant.Output -match 'Success: granted Verified GM status' -and
        $requestId.Length -eq 32 -and (Write-MySql $playerGm) -eq '6:1:nighthaven:game_master:1'
    )

    $receipt = Invoke-Tool "3`n$requestId"
    Assert-Check 'The operator can recover its own committed receipt' (
        $receipt.Code -eq 0 -and $receipt.Output -match "world nighthaven, request $requestId"
    )
    $otherReceipt = Invoke-Tool "3`n$requestId" $beta
    Assert-Check 'A different operator cannot recover the receipt' ($otherReceipt.Code -eq 1 -and $otherReceipt.Error -match 'no committed receipt')
    $audit = Write-MySql @"
SELECT CONCAT_WS(':', actor_account_id, target_account_id, outcome, world_id, approval_ref)
FROM nighthaven_accounts.gm_provisioning_audit WHERE request_id = UNHEX('$requestId');
"@
    Assert-Check 'The durable record links the operator, account, world and approval' ($audit -eq 'operator-one:get-gm:granted:nighthaven:NH-100')

    $repeat = Invoke-Grant ' Ålpha GM '
    Assert-Check 'Re-granting an active scope leaves the grant and credentials intact' (
        $repeat.Code -eq 0 -and $repeat.Output -match 'already has Verified GM status' -and
        (Write-MySql $playerGm) -eq '6:1:nighthaven:game_master:1' -and
        (Write-MySql "SELECT password_hash FROM nighthaven_accounts.account_credentials WHERE account_id = _binary'get-gm';") -ceq $verifier
    )

    $blockedScope = Invoke-Grant ' Ålpha GM ' 'grease_monkey'
    $self = Invoke-Grant 'Existing Operator'
    $missing = Invoke-Grant 'Missing Account'
    $disabled = Invoke-Grant 'Disabled Account'
    $unenrolled = Invoke-Grant 'Unenrolled Account'
    $alias = Invoke-Grant ' Alpha GM ' -Overrides @{ NIGHTHAVEN_GM_DB_USER = "$operator@alias" }
    Assert-Check 'MySQL rejects out-of-scope grants, alias identities, self-grants and ineligible accounts' (
        $blockedScope.Code -eq 1 -and $blockedScope.Error -match 'provisioning permission for that world' -and
        $alias.Code -eq 1 -and $alias.Error -match 'provisioning permission for that world' -and
        $self.Code -eq 1 -and $self.Error -match 'own account' -and
        $missing.Code -eq 1 -and $missing.Error -match 'does not exist' -and
        $disabled.Code -eq 1 -and $disabled.Error -match 'disabled or has no enrolled credential' -and
        $unenrolled.Code -eq 1 -and $unenrolled.Error -match 'disabled or has no enrolled credential' -and
        (Write-MySql $auditCount) -eq '2'
    )

    $wrongServer = Invoke-Grant ' Alpha GM ' -Overrides @{ NIGHTHAVEN_GM_DB_SERVER_UUID = [Guid]::NewGuid().ToString('D') }
    $wrongHost = Invoke-Grant ' Alpha GM ' -Overrides @{ NIGHTHAVEN_GM_DB_HOST = 'localhost' }
    Assert-Check 'A mismatched server UUID or TLS hostname prevents writes' (
        $wrongServer.Code -eq 1 -and $wrongServer.Error -match 'server UUID' -and
        $wrongHost.Code -eq 1 -and (Write-MySql $auditCount) -eq '2'
    )
    $directWrite = Invoke-MySql -Options $operatorOptions -Sql 'UPDATE nighthaven_accounts.gm_authorizations SET status = "revoked";'
    $directRead = Invoke-MySql -Options $operatorOptions -Sql 'SELECT * FROM nighthaven_accounts.account_credentials;'
    Assert-Check 'The provisioning login has routine access and cannot read verifiers or edit grants directly' (
        $directWrite.Code -ne 0 -and $directRead.Code -ne 0
    )

    $readerOptions = Join-Path $root 'reader.cnf'
    Write-ClientOptions $readerOptions 'nh_gm_reader' $operatorPassword
    $reader = Invoke-MySql -Options $readerOptions -Sql $playerGm
    $readerCall = Invoke-Tool "3`n$requestId" @{ NIGHTHAVEN_GM_DB_USER = 'nh_gm_reader' }
    Assert-Check 'The authorization reader can see capabilities and cannot call the provisioning routines' (
        $reader.Code -eq 0 -and $reader.Output -eq '6:1:nighthaven:game_master:1' -and $readerCall.Code -eq 1
    )

    $betaGrant = Invoke-Grant ' Alpha GM ' 'grease_monkey' $beta
    Assert-Check 'Grease-Monkey grants stay in that world and the account username remains accent-sensitive' (
        $betaGrant.Code -eq 0 -and (Write-MySql @'
SELECT GROUP_CONCAT(DISTINCT world_id)
FROM nighthaven_accounts.active_gm_authorizations WHERE account_id = _binary'other-player';
'@) -eq 'grease_monkey'
    )

    $createId = [Guid]::NewGuid().ToString('N')
    $create = Invoke-CreateCall 'Fresh GM' $createId $verifier
    if ($create.Code -ne 0) {
        $errorNumber = [regex]::Match($create.Error, 'ERROR \d+').Value
        throw "Verified GM creation routine failed ($errorNumber)."
    }
    $createdRows = Write-MySql @'
SELECT CONCAT_WS(':', OCTET_LENGTH(a.account_id), a.enabled, g.status, g.world_id, audit.outcome)
FROM nighthaven_accounts.accounts AS a
JOIN nighthaven_accounts.account_credentials AS c USING (account_id)
JOIN nighthaven_accounts.gm_authorizations AS g USING (account_id)
JOIN nighthaven_accounts.gm_provisioning_audit AS audit ON audit.target_account_id = a.account_id
WHERE a.username = 'Fresh GM';
'@
    Assert-Check 'Creating a Verified GM commits the account, credential, world grant and receipt together' (
        $create.Output -match '^created\s+[A-F0-9]{32}\s+nighthaven$' -and $createdRows -eq '16:1:active:nighthaven:created'
    )
    $duplicate = Invoke-CreateCall 'FRESH GM' ([Guid]::NewGuid().ToString('N')) $verifier
    $rollback = Invoke-CreateCall 'Must Roll Back' $createId $verifier
    $badVerifier = Invoke-CreateCall 'Invalid Verifier' ([Guid]::NewGuid().ToString('N')) 'not-a-verifier'
    Assert-Check 'Duplicate names, malformed credentials and an audit-write collision leave no partial account' (
        $duplicate.Error -match 'ERROR 60004' -and $rollback.Error -match 'ERROR 1062' -and $badVerifier.Error -match 'ERROR 60002' -and
        (Write-MySql 'SELECT COUNT(*) FROM nighthaven_accounts.accounts;') -eq '8' -and
        (Write-MySql 'SELECT COUNT(*) FROM nighthaven_accounts.account_credentials;') -eq '4' -and
        (Write-MySql 'SELECT COUNT(*) FROM nighthaven_accounts.gm_authorizations;') -eq '3' -and
        (Write-MySql $auditCount) -eq '4'
    )

    $null = Write-MySql "UPDATE nighthaven_accounts.gm_authorizations SET status = 'suspended', authorization_version = 2 WHERE account_id = _binary'get-gm';"
    $suspended = Invoke-Grant ' Ålpha GM '
    Assert-Check 'Suspension removes active capabilities and the provisioner cannot undo it' (
        $suspended.Code -eq 1 -and $suspended.Error -match 'suspended or revoked' -and
        (Write-MySql $playerGm) -eq '0:0' -and (Write-MySql $auditCount) -eq '4'
    )
    $redirectedCreate = Invoke-Tool "2`nnighthaven`nRedirected GM`nNH-300`nyes"
    Assert-Check 'Creation requires an interactive terminal for the hidden password' (
        $redirectedCreate.Code -eq 2 -and $redirectedCreate.Error -match 'private interactive terminal'
    )

    $concurrentInput = "1`ngrease_monkey`nFresh GM`nNH-400`nyes"
    $concurrentEnvironment = $toolEnvironment.Clone()
    $concurrentEnvironment.NIGHTHAVEN_GM_DB_USER = $otherOperator
    $first = Start-Child $Dotnet @($cli) $concurrentInput $concurrentEnvironment
    $second = Start-Child $Dotnet @($cli) $concurrentInput $concurrentEnvironment
    $concurrent = @((Wait-Child $first), (Wait-Child $second))
    Assert-Check 'Concurrent grants leave one authorization per account and world' (
        @($concurrent | Where-Object { $_.Output -match 'Success: granted Verified GM status' }).Count -eq 1 -and
        @($concurrent | Where-Object { $_.Code -ne 0 -and $_.Error -notmatch 'write conflicted' }).Count -eq 0 -and
        (Write-MySql @'
SELECT COUNT(*) FROM nighthaven_accounts.gm_authorizations AS g
JOIN nighthaven_accounts.accounts AS a USING (account_id)
WHERE a.username = 'Fresh GM' AND g.world_id = 'grease_monkey' AND g.status = 'active';
'@) -eq '1'
    )

    $sessionStart = (Write-MySql "SHOW GLOBAL STATUS LIKE 'Connections';") -split '\t'
    $multiple = Invoke-Tool "1`nnighthaven`nMissing Account`nNH-500`nyes`n1`nnighthaven`nFresh GM`nNH-501`nyes`n3`n$createId`nexit`n1"
    $sessionEnd = (Write-MySql "SHOW GLOBAL STATUS LIKE 'Connections';") -split '\t'
    Assert-Check 'A rejected request, a grant and a receipt share one login until exit' (
        $multiple.Code -eq 1 -and $multiple.Error -match 'does not exist' -and
        $multiple.Output -match 'already has Verified GM status' -and $multiple.Output -match "request $createId" -and
        $multiple.Output -match 'Session closed\.$' -and ([long]$sessionEnd[1] - [long]$sessionStart[1]) -eq 2 -and
        $multiple.Output -notmatch '\x1b' -and $multiple.Error -notmatch '\x1b'
    )

    $null = Write-MySql @"
USE nighthaven_accounts;
CREATE USER 'nh_gm_cert'@'localhost' IDENTIFIED BY ''
    REQUIRE ISSUER '/CN=Nighthaven GM test CA' AND SUBJECT '/CN=Nighthaven GM certificate operator';
INSERT INTO accounts (account_id, username, enabled)
    VALUES (_binary'cert-operator', 'Certificate Operator', TRUE);
INSERT INTO gm_provisioning_operators (mysql_username, account_id)
    VALUES ('nh_gm_cert', _binary'cert-operator');
INSERT INTO gm_provisioning_scopes (mysql_username, world_id)
    VALUES ('nh_gm_cert', 'nighthaven');
GRANT EXECUTE ON PROCEDURE provision_verified_gm TO 'nh_gm_cert'@'localhost';
"@
    $cert = Invoke-Grant 'Fresh GM' -Overrides @{
        NIGHTHAVEN_GM_DB_USER = 'nh_gm_cert'
        NIGHTHAVEN_GM_DB_PASSWORD = ''
        NIGHTHAVEN_GM_DB_CLIENT_PFX = $clientPfx
        NIGHTHAVEN_GM_DB_CLIENT_PFX_PASSWORD = $operatorPassword
    }
    $withoutCert = Invoke-Grant 'Fresh GM' -Overrides @{
        NIGHTHAVEN_GM_DB_USER = 'nh_gm_cert'
        NIGHTHAVEN_GM_DB_PASSWORD = ''
    }
    if ($cert.Code -ne 0) { throw "Certificate session failed: $($cert.Error)" }
    Assert-Check 'A MySQL account bound to its client certificate grants without a database password' (
        $cert.Output -match 'already has Verified GM status' -and $withoutCert.Code -eq 1 -and
        $withoutCert.Error -match 'lacks permission'
    )

    $null = Write-MySql @"
INSERT INTO nighthaven_accounts.accounts (account_id, username, enabled)
VALUES (_binary'grease-target', 'Grease Test Target', TRUE);
INSERT INTO nighthaven_accounts.account_credentials (account_id, password_hash)
VALUES (_binary'grease-target', '$verifier');
"@
    $greaseOperator = @{ NIGHTHAVEN_GM_DB_USER = 'nighthaven_gm_provisioning' }
    $greaseRequest = Invoke-Tool "1`ngrease_monkey`nGrease Test Target`nNH-GM_Test-0000001`nyes" $greaseOperator
    if ($greaseRequest.Code -ne 0) { throw "Grease-Monkey CLI grant failed: $($greaseRequest.Error)" }
    $greaseRequestId = [regex]::Match($greaseRequest.Output, 'Request ID: ([0-9a-f]{32})').Groups[1].Value
    Assert-Check 'The Grease-Monkey provisioning login grants an eligible test account and returns a request ID' (
        $greaseRequest.Code -eq 0 -and $greaseRequest.Output -match 'granted Verified GM status' -and
        $greaseRequestId.Length -eq 32
    )
    $greaseReceipt = Invoke-Tool "3`n$greaseRequestId" $greaseOperator
    Assert-Check 'The Grease-Monkey operator can reconcile its test ticket against the committed receipt' (
        $greaseReceipt.Code -eq 0 -and $greaseReceipt.Output -match "world grease_monkey, request $greaseRequestId" -and
        (Write-MySql "SELECT approval_ref FROM nighthaven_accounts.gm_provisioning_audit WHERE request_id = UNHEX('$greaseRequestId');") -ceq 'NH-GM_Test-0000001'
    )

    if ($InteractiveCreate) {
        $authPassword = [Guid]::NewGuid().ToString('N')
        $null = Write-MySql @"
CREATE USER 'nh_test_login'@'localhost' IDENTIFIED BY '$authPassword' REQUIRE SSL;
GRANT SELECT (account_id, enabled, username) ON nighthaven_accounts.accounts TO 'nh_test_login'@'localhost';
GRANT SELECT (account_id, password_hash) ON nighthaven_accounts.account_credentials TO 'nh_test_login'@'localhost';
"@
        Write-Host 'Use option 2, world nighthaven, username Terminal GM, approval NH-300, and answer yes.'
        Write-Host 'Enter a synthetic password of at least 15 characters twice.'
        Write-Host 'After the receipt, type exit to close provisioning and verify the new login.'
        $interactiveEnvironment = $toolEnvironment.Clone()
        $interactiveEnvironment.NIGHTHAVEN_ACCOUNTS_DB_HOST = '127.0.0.1'
        $interactiveEnvironment.NIGHTHAVEN_ACCOUNTS_DB_PORT = "$port"
        $interactiveEnvironment.NIGHTHAVEN_ACCOUNTS_DB_SERVER_UUID = $serverUuid
        $interactiveEnvironment.NIGHTHAVEN_ACCOUNTS_DB_USER = 'nh_test_login'
        $interactiveEnvironment.NIGHTHAVEN_ACCOUNTS_DB_PASSWORD = $authPassword
        $savedEnvironment = @{}
        try {
            foreach ($entry in $interactiveEnvironment.GetEnumerator()) {
                $savedEnvironment[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key)
                [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value)
            }
            & $Dotnet $cli
            $createExit = $LASTEXITCODE
            if ($createExit -eq 0) {
                Write-Host 'Verify Terminal GM using the same synthetic password.'
                & $Dotnet $accountCli verify
                $verifyExit = $LASTEXITCODE
            }
        }
        finally {
            foreach ($entry in $savedEnvironment.GetEnumerator()) {
                [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value)
            }
        }
        Assert-Check 'Interactive CLI creates an active grant and the shared login verifies its password' (
            $createExit -eq 0 -and $verifyExit -eq 0 -and (Write-MySql @'
SELECT COUNT(*)
FROM nighthaven_accounts.accounts AS a
JOIN nighthaven_accounts.account_credentials AS c USING (account_id)
JOIN nighthaven_accounts.active_gm_authorizations AS g USING (account_id)
WHERE a.username = 'Terminal GM' AND g.world_id = 'nighthaven' AND LENGTH(c.password_hash) = 97;
'@) -eq '6'
        )
    }

    Stop-TestServer
    Write-Host "Passed $($checks.Count) GM provisioning checks."
}
finally {
    if ($verifiedTestTarget -and !$server.Process.HasExited) {
        try { Stop-TestServer }
        catch { Write-Warning 'Graceful shutdown of the disposable server failed.' }
    }
    foreach ($child in $children) {
        if (!$child.HasExited) {
            $child.Kill($true)
            $null = $child.WaitForExit(10000)
        }
        $child.Dispose()
    }
    if (Test-Path -LiteralPath $root) {
        $resolvedRoot = (Resolve-Path -LiteralPath $root).Path
        if ($resolvedRoot -ne $root -or (Split-Path -Parent $resolvedRoot) -ne $tempBase) {
            throw 'Unexpected test directory location during cleanup.'
        }
        for ($attempt = 1; $attempt -le 5; $attempt++) {
            try {
                Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
                break
            }
            catch {
                if ($attempt -eq 5) { Write-Warning "Could not clean up the disposable test directory: $resolvedRoot" }
                else { Start-Sleep -Milliseconds 300 }
            }
        }
    }
}
