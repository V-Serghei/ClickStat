# Finds mojibake: UTF-8 text that was decoded as Windows-1252 and saved again
# (for example a Cyrillic letter that became two Latin-1 characters), and bytes
# that are not valid UTF-8. Works in Windows PowerShell 5.1. Keep this file ASCII.
#
# Hook mode (PostToolUse on Edit|Write|MultiEdit): reads the hook JSON from stdin.
#   Exit 0 = clean or not a checked file. Exit 2 = problem; stderr goes back to Claude.
# Manual mode: pass file paths as arguments. Exit 0 = clean, 1 = problem found.
param(
    [switch]$Hook,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Paths
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$checkedExtensions = '(?i)\.(cs|xaml|json|csproj|props|targets|resx|config|md|yml|ps1)$'
# Lead byte of a 2-byte UTF-8 sequence shown as Latin-1, then a continuation byte
# shown as Latin-1 or Windows-1252; 3-byte sequences for dashes, arrows and box
# drawing; the start of a 4-byte emoji; and U+FFFD for bytes that are not UTF-8.
$pattern = '[\u00C2-\u00DF][\u0080-\u00BF\u0152\u0153\u0160\u0161\u0178\u017D\u017E\u0192\u02C6\u02DC\u2013\u2014\u2018-\u201E\u2020-\u2022\u2026\u2030\u2039\u203A\u20AC\u2122]' +
    '|\u00E2[\u20AC\u201D\u2020\u2122]|\u00F0\u0178|\uFFFD'
# Characters that legitimately follow these letters in real text are plain ASCII,
# so Spanish or German words do not match.

function Find-Mojibake([string]$path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $text = (New-Object System.Text.UTF8Encoding($false, $false)).GetString($bytes)
    $found = New-Object System.Collections.ArrayList
    $lineNumber = 0
    foreach ($line in ($text -split "`r?`n")) {
        $lineNumber++
        if ($line -match $pattern) {
            $sample = $line.Trim()
            if ($sample.Length -gt 80) { $sample = $sample.Substring(0, 80) + '...' }
            $null = $found.Add("${path}:${lineNumber}: $sample")
            if ($found.Count -ge 10) { $null = $found.Add('...'); break }
        }
    }
    return , $found
}

function Test-Files([string[]]$files) {
    $problems = New-Object System.Collections.ArrayList
    foreach ($file in $files) {
        if (-not $file -or $file -notmatch $checkedExtensions) { continue }
        if ($file -match '[\\/]\.claude[\\/]check-results[\\/]') { continue }
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        foreach ($item in (Find-Mojibake $file)) { $null = $problems.Add($item) }
    }
    return , $problems
}

$message = 'Broken text encoding (mojibake or invalid UTF-8) found. ' +
    'Rewrite the affected text as real characters and save the file as UTF-8. ' +
    'If a string is stored data or user-visible text, check where else it is used.'

if (-not $Hook) {
    $problems = Test-Files $Paths
    if ($problems.Count -eq 0) { 'OK'; exit 0 }
    $message
    $problems
    exit 1
}

# Hook mode: never fail the tool call because of a problem in this script.
try {
    $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $file = [string]$request.tool_input.file_path
    if (-not $file) { exit 0 }
    $problems = Test-Files @($file)
    if ($problems.Count -eq 0) { exit 0 }
    [Console]::Error.WriteLine($message)
    foreach ($item in $problems) { [Console]::Error.WriteLine($item) }
    exit 2
}
catch {
    exit 0
}
