[CmdletBinding()]
param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$nod = Join-Path $repo 'tools/Nighthaven.Nod/bin/Release/net10.0/nighthaven-nod.dll'
if (!(Test-Path -LiteralPath $nod -PathType Leaf)) {
    throw 'Build Nighthaven.Nod in Release before running these tests.'
}
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$root = Join-Path $temp "nighthaven-nod-$([Guid]::NewGuid().ToString('N'))"
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$ports = [Collections.Generic.HashSet[int]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)
$handler = [Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$client = [Net.Http.HttpClient]::new($handler)
$client.Timeout = [TimeSpan]::FromSeconds(2)
$passed = 0

function Assert-Check([string]$Label, [bool]$Condition) {
    if (!$Condition) { throw "Failed check $Label" }
    $script:passed++
    Write-Host "PASS $Label"
}

function Get-TestPort {
    do {
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $listener.Start()
        try { $port = $listener.LocalEndpoint.Port }
        finally { $listener.Stop() }
    } until ($ports.Add($port))
    return $port
}

function Start-Owned([string]$Executable, [string[]]$Arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new($Executable)
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.WorkingDirectory = $root
    $info.Environment['ASPNETCORE_URLS'] = 'http://0.0.0.0:9999'
    foreach ($arg in $Arguments) { $info.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($info)
    $children.Add($process)
    return @{ Process = $process; Output = $process.StandardOutput.ReadToEndAsync(); Error = $process.StandardError.ReadToEndAsync() }
}

function Invoke-Terminal([string]$ConfigFile) {
    $child = Start-Owned $Dotnet @($nod, '--config', $ConfigFile, '--status')
    if (!$child.Process.WaitForExit(7000)) { throw 'The NOD status command did not finish within seven seconds.' }
    return @{ Code = $child.Process.ExitCode; Output = $child.Output.GetAwaiter().GetResult() + $child.Error.GetAwaiter().GetResult() }
}

function Request([int]$Port, [string]$Path, [string]$Method = 'GET', [string]$HostHeader = '') {
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), "http://127.0.0.1:$Port/$Path")
    try {
        if ($HostHeader) { $request.Headers.Host = $HostHeader }
        try { $reply = $client.SendAsync($request).GetAwaiter().GetResult() }
        catch {
            if ($_.Exception.InnerException -is [Net.Http.HttpRequestException] -or
                $_.Exception.InnerException -is [OperationCanceledException]) { return }
            throw
        }
        try {
            return @{
                Code = [int]$reply.StatusCode
                Body = $reply.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                Cache = $reply.Headers.CacheControl
            }
        }
        finally { $reply.Dispose() }
    }
    finally { $request.Dispose() }
}

