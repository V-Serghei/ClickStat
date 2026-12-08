---
name: clickstat-next
description: Picks the next small ClickStat task from docs/REFACTORING_PLAN.md and turns it into concrete steps, tests to write first, and a branch name. Read-only. Use when the user asks what to do next in ClickStat ("что дальше", "следующая задача", "что делать по плану").
---

# Next task from the plan

Only read and suggest. Do not edit files, create branches, or commit.

## 1. Read the state

1. `docs/REFACTORING_PLAN.md`: sections "Как работаем", "Как выбираем следующую задачу", and the open `- [ ]` items of the earliest unfinished stage.
2. `docs/PERFORMANCE_NOTES.md` if the task touches UI, input or speed.
3. `git branch --show-current`, `git status --short`, `git log --oneline origin/develop..HEAD`: unfinished work comes first. If the current branch has uncommitted or unmerged work, say so and suggest finishing it.
4. Read the code the candidate task touches. Check whether the item is already done in code but not ticked; report such items for `/clickstat-plan-update`.

## 2. Choose one task

Follow the plan order. Prefer the smallest item that leaves a working app and can be checked by tests. One responsibility move at a time; never mix renaming, behavior change and optimization.

## 3. Answer (in Russian, short)

- **Задача:** plan stage and item, one sentence.
- **Почему сейчас:** link to "Как выбираем следующую задачу" or a dependency.
- **Файлы:** `path:line` of the code to change.
- **Сначала тесты:** 2-5 test cases that fix current behavior, from the stage's "Проверки" section. Temporary data only.
- **Шаги:** 3-7 steps the user can do themselves (the plan says the user writes code; the assistant edits only when asked).
- **Готово, когда:** from the stage's "Готово, когда".
- **Ветка:** `feature/<short-kebab-name>` from `develop`.
- **Риски:** what can break and how to notice it.

Offer to call the `test-designer` agent for detailed test cases.
