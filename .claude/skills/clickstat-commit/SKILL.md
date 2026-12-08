---
name: clickstat-commit
description: Splits the current ClickStat changes into logical commits, verifies them first, and commits only after the user confirms. Never pushes. Run only when the user types /clickstat-commit.
disable-model-invocation: true
---

# Commit ClickStat changes

The user asked for commits by running this skill. Commit only after their confirmation in step 4. Never push, never amend or rebase existing commits, never switch branches.

## 1. Look

1. Run `git branch --show-current`. If it is `develop`, `master` or `release`, stop: commits go to a `feature/...` branch. Suggest a branch name and ask.
2. Run `git status --short --untracked-files=all` and `git diff HEAD --stat`. Read the diff and every untracked file you plan to commit.
3. Never stage: databases (`*.db`, `*.sqlite*`), logs, backups, `bin/`, `obj/`, `.claude/check-results/`, `.claude/measure-results/`, `*.user`, secrets, IDE settings. If such a file is not ignored, tell the user and suggest a `.gitignore` line.
4. Staged and deleted at the same time (`AD`) or staged copies of files that live elsewhere: report and ask before touching the index.

## 2. Verify

Run the `clickstat-verify` check script:

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .claude/hooks/verify.ps1
```

Use a timeout of at least 600000 ms. Commit only on PASS. On FAIL or BLOCKED, report it and stop. The user may say to commit anyway; then say in the commit body that checks did not pass.

## 3. Group

Follow `docs/REFACTORING_PLAN.md`: do not mix renaming, behavior changes and optimization in one commit. Typical groups:

- product code with its tests and the docs that describe it;
- tooling: `.claude/`, `CLAUDE.md`, `.gitignore`, CI;
- a migration with its model change (never split them).

A file in two groups: stage it with its main group; do not use `git add -p` unless the user asks.

## 4. Propose and confirm

Show each planned commit: message and file list. Message format, in English, Conventional Commits:

```
<type>: <what changed, imperative, at most 72 chars>

- short bullet per notable change
```

Types: `feat`, `fix`, `perf`, `refactor`, `test`, `docs`, `chore`, `ci`. End each message with the attribution trailer that the system currently requires, if any.

Ask: "Commit these N commits?" and wait for a clear yes.

## 5. Commit and report

Stage by explicit paths, never `git add -A` or `git add .`. Commit with a here-doc message. Then show `git log --oneline -<N>` and `git status --short`. Remind the user that pushing is theirs: `git push -u origin <branch>`.
