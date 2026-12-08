# Runs the same checks as CI. Works in Windows PowerShell 5.1. Keep this file ASCII.
# Manual run: exit code 0 = PASS, 1 = FAIL, 3 = BLOCKED.
# -Hook: Stop hook mode. Always exits 0 and answers with JSON.
param(
    [switch]$Hook,
    [int]$TimeoutSeconds = 540
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { Join-Path $PSScriptRoot '..\..' }
$root = [IO.Path]::GetFullPath($root)
$results = Join-Path $root '.claude\check-results'
$lastFile = Join-Path $results 'last.json'
$reportedFile = Join-Path $results 'reported.txt'
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)

function Write-Answer($value) {
    [Console]::Out.WriteLine(($value | ConvertTo-Json -Compress))
}

# A hash of the files that affect the build. Empty if Git cannot list them.
function Get-Fingerprint {
    try {
        $names = & git -C $root -c core.quotepath=off ls-files -co --exclude-standard
        if ($LASTEXITCODE -ne 0) { return '' }
        $lines = foreach ($name in ($names | Sort-Object -Unique)) {
            if ($name -like '.claude/*') { continue }
            if ($name -notmatch '(?i)\.(cs|xaml|csproj|sln|props|targets|json|resx|config|yml|ico|jpg)$') { continue }
            $path = Join-Path $root $name
            if (Test-Path -LiteralPath $path) { "$name " + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
        }
        $bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))
        $sha = [Security.Cryptography.SHA256]::Create()
        return [BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', ''
    }
    catch { return '' }
}

function New-Result($status, $reason, $log) {
    [pscustomobject]@{
        status = $status; reason = $reason; log = $log
        fingerprint = $script:fingerprint; steps = @($script:steps)
        time = (Get-Date).ToString('s')
    }
}

function Invoke-Step($name, $arguments, $runDir) {
    $log = Join-Path $runDir "$name.log"
    $command = 'dotnet ' + ($arguments -join ' ')
    $left = [int]($deadline - (Get-Date)).TotalMilliseconds
    if ($left -le 0) { return @{ code = -1; timeout = $true; text = ''; log = $log; command = $command } }

    $process = Start-Process -FilePath $script:dotnet -ArgumentList $arguments -WorkingDirectory $root `
        -NoNewWindow -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $null = $process.Handle # Needed in PowerShell 5.1 to read ExitCode later.
    $timeout = -not $process.WaitForExit($left)
    if ($timeout) {
        # Through cmd: in PowerShell 5.1, redirected stderr would become an exception here.
        & cmd.exe /c "taskkill /PID $($process.Id) /T /F >nul 2>&1"
        $null = $process.WaitForExit(5000)
        $code = -1
    }
    else {
        $process.WaitForExit()
        $code = $process.ExitCode
    }
    $text = [string](Get-Content -LiteralPath $log -Raw -Encoding UTF8 -ErrorAction SilentlyContinue)
    $errorText = [string](Get-Content -LiteralPath "$log.err" -Raw -Encoding UTF8 -ErrorAction SilentlyContinue)
    if ($errorText) {
        $text += "`n" + $errorText
        Add-Content -LiteralPath $log -Value $errorText -Encoding UTF8 -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath "$log.err" -ErrorAction SilentlyContinue
    $null = $script:steps.Add("$command -> exit code $code")
    return @{ code = $code; timeout = $timeout; text = $text; log = $log; command = $command }
}

# True only if every reported error is about the computer, not the code.
function Test-EnvironmentError($text) {
    $environment = 'NU1301|MSB3021|MSB3026|MSB3027|MSB3491|No space left|not enough space|' +
        'compatible \.NET SDK was not found|NETSDK1045|Unable to load the service index|No such host'
    $errors = @($text -split "`r?`n" | Where-Object { $_ -match '\berror\b.*\b[A-Z]{2,}\d{3,}\b' })
    if ($errors.Count -gt 0) {
        return @($errors | Where-Object { $_ -notmatch $environment }).Count -eq 0
    }
    return $text -match $environment
}

