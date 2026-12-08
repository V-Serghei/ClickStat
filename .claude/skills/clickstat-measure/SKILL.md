---
name: clickstat-measure
description: Measures CPU, memory, threads and handles of the ClickStat process the user already started, for a named scenario, and compares runs with the baseline in docs/PERFORMANCE_NOTES.md. Read-only towards the app. Use when the user asks to measure ClickStat performance ("замерь", "сделай замер", "сравни производительность").
---

# Measure ClickStat performance

The user starts ClickStat and does the scenario. You only sample the running process. Never start, close or restart the app, never read `Documents\KeyClick`.

## 1. Agree the scenario

Use the scenarios from `docs/REFACTORING_PLAN.md` ("Проверка производительности") and `docs/PERFORMANCE_NOTES.md` ("Что проверить после пересборки"). Short names:

- `idle-tray` - 10 min, window hidden in the tray, no input (`-Seconds 600`);
- `active-minute` - 60 s of keyboard, mouse, scroll and fast tab switching;
- `hidden-active` - 60 s of active input with the window hidden;
- `achievements-switch` - 60 s switching achievements/mouse/words while moving the mouse;
- `cold-start` - start the app, then sample 30 s.

Tell the user what to do, and that power mode and load must match the earlier run.

## 2. Run

When the user says they are ready:

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .claude/skills/clickstat-measure/measure.ps1 -Scenario <name> -Seconds <n>
```

Timeout: seconds + 60 s, at most 600000 ms (for longer runs use a background command). Exit 3: the app is not running - ask the user to start it.

## 3. Report (in Russian)

- The table from the output and the result file in `.claude/measure-results/`.
- Comparison with earlier runs of the same scenario in that folder and with the baseline in `PERFORMANCE_NOTES.md` ("Исходный замер": average 1.53% CPU, peak 5.55% on 16 logical CPUs). Show the difference, not conclusions the data does not support.
- One run is not proof. Suggest repeating if the difference is small or the scenario differed.
- UI delivery latency (`input.ui_batch`) lives in the app's diagnostics log; this script does not read it. Ask the user to share it if needed.

Offer `/clickstat-plan-update` to record the numbers in `PERFORMANCE_NOTES.md`; write them only after the user agrees.
