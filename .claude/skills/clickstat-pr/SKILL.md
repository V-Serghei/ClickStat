---
name: clickstat-pr
description: Prepares a pull request from the current ClickStat feature branch into develop - checks readiness, writes the title and description, and gives the compare link. Does not push or merge. Run only when the user types /clickstat-pr.
disable-model-invocation: true
---

# Prepare a pull request into develop

The base branch is always `develop` unless the user names another. Never push, merge, or open the pull request without a clear yes.

## 1. Readiness

Report each item as OK or a problem:

1. Branch is `feature/...`, working tree is clean (`git status --short`).
2. `git fetch origin`; `git merge-base --is-ancestor origin/develop HEAD` succeeds. If not, suggest `/clickstat-sync-develop`.
3. Checks: read `.claude/check-results/last.json`. It counts only if `status` is `PASS` and it is newer than the last commit (`git log -1 --format=%cI`). Otherwise run `.claude/hooks/verify.ps1` (timeout at least 600000 ms).
4. Branch is on origin: `git ls-remote --heads origin <branch>`. If not, the user pushes: `git push -u origin <branch>`.
5. `docs/REFACTORING_PLAN.md` reflects the work. If not, suggest `/clickstat-plan-update`.

## 2. Title and description

Read `git log --oneline origin/develop..HEAD` and `git diff --stat origin/develop...HEAD`. If the user-level `pr-description` skill is available, follow it. Otherwise write in English:

```
## What
## Why
## Changes
## Checks
- restore / build / test: <real result, test count>
- manual checks still needed: <from the plan>
## Plan
<stage and items of docs/REFACTORING_PLAN.md this closes>
```

Title: Conventional Commits style, at most 72 chars. Add the PR attribution line that the system currently requires, if any. Never claim a check that did not run.

## 3. Hand over

Save the description to `.claude/pr-description.md` (ignored by git) and give the user:

- the title;
- the compare link: `https://github.com/V-Serghei/ClickStat/compare/develop...<branch>?expand=1`;
- if `gh` is installed, the command they can run: `gh pr create --base develop --head <branch> --title "<title>" --body-file .claude/pr-description.md`.