function Invoke-Checks($runDir) {
    $release = '\bin\Release\'
    foreach ($running in @(Get-Process -Name 'ClickStat*' -ErrorAction SilentlyContinue)) {
        $path = $null
        try { $path = $running.Path } catch { }
        if ($path -and $path.StartsWith($root.TrimEnd('\') + '\', 'OrdinalIgnoreCase') -and
            $path.IndexOf($release, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            return New-Result 'BLOCKED' "ClickStat is running from bin\Release, so the check was skipped. No commands were run." $runDir
        }
    }

    $found = Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $found) { return New-Result 'BLOCKED' 'dotnet was not found.' $runDir }
    $script:dotnet = $found.Source

    $env:DOTNET_CLI_UI_LANGUAGE = 'en'
    $env:DOTNET_NOLOGO = '1'
    # No helper processes may stay alive: they would keep the hook's output open.
    $env:MSBUILDDISABLENODEREUSE = '1'
    $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    $env:UseSharedCompilation = 'false'
    # Keep test diagnostics out of the user's Documents\KeyClick folder.
    $env:CLICKSTAT_DIAGNOSTICS_DIR = Join-Path $runDir 'diagnostics'

    $commands = @(
        @{ name = '1-restore'; args = @('restore', 'ClickStat.sln') },
        @{ name = '2-build'; args = @('build', 'ClickStat.sln', '--configuration', 'Release', '--no-restore') },
        @{ name = '3-test'; args = @('test', 'ClickStat.Tests/ClickStat.Tests.csproj', '--configuration', 'Release', '--no-build') }
    )
    $testSummary = ''
    foreach ($item in $commands) {
        $step = Invoke-Step $item.name $item.args $runDir
        if ($step.timeout) {
            # A hanging test may be a code bug. A slow restore or build gives no verdict.
            $status = if ($item.name -eq '3-test' -and $step.text) { 'FAIL' } else { 'BLOCKED' }
            return New-Result $status "Time limit reached: $($step.command)" $step.log
        }
        if ($step.code -ne 0) {
            if ($item.name -ne '3-test' -and (Test-EnvironmentError $step.text)) {
                return New-Result 'BLOCKED' "Environment problem: $($step.command)" $step.log
            }
            $details = @($step.text -split "`r?`n" |
                Where-Object { $_ -match '\berror\b|\[FAIL\]|^\s*Failed ' } |
                ForEach-Object { $_.Trim() } | Select-Object -Unique -First 10) -join "`n"
            return New-Result 'FAIL' "Failed: $($step.command) (exit code $($step.code))`n$details" $step.log
        }
        if ($item.name -eq '3-test') {
            if ($step.text -notmatch 'Failed:\s*0, Passed:\s*(\d+), Skipped:\s*\d+, Total:\s*\d+' -or [int]$Matches[1] -eq 0) {
                return New-Result 'BLOCKED' 'dotnet test ended without any passed tests, so the result is not confirmed.' $step.log
            }
            $testSummary = $Matches[0]
        }
    }
    return New-Result 'PASS' "All checks passed. $testSummary" $runDir
}

function Invoke-AllChecks {
    $script:steps = New-Object System.Collections.ArrayList
    $mutex = $null
    $owned = $false
    try {
        $key = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash(
            [Text.Encoding]::UTF8.GetBytes($root.ToLowerInvariant()))) -replace '-', ''
        $mutex = New-Object System.Threading.Mutex($false, "Local\ClickStatVerify-$key")
        try { $owned = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $owned = $true }
        if (-not $owned) { return New-Result 'BLOCKED' 'Another check of this project is already running.' '' }

        $runDir = Join-Path $results ((Get-Date).ToString('yyyyMMdd-HHmmss') + "-$PID")
        $null = New-Item -ItemType Directory -Force -Path $runDir
        try { $result = Invoke-Checks $runDir }
        catch { $result = New-Result 'BLOCKED' "The check script failed: $($_.Exception.Message)" $runDir }

        $json = $result | ConvertTo-Json
        Set-Content -LiteralPath (Join-Path $runDir 'summary.json') -Value $json -Encoding UTF8
        Set-Content -LiteralPath $lastFile -Value $json -Encoding UTF8
        # Keep the 20 newest runs. Only folders named by this script are removed.
        Get-ChildItem -LiteralPath $results -Directory |
            Where-Object { $_.Name -match '^\d{8}-\d{6}-\d+$' } | Sort-Object Name -Descending |
            Select-Object -Skip 20 | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        return $result
    }
    finally {
        if ($owned) { $mutex.ReleaseMutex() }
        if ($mutex) { $mutex.Dispose() }
    }
}

try {
    if (-not $Hook) {
        $script:fingerprint = Get-Fingerprint
        $result = Invoke-AllChecks
        "Result: $($result.status)"
        $result.reason
        $result.steps
        "Logs: $($result.log)"
        exit $(switch ($result.status) { 'PASS' { 0 } 'FAIL' { 1 } default { 3 } })
    }

    # If the input cannot be read, never block: that could start an endless loop.
    $alreadyContinuing = $true
    try {
        $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
        $alreadyContinuing = $null -eq $request -or [bool]$request.stop_hook_active
    }
    catch { }

    # Off switches.
    if ($env:CLICKSTAT_SKIP_STOP_HOOK -eq '1') { exit 0 }
    if (Test-Path -LiteralPath (Join-Path $results 'disable-hook')) { exit 0 }

    $script:fingerprint = Get-Fingerprint
    $last = $null
    $reported = ''
    try { $last = Get-Content -LiteralPath $lastFile -Raw -Encoding UTF8 | ConvertFrom-Json } catch { }
    try { $reported = (Get-Content -LiteralPath $reportedFile -Raw).Trim() } catch { }

    $same = $script:fingerprint -and $last -and $last.fingerprint -eq $script:fingerprint
    if ($same -and $last.status -eq 'PASS') { exit 0 }
    if ($same -and $last.status -eq 'FAIL' -and ($alreadyContinuing -or $reported -eq $script:fingerprint)) {
        Write-Answer @{ systemMessage = "ClickStat check: still FAIL, files have not changed. Log: $($last.log)" }
        exit 0
    }

    $result = Invoke-AllChecks
    switch ($result.status) {
        'PASS' { Write-Answer @{ systemMessage = "ClickStat check: PASS. $($result.reason)" } }
        'FAIL' {
            # Block only if the notice can be saved; otherwise every reply could be blocked.
            $saved = $false
            try {
                Set-Content -LiteralPath $reportedFile -Value $script:fingerprint -Encoding ASCII
                $saved = $true
            }
            catch { }
            if ($alreadyContinuing -or -not $saved) {
                Write-Answer @{ systemMessage = "ClickStat check: FAIL. $($result.reason)`nLog: $($result.log)" }
            }
            else {
                Write-Answer @{
                    decision = 'block'
                    reason = "ClickStat check: FAIL.`n$($result.reason)`nLog: $($result.log)`n" +
                        'Read the log. Fix the problem only if it is part of the current task; otherwise report it to the user. Do not weaken tests.'
                }
            }
        }
        default { Write-Answer @{ systemMessage = "ClickStat check: BLOCKED (not PASS). $($result.reason) Log: $($result.log)" } }
    }
    exit 0
}
catch {
    $message = "ClickStat check: BLOCKED (not PASS). $($_.Exception.Message)"
    if ($Hook) { Write-Answer @{ systemMessage = $message }; exit 0 }
    $message
    exit 3
}
