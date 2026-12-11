# Requires PowerShell 7 and a Release build of Nighthaven.World.
param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cli = Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll'
if (!(Test-Path -LiteralPath $cli -PathType Leaf)) {
    throw 'Build Nighthaven.World in Release before running these tests.'
}

$worlds = Join-Path $repo 'config/local-development/worlds'
$nighthaven = 'nighthaven_dev'
$greaseMonkey = 'grease_monkey_dev'
$loginVariable = 'NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN'
$nighthavenCredential = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$greaseMonkeyCredential = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$loginCredential = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$nighthavenInstance = [Guid]::NewGuid().ToString('D')
$greaseMonkeyInstance = [Guid]::NewGuid().ToString('D')
$differentInstance = [Guid]::NewGuid().ToString('D')
$account = 'Authorized_Account-2'
$accountHeader = @{ 'X-Nighthaven-Account' = $account }
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$checks = [Collections.Generic.List[string]]::new()
$handler = [Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$handler.AllowAutoRedirect = $false
$http = [Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(2)

function Assert-Handoff([string]$Label, [bool]$Passed) {
    if (!$Passed) { throw "Failed test: $Label" }
    $checks.Add($Label)
}

function Stop-TestDirectory([Diagnostics.Process]$Process) {
    try {
        if (!$Process.HasExited) {
            $Process.Kill($true)
            if (!$Process.WaitForExit(5000)) { throw 'Test directory did not stop.' }
        }
    }
    catch [InvalidOperationException] {
        if (!$Process.HasExited) { throw }
    }
}

function Start-TestDirectory([string]$Login = '') {
    $reservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $reservation.Start()
        $port = $reservation.LocalEndpoint.Port
    }
    finally { $reservation.Stop() }

    $start = [Diagnostics.ProcessStartInfo]::new($Dotnet)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in @($cli, '--run-directory', $worlds, '--directory-port', $port)) {
        $start.ArgumentList.Add([string]$argument)
    }
    $null = $start.Environment.Remove('NIGHTHAVEN_LOG_LEVEL')
    $null = $start.Environment.Remove($loginVariable)
    $start.Environment['NIGHTHAVEN_DIRECTORY_TOKEN_NIGHTHAVEN_DEV'] = $nighthavenCredential
    $start.Environment['NIGHTHAVEN_DIRECTORY_TOKEN_GREASE_MONKEY_DEV'] = $greaseMonkeyCredential
    $start.Environment['ASPNETCORE_URLS'] = "http://127.0.0.2:$port"
    if ($Login) { $start.Environment[$loginVariable] = $Login }

    $process = [Diagnostics.Process]::Start($start)
    $processes.Add($process)
    return @{
        Process = $process
        Port = $port
        Output = $process.StandardOutput.ReadToEndAsync()
        Error = $process.StandardError.ReadToEndAsync()
    }
}

function New-DirectoryRequest(
    $Directory, [string]$Path, [string]$Method = 'POST', [string]$Credential = '',
    [hashtable]$Headers = @{}
) {
    $url = "http://127.0.0.1:$($Directory.Port)/internal/worlds$Path"
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), $url)
    if ($Credential) {
        $request.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Credential)
    }
    foreach ($entry in $Headers.GetEnumerator()) {
        if (!$request.Headers.TryAddWithoutValidation($entry.Key, [string[]]$entry.Value)) {
            $request.Dispose()
            throw 'Test request could not set a required header.'
        }
    }
    return $request
}

function Invoke-DirectoryRequest(
    $Directory, [string]$Path, [string]$Method = 'POST', [string]$Credential = '',
    [hashtable]$Headers = @{}
) {
    $request = New-DirectoryRequest $Directory $Path $Method $Credential $Headers
    try {
        $response = $http.SendAsync($request).GetAwaiter().GetResult()
        try {
            return @{
                Code = [int]$response.StatusCode
                Body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                NoStore = $response.Headers.CacheControl.NoStore
            }
        }
        finally { $response.Dispose() }
    }
    finally { $request.Dispose() }
}

function Wait-TestDirectory($Directory) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Directory.Process.HasExited) {
            throw "Directory exited before readiness with code $($Directory.Process.ExitCode)."
        }
        try {
            if ((Invoke-DirectoryRequest $Directory '' GET).Code -eq 200) { return }
            throw 'Directory returned an unexpected startup status.'
        }
        catch {
            if ($_.Exception.InnerException -isnot [Net.Http.HttpRequestException] -and
                $_.Exception.InnerException -isnot [OperationCanceledException]) { throw }
        }
        Start-Sleep -Milliseconds 100
    } while ($clock.Elapsed.TotalSeconds -lt 15)
    throw 'Directory did not report readiness within 15 seconds.'
}

function Test-RejectedLoginCredential([string]$Credential) {
    $directory = Start-TestDirectory $Credential
    if (!$directory.Process.WaitForExit(15000)) { throw 'Rejected directory did not exit.' }
    $diagnostics = $directory.Error.GetAwaiter().GetResult() + $directory.Output.GetAwaiter().GetResult()
    return ($directory.Process.ExitCode -ne 0 -and !$diagnostics.Contains($Credential))
}

