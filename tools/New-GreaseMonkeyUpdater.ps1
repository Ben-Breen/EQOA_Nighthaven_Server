# Generates a synthetic bootstrap for the private Grease-Monkey test updater.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$ServerAddress,
    [ValidateRange(1,65535)][int]$ServerPort = 7000,
    [ValidatePattern('^[ -~]{1,512}\z')][string]$Note = 'Welcome to the Grease-Monkey testing world.',
    [string]$NewsFile
)

$ErrorActionPreference = 'Stop'

$address = $null
if (-not [Net.IPAddress]::TryParse($ServerAddress, [ref]$address) -or
    $address.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or
    $address.ToString() -cne $ServerAddress) {
    throw 'ServerAddress must be a dotted-decimal IPv4 address.'
}

if ($NewsFile) {
    $news = Get-Item -LiteralPath $NewsFile
    if ($news -isnot [IO.FileInfo]) {
        throw 'NewsFile must be an existing local file.'
    }
}

. (Join-Path $PSScriptRoot 'ProtocolEvidenceLab/E01BootstrapResponder.ps1') -LibraryOnly
$catalog = @(Get-E01BootstrapCatalog -ChangesText $Note -PatchAddress $address -PatchPort $ServerPort)
$fullDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $fullDirectory) {
    throw 'Choose a new output directory. Existing directories are preserved.'
}
[void][IO.Directory]::CreateDirectory($fullDirectory)

$routes = foreach ($entry in $catalog) {
    $file = [IO.Path]::GetFileName($entry.path)
    $payload = [IO.File]::Open((Join-Path $fullDirectory $file), [IO.FileMode]::CreateNew)
    try { $payload.Write($entry.body, 0, $entry.body.Length) }
    finally { $payload.Dispose() }
    [ordered]@{ path = $entry.path; file = $file; content_type = $entry.content_type }
}
if ($NewsFile) {
    $routes += [ordered]@{
        path = '/patch/web/eqoa/motd/news.html'
        file = $news.FullName
        content_type = 'text/plain'
    }
}

# The .gz route serves a gzip file as its body without HTTP content encoding.
$manifestPath = Join-Path $fullDirectory 'updater.json'
$manifest = [IO.File]::Open($manifestPath, [IO.FileMode]::CreateNew)
try {
    $bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $routes))
    $manifest.Write($bytes, 0, $bytes.Length)
}
finally { $manifest.Dispose() }

$manifestPath
