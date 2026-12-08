---
name: clickstat-plan-update
description: Updates docs/REFACTORING_PLAN.md (and PERFORMANCE_NOTES.md when relevant) after finished ClickStat work - ticks items proven done, fixes stale facts, adds a dated state note with real check results. Use when the user asks to update the plan, in any language, or after a task is finished.
---

# Update the refactoring plan

Edit only `docs/REFACTORING_PLAN.md` and, for UI or performance work, `docs/PERFORMANCE_NOTES.md`. Write `REFACTORING_PLAN.md` in English; `PERFORMANCE_NOTES.md` stays in its current language. Keep the existing style and structure. Do not commit.

## 1. Collect facts

1. Work since the last update: `git log --oneline origin/develop..HEAD`, `git diff origin/develop...HEAD --stat`, and uncommitted changes.
2. Check result: `.claude/check-results/last.json`. Use the test count only if `status` is `PASS`; give the date of that run. Never write a number you did not see.
3. Read the code behind each item you plan to tick.

## 2. Change

- Tick `- [ ]` -> `- [x]` only when the code and tests prove the item. Partly done: leave unticked and add a short note under the stage ("State (YYYY-MM-DD): ...").
- Fix stale facts in "Already done" and "State on ..." (test counts, "not yet ...", finished stages).
- Add or replace the top "State on YYYY-MM-DD" block: 3-6 lines, what was finished, the real check result, what is still not confirmed (manual checks, measurements).
- Never remove open items, decisions, or rules. Never mark measurements or manual checks as done without the user's data.
- Today's date comes from the environment, not from memory.

## 3. Report

Show the diff of the docs (`git diff -- docs`) and list: items ticked, facts fixed, items that look done but lack proof.