function Test-AlternateLoopbackBlocked($Directory) {
    $client = [Net.Sockets.TcpClient]::new()
    try {
        $client.ConnectAsync('127.0.0.2', $Directory.Port).WaitAsync([TimeSpan]::FromMilliseconds(500)).GetAwaiter().GetResult()
        return $false
    }
    catch {
        if ($_.Exception.InnerException -is [Net.Sockets.SocketException] -or
            $_.Exception.InnerException -is [TimeoutException]) { return $true }
        throw
    }
    finally { $client.Dispose() }
}

function Set-WorldLease($Directory, [string]$World, [string]$Credential, [string]$Instance, [string]$Method = 'POST') {
    $listener = if ($World -ceq $nighthaven) { '127.0.0.1:11071' } else { '127.0.0.1:11072' }
    $response = Invoke-DirectoryRequest $Directory "/$World" $Method $Credential @{
        'X-Nighthaven-Instance' = $Instance
        'X-Nighthaven-Listener' = $listener
    }
    if ($response.Code -ne 204) { throw "Lease update failed with HTTP $($response.Code)." }
}

function New-TestHandoff($Directory) {
    $response = Invoke-DirectoryRequest $Directory "/$nighthaven/handoffs" POST $loginCredential $accountHeader
    if ($response.Code -ne 201 -or !$response.NoStore) {
        throw "Handoff issuance failed with HTTP $($response.Code) or allowed caching."
    }
    $grant = ConvertFrom-Json -InputObject $response.Body
    if ($grant.handoff_token -cnotmatch '^[0-9A-F]{64}$' -or $grant.expires_in_seconds -ne 10) {
        throw 'Handoff response has an unexpected token format or lifetime.'
    }
    return $grant.handoff_token
}

