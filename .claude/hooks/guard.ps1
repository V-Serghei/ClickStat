# Blocks dangerous shell commands before they run. Works in Windows PowerShell 5.1. Keep this file ASCII.
#
# Hook mode (PreToolUse on Bash|PowerShell): reads the hook JSON from stdin.
#   Exit 0 = allowed. Exit 2 = blocked; stderr goes back to Claude.
# Manual mode: pass a command string. Exit 0 = allowed, 2 = blocked (reason printed).
#
# Blocked:
#   1. git push to develop, master or release, any force push, --all/--mirror,
#      and a plain push while the current branch is protected.
#   2. Any command that names the user's data folder Documents\KeyClick.
#   3. dotnet build/test/run/publish/clean/msbuild/ef while ClickStat runs
#      from this repository's bin\Release.
param(
    [switch]$Hook,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Command
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { Join-Path $PSScriptRoot '..\..' }
$root = [IO.Path]::GetFullPath($root)
$protected = '(develop|master|release)'

function Get-CurrentBranch {
    try {
        $branch = & git -C $root branch --show-current 2>$null
        if ($LASTEXITCODE -eq 0) { return [string]$branch }
    }
    catch { }
    return ''
}

function Test-ReleaseAppRunning {
    $release = '\bin\Release\'
    foreach ($running in @(Get-Process -Name 'ClickStat*' -ErrorAction SilentlyContinue)) {
        $path = $null
        try { $path = $running.Path } catch { }
        if ($path -and $path.StartsWith($root.TrimEnd('\') + '\', 'OrdinalIgnoreCase') -and
            $path.IndexOf($release, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            return $true
        }
    }
    return $false
}

# Returns a reason to block, or an empty string.
function Get-BlockReason([string]$text) {
    if (-not $text) { return '' }

    # 2. User data folder: a literal path, or a path built from the Documents folder.
    # Searching source code for the words (grep, rg, git grep, Select-String, findstr)
    # is allowed unless the command contains the literal path itself.
    $isSearch = $text -match '(?i)^\s*(grep|egrep|rg|findstr|Select-String|git\s+grep)\b'
    $buildsPath = $text -match '(?i)(GetFolderPath|SpecialFolder|\[Environment\]).*MyDocuments.*KeyClick'
    if ($text -match '(?i)Documents["'']?\s*[\\/]+\s*["'']?KeyClick' -or ($buildsPath -and -not $isSearch)) {
        return 'The command names Documents\KeyClick, the user''s real ClickStat data. ' +
            'Tests and tools must use temporary data. If the user needs something from that folder, ask them to do it themselves.'
    }

    # 1. Git push rules, checked per command segment.
    foreach ($segment in ($text -split '&&|\|\||;|\r?\n|\|')) {
        if ($segment -notmatch '(?i)\bgit\b.*\bpush\b') { continue }
        $push = $segment.Substring($segment.ToLowerInvariant().IndexOf('push'))
        if ($push -match '(?i)(\s|^)(--force(-with-lease|-if-includes)?|-f|--mirror|--all|--delete|-d)(\s|=|$)' -or
            $push -match '\s\+\S') {
            return 'Force push, --all, --mirror and branch deletion via push are not allowed. Ask the user to do it themselves.'
        }
        if ($push -match "(?i)(\s|:|/)$protected(\s|$|[""'])") {
            return "Pushing to develop, master or release is not allowed: these branches are protected and change only through pull requests. " +
                'Push the feature branch and let the user open a pull request.'
        }
        if ($push -match '(?i)^push\s*(-u\s+|--set-upstream\s+)?(origin)?\s*$') {
            $current = Get-CurrentBranch
            if ($current -match "^(?i)$protected$") {
                return "The current branch is $current, which is protected. Do not push it; switch to a feature branch."
            }
        }
    }

    # 3. Build while the Release app is running.
    if ($text -match '(?i)\b(dotnet(\.exe)?\s+(build|test|run|publish|clean|msbuild|ef)\b|msbuild(\.exe)?\b)') {
        if (Test-ReleaseAppRunning) {
            return 'ClickStat is running from bin\Release. Do not build and do not close it. Report that the check is blocked.'
        }
    }
    return ''
}

if (-not $Hook) {
    $reason = Get-BlockReason ($Command -join ' ')
    if ($reason) { "BLOCKED: $reason"; exit 2 }
    'ALLOWED'
    exit 0
}

# Hook mode: a problem in this script must not block every command.
try {
    $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $reason = Get-BlockReason ([string]$request.tool_input.command)
    if (-not $reason) { exit 0 }
    [Console]::Error.WriteLine("Blocked by .claude/hooks/guard.ps1: $reason")
    exit 2
}
catch {
    exit 0
}
