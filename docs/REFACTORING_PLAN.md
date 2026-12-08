# ClickStat: stabilization and refactoring plan

Review date: 2026-11-04. This is the current route; older notes on the desktop remain a history of decisions.

## State on 2026-12-08

- Typing trainer ported from the RDC-READ branch and finished (commit 9508a53): session logic lives in TypingTrainingSession with TimeProvider, a separate service opens the trainer window, the result is saved once and is not confused with a new attempt when Start is pressed during the save.
- SQLite vulnerability closed: SQLitePCLRaw.bundle_e_sqlite3 is pinned to 2.1.14 (EF Core 9.0.7 pulled 2.1.10, CVE-2025-6965), commit 7d51673. `dotnet list package --vulnerable` finds nothing; no NU1903 during the build.
- The plan was re-checked against the code: items proven by code and tests are ticked, partly done items have a dated note under their stage.
- Check on 2026-12-08: Release build and 159 tests pass.
- Not yet confirmed: manual check of the trainer window from both tabs, the app on the real database after the SQLite update, a repeated CPU/RAM measurement.

## State on 2026-11-12

Input UI and achievements optimization finished: events are batched without an artificial wait for the first press, the hidden keyboard/mouse tabs are not redrawn on every event, the mouse model highlight is fixed, achievements are virtualized, cards and brushes are reused. 134 tests passed. A real repeated CPU/RAM measurement after the changes is still needed; readiness for 4 GB RAM is not claimed. Details and scenarios: [PERFORMANCE_NOTES.md](PERFORMANCE_NOTES.md).

## Goal

Understandable code, safe statistics and predictable background work. Every change has a concrete result and checks. Splitting a large file into several files is not, by itself, a finished refactoring.

New features, cloud sync, new achievements and bringing back key-pair analysis are postponed until the existing behavior is stable.

## How we work

- The user is learning and writes the code. The assistant first reads the current files, then gives concrete steps and checks the result. The assistant changes sources on its own only when explicitly asked.
- Code comments, XML documentation and this plan are in English. Explanations to the user may be in Russian.
- No commits or pushes without a separate request. Branches are `feature/...`; branch names below are suggestions, not orders to create them.
- One finished responsibility move at a time. Do not mix renaming, behavior change and optimization in one large change.
- Before a move, pin the required behavior with a test. After the move, run the related checks; before finishing a branch, run the build and the whole suite.
- No generic Repository<T>, no separate UnitOfWork over DbContext, no mediators and no new projects without a concrete need. Interfaces belong on real boundaries: database, Windows API, time, notifications.
- Checks use their own temporary data. The personal database is never used for experiments or automated tests; updating it requires a backup and explicit permission.
- The developer generates migrations and reviews them before use. The app applies only finished migrations. No schema generation from models at startup.

## Already done

- Automatic phrase capture and key-pair capture removed. The old WordPhrases table is still kept in the existing database.
- IWordStatisticsRepository and its SQLite implementation extracted for words: batch write, read, history deletion. WordProcessor is not fully split yet.
- The low-level mouse hook runs on its own thread with a Windows message queue.
- Delivery delays of mouse events to the UI reduced; latency diagnostics added.
- The cursor heatmap scales to the available space. Achievements load with an indicator; cards are virtualized and reused (2026-11-12).
- EF entities and configurations added for the formerly hand-made tables, InitialSchema and RemoveLegacyKeyBigrams.
- The user's working database was checked, backed up and attached to the migration history. KeyBigrams was removed by a migration, other records were kept.
- DatabaseInitializer applies migrations before processors and the window are created, and makes a verified backup before upgrading an existing managed database. Old CREATE/ALTER/EnsureCreated calls were removed from processors.
- CI builds the solution and runs the tests for develop/release/master. Last confirmed local run with the same commands: 159 tests (2026-12-08). This does not mean full coverage of the app.

## Findings of the code review (2026-11-04)

