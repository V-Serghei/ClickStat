---
name: clickstat-verify
description: Verifies ClickStat changes by reviewing the diff and running the CI restore, build, and test commands. Use after changing C#, XAML, project, solution, package, SDK, or CI files, or when the user asks to check or verify ClickStat, in any language. Reports PASS, FAIL, or NOT RUN; does not fix code.
---

# Verify ClickStat

Only check and report. Do not edit files, start or close the app, commit, or push.

## 1. Review the diff

1. Run `git status --short`, `git diff HEAD --stat`, and `git diff HEAD`. Read relevant untracked files too: Git diff does not show them.
2. If the user wants the whole branch checked, also read `git diff <base>...HEAD`.
3. Look closely at test changes: deleted or skipped tests, removed or weaker assertions, changed expected values, and longer timeouts. Explain whether the product change justifies each one.

## 2. Run the checks

Run the project's check script from the repository root. Do not run the dotnet commands yourself: the script is the single source of truth and runs the same restore, build, and test commands as CI, in order, stopping at the first failure.

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .claude/hooks/verify.ps1
```

It can take several minutes; use a timeout of at least 600000 ms. The script already handles:

- ClickStat running from `bin\Release`: no commands run, result BLOCKED; report it in one line as skipped and do not ask the user to close the app;
- another check already running, missing `dotnet`, network or disk problems, time limit: BLOCKED;
- a test run with zero passed tests: BLOCKED, never PASS;
- test diagnostics kept out of `Documents\KeyClick`.

Exit code: `0` = PASS, `1` = FAIL, `3` = BLOCKED (report it as NOT RUN with the reason).

Then read `.claude/check-results/last.json` (`status`, `reason`, `steps`, `log`). On FAIL or BLOCKED, open the log folder it names (`1-restore.log`, `2-build.log`, `3-test.log`) and quote the real errors. Commands missing from `steps` were NOT RUN.

## 3. Report

In the user's language:

- **Result:** PASS only if all three commands passed; FAIL if a command found a code or project problem; otherwise NOT RUN
- **Commands:** each command, its PASS/FAIL/NOT RUN status, exit code, and real result (errors, warnings, test counts)
- **Diff:** what changed and any concerns, with test changes listed separately
- **Not checked:** what the commands do not cover, such as the real UI

Use only output you saw in this run. Passing commands do not cancel a problem found in the diff.
