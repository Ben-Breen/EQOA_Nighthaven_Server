# Requires PowerShell 7 and a Release build of Nighthaven.World.
param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cli = Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll'
if (!(Test-Path -LiteralPath $cli -PathType Leaf)) {
    throw 'Build Nighthaven.World in Release before running these tests.'
}

$tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $tempBase ('nighthaven-host-tests-' + [Guid]::NewGuid().ToString('N'))
$worlds = Join-Path $root 'worlds'
$loopback = [Net.IPAddress]::Loopback
$ports = [Collections.Generic.HashSet[int]]::new()
$sockets = [Collections.Generic.List[Net.Sockets.Socket]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$checks = [Collections.Generic.List[string]]::new()
$handler = [Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$handler.AllowAutoRedirect = $false
$http = [Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(1)
$dbProbe = [Net.Sockets.TcpListener]::new($loopback, 0)
$secretMarker = 'HostTestPasswordSentinel'

function Assert-Test([string]$Label, [bool]$Passed) {
    if (!$Passed) { throw "Failed test: $Label" }
    $checks.Add($Label)
}

function Reserve-Port([Net.Sockets.SocketType]$Type, [Net.Sockets.ProtocolType]$Protocol) {
    do {
        $socket = [Net.Sockets.Socket]::new($loopback.AddressFamily, $Type, $Protocol)
        $sockets.Add($socket)
        $socket.ExclusiveAddressUse = $true
        $socket.Bind([Net.IPEndPoint]::new($loopback, 0))
        $port = $socket.LocalEndPoint.Port
        if ($ports.Add($port)) {
            return @{ Port = $port; Socket = $socket }
        }
        $socket.Dispose()
    } while ($true)
}

function New-WorldFixture(
    [string]$WorldId, [int]$UdpPort, [string]$Profile = 'development', [string]$Address = '127.0.0.1',
    [string]$LogName = $WorldId
) {
    $config = Join-Path $worlds "$WorldId.yaml"
    $secret = "NH_HOST_TEST_$($WorldId.ToUpperInvariant())"
    $dbPort = $dbProbe.LocalEndpoint.Port
    [IO.File]::WriteAllText($config, @"
world_id: $WorldId
profile: $Profile
advertised_name: Test $WorldId
listener: { address: $Address, port: $UdpPort }
database:
  host: 127.0.0.1
  port: $dbPort
  name: nh_host_test_database_$WorldId
  user: nh_host_test_user_$WorldId
  password_env: $secret
logging:
  directory: logs/$LogName
"@)
    return @{
        Id = $WorldId
        Config = $config
        SecretReference = $secret
        Log = Join-Path $root "logs/$LogName/host.ndjson"
    }
}

function Start-World($Fixture, [string]$HealthPort, [switch]$SetSecret, [hashtable]$Environment = @{},
    [string[]]$Mode = @('--run-development')) {
    $start = [Diagnostics.ProcessStartInfo]::new($Dotnet)
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in @($cli, '--config', $Fixture.Config) + $Mode + @('--health-port', $HealthPort)) {
        $start.ArgumentList.Add([string]$argument)
    }
    $null = $start.Environment.Remove('NIGHTHAVEN_LOG_LEVEL')
    $null = $start.Environment.Remove($Fixture.SecretReference)
    if ($SetSecret) { $start.Environment[$Fixture.SecretReference] = $secretMarker }
    foreach ($entry in $Environment.GetEnumerator()) {
        $start.Environment[$entry.Key] = $entry.Value
    }
    $process = [Diagnostics.Process]::Start($start)
    $processes.Add($process)
    return @{
        Process = $process
        Output = $process.StandardOutput.ReadToEndAsync()
        Error = $process.StandardError.ReadToEndAsync()
        Fixture = $Fixture
        HealthPort = $HealthPort
    }
}

function Get-WorldExit($World) {
    if (!$World.Process.WaitForExit(15000)) {
        throw "World '$($World.Fixture.Id)' did not exit within 15 seconds."
    }
    $output = $World.Output.GetAwaiter().GetResult()
    $diagnostic = $World.Error.GetAwaiter().GetResult()
    return @{ Code = $World.Process.ExitCode; Text = "$output $diagnostic" }
}

function Get-WorldProbe($World, [string]$Status) {
    $path = if ($Status -eq 'live') { '/health/live' } else { '/health/ready' }
    $url = "http://127.0.0.1:$($World.HealthPort)$path"
    try {
        $response = $http.GetAsync($url).GetAwaiter().GetResult()
    }
    catch {
        if ($_.Exception.InnerException -is [Net.Http.HttpRequestException] -or
            $_.Exception.InnerException -is [OperationCanceledException]) { return $false }
        throw
    }

    try {
        if ($response.StatusCode -eq [Net.HttpStatusCode]::ServiceUnavailable) { return $false }
        if ($response.StatusCode -ne [Net.HttpStatusCode]::OK) { throw "Unexpected response status for $path." }
        $result = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
        if ($result.world_id -cne $World.Fixture.Id -or $result.scope -cne 'development_host' -or
            $result.status -cne $Status) {
            throw "Unexpected response identity, scope, or status for $path."
        }
        return $true
    }
    finally {
        $response.Dispose()
    }
}

function Wait-WorldReady($World) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($World.Process.HasExited) {
            $result = Get-WorldExit $World
            throw "World '$($World.Fixture.Id)' exited before readiness with code $($result.Code). $($result.Text)"
        }
        if (Get-WorldProbe $World 'ready') { return }
        Start-Sleep -Milliseconds 100
    } while ($clock.Elapsed.TotalSeconds -lt 15)
    throw "World '$($World.Fixture.Id)' did not report readiness within 15 seconds."
}

function Stop-World($World) {
    $World.Process.StandardInput.WriteLine('stop')
    $World.Process.StandardInput.Flush()
    return (Get-WorldExit $World)
}

function Read-WorldLog($Fixture) {
    Get-Content -LiteralPath $Fixture.Log | ConvertFrom-Json
}

function Test-LifecycleLog($Fixture) {
    $events = @(Read-WorldLog $Fixture)
    return ($events.Count -eq 4 -and ($events.event -join ',') -ceq 'starting,ready,stopping,stopped' -and
        @($events | Where-Object { $_.world_id -cne $Fixture.Id }).Count -eq 0)
}

function Test-TcpPortAvailable([int]$Port) {
    $socket = [Net.Sockets.Socket]::new($loopback.AddressFamily, [Net.Sockets.SocketType]::Stream,
        [Net.Sockets.ProtocolType]::Tcp)
    try {
        $socket.ExclusiveAddressUse = $true
        $socket.Bind([Net.IPEndPoint]::new($loopback, $Port))
        return $true
    }
    catch {
        if ($_.Exception.InnerException -is [Net.Sockets.SocketException]) { return $false }
        throw
    }
    finally { $socket.Dispose() }
}

try {
    $null = New-Item -ItemType Directory -Path $worlds
    Copy-Item -LiteralPath (Join-Path $repo 'config/defaults.yaml') -Destination $root
    Copy-Item -LiteralPath (Join-Path $repo 'config/profiles') -Destination $root -Recurse

    $dbProbe.Start()
    $null = $ports.Add($dbProbe.LocalEndpoint.Port)
    $alphaUdp = Reserve-Port Dgram Udp
    $alphaHealth = Reserve-Port Stream Tcp
    $betaUdp = Reserve-Port Dgram Udp
    $betaHealth = Reserve-Port Stream Tcp
    $spareUdp = Reserve-Port Dgram Udp
    $spareHealth = Reserve-Port Stream Tcp
    $ambientUrl = Reserve-Port Stream Tcp
    $ambientKestrelUrl = Reserve-Port Stream Tcp

    $alpha = New-WorldFixture 'alpha' $alphaUdp.Port
    $beta = New-WorldFixture 'beta' $betaUdp.Port
    $alphaUdp.Socket.Dispose()
    $alphaHealth.Socket.Dispose()
    $ambientUrl.Socket.Dispose()
    $ambientKestrelUrl.Socket.Dispose()
    $first = Start-World $alpha $alphaHealth.Port -SetSecret -Environment @{
        ASPNETCORE_URLS = "http://127.0.0.1:$($ambientUrl.Port)"
        Kestrel__Endpoints__Injected__Url = "http://127.0.0.1:$($ambientKestrelUrl.Port)"
    }
    $betaUdp.Socket.Dispose()
    $betaHealth.Socket.Dispose()
    $second = Start-World $beta $betaHealth.Port
    Wait-WorldReady $first
    Wait-WorldReady $second
    Assert-Test 'Two instances report distinct liveness and readiness' (
        (Get-WorldProbe $first 'live') -and (Get-WorldProbe $second 'live') -and
        (Get-WorldProbe $first 'ready') -and (Get-WorldProbe $second 'ready')
    )
    Assert-Test 'Ambient HTTP configuration cannot open additional endpoints' (
        (Test-TcpPortAvailable $ambientUrl.Port) -and (Test-TcpPortAvailable $ambientKestrelUrl.Port)
    )

    $udpConflict = New-WorldFixture 'udp_conflict' $alphaUdp.Port
    $spareHealth.Socket.Dispose()
    $blockedUdp = Get-WorldExit (Start-World $udpConflict $spareHealth.Port -SetSecret)
    Assert-Test 'Duplicate UDP ownership fails in the new process' (
        $blockedUdp.Code -ne 0 -and ('startup_failed' -cin @(Read-WorldLog $udpConflict).event)
    )

    $healthConflict = New-WorldFixture 'health_conflict' $spareUdp.Port
    $spareUdp.Socket.Dispose()
    $blockedHealth = Get-WorldExit (Start-World $healthConflict $alphaHealth.Port -SetSecret)
    Assert-Test 'Duplicate health port fails in the new process' (
        $blockedHealth.Code -ne 0 -and ('startup_failed' -cin @(Read-WorldLog $healthConflict).event)
    )
    $retry = Start-World $healthConflict $spareHealth.Port
    Wait-WorldReady $retry
    Assert-Test 'Failed health startup releases its UDP port' ((Stop-World $retry).Code -eq 0)

    $sharedLog = New-WorldFixture 'shared_log' $spareUdp.Port -LogName 'alpha'
    $blocked = Get-WorldExit (Start-World $sharedLog $spareHealth.Port)
    Assert-Test 'A second world cannot write to an active world log' ($blocked.Code -ne 0 -and $blocked.Text -match 'log')
    Assert-Test 'Both original instances survive other worlds failing to start' (
        (Get-WorldProbe $first 'ready') -and (Get-WorldProbe $second 'ready')
    )

    $external = New-WorldFixture 'external' $spareUdp.Port -Address '192.0.2.1'
    $blocked = Get-WorldExit (Start-World $external $spareHealth.Port)
    Assert-Test 'Development runtime rejects non-loopback listeners' ($blocked.Code -ne 0 -and $blocked.Text -match 'loopback')
    $production = New-WorldFixture 'nighthaven' $spareUdp.Port -Profile 'production'
    $blocked = Get-WorldExit (Start-World $production $spareHealth.Port)
    Assert-Test 'Development runtime rejects the production profile' ($blocked.Code -ne 0 -and $blocked.Text -match 'development')
    $blocked = Get-WorldExit (Start-World $alpha $spareHealth.Port -Mode '--run-world')
    Assert-Test 'Release world startup requires testing or production configuration' (
        $blocked.Code -eq 1 -and $blocked.Text -match 'requires the testing or production profile'
    )
    $blocked = Get-WorldExit (Start-World $production $spareHealth.Port -Mode @('--run-world', '--run-development'))
    Assert-Test 'World and development run modes cannot be combined' ($blocked.Code -eq 2 -and $blocked.Text -match 'exactly one')
    $blocked = Get-WorldExit (Start-World $production '65536' -Mode '--run-world')
    Assert-Test 'Release world startup validates its health port' ($blocked.Code -eq 2 -and $blocked.Text -match 'health.port')
    $externalTesting = New-WorldFixture 'external_testing' $spareUdp.Port -Profile 'testing' -Address '192.0.2.1'
    $blocked = Get-WorldExit (Start-World $externalTesting $spareHealth.Port -Mode '--run-world')
    Assert-Test 'Release world startup rejects non-loopback listeners' ($blocked.Code -eq 1 -and $blocked.Text -match 'loopback')
    $blocked = Get-WorldExit (Start-World $healthConflict '65536')
    Assert-Test 'Development runtime rejects an out-of-range health port' ($blocked.Code -ne 0 -and $blocked.Text -match 'health.port')

    $stoppedFirst = Stop-World $first
    Assert-Test 'Graceful stop succeeds while the other world stays ready' (
        $stoppedFirst.Code -eq 0 -and (Get-WorldProbe $second 'ready')
    )
    Assert-Test 'First world records its own ordered lifecycle' (Test-LifecycleLog $alpha)
    $blocked = Get-WorldExit (Start-World $sharedLog $spareHealth.Port)
    Assert-Test 'A stopped world retains ownership of its log directory' (
        $blocked.Code -ne 0 -and $blocked.Text -match 'belongs to a different world' -and (Test-LifecycleLog $alpha)
    )
    $replacement = Start-World $alpha $alphaHealth.Port
    Wait-WorldReady $replacement
    Assert-Test 'The same world restarts on both of its original ports' ((Get-WorldProbe $replacement 'live') -and
        (Get-WorldProbe $second 'ready'))
    $stoppedReplacement = Stop-World $replacement
    $stoppedSecond = Stop-World $second
    Assert-Test 'Each running instance stops independently' ($stoppedReplacement.Code -eq 0 -and $stoppedSecond.Code -eq 0)
    Assert-Test 'Second world records its own ordered lifecycle' (Test-LifecycleLog $beta)
    Assert-Test 'Development runtime leaves the configured database untouched' (!$dbProbe.Pending())

    $logText = Get-Content -LiteralPath @($alpha.Log, $beta.Log, $udpConflict.Log, $healthConflict.Log) -Raw
    $outputText = @($stoppedFirst.Text, $stoppedSecond.Text, $stoppedReplacement.Text, $blockedUdp.Text, $blockedHealth.Text)
    Assert-Test 'Lifecycle logs and diagnostics redact database information' (
        ($logText + $outputText -join ' ') -cnotmatch 'HostTestPasswordSentinel|NH_HOST_TEST_|nh_host_test_database_|nh_host_test_user_'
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
    foreach ($socket in $sockets) { $socket.Dispose() }
    $dbProbe.Stop()
    $http.Dispose()
    $resolvedRoot = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($resolvedRoot) -eq [IO.Path]::TrimEndingDirectorySeparator($tempBase) -and
        (Split-Path -Leaf $resolvedRoot) -match '^nighthaven-host-tests-[a-f0-9]{32}$' -and
        (Test-Path -LiteralPath $resolvedRoot -PathType Container)) {
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    }
}

$checks | ForEach-Object { Write-Host "PASS $_" }
Write-Host "$($checks.Count) world host checks passed."