| Place | Problem | Consequence |
|---|---|---|
| App.Application_Exit | Chain of synchronous Wait(), selective shutdown; the container is not disposed centrally | No single guarantee that queues, timers and saves finish |
| MainViewModel, about 588 lines | Navigation, input events, saving, modifier state, windows and notifications | The view drives background collection and is hard to test |
| SavingClickService / GetDataClickService | Create processors with new | Hidden dependencies, paths and lifetime are harder to control |
| Core.csproj | Core depends on Infrastructure; interfaces also use Windows Forms types | The name Core does not match an independent core |
| WordProcessor, about 409 lines | Input, language, filters, settings, timer, buffer and some direct EF access | The repository is only partly extracted |
| InputMonitorService | Hook, Raw Input, polling, duplicate suppression and an unbounded Channel<Action> in one class; the queue has no explicit completion | Hard to verify counting accuracy, lag and shutdown |
| KeyboardMonitor | The hook is created in the constructor; the creating thread is tied to the UI | Keyboard delays may be linked to UI work; needs checking |
| MouseDataProcessor, about 490 lines | Clicks, scroll, distance, two heatmaps, position sampling, buffers, SQLite | Too many reasons to change one class |
| MouseViewModel.LoadDataAsync | Resets session deltas after the background read | Displayed events that arrive during the load may be lost; needs a reproducing test |
| AchievementService | SQL, goal catalog, progress calculation, saving unlocks, timer and tray notifications | Achievement rules depend on the UI and the real database |
| AchievementsView.xaml | ItemsControl + plain WrapPanel create all cards | Batched adding softens the delay but does not limit the number of visuals |
| GamepadMonitorService, about 967 lines | Two device APIs, discovery/polling, normalization, snapshots, counting and SQL | The largest mixed module |
| TypingTrainerViewModel, about 502 lines | Session rules, time, statistics, UI and saving | Calculations are hard to test without WPF |
| KeyboardViewModel and WordProcessor | Duplicated ResolveChar/ToUnicodeEx | Input fixes have to be kept in sync in several places |
| ViewModels | Permanent subscriptions to live events; some updates continue outside the active tab | Background counting must be separated from hidden UI updates |
| DataContext.ConfigureDatabaseOnce | Opens a connection in the constructor; the path is marked configured before success | Side effects when creating a context and unreliable retry after a failure |
| AppUsageProcessor | Active process and MainModule lookup sit on the event handling path | Possible queue delays; move only while keeping correct event attribution |
| Packages | The build reported NU1903 for SQLitePCLRaw.lib.e_sqlite3; there are preview/RC dependencies | A separate, verified update was needed before release (SQLite fixed 2026-12-08) |

This table is a snapshot of the 2026-11-04 review; line counts are a guide, not a norm. Possible races and delays above are not claimed as proven without a test or a measurement.

## Stage 0. Pin a working baseline

- [ ] Manually run a fresh Release build: open the main tabs, check input, exit through the tray and start again.
- [ ] Check that the removed KeyBigrams is not created again, the migration history is kept, and no backup appears on every start when there are no new migrations.
- [ ] Record current CPU/memory/latency for the same scenarios described below.
- [x] Update the known vulnerable SQLite dependency as a separate change: find the package chain, check compatibility and the audit result. Do not update all packages at once.
- [ ] Clarify the legacy migration status in the README: the user's database is already accepted; arbitrary old databases of other users are still correctly rejected.
- [ ] At the user's decision, make a checkpoint commit. Do not include databases, logs, backups or personal IDE settings.

Done when there is a reproducible working baseline, current measurements and a list of known limitations. Do not remove the old WordPhrases along the way.

## Stage 1. Paths, dependencies, startup and shutdown

- [x] Introduce one paths object: database, settings, backup, diagnostics, export. Defaults keep the existing file locations.
- [x] Remove repeated MyDocuments/KeyClick from classes; do not change file locations together with the refactoring.
- [x] SavingClickService and GetDataClickService receive processors through the constructor; registration of concrete instances lives in App.
- [ ] Move DI registration out of App.xaml.cs into separate registration methods/classes.
- [ ] Introduce ApplicationLifecycle: explicit StartAsync and a matching StopAsync. Constructors do not install hooks and do not start timers or background loops.
- [ ] Shutdown order: stop accepting new events, complete queues, stop periodic work, save buffers, release subscriptions/hooks/timers and the container.
- [x] Remove blocking Wait() from the normal exit path. Handle a repeated exit request and a partially finished startup.
- [ ] Handle two instances started for the same database before hooks are installed; the EF migration lock does not prevent double counting.
- [ ] Separate the diagnostics enable policy from the App constructor; the tool must stay available for investigations, and its load must be measured.

