function Get-NighthavenMySqlClient {
    param([string]$MySqlBin, [string]$ClientDefaultsFile, [string]$ServerHost, [int]$ServerPort, [guid]$ExpectedServerUuid)

    $bin = Get-Item -LiteralPath $MySqlBin
    $defaults = Get-Item -LiteralPath $ClientDefaultsFile
    if (!$bin.PSIsContainer -or $defaults.PSIsContainer) {
        throw 'Specify a MySQL binary directory and a private MySQL client option file.'
    }

    # Limit the file to credentials and connection options. A mysqldump or mysql
    # option group could otherwise silently change which objects are read or written.
    $connectionKeys = @('user', 'password', 'host', 'port', 'protocol', 'ssl-mode', 'ssl-ca', 'ssl-capath', 'ssl-cert', 'ssl-key')
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $clientGroup = $false
    $tlsMode = 'REQUIRED'
    foreach ($line in [IO.File]::ReadLines($defaults.FullName)) {
        $setting = $line.Trim()
        if (!$setting -or $setting.StartsWith('#') -or $setting.StartsWith(';')) { continue }
        if ($setting -ceq '[client]' -and !$clientGroup) {
            $clientGroup = $true
            continue
        }
        if (!$clientGroup -or $setting -cnotmatch '^([a-z-]+)\s*=\s*(.*)$' -or
            $connectionKeys -cnotcontains $Matches[1] -or !$seen.Add($Matches[1])) {
            throw 'The MySQL option file must contain one [client] group and only individual connection settings.'
        }
        if ($Matches[1] -ceq 'ssl-mode') {
            $tlsMode = $Matches[2].Trim('"', "'").ToUpperInvariant()
            if ($tlsMode -notin @('REQUIRED', 'VERIFY_CA', 'VERIFY_IDENTITY')) {
                throw 'The MySQL operation requires TLS. Set ssl-mode to REQUIRED, VERIFY_CA, or VERIFY_IDENTITY.'
            }
        }
        if ($Matches[1] -ceq 'user' -and !$Matches[2].Trim('"', "'")) {
            throw 'Set the MySQL user in the private client option file.'
        }
    }
    if (!$seen.Contains('user')) { throw 'Set the MySQL user in the private client option file.' }

    $suffix = if ($IsWindows) { '.exe' } else { '' }
    return @{
        Mysql = Join-Path $bin.FullName "mysql$suffix"
        Dump = Join-Path $bin.FullName "mysqldump$suffix"
        Arguments = @("--defaults-file=$($defaults.FullName)", '--no-login-paths', '--protocol=TCP',
            "--host=$ServerHost", "--port=$ServerPort", "--ssl-mode=$tlsMode",
            '--default-character-set=utf8mb4')
        # MySQL rejects an invalid JSON path. Evaluate the status on the same
        # connection that will dump or import the schema, before processing data.
        IdentityGuard = "SET @nighthaven_target_guard = JSON_EXTRACT('{}', IF(@@server_uuid = '$ExpectedServerUuid', '$', 'wrong server UUID'))"
    }
}

function Invoke-NighthavenMySqlClient {
    param([string]$Binary, [string[]]$Arguments, [string]$Operation, [string]$SqlPrefix,
        [IO.Stream]$SqlStream, [switch]$FailOnWarnings)

    if (!(Test-Path -LiteralPath $Binary -PathType Leaf)) {
        throw "MySQL client binary was not found at '$Binary'."
    }
    $start = [Diagnostics.ProcessStartInfo]::new($Binary)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $utf8 = [Text.UTF8Encoding]::new($false)
    $start.StandardInputEncoding = $utf8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $null = $start.Environment.Remove('MYSQL_PWD')
    $process = [Diagnostics.Process]::Start($start)
    try {
        $output = $process.StandardOutput.ReadToEndAsync()
        $errors = $process.StandardError.ReadToEndAsync()
        $inputFailed = $false
        try {
            if ($SqlPrefix) { $process.StandardInput.BaseStream.Write($utf8.GetBytes($SqlPrefix)) }
            if ($SqlStream) { $SqlStream.CopyTo($process.StandardInput.BaseStream) }
            $process.StandardInput.Close()
        }
        catch [IO.IOException] {
            # The client closes its input on the first SQL error.
            $inputFailed = $true
            $process.StandardInput.BaseStream.Dispose()
        }

        $process.WaitForExit()
        $result = $output.GetAwaiter().GetResult()
        $diagnostics = $errors.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0 -or $inputFailed -or ($FailOnWarnings -and $diagnostics.Trim())) {
            $code = [regex]::Match($diagnostics, '(?:\bERROR\s+|\bGot error:\s*)([0-9]+)').Groups[1].Value
            if ($code -eq '3143') {
                throw 'MySQL rejected the expected server UUID or a required recovery condition.'
            }
            $detail = if ($code) { " (MySQL error $code)" } else { '' }
            throw "MySQL $Operation failed$detail. Client exit code $($process.ExitCode)."
        }
        return $result.TrimEnd()
    }
    finally { $process.Dispose() }
}
