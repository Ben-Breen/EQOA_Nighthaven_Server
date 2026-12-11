# Starts the Release world with Windows DPAPI-protected PSCredential entries.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SecretFile,
    [Parameter(Mandatory)][string[]]$WorldArguments,
    [string]$Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This launcher requires PowerShell 7 on Windows for DPAPI credentials.' }
$repo = Split-Path -Parent $PSScriptRoot
$server = Join-Path $repo 'server/Nighthaven.World/bin/Release/net10.0/nighthaven-world.dll'
if (![IO.File]::Exists($server)) { throw 'Build Nighthaven.World in Release first.' }

$creds = @(Import-Clixml -LiteralPath $SecretFile)
$names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($credential in $creds) {
    if ($credential -isnot [pscredential] -or
        $credential.UserName -cnotmatch '^(?:NIGHTHAVEN|GREASE_MONKEY)_[A-Z0-9_]+$' -or
        !$names.Add($credential.UserName) -or $credential.Password.Length -eq 0) {
        throw 'Use one encrypted credential per Nighthaven environment variable.'
    }
}

$previous = @{}
try {
    foreach ($credential in $creds) {
        $name = $credential.UserName
        $previous[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $credential.GetNetworkCredential().Password)
    }
    & $Dotnet $server @WorldArguments
    exit $LASTEXITCODE
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name])
    }
}