Paths state (2026-11-04): keyboard, mouse, activity, apps, words, templates, training, gamepad and achievement processors receive AppPaths through the constructor. SettingsViewModel also receives paths through DI. PerformanceLog uses AppPaths for the default directory and keeps CLICKSTAT_DIAGNOSTICS_DIR. When App starts the external monitor, it passes the directory through that variable. The independent ClickStat.Diagnostics keeps its own fallback for a standalone run without the variable. Existing file locations did not change.

Paths state (2026-12-08): the default data directory is defined only in AppPaths.CreateDefault() and in the independent ClickStat.Diagnostics. The app has no export feature now, so no export path is needed. Theme and localization are still static singletons built on AppPaths.CreateDefault(); moving their lifetime into DI is still ahead.

Shutdown state (2026-11-05): ShutdownCoordinator completes the keyboard and mouse queues and stops gamepads before the final write. All six statistics sources report a final save failure after restoring their buffer. The coordinator tries to save the other sources and on a repeated exit retries only the unfinished steps. A failure keeps the app open; a successful shutdown disposes the DI container and the tray icon. Checks run on temporary databases, including forced SQLite errors and a repeated write without doubled counters.

Lifecycle state (2026-12-08): DI registration is still in App.ConfigureServices; App's constructor still starts the diagnostics monitor; timers of several processors (for example MouseDataProcessor, AchievementService) still start in constructors; there is no single-instance guard.

Checks: start/stop/restart; a failed migration does not create processors; no new events are accepted after stop; previously accepted events are saved; no hanging background consumer. Every test sets temporary paths explicitly.

Done when resource owners are known, all resources are released through one path, and working objects are created through explicit dependencies.

## Stage 2. Finish the words module

Update (2026-11-04): EnglishDictionary and the IsKnown flag were removed; the RemoveWordRecognitionFlag migration keeps words, counts and dates. Language stop words live in separate word-exclusions/ru.json and en.json. Up to four identical letters in a row are allowed; five or more are cut off. The display threshold stays at 6. Checks cover the real JSON files, skipping stop words when writing, hiding old records and keeping data during the migration.

- [x] Remove the remaining direct EF access from WordProcessor in history analysis. Table preparation does not come back there.
- [ ] Separate rebuilding text from keys, accepting a ready CapturedWord, filtering, accumulation and reading statistics.
- [x] Extract WordCounterBuffer with add, take-batch and return-after-failed-write operations. Define behavior when capture is disabled during a save.
- [x] Move capture settings and their saving out of WordProcessor into a settings service; no file writes while processing a word.
- [ ] Move the shared Windows character-resolution logic from WordProcessor and KeyboardViewModel into one adapter, without changing layout, Shift/CapsLock/dead-key rules.
- [x] Keep the threshold of 6, per-language exclusions and the composite word key. Do not replace the layout with per-word language detection.
- [ ] In tests, separate pure buffer logic checks from real SQLite checks. A test repository does not prove the SQL is correct.

State (2026-12-08): KeyTextResolver in Presentation is used by KeyboardViewModel and TypingTrainerViewModel, but WordProcessor (Infrastructure) keeps its own ResolveChar/ToUnicodeEx, and KeyboardViewModel still contains an old private copy. The threshold of 6 and separate rows per language are covered by WordProcessorPersistenceTests. WordCounterBufferTests are pure, but WordProcessorPersistenceTests still mixes fake-repository tests with real SQLite tests.

Checks: all existing tests, a write failure with new events in the buffer, disabling during a save, excluded words, the length limit, different layouts and keeping languages. Pure counter tests create neither WPF nor a database.

