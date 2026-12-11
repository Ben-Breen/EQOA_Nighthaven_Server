#Requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [guid]$ServerUuid,
    [Parameter(Mandatory)]
    [ValidatePattern('^(?:[0-9a-fA-F]{2}){1,128}$')]
    [string]$AccountRef,
    [string]$RuntimeDirectory = 'C:/Nighthaven'
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $ServerUuid -eq [guid]::Empty) { throw 'Use the launcher Windows account and the verified MySQL UUID.' }
$runtime = (Resolve-Path -LiteralPath $RuntimeDirectory).Path
$operator = Join-Path $runtime 'operator/grease-monkey.yaml'
$launcher = Join-Path $runtime 'Start-GreaseMonkey.ps1'
$inventory = Join-Path $runtime 'nos-inventory.yaml'
$credential = Join-Path $runtime 'operator/gm-reader.clixml'
$ca = Join-Path $runtime 'mysql-tls/ca.pem'
$variable = 'NIGHTHAVEN_GM_READER_PASSWORD'
$operatorText = [IO.File]::ReadAllText($operator)
$launcherText = [IO.File]::ReadAllText($launcher)
$inventoryText = [IO.File]::ReadAllText($inventory)
$pin = '    developer: true'
$loaderLine = "    `$saved += @(Import-Clixml -LiteralPath (Join-Path `$PSScriptRoot 'operator/server-credential.clixml'))"
if (!(Test-Path -LiteralPath $ca -PathType Leaf) -or (Test-Path -LiteralPath $credential) -or
    $operatorText -match '(?m)^\s*(gm_authority|account_ref):' -or
    ([regex]::Matches($operatorText, '(?m)^\s+- id: local_developer\s*$')).Count -ne 1 -or
    ([regex]::Matches($operatorText, [regex]::Escape($pin))).Count -ne 1 -or
    !$launcherText.Contains($loaderLine) -or !$inventoryText.TrimEnd().EndsWith('- NIGHTHAVEN_OPERATOR_PFX_PASSWORD')) {
    throw 'The deployed files differ from the initial Grease-Monkey operator setup. Review them before making changes.'
}
$caYaml = $ca.Replace('\', '/').Replace("'", "''")
$newOperator = $operatorText.Replace($pin, "$pin`n    account_ref: '$($AccountRef.ToUpperInvariant())'").TrimEnd() + @"

gm_authority:
  port: 3306
  user: nighthaven_gm_reader
  server_uuid: '$ServerUuid'
  password_env: $variable
  ca: '$caYaml'
"@
$newLauncher = $launcherText.Replace($loaderLine, "$loaderLine`n    `$saved += @(Import-Clixml -LiteralPath (Join-Path `$PSScriptRoot 'operator/gm-reader.clixml'))").
    Replace("'NIGHTHAVEN_OPERATOR_PFX_PASSWORD'))", "'NIGHTHAVEN_OPERATOR_PFX_PASSWORD', '$variable'))")
$tokens = $null
$errors = $null
$null = [Management.Automation.Language.Parser]::ParseInput($newLauncher, [ref]$tokens, [ref]$errors)
if ($errors.Count -or !$newLauncher.Contains("'$variable'")) { throw 'Unable to wire the reader credential safely.' }
$password = Read-Host 'MySQL GM authority reader password' -AsSecureString
if ($password.Length -eq 0) { throw 'The reader password is required.' }
$backupPaths = [Collections.Generic.List[string]]::new()
$credentialCreated = $false
$writing = $false
try {
    foreach ($path in @($operator, $launcher, $inventory)) {
        $backup = "$path.before-gm-authority"
        [IO.File]::Copy($path, $backup, $false)
        $backupPaths.Add($backup)
    }
    [pscredential]::new($variable, $password) | Export-Clixml -LiteralPath $credential -NoClobber
    $credentialCreated = $true
    $writing = $true
    [IO.File]::WriteAllText($launcher, $newLauncher)
    [IO.File]::WriteAllText($inventory, $inventoryText.TrimEnd() + "`n      - $variable`n")
    [IO.File]::WriteAllText($operator, $newOperator + "`n")
}
catch {
    if ($writing) {
        [IO.File]::WriteAllText($operator, $operatorText)
        [IO.File]::WriteAllText($launcher, $launcherText)
        [IO.File]::WriteAllText($inventory, $inventoryText)
    }
    if ($credentialCreated) { [IO.File]::Delete($credential) }
    foreach ($backup in $backupPaths) { [IO.File]::Delete($backup) }
    throw
}
finally {
    $password.Dispose()
}
Write-Host 'Configured Grease-Monkey GM authority. Restart Grease-Monkey from the launcher, then check GM authorization in NOD.'