try {
    $null = New-Item -Path $root -ItemType Directory
    $fixture = Join-Path $root 'health-fixture.ps1'
    [IO.File]::WriteAllText($fixture, @'
param([int]$Port, [string]$ResponsePath)
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $Port)
$listener.Start()
try {
    while ($true) {
        $connection = $listener.AcceptTcpClient()
        try {
            $stream = $connection.GetStream()
            $stream.ReadTimeout = 1000
            $reader = [IO.StreamReader]::new($stream)
            while ($reader.ReadLine()) {}
            $response = Get-Content -LiteralPath $ResponsePath -Raw | ConvertFrom-Json
            $body = [Text.Encoding]::UTF8.GetBytes($response.body)
            $header = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 $($response.code) Status
Content-Length: $($body.Length)
Content-Type: application/json
Connection: close

".Replace([string][char]13, '').Replace([string][char]10, ([string][char]13 + [char]10)))
            $stream.Write($header)
            $stream.Write($body)
        }
        catch [IO.IOException] { }
        finally { $connection.Dispose() }
    }
}
finally { $listener.Stop() }
'@, $utf8)
    $worldPort = Get-TestPort
    $absentPort = Get-TestPort
    $webPort = Get-TestPort
    $operatorPort = Get-TestPort
    $responsePath = Join-Path $root 'health.json'
    $healthy = @{
        world_id = 'grease_monkey'; scope = 'world_host'; status = 'ready'; mysql_status = 'ready'
        directory_status = 'registered'; updater_status = 'ready'; authentication_status = 'ready'
    }
    @{ code = 200; body = ($healthy | ConvertTo-Json -Compress) } | ConvertTo-Json | Set-Content -LiteralPath $responsePath
    $fixtureProcess = Start-Owned (Get-Process -Id $PID).Path @('-NoProfile', '-File', $fixture, "$worldPort", $responsePath)
    $configPath = Join-Path $root 'dashboard.json'
    $source = @{ world_id = 'grease_monkey'; health_port = $worldPort; event_log = 'host.ndjson'; operator_port = $operatorPort }
    @{ worlds = @($source) } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $configPath

    $logPath = Join-Path $root 'host.ndjson'
    $private = 'synthetic-private-credential'
    $valid = @{
        schema_version = 1; service = 'nighthaven-world'; world_id = 'grease_monkey'
        subsystem = 'updater'; event = 'ready'; timestamp_utc = '2026-11-28T18:00:00Z'; reason = $private
    }
    $different = $valid.Clone()
    $different.world_id = 'nighthaven'
    $different.event = 'startup_failed'
    $unfinished = $valid.Clone()
    $unfinished.event = 'stopping'
    $lines = @(
        ('X' * (132 * 1024))
        '{malformed JSON}'
        ($different | ConvertTo-Json -Compress)
        ($valid | ConvertTo-Json -Compress)
        ($unfinished | ConvertTo-Json -Compress)
    )
    [IO.File]::WriteAllText($logPath, ($lines -join [Environment]::NewLine), $utf8)
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($fixtureProcess.Process.HasExited) { throw 'The health fixture stopped before listening.' }
        $first = Request $worldPort 'health/ready'
        if ($first.Code -eq 200) { break }
        Start-Sleep -Milliseconds 100
    } while ($deadline.Elapsed.TotalSeconds -lt 8)
    if ($first.Code -ne 200) { throw 'The health fixture never answered.' }

    $terminal = Invoke-Terminal $configPath
    Assert-Check 'Terminal status uses real readiness and a structured event' (
        $terminal.Code -eq 0 -and $terminal.Output -match 'grease_monkey\s+ready' -and
        $terminal.Output -match 'Directory\s+registered' -and $terminal.Output -match 'Latest event.*updater.*ready')
    Assert-Check 'Terminal omits unknown reasons, adjacent world events and incomplete records' (
        !$terminal.Output.Contains($private) -and $terminal.Output -notmatch 'startup failed|stopping|Discovery')

    $discoveryFixture = $healthy.Clone()
    $discoveryFixture.discovery_status = 'ready'
    @{ code = 200; body = ($discoveryFixture | ConvertTo-Json -Compress) } |
        ConvertTo-Json | Set-Content -LiteralPath $responsePath
    $terminal = Invoke-Terminal $configPath
    Assert-Check 'Terminal displays Discovery only when its readiness is present' (
        $terminal.Code -eq 0 -and $terminal.Output -match 'Discovery\s+ready')

    $wrong = $healthy.Clone()
    $wrong.world_id = 'different_world'
    @{ code = 200; body = ($wrong | ConvertTo-Json -Compress) } | ConvertTo-Json | Set-Content -LiteralPath $responsePath
    $terminal = Invoke-Terminal $configPath
    Assert-Check 'A healthy HTTP reply with the wrong world ID is rejected' (
        $terminal.Code -eq 1 -and $terminal.Output -match 'grease_monkey\s+invalid response')

    $degraded = $healthy.Clone()
    $degraded.status = 'not_ready'
    $degraded.mysql_status = 'missing_credentials'
    $degraded.authentication_status = $private
    $degraded.discovery_status = 'unavailable'
    $discoveryEvent = $valid.Clone()
    $discoveryEvent.subsystem = 'discovery'
    $discoveryEvent.event = 'unavailable'
    [IO.File]::WriteAllText($logPath, (@($lines[0..3]) + @($discoveryEvent | ConvertTo-Json -Compress) +
        @($lines[4])) -join [Environment]::NewLine, $utf8)
    @{ code = 503; body = ($degraded | ConvertTo-Json -Compress) } | ConvertTo-Json | Set-Content -LiteralPath $responsePath
    @{ worlds = @($source, @{ world_id = 'nighthaven'; health_port = $absentPort; event_log = 'unavailable.ndjson' }) } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $configPath
    $dashboard = Start-Owned $Dotnet @($nod, '--config', $configPath, '--web', "$webPort")
    $deadline.Restart()
    do {
        if ($dashboard.Process.HasExited) { throw "NOD exited before listening. $($dashboard.Error.GetAwaiter().GetResult())" }
        $status = Request $webPort 'api/status'
        if ($status.Code -eq 200 -and ($snapshot = $status.Body | ConvertFrom-Json).sampled_at_utc) { break }
        Start-Sleep -Milliseconds 100
    } while ($deadline.Elapsed.TotalSeconds -lt 8)

    Assert-Check 'Web monitor distinguishes not-ready and unavailable worlds' (
        $snapshot.worlds.Count -eq 2 -and $snapshot.worlds[0].status -eq 'not_ready' -and
        $snapshot.worlds[0].mysql_status -eq 'missing_credentials' -and $snapshot.worlds[1].status -eq 'unavailable' -and
        $snapshot.worlds[1].event_log_status -eq 'unavailable')
    Assert-Check 'Web JSON projects only complete, recognized diagnostic events and status codes' (
        $snapshot.worlds[0].events.Count -eq 2 -and $snapshot.worlds[0].events[1].event -eq 'ready' -and
        $null -eq $snapshot.worlds[0].authentication_status -and !$status.Body.Contains($private) -and $status.Cache.NoStore)

    $styles = (Request $webPort 'dashboard.css').Body
    $script = (Request $webPort 'dashboard.js').Body
    Assert-Check 'Web displays the optional Discovery status and diagnostic events' (
        $snapshot.worlds[0].discovery_status -eq 'unavailable' -and $null -eq $snapshot.worlds[1].discovery_status -and
        $snapshot.worlds[0].events[0].subsystem -eq 'discovery' -and $script.Contains('"discovery_status"'))
    Assert-Check 'Web serves the dashboard, styling and script' (
        (Request $webPort '').Body.Contains('Operations dashboard') -and
        $styles.Contains('.world-card') -and $script.Contains('/api/status'))
    Assert-Check 'Web displays named states with the operations palette' (
        $styles.Contains('#5fffc2') -and $styles.Contains('#67e8ff') -and $styles.Contains('#ffe073') -and
        $styles.Contains('#ff829d') -and $styles.Contains('#a4afc3') -and
        $script.Contains('"Starting"') -and $script.Contains('"Not Ready"') -and $script.Contains('"Unavailable"'))
    Assert-Check 'Web provides an optional link to the local HTTPS operator console' (
        $snapshot.worlds[0].operator_port -eq $operatorPort -and $null -eq $snapshot.worlds[1].operator_port -and
        $script.Contains('https://localhost:${world.operator_port}/internal/operator/console'))
    Assert-Check 'Web rejects write methods and alternative host names' (
        (Request $webPort 'api/status' 'POST').Code -eq 405 -and
        (Request $webPort 'api/status' 'GET' "elsewhere.example:$webPort").Code -eq 400)

    $duplicateConfig = Join-Path $root 'duplicate.json'
    @{ worlds = @($source, $source) } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $duplicateConfig
    $duplicate = Invoke-Terminal $duplicateConfig
    Assert-Check 'Duplicate world controls are rejected before probing' (
        $duplicate.Code -eq 2 -and $duplicate.Output.Contains('must be unique'))
    Write-Host "$passed NOD checks passed."
}
finally {
    foreach ($child in $children) {
        if (!$child.HasExited) { $child.Kill($true); $null = $child.WaitForExit(5000) }
        $child.Dispose()
    }
    $client.Dispose()
    $candidate = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($candidate) -eq $temp -and
        (Split-Path -Leaf $candidate) -match '^nighthaven-nod-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $candidate -PathType Container)) {
        Remove-Item -LiteralPath $candidate -Recurse -Force
    }
}