Done when WordProcessor coordinates clear operations and the counting rules are checked without the Windows API and SQL.

## Stage 3. Fix project boundaries, starting with words

- [ ] Move independent word contracts/models into Core. EF entities stay in Infrastructure; UI models in Presentation.
- [ ] Move services that implement the Windows API and SQLite from Core to Infrastructure. Core must not depend on Infrastructure.
- [ ] Replace Windows Forms Keys/MouseButtons at the core boundary with own event types, only where the core really needs that information.
- [ ] Set the dependency direction: Infrastructure -> Core; Presentation -> Core; App wires Presentation and Infrastructure.
- [ ] Remove direct ViewModel dependencies on concrete processors as modules move, not all at once.
- [ ] Do not create a new project just for a folder. The existing Core/Infrastructure/Presentation/App are enough.
- [ ] Move the existing EF entities Model -> Entities separately; check the model snapshot and that there is no unintended DropTable/CreateTable.

State (2026-12-08): ClickStat.Core still references ClickStat.Infrastructure; Core interfaces and services still use Windows Forms Keys/MouseButtons. Entities are split between Data/Entities (newer tables) and Data/Model (older tables). TypingTrainerViewModel now depends on the ITypingTrainingResultStore interface instead of the concrete processor.

Done when the words module can be tested through Core without the SQLite/Windows implementation. Move the other modules the same way, step by step.

## Stage 4. Input, queues and MainViewModel

- [ ] Pin with tests the current policy for key hold, duplicates from Hook/Raw Input/polling, KeyUp without KeyDown and modifiers. Do not change RDP behavior blindly.
- [ ] Extract KeyboardEventDeduplicator from InputMonitorService with controllable time.
- [ ] Check the thread that installs the keyboard hook; if a link to the UI is confirmed, use a separate message loop while keeping Raw Input and duplicate suppression.
- [ ] Replace Channel<Action> with typed events; add queue length/age metrics, completion and an overload policy. Do not simply drop events with DropOldest.
- [ ] Move input subscriptions and routing out of MainViewModel into InputStatisticsCoordinator. MainViewModel keeps navigation and window shell state.
- [ ] Move window/dialog handling out of ViewModels into a separate UI service where it blocks tests.
- [ ] Move active-app resolution out of the hot handler; keep the app attribution at the moment of the event, not the app active after the queue is processed.
- [x] Background statistics keep counting; hidden tabs do not get visual collection updates on every input. On opening: a consistent snapshot plus new events.

State (2026-12-08): hidden tabs and the hidden window keep counts without per-event UI updates (LiveInputBatchTests, LiveFeedbackViewModelTests). The typing trainer window is opened through ITypingTrainerWindowService; MainViewModel, MouseViewModel and AchievementsViewModel still open dialogs and windows directly. InputMonitorService still uses an unbounded Channel<Action>; AppUsageProcessor still resolves the foreground process and MainModule on the handling path.

Checks: duplicates/hold/modifiers, event order, queue stop, consumer lag, active app switch, UI busy with a heavy tab. First deterministic logic tests, then a separate manual Windows/RDP check.

Done when MainViewModel is not a global input handler, queues are observable, and background counters do not depend on the open tab.

## Stage 5. Mouse and heatmap

- [ ] Split MouseDataProcessor into button/scroll/distance accumulation, position sampling, heatmap aggregation and MouseStatisticsRepository. Do not give every small class its own timer.
- [ ] Document the meaning of Seconds/Visits, the coordinate system, distance units, multiple monitors and negative coordinates.
- [x] Check the possible race between the baseline and live events in MouseViewModel.LoadDataAsync; implement snapshots with an event boundary or consistent deltas.
- [x] Separate position sampling from visualization. A hidden map is not redrawn; source data resolution and on-screen image size are not mixed.
- [x] The render is built off the UI thread from an immutable snapshot; the UI receives a ready, safe result.

