# Requires PowerShell 7 and a Release build of Nighthaven.World.
param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cli = Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll'
$worlds = Join-Path $repo 'config/local-development/worlds'
if (!(Test-Path -LiteralPath $cli -PathType Leaf)) {
    throw 'Build Nighthaven.World in Release before running these tests.'
}

$nighthaven = 'nighthaven_dev'
$greaseMonkey = 'grease_monkey_dev'
$firstToken = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$secondToken = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$checks = [Collections.Generic.List[string]]::new()
$handler = [Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$handler.AllowAutoRedirect = $false
$http = [Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(2)

function Assert-Directory([string]$Label, [bool]$Passed) {
    if (!$Passed) { throw "Failed test: $Label" }
    $checks.Add($Label)
}

function Start-Directory([string]$First, [string]$Second, [string]$Inventory = $worlds) {
    $reservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $reservation.Start()
        $port = $reservation.LocalEndpoint.Port
    }
    finally {
        $reservation.Stop()
    }

    $start = [Diagnostics.ProcessStartInfo]::new($Dotnet)
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in @($cli, '--run-directory', $Inventory, '--directory-port', $port)) {
        $start.ArgumentList.Add([string]$argument)
    }
    $null = $start.Environment.Remove('NIGHTHAVEN_LOG_LEVEL')
    $null = $start.Environment.Remove('NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN')
    $null = $start.Environment.Remove('NIGHTHAVEN_DIRECTORY_TOKEN_NIGHTHAVEN_DEV')
    $null = $start.Environment.Remove('NIGHTHAVEN_DIRECTORY_TOKEN_GREASE_MONKEY_DEV')
    if ($First) { $start.Environment['NIGHTHAVEN_DIRECTORY_TOKEN_NIGHTHAVEN_DEV'] = $First }
    if ($Second) { $start.Environment['NIGHTHAVEN_DIRECTORY_TOKEN_GREASE_MONKEY_DEV'] = $Second }

    $process = [Diagnostics.Process]::Start($start)
    $processes.Add($process)
    return @{
        Process = $process
        Port = $port
        Output = $process.StandardOutput.ReadToEndAsync()
        Error = $process.StandardError.ReadToEndAsync()
    }
}

function Invoke-DirectoryRequest(
    $Directory, [string]$Method = 'GET', [string]$World = '', [string]$Token = '', [string]$Instance = '',
    [string]$Listener = ''
) {
    $route = '/internal/worlds'
    if ($World) { $route += '/' + $World }
    $url = "http://127.0.0.1:$($Directory.Port)$route"
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), $url)
    try {
        if ($Token) {
            $request.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token)
        }
        if ($Instance) { $request.Headers.Add('X-Nighthaven-Instance', $Instance) }
        if ($Method -eq 'POST' -and !$PSBoundParameters.ContainsKey('Listener')) {
            $Listener = switch ($World) {
                $nighthaven { '127.0.0.1:11071' }
                $greaseMonkey { '127.0.0.1:11072' }
            }
        }
        if ($Listener) { $request.Headers.Add('X-Nighthaven-Listener', $Listener) }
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