try {
    $disabled = Start-TestDirectory
    Wait-TestDirectory $disabled
    Assert-Handoff 'Handoff routes are absent until a login credential is configured' (
        (Invoke-DirectoryRequest $disabled "/$nighthaven/handoffs" POST $loginCredential $accountHeader).Code -eq 404 -and
        (Invoke-DirectoryRequest $disabled "/$nighthaven/handoffs/redeem" POST $nighthavenCredential).Code -eq 404
    )
    Stop-TestDirectory $disabled.Process
    Assert-Handoff 'Malformed login credentials fail startup without being printed' (Test-RejectedLoginCredential 'test-invalid')
    Assert-Handoff 'Login credentials cannot be reused as world credentials' (Test-RejectedLoginCredential $nighthavenCredential)

    $directory = Start-TestDirectory $loginCredential
    Wait-TestDirectory $directory
    Assert-Handoff 'An inherited address setting does not expose the directory on another loopback address' (
        Test-AlternateLoopbackBlocked $directory
    )
    Assert-Handoff 'A configured but unready world cannot receive a handoff' (
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST $loginCredential $accountHeader).Code -eq 503
    )
    Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance
    Set-WorldLease $directory $greaseMonkey $greaseMonkeyCredential $greaseMonkeyInstance
    Assert-Handoff 'Only the login role can issue handoffs' (
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST '' $accountHeader).Code -eq 401 -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST $nighthavenCredential $accountHeader).Code -eq 401
    )
    Assert-Handoff 'Handoff issuance rejects malformed and duplicate account headers' (
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST $loginCredential @{ 'X-Nighthaven-Account' = 'invalid!' }).Code -eq 400 -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST $loginCredential @{ 'X-Nighthaven-Account' = @('one', 'two') }).Code -eq 400
    )
    $binaryHeader = 'X-Nighthaven-Account-Binary'
    $invalidBinaryReferences = @{
        'noncanonical binary reference' = @{ $binaryHeader = 'AB' }
        'padded binary reference' = @{ $binaryHeader = 'AA==' }
        'oversized binary reference' = @{ $binaryHeader = ('A' * 172) }
        'mixed binary and text references' = @{ $binaryHeader = 'AA'; 'X-Nighthaven-Account' = $account }
    }
    foreach ($case in $invalidBinaryReferences.GetEnumerator()) {
        $invalid = Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST $loginCredential $case.Value
        Assert-Handoff "Handoff issuance rejects $($case.Key) (HTTP $($invalid.Code))" ($invalid.Code -eq 400)
    }
    $maximumAccount = [Convert]::ToBase64String([byte[]]::new(128)).TrimEnd('=')
    $binaryGrant = Invoke-DirectoryRequest $directory "/$nighthaven/handoffs" POST $loginCredential @{ $binaryHeader = $maximumAccount }
    $binaryRedeem = Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential @{
        'X-Nighthaven-Instance' = $nighthavenInstance
        'X-Nighthaven-Handoff' = (ConvertFrom-Json -InputObject $binaryGrant.Body).handoff_token
    }
    Assert-Handoff 'Handoff redemption preserves a 128-byte binary account reference' (
        $binaryGrant.Code -eq 201 -and $binaryRedeem.Code -eq 200 -and
        (ConvertFrom-Json -InputObject $binaryRedeem.Body).account_ref_base64url -ceq $maximumAccount
    )

    $grant = New-TestHandoff $directory
    $redeem = @{
        'X-Nighthaven-Instance' = $nighthavenInstance
        'X-Nighthaven-Handoff' = $grant
    }
    $wrongWorld = $redeem.Clone()
    $wrongWorld['X-Nighthaven-Instance'] = $greaseMonkeyInstance
    $wrongInstance = $redeem.Clone()
    $wrongInstance['X-Nighthaven-Instance'] = $differentInstance
    $badGrant = $redeem.Clone()
    $badGrant['X-Nighthaven-Handoff'] = 'invalid'
    Assert-Handoff 'Redemption requires an authorized world role and valid headers' (
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $loginCredential $redeem).Code -eq 401 -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $badGrant).Code -eq 400
    )
    Assert-Handoff 'A different world or instance cannot redeem the handoff' (
        (Invoke-DirectoryRequest $directory "/$greaseMonkey/handoffs/redeem" POST $greaseMonkeyCredential $wrongWorld).Code -eq 404 -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $wrongInstance).Code -eq 404
    )
    Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance
    $accepted = Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem
    Assert-Handoff 'The renewed original lease redeems the preserved handoff for the bound account once' (
        $accepted.Code -eq 200 -and $accepted.NoStore -and
        (ConvertFrom-Json -InputObject $accepted.Body).account_id -ceq $account -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem).Code -eq 404
    )

    $redeem['X-Nighthaven-Handoff'] = New-TestHandoff $directory
    $concurrentRequests = @(
        (New-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem)
        (New-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem)
    )
    try {
        $concurrentResponses = @($concurrentRequests | ForEach-Object { $http.SendAsync($_) })
        $codes = foreach ($operation in $concurrentResponses) {
            $response = $operation.GetAwaiter().GetResult()
            try { [int]$response.StatusCode }
            finally { $response.Dispose() }
        }
        Assert-Handoff 'Concurrent redemption grants exactly one success' ((($codes | Sort-Object) -join ',') -eq '200,404')
    }
    finally { $concurrentRequests | ForEach-Object { $_.Dispose() } }

    $redeem['X-Nighthaven-Handoff'] = New-TestHandoff $directory
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalSeconds -lt 10.5) {
        Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance
        Start-Sleep -Milliseconds 1200
    }
    Assert-Handoff 'A handoff expires even while its world keeps the lease alive' (
        (Invoke-DirectoryRequest $directory "/$nighthaven" GET).Code -eq 200 -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem).Code -eq 404
    )

    $leaseClock = [Diagnostics.Stopwatch]::StartNew()
    $redeem['X-Nighthaven-Handoff'] = New-TestHandoff $directory
    do {
        $leaseExpired = (Invoke-DirectoryRequest $directory "/$nighthaven" GET).Code -eq 404
        if ($leaseExpired) { break }
        Start-Sleep -Milliseconds 100
    } while ($leaseClock.Elapsed.TotalSeconds -lt 8)
    Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance
    Assert-Handoff 'Reacquiring an expired lease rejects the old handoff for the same instance' (
        $leaseExpired -and $leaseClock.Elapsed.TotalSeconds -lt 9 -and
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem).Code -eq 404
    )

    $redeem['X-Nighthaven-Handoff'] = New-TestHandoff $directory
    Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance DELETE
    Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance
    Assert-Handoff 'Withdrawing and re-registering the same instance invalidates its earlier handoffs' (
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem).Code -eq 404
    )
    $redeem['X-Nighthaven-Handoff'] = New-TestHandoff $directory
    Set-WorldLease $directory $nighthaven $nighthavenCredential $nighthavenInstance DELETE
    Set-WorldLease $directory $nighthaven $nighthavenCredential $differentInstance
    $redeem['X-Nighthaven-Instance'] = $differentInstance
    Assert-Handoff 'A restarted world instance cannot redeem its predecessor handoff' (
        (Invoke-DirectoryRequest $directory "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem).Code -eq 404
    )
    $redeem['X-Nighthaven-Handoff'] = New-TestHandoff $directory
    Stop-TestDirectory $directory.Process
    $restarted = Start-TestDirectory $loginCredential
    Wait-TestDirectory $restarted
    Set-WorldLease $restarted $nighthaven $nighthavenCredential $differentInstance
    Assert-Handoff 'Directory restart discards every outstanding handoff' (
        (Invoke-DirectoryRequest $restarted "/$nighthaven/handoffs/redeem" POST $nighthavenCredential $redeem).Code -eq 404
    )
}
finally {
    foreach ($process in $processes) {
        try { Stop-TestDirectory $process }
        finally { $process.Dispose() }
    }
    $http.Dispose()
}

$checks | ForEach-Object { Write-Host "PASS $_" }
Write-Host "$($checks.Count) world handoff checks passed."