State (2026-12-08): LoadDataAsync merges the database snapshot with live counts so the display never rolls back (test MouseReload_DoesNotRollBackEventsDeliveredDuringTheRead). The cursor heatmap is loaded only when it is shown and rendered by CursorHeatmapRenderer in Task.Run into a frozen bitmap, capped at 1920 px independently of the on-screen width. MouseDataProcessor is still one class of about 505 lines with its own save and sampling timers started in the constructor.

Checks: click/scroll totals before and after a tab refresh, events during the load, edge coordinates, several screens/DPI, no movement, a write failure, stopping with a buffer. Small reference data for aggregation checks; visual scaling checks separately.

Done when a page refresh does not lose live deltas and the heatmap has clear, testable math.

## Stage 6. Achievements

- [ ] AchievementCatalog: goal definitions and localization references; no SQL, timers or windows.
- [ ] AchievementEvaluator: progress calculation from a statistics snapshot; controllable time for days/streaks/challenges.
- [ ] AchievementRepository: reading the needed aggregates and saving unlocks.
- [ ] AchievementTracker: check schedule, protection against re-entry, and notifications only for new achievements.
- [ ] Notifications and opening windows stay in Presentation behind an explicit contract.
- [ ] Check queries: do not reread the same statistics many times without reason; add indexes only for measured queries.
- [x] Replace creating all cards with limited rendering of the visible area: choose grid row virtualization or paging by measurements and convenience. Do not treat Task.Yield as real virtualization.

State (2026-12-08): AchievementsView uses a virtualizing ListBox with recycled rows (test VirtualizedView_CreatesOnlyVisibleRows); concurrent loads share one query. AchievementService (about 293 lines) still holds the catalog, SQL, progress calculation, unlock saving, a DispatcherTimer and tray notifications.

Checks: below/at/above the threshold; reward once; reload without notifications; language change without a repeated award; day streak; day rollover; challenge with a baseline value; opening the right achievement from a notification.

Done when the rules are checked without WPF/SQLite and opening the tab does not require creating the whole card catalog.

## Stage 7. Gamepads

- [ ] Extract XInput and WinMM adapters from GamepadMonitorService.
- [ ] Separate device discovery, mirror suppression and type detection from counting.
- [ ] Make axis normalization, dead zone and significant-change detection pure functions.
- [ ] Split GamepadStatisticsAccumulator and GamepadStatisticsRepository; pass device snapshots to the UI separately from writing.
- [ ] Keep the current active/hidden tab behavior; a change of background collection mode is agreed separately.

State (2026-12-08): GamepadMonitorService is still one class of about 1006 lines; nothing from this stage is started.

Checks: XInput/WinMM adapters on fake snapshots, mirrored devices, connect/disconnect, dead zone, held buttons, reopening the tab, saving on stop. A real device check stays manual.

Done when the device API can be replaced with a test source and the counting rules do not need a physical gamepad.

## Stage 8. Trainer, statistics and the UI layer

- [x] Extract TrainingSession from TypingTrainerViewModel: position, errors, pause, completion and final figures. Pass time through TimeProvider or a narrow contract.
- [x] The result is saved once; the UI layer opens the result window.
- [ ] Separate the session text, highlighting and speed calculation from KeyboardViewModel; do not keep global statistics in a visual collection.
- [ ] Extract the date range calculation for the statistics period selector; check month/year boundaries, leap years, the current period.
- [ ] Introduce a shared PropertyChanged/async command mechanism only after the main mixed responsibilities are removed. Command exceptions must be observed, re-entry controlled.
- [ ] Subscriptions/DispatcherTimer have an explicit owner and are released. Switching tabs must not multiply subscriptions.
- [ ] Bring shared button/scroll styles and repeated UI blocks to one look in separate changes.

State (2026-12-08): the trainer session is TypingTrainingSession (Presentation/Model) with time through TimeProvider; saving goes through ITypingTrainingResultStore; a repeated save and the race with Start/Reset are covered by TypingTrainerViewModelTests. TypingTrainerWindow opens the result window on the SessionFinished event; ITypingTrainerWindowService opens the trainer window. Only opening the trainer window and the key list (KeyboardLayoutDefinition) left KeyboardViewModel; its session input buffer, highlighting and speed are still there.

