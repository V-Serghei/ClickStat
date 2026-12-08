---
name: clickstat-migration
description: Creates and reviews an EF Core migration for ClickStat after an entity or configuration change - generates it with dotnet ef, checks the generated code and SQL for data loss, and verifies the build. Never applies migrations to any database. Run only when the user types /clickstat-migration <Name>.
disable-model-invocation: true
---

# Create an EF Core migration

Rules from `docs/REFACTORING_PLAN.md`: the developer generates migrations and checks them before use; the app applies only finished migrations at startup (DatabaseInitializer, with a backup). Never run `dotnet ef database update`, never open or change the user's database in `Documents\KeyClick`.

Facts:
- `DataContext` and the design-time `DataContextFactory` (uses `:memory:`) are in `ClickStat.Infrastructure/Data/Context/`.
- Migrations live in `ClickStat.Infrastructure/Data/Migrations/` with `DataContextModelSnapshot.cs`.
- `dotnet ef` is installed as a global tool.

## 1. Before

1. Name: PascalCase, describes the change (`AddAchievementIndex`, not `Update1`). Ask if missing.
2. Working tree: the entity/configuration change is present; no unrelated migration work. One migration per logical change; do not mix with moving entities between folders.
3. If ClickStat runs from `bin\Release`, the build is blocked: report and stop.
4. Check what EF sees: `dotnet ef migrations has-pending-model-changes --project ClickStat.Infrastructure --startup-project ClickStat.Infrastructure`. No changes: stop and report.

## 2. Generate

```powershell
dotnet ef migrations add <Name> --project ClickStat.Infrastructure --startup-project ClickStat.Infrastructure --output-dir Data/Migrations
```

Check the exit code. On failure report the real error and stop.

## 3. Review

1. Read the new `<timestamp>_<Name>.cs`, its `.Designer.cs`, and `git diff` of `DataContextModelSnapshot.cs`.
2. Generate SQL for review only: `dotnet ef migrations script <PreviousMigration> <Name> --project ClickStat.Infrastructure --startup-project ClickStat.Infrastructure`.
3. Call the `migration-reviewer` agent with the migration files, the snapshot diff, the SQL, and the entity/configuration diff.
4. Look yourself for: `DropTable`, `DropColumn`, `RenameColumn` shown as drop + add, SQLite table rebuilds, new non-null columns without defaults, `Down()` that loses data. Unintended drops mean the model is wrong: fix the model, `dotnet ef migrations remove ...` and regenerate; never hand-edit around it without the user's decision.

## 4. Verify

Run `.claude/hooks/verify.ps1` (timeout at least 600000 ms). Migration tests must use temporary SQLite files. Suggest a test that applies all migrations to a temporary database and checks the existing data survives, if one does not exist.

## 5. Report

Migration name and files, what `Up()` and `Down()` do in one line each, reviewer findings, check result. Remind: the app applies it at next start after a backup; the user decides when to run it.
