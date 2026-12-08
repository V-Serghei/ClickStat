# ClickStat

Local Windows app that records keyboard, mouse, word, app, and gamepad statistics.

## Stack

- C#, WPF, `net10.0-windows`; SDK 10.0.401 is set in `global.json`
- SQLite with EF Core 9.0.7 and migrations
- LiveCharts for charts; MouseKeyHook for global input
- xUnit 2.9.3 for tests; GitHub Actions on Windows for CI

## Structure

- `ClickStat.App` - startup, dependency injection, word-exclusion files
- `ClickStat.Presentation` - WPF views, view models, themes, translations
- `ClickStat.Core` - services and interfaces; references Infrastructure
- `ClickStat.Infrastructure` - database, input monitoring, shutdown
- `ClickStat.Diagnostics` - separate diagnostics program
- `ClickStat.Tests` - tests
- `docs/REFACTORING_PLAN.md` - plan and known problems

## Checks

Run in this order and stop at the first failure (same commands as `.github/workflows/ci.yml`):

```powershell
dotnet restore ClickStat.sln
dotnet build ClickStat.sln --configuration Release --no-restore
dotnet test ClickStat.Tests/ClickStat.Tests.csproj --configuration Release --no-build
```

If ClickStat is running from `bin\Release`, skip the build and tests: do not close the app and do not ask the user to close it or to rerun the check. Say in one line that the check was skipped because the app is running, and never call the change verified.

## Rules

- Never invent results. Say PASS only after the command really succeeded.
- Never delete, skip, or weaken a test just to make a check pass.
- Tests use temporary data. Never touch the user's database in `Documents\KeyClick`.
- Do not start the app, commit, or push unless the user asks.
- Keep other people's uncommitted changes.
- Everything committed is in English: code, comments, messages, docs, `.claude/` files, commit messages and PR texts. Russian is allowed only as data the app needs: `Localization/ru.json`, `word-exclusions/ru.json`, Russian keyboard labels, and Russian test inputs. Talk to the user in Russian.
- `develop`, `master`, and `release` are protected on origin: never push to them. Work goes to `feature/...` branches and reaches `develop` only through a pull request.

## Tooling in `.claude/`

- Skills the user runs: `/clickstat-commit`, `/clickstat-sync-develop`, `/clickstat-pr`, `/clickstat-migration`.
- Skills Claude may use: `clickstat-verify`, `clickstat-next`, `clickstat-plan-update`, `clickstat-measure`.
- Agents (read-only): `clickstat-reviewer`, `code-quality-reviewer`, `test-designer`, `migration-reviewer`.
- Hooks: `guard.ps1` blocks protected pushes, force pushes, `Documents\KeyClick`, and builds while the Release app runs; `check-encoding.ps1` and `verify.ps1` check edits and the build.