Checks: a pause does not increase active time; correct speed/accuracy formulas; the last character finishes the session once; reset; different whitespace characters; date ranges; cancelling a stale load; releasing subscriptions.

Done when ViewModels handle presentation and session/period calculations are checked with plain tests without a window.

## Stage 9. Release readiness

- [ ] A verified tool that accepts known old schemas, if the release targets users of earlier versions. Backup and structure check first; an unknown schema is never accepted blindly.
- [ ] A separate migration that removes WordPhrases after an explicit decision about the old history. Do not mix it with moving entities.
- [x] A migration creation script with a name and an explicit development database path; errors of every command are checked. Apply only after reviewing the generated file, not as a blind chain.
- [ ] One clear error log, size/age limits, a diagnostics mode. Do not write typed words, texts or key names into regular performance logs.
- [ ] A limit on the number of backup copies with a clear policy; never delete the only usable copy automatically.
- [ ] Remove unused packages/methods after checking references. Review preview/RC packages one at a time, checking the UI and native dependencies.
- [ ] CI: build, unit/integration tests, a model-vs-migrations mismatch check; package audit with an agreed policy. A coverage report is a tool for finding gaps, not a goal.
- [ ] README: actual features, enabling/disabling capture, data location, backup/restore, update compatibility, known limitations.
- [ ] Check install/unpack on a clean Windows, running without an IDE, updating over the previous release, autostart, exit through the tray, new/managed/old database.

State (2026-12-08): the `/clickstat-migration` skill creates a named migration through the design-time DataContextFactory (in-memory, no real database), checks every command's exit code and the generated SQL, and never applies migrations. PerformanceLog has a size limit, but there is no single error log with retention. Backups are created without a count limit. CI runs restore, build and tests, without a migration check or package audit. The unused `SQLite` 3.13.0 package is still referenced in ClickStat.App; Microsoft.Extensions.DependencyInjection is a 10.0 preview and LiveChartsCore is an RC.

Done when checks run on the built artifact, not only from the IDE, and an update needs no manual SQL from the user.

## Performance check

Measure the baseline first. Do not promise specific CPU savings just from new classes.

Scenarios on one laptop, with the same power mode and comparable load:

1. Cold start and restart: time to the window, to input start, migrations, unnecessary backups.
2. 10 minutes idle with the window in the tray: process CPU accounting for the number of logical CPUs, memory, thread count, disk writes, queue and log sizes.
3. Active typing and mouse movement with the window hidden, then opening a tab: correct totals and no queue growth.
4. Fast switching between achievements/mouse/words while moving the mouse: UI dispatch and event handling duration; p50/p95/p99, first and later switches separately.
5. Refreshing data while typing: no lost or double counts.
6. Long run and opening/closing windows many times: memory, subscriptions and threads do not grow without bound.
7. Large history: query plans, read/write time, database and backup size. Database compaction/cleanup does not run on every start.

Numeric CPU/memory/latency budgets are set after baseline measurements on this device. Correctness criteria apply right away: zero lost or duplicated accepted events, correct shutdown, no unbounded lag and a safe database.

## Test boundaries

- Unit: counting rules, buffer/retry, duplicate suppression, periods, achievements, axis normalization, TrainingSession.
- Integration: real SQLite, migrations, backup, transactions, write errors, repositories.
- Windows-specific: message loop, moving callbacks to the right thread; system input scenarios separate from pure logic.
- Manual checks: real UI/DPI/monitors/mouse/RDP/gamepad, tray and autostart.
- Do not write tests for every getter/setter, class name or call order without user-facing meaning. A filter check in a fake repository is not a check of the real SQL.

## How we choose the next task

1. Close stage 0 and the current migration changes.
2. Start stage 1 with AppPaths and removing the hidden new of keyboard processors.
3. Then finish the lifecycle and shutdown.
4. After that: WordProcessor -> project boundaries -> input/MainViewModel -> mouse -> achievements -> gamepads -> trainer/UI -> release.

Each block has its own small result and a point where we can stop with a working app. Any new interface is added together with its first real use, not in advance for the sake of folder structure.