function Wait-Directory($Directory) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Directory.Process.HasExited) {
            throw "Directory exited before readiness with code $($Directory.Process.ExitCode)."
        }
        try {
            $result = Invoke-DirectoryRequest $Directory
            if ($result.Code -eq 200) { return $result }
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

function Test-RejectedStartup($Directory, [string]$Message) {
    if (!$Directory.Process.WaitForExit(15000)) { throw 'Rejected directory did not exit.' }
    $text = $Directory.Error.GetAwaiter().GetResult()
    return ($Directory.Process.ExitCode -ne 0 -and $text.Contains($Message) -and
        !$text.Contains($firstToken) -and !$text.Contains($secondToken))
}

try {
    $missingToken = Start-Directory $firstToken ''
    Assert-Directory 'A configured world requires a credential before directory startup' (
        Test-RejectedStartup $missingToken 'NIGHTHAVEN_DIRECTORY_TOKEN_GREASE_MONKEY_DEV'
    )
    $duplicateToken = Start-Directory $firstToken $firstToken
    Assert-Directory 'A directory credential can authorize only one world' (
        Test-RejectedStartup $duplicateToken 'Directory tokens must be distinct'
    )
    $production = Start-Directory $firstToken $secondToken (Join-Path $repo 'config/worlds')
    Assert-Directory 'Directory rejects profiles outside loopback development' (
        Test-RejectedStartup $production 'requires development worlds with IPv4 loopback listeners'
    )

    $directory = Start-Directory $firstToken $secondToken
    $first = [Guid]::NewGuid().ToString()
    $second = [Guid]::NewGuid().ToString()
    $competing = [Guid]::NewGuid().ToString()
    $empty = Wait-Directory $directory
    Assert-Directory 'The directory starts with a cache-disabled empty list' (
        $empty.NoStore -and @(ConvertFrom-Json -InputObject $empty.Body).Count -eq 0
    )
    Assert-Directory 'Unconfigured identity cannot register' (
        (Invoke-DirectoryRequest $directory POST unconfigured $firstToken $first).Code -eq 404
    )
    Assert-Directory 'Registration requires a token for the exact configured world' (
        (Invoke-DirectoryRequest $directory POST $greaseMonkey $firstToken $first).Code -eq 401 -and
        (Invoke-DirectoryRequest $directory POST $nighthaven '' $first).Code -eq 401
    )
    Assert-Directory 'Registration requires a valid instance identifier' (
        (Invoke-DirectoryRequest $directory POST $nighthaven $firstToken invalid).Code -eq 400
    )
    Assert-Directory 'Registration must match the configured listener' (
        (Invoke-DirectoryRequest $directory POST $nighthaven $firstToken $first '127.0.0.1:1').Code -eq 400 -and
        (Invoke-DirectoryRequest $directory POST $nighthaven $firstToken $first '').Code -eq 400
    )
    Assert-Directory 'Two independently authenticated instances register' (
        (Invoke-DirectoryRequest $directory POST $nighthaven $firstToken $first).Code -eq 204 -and
        (Invoke-DirectoryRequest $directory POST $greaseMonkey $secondToken $second).Code -eq 204
    )
    $list = Invoke-DirectoryRequest $directory
    $entries = @(ConvertFrom-Json -InputObject $list.Body)
    $expected = @($greaseMonkey, $nighthaven)
    Assert-Directory 'Only ready registered worlds are listed in world ID order' (
        $list.Code -eq 200 -and $list.NoStore -and ($entries.world_id -join ',') -ceq ($expected -join ',')
    )
    $lookup = Invoke-DirectoryRequest $directory GET $nighthaven
    $selected = ConvertFrom-Json -InputObject $lookup.Body
    Assert-Directory 'An internal lookup returns the configured endpoint for the selected world' (
        $lookup.Code -eq 200 -and $selected.world_id -ceq $nighthaven -and
        $selected.listener.address -ceq '127.0.0.1' -and $selected.listener.port -eq 11071
    )
    Assert-Directory 'A competing instance can neither claim nor withdraw an active lease' (
        (Invoke-DirectoryRequest $directory POST $nighthaven $firstToken $competing).Code -eq 409 -and
        (Invoke-DirectoryRequest $directory DELETE $nighthaven $firstToken $competing).Code -eq 409
    )

    Start-Sleep -Milliseconds 3200
    Assert-Directory 'The same instance can renew its lease' (
        (Invoke-DirectoryRequest $directory POST $nighthaven $firstToken $first).Code -eq 204
    )
    $expiry = [Diagnostics.Stopwatch]::StartNew()
    do {
        $expired = (Invoke-DirectoryRequest $directory GET $greaseMonkey).Code -eq 404
        if ($expired) { break }
        Start-Sleep -Milliseconds 100
    } while ($expiry.Elapsed.TotalSeconds -lt 8)
    Assert-Directory 'An unrenewed lease expires while the other world remains available' (
        $expired -and (Invoke-DirectoryRequest $directory GET $nighthaven).Code -eq 200
    )
    Assert-Directory 'A replacement can register after expiry and rejects stale withdrawals' (
        (Invoke-DirectoryRequest $directory POST $greaseMonkey $secondToken $competing).Code -eq 204 -and
        (Invoke-DirectoryRequest $directory DELETE $greaseMonkey $secondToken $second).Code -eq 409
    )
    Assert-Directory 'Graceful withdrawal removes the world immediately' (
        (Invoke-DirectoryRequest $directory DELETE $greaseMonkey $secondToken $competing).Code -eq 204 -and
        (Invoke-DirectoryRequest $directory GET $greaseMonkey).Code -eq 404
    )
}
finally {
    foreach ($process in $processes) {
        try {
            if (!$process.HasExited) {
                $process.Kill($true)
                $null = $process.WaitForExit(5000)
            }
        }
        catch [InvalidOperationException] {
            if (!$process.HasExited) { throw }
        }
        finally { $process.Dispose() }
    }
    $http.Dispose()
}

$checks | ForEach-Object { Write-Host "PASS $_" }
Write-Host "$($checks.Count) world directory checks passed."
