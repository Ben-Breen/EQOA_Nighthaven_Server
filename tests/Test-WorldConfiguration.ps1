# Requires PowerShell 7 and a Release build of Nighthaven.World.
param(
    [string]$Dotnet = 'dotnet',
    [string]$WorldDll
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path -Parent $PSScriptRoot
$cli = if ($WorldDll) { (Resolve-Path -LiteralPath $WorldDll).Path }
    else { Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll' }
if (!(Test-Path -LiteralPath $cli -PathType Leaf)) {
    throw 'Build Nighthaven.World in Release before running these tests.'
}

$tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $tempBase ('nighthaven-config-tests-' + [Guid]::NewGuid().ToString('N'))
$config = Join-Path $root 'config'
$worlds = Join-Path $config 'worlds'
$production = Join-Path $worlds 'nighthaven.yaml'
$testing = Join-Path $worlds 'grease-monkey.yaml'
$defaults = Join-Path $config 'defaults.yaml'
$testingProfile = Join-Path $config 'profiles/testing.yaml'
$newLine = [Environment]::NewLine
$logVariable = 'NIGHTHAVEN_LOG_LEVEL'
$dbVariable = 'GREASE_MONKEY_WORLD_DB_PASSWORD'
$originalLogLevel = [Environment]::GetEnvironmentVariable($logVariable)
$originalPassword = [Environment]::GetEnvironmentVariable($dbVariable)
$checks = [Collections.Generic.List[string]]::new()

function Assert-Test([string]$Label, [bool]$Passed) {
    if (!$Passed) { throw "Failed test: $Label" }
    $checks.Add($Label)
}

function Invoke-World([string[]]$CliArgs, [int]$ExitCode = 0, [string]$Contains = '') {
    $output = (& $Dotnet $cli @CliArgs 2>&1 | Out-String)
    if ($LASTEXITCODE -ne $ExitCode -or ($Contains -and !$output.Contains($Contains))) {
        throw "Unexpected CLI result for $($CliArgs[0]), expected exit $ExitCode with '$Contains'. Output: $output"
    }
    return $output
}

function Get-EffectiveConfig([string]$Path, [string[]]$Overrides = @()) {
    Invoke-World (@('--config', $Path, '--print-effective-config') + $Overrides) | ConvertFrom-Json
}

function Test-ChangedWorld([string]$File, [string]$Updated, [string[]]$CliArgs, [string]$ExpectedError) {
    $original = [IO.File]::ReadAllText($File)
    if ($Updated -ceq $original) { throw 'Configuration test fixture did not change.' }
    try {
        [IO.File]::WriteAllText($File, $Updated)
        return (Invoke-World $CliArgs 1 $ExpectedError)
    }
    finally {
        [IO.File]::WriteAllText($File, $original)
    }
}

try {
    $null = New-Item -ItemType Directory -Path $root
    $null = New-Item -ItemType Directory -Path $config
    foreach ($entry in @('defaults.yaml', 'profiles', 'worlds')) {
        Copy-Item -LiteralPath (Join-Path $repo "config/$entry") -Destination $config -Recurse
    }
    $prodText = [IO.File]::ReadAllText($production)
    $defaultsText = [IO.File]::ReadAllText($defaults)
    $profileText = [IO.File]::ReadAllText($testingProfile)
    $validateProd = @('--config', $production, '--validate-config')
    $validateTest = @('--config', $testing, '--validate-config')
    $inventory = @('--validate-inventory', $worlds)

    Remove-Item -LiteralPath "Env:$logVariable", "Env:$dbVariable" -ErrorAction SilentlyContinue
    Assert-Test 'Both configured worlds validate together' ((Invoke-World $inventory).Contains('Validated 2'))
    $testText = @'
world_id: grease_monkey
profile: testing
advertised_name: Grease-Monkey
listener: { address: 127.0.0.1, port: 10072 }
database:
  host: 127.0.0.1
  port: 3306
  name: nighthaven_test
  user: grease_monkey_world
  password_env: GREASE_MONKEY_WORLD_DB_PASSWORD
logging:
  directory: logs/grease_monkey
creation:
  experimental_allowlist:
    - { race: gnome, class: monk, origin: default }
'@
    [IO.File]::WriteAllText($testing, $testText)
    Assert-Test 'Protected world defaults to original creation' ((Get-EffectiveConfig $production).creation.policy -eq 'original')
    $effective = Get-EffectiveConfig $testing
    Assert-Test 'Character roster defaults to three pages' ($effective.creation.roster_pages -eq 3)
    Assert-Test 'Client pager advertisement defaults off' (!$effective.creation.client_pager)
    [IO.File]::WriteAllText($testing, $testText.Replace('  experimental_allowlist:', "  roster_pages: 5${newLine}  experimental_allowlist:"))
    Assert-Test 'The world can opt in to five character pages' ((Get-EffectiveConfig $testing).creation.roster_pages -eq 5)
    [IO.File]::WriteAllText($testing, $testText)
    Assert-Test 'Preferred display name and creation tuple' (
        $effective.advertised_name -ceq 'Grease-Monkey' -and $effective.creation.experimental_allowlist[0].class -ceq 'monk'
    )
    $fallback = Get-EffectiveConfig $testing @('--advertised-name', 'Grease Monkey')
    Assert-Test 'Fallback preserves world identity and listener' (
        $fallback.advertised_name -ceq 'Grease Monkey' -and $fallback.world_id -ceq $effective.world_id -and
        $fallback.listener.port -eq $effective.listener.port -and $fallback.profile -ceq $effective.profile
    )
    Assert-Test 'Log path resolves under the shared configuration root' (
        $effective.logging.directory -ceq (Join-Path $config 'logs/grease_monkey')
    )

    [Environment]::SetEnvironmentVariable($dbVariable, 'PASSWORD_TEST_SENTINEL')
    $report = Invoke-World @('--config', $testing, '--print-effective-config')
    Assert-Test 'Effective output redacts all database fields and secrets' (
        $report.Contains('[redacted]') -and
        $report -cnotmatch 'PASSWORD_TEST_SENTINEL|GREASE_MONKEY_WORLD_DB_PASSWORD|nighthaven_test|grease_monkey_world'
    )
    Remove-Item -LiteralPath "Env:$dbVariable"

    try {
        [IO.File]::WriteAllText($defaults, $defaultsText.Replace('Information', 'Debug') +
            "${newLine}listener: { address: 127.0.0.2 }${newLine}database: { port: 3307 }")
        Assert-Test 'Shared defaults override built-ins' ((Get-EffectiveConfig $testing).logging.level -ceq 'Debug')
        [IO.File]::WriteAllText($testingProfile, $profileText.Replace('[]', '[{ race: ogre, class: bard, origin: default }]') +
            "${newLine}logging: { level: Warning }")
        Assert-Test 'Profile overrides shared defaults' ((Get-EffectiveConfig $testing).logging.level -ceq 'Warning')
        $partialWorld = $testText.Replace('address: 127.0.0.1, ', '') -replace '(?m)^  port: 3306\r?\n', ''
        [IO.File]::WriteAllText($testing, $partialWorld.Replace('directory: logs/grease_monkey',
            "directory: logs/grease_monkey${newLine}  level: Error"))
        $merged = Get-EffectiveConfig $testing
        Assert-Test 'World config overrides profile and merges maps by key' (
            $merged.logging.level -ceq 'Error' -and $merged.listener.address -eq '127.0.0.2' -and $merged.listener.port -eq 10072
        )
        Assert-Test 'World list replaces the profile list' (
            $merged.creation.experimental_allowlist.Count -eq 1 -and $merged.creation.experimental_allowlist[0].race -ceq 'gnome'
        )
        [Environment]::SetEnvironmentVariable($logVariable, 'Critical')
        Assert-Test 'Mapped environment override wins over YAML' ((Get-EffectiveConfig $testing).logging.level -ceq 'Critical')
        Assert-Test 'CLI override wins over environment' (
            (Get-EffectiveConfig $testing @('--log-level', 'Trace')).logging.level -ceq 'Trace'
        )
    }
    finally {
        [IO.File]::WriteAllText($testing, $testText)
        [IO.File]::WriteAllText($defaults, $defaultsText)
        [IO.File]::WriteAllText($testingProfile, $profileText)
        Remove-Item -LiteralPath "Env:$logVariable" -ErrorAction SilentlyContinue
    }

    $cases = @(
        @{ Label = 'Bad YAML'; Text = $testText.Replace('port: 10072 }', 'port: 10072'); Error = 'Malformed YAML.' },
        @{ Label = 'Duplicate mapping key'; Text = $testText.Replace('port: 10072', 'port: 10072, port: 10073'); Error = 'Duplicate setting' },
        @{ Label = 'Unsupported YAML tag'; Text = $testText.Replace('advertised_name: Grease-', 'advertised_name: !custom Grease-'); Error = 'untagged YAML value' },
        @{ Label = 'YAML anchors'; Text = $testText.Replace('advertised_name: Grease-', 'advertised_name: &world Grease-'); Error = 'without anchors or aliases' },
        @{ Label = 'Multiple YAML documents'; Text = $testText + "${newLine}---${newLine}{}"; Error = 'exactly one YAML document' },
        @{ Label = 'Oversized file'; Text = $testText + (' ' * 65536); Error = 'exceeds 64 KiB' },
        @{ Label = 'Unsupported schema version'; Text = "schema_version: 2${newLine}" + $testText; Error = 'schema_version' },
        @{ Label = 'Quoted port'; Text = $testText.Replace('port: 10072', 'port: "10072"'); Error = 'decimal integer' },
        @{ Label = 'Out-of-range port'; Text = $testText.Replace('port: 10072', 'port: 65536'); Error = 'decimal integer' },
        @{ Label = 'Zero character pages'; Text = $testText.Replace('  experimental_allowlist:', "  roster_pages: 0${newLine}  experimental_allowlist:"); Error = 'creation.roster_pages' },
        @{ Label = 'More than five character pages'; Text = $testText.Replace('  experimental_allowlist:', "  roster_pages: 6${newLine}  experimental_allowlist:"); Error = 'creation.roster_pages' },
        @{ Label = 'Listener hostname in place of address'; Text = $testText.Replace('address: 127.0.0.1', 'address: localhost'); Error = 'address literal' },
        @{ Label = 'Boolean advertised name'; Text = $testText.Replace('advertised_name: Grease-Monkey', 'advertised_name: true'); Error = 'single-line string' },
        @{ Label = 'Unregistered feature'; Text = $testText + "${newLine}features: { town_notice_board: true }"; Error = 'Unknown setting' },
        @{ Label = 'GM native commands require native dispatch'; Text = $testText + "${newLine}features: { native_commands: { gm_enabled: true } }"; Error = 'require native commands' },
        @{ Label = 'Unknown native command rule'; Text = $testText + "${newLine}features: { native_commands: { commands: { unexpected: { enabled: false } } } }"; Error = 'Unknown native command' },
        @{ Label = 'Native duty timeout outside bounds'; Text = $testText + "${newLine}features: { native_commands: { duty: { inactivity_seconds: 0 } } }"; Error = 'Number is out of range' },
        @{ Label = 'Missing required value'; Text = $testText.Replace('port: 10072', ''); Error = 'Required setting is missing' },
        @{ Label = 'Unknown catalog class'; Text = $testText.Replace('class: monk', 'class: invalid'); Error = 'creation.experimental_allowlist[0].class' },
        @{ Label = 'Non-Human origin'; Text = $testText.Replace('origin: default', 'origin: east'); Error = 'creation.experimental_allowlist[0].origin' },
        @{ Label = 'Duplicate experimental tuple'; Text = $testText + "${newLine}    - { race: gnome, class: monk, origin: default }"; Error = 'Duplicate experimental creation tuple' },
        @{ Label = 'Testing identity on production profile'; Text = $testText.Replace('profile: testing', 'profile: production'); Error = 'reserved world ID' },
        @{ Label = 'Missing profile'; Text = $testText.Replace('profile: testing', 'profile: missing'); Error = 'Expected one of production' }
    )
    foreach ($case in $cases) {
        $null = Test-ChangedWorld $testing $case.Text $validateTest $case.Error
        Assert-Test $case.Label $true
    }
    $null = Test-ChangedWorld $production ($prodText + "${newLine}features: { native_commands: { enabled: true } }") $validateProd 'available only on Grease-Monkey'
    Assert-Test 'Production rejects native command configuration before promotion' $true
    $null = Test-ChangedWorld $production ($prodText + "${newLine}creation: { client_pager: true }") $validateProd 'available only on Grease-Monkey'
    Assert-Test 'Production rejects the Frontiers pager advertisement' $true
    $coachConfig = [IO.File]::ReadAllText((Join-Path $repo 'config/worlds/grease-monkey.yaml'))
    $coachBlock = [regex]::Match($coachConfig, '(?ms)^  coach_travel:\r?\n.*?(?=^  native_commands:)').Value.TrimEnd()
    if (!$coachBlock) { throw 'Missing Grease-Monkey coach pilot settings.' }
    $coachFeatures = "$newLine" + "features:$newLine" + $coachBlock
    $null = Test-ChangedWorld $production ($prodText + $coachFeatures) $validateProd 'available only on Grease-Monkey'
    Assert-Test 'Production cannot enable the two-stop coach pilot' $true
    try {
        [IO.File]::WriteAllText($testing, $testText + $coachFeatures)
        Assert-Test 'Grease-Monkey exposes the active coach pilot' ((Get-EffectiveConfig $testing).features.coach_travel.enabled)
        $disabled = $coachFeatures.Replace('enabled: true', 'enabled: false')
        [IO.File]::WriteAllText($testing, $testText + $disabled)
        Assert-Test 'Disabling the coach pilot removes it from effective features' (!(Get-EffectiveConfig $testing).features.coach_travel)
    }
    finally { [IO.File]::WriteAllText($testing, $testText) }
    try {
        [IO.File]::WriteAllText($testing, $testText + "${newLine}features: { native_commands: { enabled: true, observe_chat: true, commands: { gm_position: { cooldown_ms: 300 } } } }")
        $effectiveNative = (Get-EffectiveConfig $testing).features.native_commands
        Assert-Test 'Grease-Monkey exposes the effective native command policy' (
            $effectiveNative.enabled -and $effectiveNative.observe_chat -and !$effectiveNative.gm_enabled -and
            $effectiveNative.rules.gm_position.cooldown_milliseconds -eq 300
        )
    }
    finally { [IO.File]::WriteAllText($testing, $testText) }
    $unknown = Test-ChangedWorld $testing ($testText + "${newLine}SECRET_KEY_SENTINEL: SECRET_VALUE_SENTINEL") $validateTest 'Unknown setting'
    Assert-Test 'Unknown key and value are redacted in diagnostics' ($unknown -cnotmatch 'SECRET_(KEY|VALUE)_SENTINEL')
    $null = Test-ChangedWorld $testingProfile ($profileText + "${newLine}profile: production") $validateTest 'Unknown setting'
    Assert-Test 'Profiles cannot chain to another profile' $true
    $null = Test-ChangedWorld $production ($prodText.Replace('profile: production', 'profile: testing')) $validateProd 'reserved world ID'
    Assert-Test 'Production identity cannot select testing policy' $true
    $null = Test-ChangedWorld $production ($prodText + "${newLine}creation: { policy: original_plus_allowlist }") $validateProd 'Production requires original'
    Assert-Test 'Production cannot override creation policy' $true
    $null = Test-ChangedWorld $production ($prodText + "${newLine}creation: { experimental_allowlist: [{race: gnome, class: monk, origin: default}] }") $validateProd 'requires an empty allowlist'
    Assert-Test 'Production cannot enable an experimental tuple' $true

    $collisions = @(
        @{ From = 'world_id: grease_monkey'; To = 'world_id: nighthaven'; Error = 'World ID is already used' },
        @{ From = 'Grease-Monkey'; To = '" nIgHtHaVeN "'; Error = 'Advertised name is already used' },
        @{ From = '127.0.0.1, port: 10072'; To = '0.0.0.0, port: 10071'; Error = 'Listener overlaps' },
        @{ From = '127.0.0.1, port: 10072'; To = '"::ffff:127.0.0.1", port: 10071'; Error = 'Listener overlaps' },
        @{ From = 'name: nighthaven_test'; To = 'name: nighthaven_prod'; Error = 'Database target is already used' },
        @{ From = 'user: grease_monkey_world'; To = 'user: nighthaven_world'; Error = 'Database runtime user is already used' },
        @{ From = 'password_env: GREASE_MONKEY_WORLD_DB_PASSWORD'; To = 'password_env: NIGHTHAVEN_WORLD_DB_PASSWORD'; Error = 'Password reference is already used' },
        @{ From = 'directory: logs/grease_monkey'; To = 'directory: logs/../logs/nighthaven'; Error = 'Log directory is already used' }
    )
    foreach ($case in $collisions) {
        $changed = $testText.Replace($case.From, $case.To)
        if ($case.From -eq 'world_id: grease_monkey') {
            $changed = $prodText.Replace('port: 10071', 'port: 10072')
        }
        $null = Test-ChangedWorld $testing $changed $inventory $case.Error
        Assert-Test $case.Error $true
    }

    [Environment]::SetEnvironmentVariable($logVariable, 'INVALID_LOG_LEVEL')
    $badLevel = Invoke-World $validateTest 1 'NIGHTHAVEN_LOG_LEVEL'
    Assert-Test 'Bad environment override rejected without echoing input' (!$badLevel.Contains('INVALID_LOG_LEVEL'))
    Remove-Item -LiteralPath "Env:$logVariable"
    $null = Invoke-World (@('--config', $testing)) 2 'exactly one inspection mode'
    Assert-Test 'World configuration requires an explicit mode' $true
    $null = Invoke-World ($validateTest + @('--world-id', 'other')) 2 'Unrecognized command-line option'
    Assert-Test 'CLI cannot override world identity' $true
    Assert-Test 'Validation does not create the configured log directories' (!(Test-Path -LiteralPath (Join-Path $config 'logs')))
}
finally {
    Set-Item -LiteralPath "Env:$logVariable" -Value $originalLogLevel
    Set-Item -LiteralPath "Env:$dbVariable" -Value $originalPassword
    $resolvedRoot = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($resolvedRoot) -eq [IO.Path]::TrimEndingDirectorySeparator($tempBase) -and
        (Split-Path -Leaf $resolvedRoot) -match '^nighthaven-config-tests-[a-f0-9]{32}$' -and
        (Test-Path -LiteralPath $resolvedRoot -PathType Container)) {
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    }
}

$checks | ForEach-Object { Write-Host "PASS $_" }
Write-Host "$($checks.Count) configuration checks passed."
