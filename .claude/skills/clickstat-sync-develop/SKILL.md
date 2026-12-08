---
name: clickstat-sync-develop
description: Brings the current ClickStat feature branch up to date with origin/develop, resolves merge conflicts, and verifies the result so the branch can be pushed and merged by pull request. Never pushes and never changes develop. Run only when the user types /clickstat-sync-develop.
disable-model-invocation: true
---

# Sync a feature branch with develop

Goal: the branch merges into `origin/develop` without conflicts and passes the checks. `develop`, `master` and `release` are protected on origin and change only through pull requests: never push, merge into, or commit on them.

## 1. Check the start

1. `git branch --show-current` must be a `feature/...` branch. Otherwise stop.
2. `git status --short`: the working tree must be clean. If not, stop and suggest `/clickstat-commit` first. Never stash or discard the user's changes without asking.
3. `git fetch origin`.

## 2. Decide

- `git merge-base --is-ancestor origin/develop HEAD` succeeds: already up to date. Report and go to step 4.
- Otherwise run `git merge-tree --write-tree origin/develop HEAD`. Exit code 0 means no conflicts; non-zero lists the conflicting files.

Report the number of new commits on develop (`git log --oneline HEAD..origin/develop`) and the conflicting files. Ask the user: merge `origin/develop` into the branch (default, keeps history, safe for a pushed branch) or rebase (only if the branch was never pushed: check `git ls-remote --heads origin <branch>`).

## 3. Merge and resolve

1. `git merge origin/develop` (or `git rebase origin/develop` if chosen).
2. For each conflict: read both sides and the commits that changed them (`git log --oneline -3 origin/develop -- <file>`, same for HEAD). Keep the intent of both sides. Never resolve by blindly taking one side of a whole file.
3. Special cases:
   - `Data/Migrations/*` and `DataContextModelSnapshot.cs`: do not hand-merge two migrations into one. Keep both migration files; if both sides changed the snapshot, stop and ask: the usual fix is to remove the branch migration and regenerate it with `/clickstat-migration`.
   - `Localization/*.json`: keep all keys from both sides; check the JSON still parses.
   - `docs/*.md`: keep both texts, then remove real duplicates.
4. After resolving, search for leftover markers: `git diff --check` and a search for `<<<<<<<`, `=======`, `>>>>>>>` in changed files.
5. If a conflict needs a product decision, stop with `git merge --abort` (or `git rebase --abort`), report and ask.

## 4. Verify

Run the check script (timeout at least 600000 ms):

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .claude/hooks/verify.ps1
```

On FAIL, fix only what the merge broke; do not weaken tests.

## 5. Commit and report

A merge with resolved conflicts needs a commit: show the message (`Merge origin/develop into <branch>`, list of resolved files in the body) and commit after the user's yes. Then confirm `git merge-base --is-ancestor origin/develop HEAD` succeeds.

Report: commits taken from develop, each conflict and how it was resolved, check result. The user pushes: `git push origin <branch>` (or `--force-with-lease` after a rebase, which the user runs themselves).
