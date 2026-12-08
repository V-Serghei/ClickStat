# ClickStat performance notes

Updated: 2026-11-12. The changes concern the UI; counting and saving events in the
background processors are not limited by the redraw rate.

## Baseline measurement

During an active minute on 2026-11-05 the process used 1.53% of total CPU on average,
peaking at 5.55% on 16 logical processors. The log recorded 1204 mouse event delivery
delays to the UI of 100 ms or more, with a maximum of 1435 ms. Achievements loaded in
371–809 ms. These are baseline figures before the current changes, not results after them.

## Finished

- LiveEventBus accumulates counters and keeps at most one pending Dispatcher job.
  The first input does not wait for a 50–100 ms timer. An event that arrives during
  delivery goes into the next batch.
- The order of physical keys and Shift for the trainer is kept separately from the
  aggregated counters. In open keyboard and mouse tabs counters and highlighting update
  on the next Dispatcher pass with Input priority.
- Hidden keyboard/mouse tabs accumulate values without redraw notifications. While the
  main window is hidden or minimized, the counter batch waits for the window to be
  restored; the UI job queue does not grow with every event.
- Historical events after restoring do not replay old highlighting and do not raise
  the current typing speed. Fresh events in the same batch keep their highlighting.
- The mouse model highlights the left, right and middle buttons, both side buttons
  and both scroll directions. Repeated blur shadow effects on cards were removed.
- Displayed mouse counters do not roll back when a read of an older database snapshot
  finishes. This guarantees monotonic values; a fully consistent boundary between the
  snapshot and live deltas remains a separate refactoring plan task.
- Achievements are shown as virtualized rows of three cards. Unchanged cards and rows
  are reused. Reopening within 10 seconds uses the cache, and the Refresh button
  bypasses it. After leaving the tab, a finishing request does not build its cards.
- Theme, keyboard heatmap and trainer brushes are frozen and reused. Converters do not
  create a new brush for every repeated binding read.

## Automated checks

134 tests pass in Release, including 35 added checks/cases.

- Controlled batch: 10000 key presses, 10000 clicks and 10000 scroll events are
  delivered in one UI batch without losing values.
- Concurrent sources, events during delivery, trainer order, hiding/restoring the
  window, no waiting for continuous input to end.
- Keyboard counters and highlighting, all five surfaces of the mouse model, the wheel,
  highlight expiry, no notifications from a hidden tab.
- Mouse refresh during a database read without rolling back the displayed counter.
- Achievement cache and forced refresh, retry after an error, cancelling the build of
  a hidden tab and reusing cards/rows.
- A real WPF control with 300 achievements: the visible row is created, the last
  invisible row has no visual container.
- Keeping colors and reusing frozen brushes.

All file/SQLite tests use temporary data. The user's running app and database were
neither stopped nor changed for experiments.

## What to check after rebuilding

1. Repeat the active minute: keyboard, mouse, scrolling and fast tab switching.
2. Separately record a minute with the window hidden and active input. After restoring,
   check the totals and that old presses are not replayed.
3. Compare CPU, working set, private bytes and input.ui_batch delays with the baseline.
   The scenario and power mode must match.
4. Take a retained memory profile and check a 4 GB RAM configuration.
5. Separately measure a cold start. (The vulnerable SQLite dependency was updated on
   2026-12-08; see the refactoring plan.)

Tests are not a measurement of the whole app's consumption. Lower overall CPU/RAM and
fitness for 4 GB are not yet confirmed by a repeated measurement. Lazy tab creation and
a separate UI process are not part of this stage.
