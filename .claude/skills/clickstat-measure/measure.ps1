# Samples CPU and memory of a running ClickStat process. Read-only: it never
# starts, stops or changes the app and never reads the user's data folder.
# Works in Windows PowerShell 5.1. Keep this file ASCII.
#
# Usage: measure.ps1 -Scenario active-minute [-Seconds 60] [-Interval 1] [-ProcessName ClickStat.App]
# Exit 0 = measured, 3 = process not found. Writes JSON and a Markdown summary to
# .claude/measure-results/<time>-<scenario>.{json,md} and prints the summary.
param(
    [Parameter(Mandatory = $true)][string]$Scenario,
    [int]$Seconds = 60,
    [double]$Interval = 1,
    [string]$ProcessName = 'ClickStat.App'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { Join-Path $PSScriptRoot '..\..\..' }
$root = [IO.Path]::GetFullPath($root)
$outDir = Join-Path $root '.claude\measure-results'
$safeScenario = ($Scenario -replace '[^A-Za-z0-9_-]', '-')

$process = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $process) { "Process $ProcessName is not running. Start ClickStat yourself and run again."; exit 3 }

$cores = [Environment]::ProcessorCount
$samples = New-Object System.Collections.ArrayList
$started = Get-Date
$prevCpu = $process.TotalProcessorTime.TotalMilliseconds
$prevTime = [Diagnostics.Stopwatch]::StartNew()

while ($prevTime.Elapsed.TotalSeconds -lt $Seconds) {
    Start-Sleep -Milliseconds ([int]($Interval * 1000))
    $process.Refresh()
    if ($process.HasExited) { break }
    $cpu = $process.TotalProcessorTime.TotalMilliseconds
    $elapsedMs = $prevTime.Elapsed.TotalMilliseconds
    $null = $samples.Add([pscustomobject]@{
        t = [math]::Round($elapsedMs / 1000, 1)
        cpuPercent = [math]::Round(($cpu - $prevCpu) / ($Interval * 1000 * $cores) * 100, 2)
        workingSetMB = [math]::Round($process.WorkingSet64 / 1MB, 1)
        privateMB = [math]::Round($process.PrivateMemorySize64 / 1MB, 1)
        threads = $process.Threads.Count
        handles = $process.HandleCount
    })
    $prevCpu = $cpu
}

if ($samples.Count -eq 0) { "No samples: the process exited."; exit 3 }

function Get-Stats($name) {
    $values = @($samples | ForEach-Object { $_.$name } | Sort-Object)
    $avg = ($values | Measure-Object -Average).Average
    $p95 = $values[[math]::Min($values.Count - 1, [int][math]::Ceiling($values.Count * 0.95) - 1)]
    [pscustomobject]@{ avg = [math]::Round($avg, 2); p95 = $p95; max = $values[-1]; min = $values[0] }
}

$summary = [ordered]@{
    scenario = $Scenario
    started = $started.ToString('s')
    seconds = $Seconds
    samples = $samples.Count
    logicalCpus = $cores
    processPath = $(try { $process.Path } catch { '' })
    commit = $(try { (& git -C $root rev-parse --short HEAD) } catch { '' })
    cpuPercent = Get-Stats 'cpuPercent'
    workingSetMB = Get-Stats 'workingSetMB'
    privateMB = Get-Stats 'privateMB'
    threads = Get-Stats 'threads'
    handles = Get-Stats 'handles'
}

$null = New-Item -ItemType Directory -Force -Path $outDir
$base = Join-Path $outDir ($started.ToString('yyyyMMdd-HHmmss') + "-$safeScenario")
([ordered]@{ summary = $summary; samples = $samples } | ConvertTo-Json -Depth 5) |
    Set-Content -LiteralPath "$base.json" -Encoding UTF8

$lines = @(
    "# Measurement: $Scenario",
    '',
    "Start $($summary.started), $($samples.Count) samples over $Seconds s, $cores logical CPUs, commit $($summary.commit).",
    '',
    '| Metric | avg | p95 | max | min |',
    '|---|---|---|---|---|'
)
foreach ($name in 'cpuPercent', 'workingSetMB', 'privateMB', 'threads', 'handles') {
    $s = $summary[$name]
    $lines += "| $name | $($s.avg) | $($s.p95) | $($s.max) | $($s.min) |"
}
$lines += ''
$lines += 'cpuPercent is the share of total CPU (all logical CPUs).'
$lines | Set-Content -LiteralPath "$base.md" -Encoding UTF8
$lines
"Saved: $base.json"
exit 0
