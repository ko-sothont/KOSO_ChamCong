# Web chấm công KDSO: Đợt 2 Implementation Plan

**Goal:** Finish Đợt 2 of the design: Dự án, Công việc (Kanban, checklist), Tổng quan, month submission / close / reopen / adjust, Tổ chức, Cài đặt, importer, DEPLOY.md.

**Spec:** `docs/superpowers/specs/2026-12-10-chamcong-csharp-design.md` (§8.5, §8.6, §8.8, §8.9, §9 row 2, §9a).
**Behaviour source of truth:** `C:\Users\COM 0013\source\repos\kdso-chamcong\reference\app-reference.html` (one `<script>`, ~1800 lines; search by function name), plus `kdso-chamcong\docs\business-rules.md` and `kdso-chamcong\docs\acceptance-tests.md`. Demo data in the same shape: `kdso-chamcong\reference\sample-state.json`.

Done when (spec §9): C3, C5, D1, D2 pass; Bảng công 12/2026 after importing `sample-state.json` matches the reference; `docs/DEPLOY.md` exists; `dotnet build` and `dotnet test` green.

## Global Constraints (every task)

- All UI text in Vietnamese, **copied verbatim from the reference** (headings, labels, buttons, messages, empty states). Code, identifiers, commits in English.
- Reuse the reference CSS already in `src/KDSO.ChamCong.Web/wwwroot/app.css` (same class names as the reference markup). Extra styles go to `wwwroot/site.css`, appended at the end under a comment naming your task.
- Port rules faithfully; do not "improve". Anything that looks wrong goes to `docs/QUESTIONS.md` (append).
- Permissions enforced in services (server side), never only by hiding UI. Mirror reference `vis`, `FULL`, `seeP`, `seeT`, `myProj`, `ADM`, `isSenior` via `AccessService`.
- Time zone Asia/Bangkok via `VnClock` (`access.Clock.Today`). Dates are `DateTime` (date part) in Core (netstandard2.0, no DateOnly).
- **No new EF migrations.** All 22 ERD tables and columns already exist in `src/KDSO.ChamCong.Data/Migrations/*_Init.cs` / `AppDbContext.cs`. If you truly need a schema change, stop and report instead.
- Never print or commit passwords. `appsettings.Development.json` is gitignored.
- Commit messages end with the line `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Codebase conventions (read these files before writing code)

- Services: `src/KDSO.ChamCong.Data/Services/*.cs`. Pattern (see `OtService.cs`, `LeaveService.cs`): primary-constructor class taking `AppDbContext db, AccessService access, ...`; every public method starts with `await access.LoadAsync(); db.ChangeTracker.Clear();`; permission failures throw `UnauthorizedAccessException`, rule failures throw `InvalidOperationException` with the reference's Vietnamese message; multi-table writes use a transaction; after saving call `notifier.Publish(new ChangeEvent("<table>", empId, day))`; notifications via `FeedService.Notify(db, ...)`.
- DbContext is Transient; services are Scoped (one per Blazor circuit). Register new services in `src/KDSO.ChamCong.Web/Program.cs` next to the others.
- Pages: `src/KDSO.ChamCong.Web/Components/Pages/*.razor`, `@inherits PageBase` (`Components/Shared/PageBase.cs`): override `ReloadAsync` and `WatchTables`; wrap writes in `Run(() => ..., "toast text")`; wrap reads triggered by UI events (month navigation, filters, opening dialogs that query) in `Guard(...)`; never call `Guard` inside `Run` (the gate is not re-entrant). Dialogs: native `<dialog id=..>` + `ShowDialog("id")` / `CloseDialog("id")`. Header extras: `<SectionContent SectionName="top-extra">`.
- Rules/formatting: `src/KDSO.ChamCong.Core/Rules/AttendanceRules.cs`, `RuleTypes.cs` (`Fmt.Num`, `Fmt.Hm`, `Fmt.Dmy`, ...). Grid/summary: `AttendanceService.GetMonthAsync`.
- Tab visibility: `src/KDSO.ChamCong.Web/Tabs.cs`. Placeholder pages to replace: `Pages/TongQuan.razor`, `CongViec.razor`, `DuAn.razor`, `ToChuc.razor`, `CaiDat.razor`.
- Tests: xUnit in `tests/KDSO.ChamCong.Tests` (run `dotnet test`). Service tests may use SQL Server LocalDB `(localdb)\MSSQLLocalDB` with a throwaway database name per test class (create with `Database.MigrateAsync()`, drop on dispose).

## Working setup for each task (parallel, isolated)

Each task works in its own git worktree and database so tasks do not collide:

```bash
git -C "C:/Users/COM 0013/source/repos/KDSO.ChamCong" worktree add "C:/Users/COM 0013/source/repos/KDSO.ChamCong-wt/<task>" -b dot2/<task>
cp "C:/Users/COM 0013/source/repos/KDSO.ChamCong/src/KDSO.ChamCong.Web/appsettings.Development.json" "C:/Users/COM 0013/source/repos/KDSO.ChamCong-wt/<task>/src/KDSO.ChamCong.Web/"
cd "C:/Users/COM 0013/source/repos/KDSO.ChamCong-wt/<task>" && dotnet tool restore
```

Run the app for a manual check on your own port and database:

```bash
ConnectionStrings__Default='Server=(localdb)\MSSQLLocalDB;Database=KdsoChamCong_<task>;Trusted_Connection=True;TrustServerCertificate=True' \
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/KDSO.ChamCong.Web --no-launch-profile --urls http://localhost:<port>
```

Demo logins: nv001@demo.local (Admin), nv002 (manager/PM of DA001), nv003, nv004 (staff under nv002); password = `Demo:Password` in that appsettings file. Stop your server before finishing. Commit on your branch; do not merge into `main` (the lead merges).

## Tasks

| Task | Branch / port | Owns |
|---|---|---|
| **T1 projects** | `dot2/projects`, 5181 | `DuAn.razor`, `CongViec.razor`, new `ProjectService`/`TaskService`, `AccessService` additions `SeeProject`/`SeeTask`/`MyProjects` (reference `seeP`/`seeT`/`myProj`/`mates`), time allocation (`time_allocations`, reference `openEd` allocation rows `alRow`/`alTot`/`alUpd`, rule "tổng phân bổ = giờ làm") inside the Bảng công edit dialog, project dashboard on Chấm công (`renderPDash`). |
| **T2 month close** | `dot2/close`, 5182 | Month submission and close in Bảng công (`renderSub`, `subInfo`, `openSheet`, `snapMonth`, `autoClose`, `closeDay`, `isClosed`, `locked`), admin adjust of closed numbers (`openCadj` → `month_close_history`), reopen per employee with deadline (`openReopen`, `syncReopen`, green cells, "Đóng ngay"), a hosted service that auto-closes hourly after `ot_close_day`, `AccessService.MonthLockedAsync` updated, tests for C5. |
| **T3 org & settings** | `dot2/org`, 5183 | `TongQuan.razor` (`renderOv`, `todoHTML`, KPIs per role), `ToChuc.razor` (`renderOrg`, drag to change manager, FULL only), `CaiDat.razor` (company settings form, holidays, leave type catalog `renderLT`, export all data as JSON), test for C3. |
| **T4 import & deploy** | `dot2/import`, no web port | New console project `src/KDSO.ChamCong.Import` (`KDSO.ChamCong.Import <export.json> [--with-test-data] [--connection <cs>]`), idempotent upsert by natural keys into every table, `sim:1`/`sample:1` skipped unless flag, `cfg.admins`→`is_admin`, `cfg.mgrs`→`is_gm`; tests D1, D2 and B6/parity (import `sample-state.json`, today fixed 2026-12-10, Bảng công 12/2026 matches the reference values); `docs/DEPLOY.md` in Vietnamese per spec §8.9. |

Overlap: T1 and T2 both edit `BangCong.razor` (T1 only the edit dialog, T2 the submission/close panel and cell colours). T1 and T3 both touch `AccessService.cs` only by adding members. All tasks add lines to `Program.cs`. The lead resolves these merges.

Each task ends with: `dotnet build` clean, `dotnet test` green, a manual browser check of its screens (or for T4, a run against `sample-state.json` twice), commit on its branch, and a short report: what was built, what was skipped or deviates from the reference, open questions.
