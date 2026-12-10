# Web chấm công KDSO: Mốc 1 "giao diện chạy được" Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Blazor Server site on the developer machine (LocalDB) that the owner can log into and click through: all 10 tabs styled like the reference, with working Chấm công (check in/out), Bảng công (full calculation rules), Nghỉ phép, Tăng ca and Nhân viên; no legacy data import.

**Architecture:** `KDSO.ChamCong.Core` (netstandard2.0) holds POCO entities and pure rule functions ported from the reference. `KDSO.ChamCong.Data` (net10) holds EF Core/SQL Server mapping to the ERD names plus services that enforce permissions. `KDSO.ChamCong.Web` (net10, Blazor Server, Interactive Server render mode) renders pages that call only services. Realtime goes through a singleton in-memory `ChangeNotifier`.

**Tech Stack:** .NET 10 SDK (10.0.300 installed), C#, Blazor Server, EF Core 10 + `Microsoft.EntityFrameworkCore.SqlServer`, ASP.NET Core Identity (Guid keys), SQL Server LocalDB `(localdb)\MSSQLLocalDB` for dev, xUnit.

**Spec:** `C:\Users\COM 0013\source\repos\kdso-chamcong\docs\superpowers\specs\2026-12-10-chamcong-csharp-design.md`. Read it with this plan, together with:
- `kdso-chamcong/db/schema.sql`
- `docs/business-rules.md`
- `docs/acceptance-tests.md`
- `reference/app-reference.html`

## Global Constraints

- **Repo:** `C:\Users\COM 0013\source\repos\KDSO.ChamCong`, a new git repo. Branch `main`. Commit after every task.
- **Language:**
  - All UI text is Vietnamese, copied exactly from `reference/app-reference.html`.
  - Code, identifiers and commit messages are in English.
- **Target frameworks:**
  - `KDSO.ChamCong.Core` targets `netstandard2.0`. Use `DateTime` (date part) and `TimeSpan`, never `DateOnly`/`TimeOnly`. No dependency on EF or ASP.NET.
  - Every other project targets `net10.0`.
- **Database names:** table and column names exactly as in `db/schema.sql` (snake_case).
  - Exceptions: join tables `project_managers(project_id, employee_id)` and `task_assignees(task_id, employee_id)` replace `projects.pm_ids` and `tasks.assignees`.
  - Added `tasks.done_at date`.
  - Added `company_settings` columns `sub_day int default 3`, `sub_from int default 25`, `ot_req_days int default 3`, `ot_appr_days int default 5`.
  - List columns (`categories`, `job_titles`, `holidays`, `ot_rates_day`, `ot_rates_night`, `tasks.tags`) are stored as JSON in `nvarchar(max)`.
  - Every deviation goes in `docs/DECISIONS.md`.
- **Default settings** (seeded):
  - Shift 08:00–17:30, lunch 12:00–13:30, `grace_min` 5, `late_makeup_max` 30, `saturday_mode` `nghi`.
  - Night 22:00–06:00, `ot_min` 30, `ot_cap_month` 40, rates day 150/200/300 and night 210/270/390.
  - `annual_leave_days` 12, `ot_req_day` 3, `ot_close_day` 5.
- **Leave types to seed:** the table in `docs/business-rules.md` §4: P, O, R, CT, K, X, KH, CK, TG, VS, with `paid`/`negative`/`max_days`/`need_note`/`bhxh` exactly as listed.
- **Time:** "today" is `TimeProvider` converted to `Asia/Bangkok`. Rules take `today` as a parameter.
- **Permissions:**
  - Every read/write goes through a service that calls `AccessService`. Razor components never inject `AppDbContext`.
  - Every hours change writes `attendance_adjustments` (who, when, old → new, reason).
- **Secrets and development data:**
  - No secrets in the repo. The production connection string is not committed.
  - Demo passwords live only in `appsettings.Development.json`, under key `Demo:Password`. Choose a random value when creating the file, and do not echo it in chat.
- **Accounts:** account activation uses an Admin-issued 6-digit code valid 7 days (spec §8.3, option b).

## Review Focus

1. **Check-out before check-in, or missing check-out on a past day.** Expect a validation message on save. A past day with no check-out counts full standard hours with `NoOut = true`, as A-rules state. Owner: Task 4 (rule) and Task 8 (form).
2. **A left or not-yet-activated employee trying to log in.** Expect a clear Vietnamese refusal, never a crash or a half-logged-in state. Owner: Task 6.
3. **Staff calling a service for another employee's data** (bypassing UI). Expect an empty result or `UnauthorizedAccessException`. Owner: Task 6 test `Staff_cannot_read_other_attendance`.
4. **Overlapping leave request** for days already covered by a pending or approved leave. Expect a refusal with "Đã có đơn nghỉ trùng ngày", exactly as the reference. Owner: Task 9.
5. **Two browser windows open.** Expect a check-in in window A to update the Bảng công cell in window B without reload. Owner: Task 7 (notifier) and Task 8 (subscription).

---

### Task 1: Solution scaffold

**Files:**
- Create: `KDSO.ChamCong.slnx`
- Create: `src/KDSO.ChamCong.Core/KDSO.ChamCong.Core.csproj` (netstandard2.0, `LangVersion` latest, `Nullable` enable)
- Create: `src/KDSO.ChamCong.Data/KDSO.ChamCong.Data.csproj`
- Create: `src/KDSO.ChamCong.Web/` (`dotnet new blazor --interactivity Server --all-interactive --empty`)
- Create: `tests/KDSO.ChamCong.Tests/` (xunit)
- Create: `.gitignore` (`dotnet new gitignore`), `README.md` (Vietnamese: how to run)
- Create: `docs/DECISIONS.md`, `docs/QUESTIONS.md`
- Copy the spec and this plan into `docs/superpowers/specs/` and `docs/superpowers/plans/`.

- [ ] **Step 1:** Create the projects and references.
  - Web references Data and Core.
  - Data references Core.
  - Tests references all three.
- [ ] **Step 2:** Run `dotnet build KDSO.ChamCong.slnx`. Expected: `Build succeeded. 0 Warning(s) 0 Error(s)`.
- [ ] **Step 3:** Run `dotnet test`. Expected: the template test passes.
- [ ] **Step 4:** Write the `DECISIONS.md` entries:
  - C# instead of Next.js, with the reason from spec §1.
  - SQL Server instead of PostgreSQL.
  - The join tables.
  - The added columns.
- [ ] **Step 5:** `git init`, then commit `chore: scaffold KDSO.ChamCong solution`.

### Task 2: Core entities

**Files:**
- Create: `src/KDSO.ChamCong.Core/Entities/*.cs`, one file per table.

**Interfaces:**
- **Produces:** POCO classes, one per table:
  - `CompanySettings`, `LeaveType`, `Owner`
  - `Employee`, `EmployeePause`, `EmployeeExit`, `EmployeeHistory`
  - `Project`, `ProjectManager`, `TaskItem` (table `tasks`; avoid the clash with `System.Threading.Tasks.Task`), `TaskAssignee`
  - `Attendance`, `AttendanceAdjustment`, `TimeAllocation`
  - `OtRequest`, `LeaveRequest`
  - `GroupFeed`, `Notification`, `OtFeed`
  - `MonthSubmission`, `MonthClose`, `MonthCloseRow`, `MonthCloseHistory`, `MonthReopen`
- **Property rules:**
  - Properties are PascalCase of the column (`work_date` → `WorkDate`).
  - Types: `text` → `string` / `string?`, `date` → `DateTime`, `time` → `TimeSpan`, `timestamptz` → `DateTimeOffset`, `uuid` → `Guid`, `jsonb` → `string`, list columns → `List<string>`/`List<int>`/`List<DateTime>`.
  - Navigation properties only where a foreign key exists in `schema.sql`, plus the two join tables.
  - `Employee.AuthUserId` is `Guid?`.

- [ ] **Step 1:** Write the entity classes. No logic.
- [ ] **Step 2:** Run `dotnet build`. Expected: success.
- [ ] **Step 3:** Commit `feat(core): add ERD entities`.

### Task 3: EF Core mapping and first migration

**Files:**
- Create: `src/KDSO.ChamCong.Data/AppDbContext.cs`
- Create: `src/KDSO.ChamCong.Data/Configurations/*.cs` (one `IEntityTypeConfiguration<T>` per entity)
- Create: `src/KDSO.ChamCong.Data/Seed/DefaultSeed.cs`
- Test: `tests/KDSO.ChamCong.Tests/Data/ModelMappingTests.cs`

**Interfaces:**
- **Produces:**
  - `public class AppDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>` with a `DbSet` for every entity in Task 2.
  - `public class AppUser : IdentityUser<Guid>`, in Data.
  - `public static Task DefaultSeed.EnsureAsync(AppDbContext db)` inserts `company_settings` id 1 with the Global Constraints defaults, plus the 10 leave types, if missing. It is idempotent.

- [ ] **Step 1: Write the failing test.**
  - `ModelMappingTests.All_erd_tables_are_mapped` builds the model with an in-memory provider configuration (no DB). It asserts that the set of `GetTableName()` for non-Identity entities equals the 22 table names from `schema.sql` plus `project_managers` and `task_assignees`.
  - `Attendance_has_composite_key` asserts that the key of `Attendance` is `(employee_id, work_date)`.
  - `OtRequest_key_matches_attendance` asserts the same composite primary key and a foreign key to `attendance`.
- [ ] **Step 2:** Run `dotnet test --filter ModelMappingTests`. Expected: FAIL.
- [ ] **Step 3:** Implement the configurations. Exact names come from `schema.sql`. Check constraints (`status in (...)`, `leave_part in (...)`, `hours >= 0`) use `HasCheckConstraint`. Indexes are the four from `schema.sql`.
- [ ] **Step 4:** Run the test. Expected: PASS.
- [ ] **Step 5:** Run `dotnet ef migrations add Init -p src/KDSO.ChamCong.Data -s src/KDSO.ChamCong.Web`, then `dotnet ef database update` against `Server=(localdb)\MSSQLLocalDB;Database=KdsoChamCong_Dev;Trusted_Connection=True`. Then run `sqlcmd -S "(localdb)\MSSQLLocalDB" -d KdsoChamCong_Dev -Q "select count(*) from sys.tables"`. Expected: 24 business tables plus Identity tables plus `__EFMigrationsHistory`.
- [ ] **Step 6:** Commit `feat(data): map ERD to SQL Server with initial migration`.

### Task 4: Attendance rules (port of `shift`, `negH`, `calc`, `wkSeg`, `wkPool`, `calcW`, `otInfo`, `summary`, `lDays`)

**Files:**
- Create: `src/KDSO.ChamCong.Core/Rules/RuleContext.cs`, `DayInput.cs`, `DayResult.cs`, `AttendanceRules.cs`, `MonthSummary.cs`, `LeaveRules.cs`
- Test: `tests/KDSO.ChamCong.Tests/Rules/CalcTests.cs`, `WeekMakeupTests.cs`, `LeaveOtTests.cs`, `SummaryTests.cs`
- Test data: `tests/KDSO.ChamCong.Tests/TestData/sample-state.json`, copied from `kdso-chamcong/reference/sample-state.json`
- Test helper: `tests/KDSO.ChamCong.Tests/TestData/SampleState.cs` maps a record (`in`, `out`, `st`, `lv`, `half`, `otReq{f,t,ds}`, `ot{s,m,by}`) to `DayInput`.

**Interfaces (all minutes are `int`, days are `DateTime` date-only):**
- `public sealed class RuleContext { CompanySettings Settings; IReadOnlyDictionary<string, LeaveType> LeaveTypes; DateTime Today; }`
- `public sealed class DayInput { string? Status; decimal LeaveFraction = 1; string? HalfPart /* am|pm|half */; TimeSpan? In; TimeSpan? Out; TimeSpan? OtFrom; TimeSpan? OtTo; DateTime? OtRequestDate; string? OtStatus /* wait|ok|no */; string? OtDecidedBy; }`
- `public sealed class ShiftInfo { int Start; int End; int Std; decimal Weight; }`
- `public sealed class DayResult`, with fields named after the reference `o` object:
  - `Mins`, `Late`, `LateRaw`, `Mk`, `Ot`, `Otn`
  - `decimal Cong`, `Lv`, `Abs`, `int Dt`, `string? St`
  - `decimal Neg`, `decimal Ph`, `int? Base`, `int Need`, `decimal Avail`, `decimal W`, `int Std`, `int Extra`
  - `bool NoOut`, `bool Open`, `string Sym`, `string Cls`
  - `int Over`, `int Wk`, `DateTime? WkEnd`, `IReadOnlyList<(DateTime Day, int Mins)> WkSrc`
- `public static class AttendanceRules`:
  - `ShiftInfo? Shift(DateTime day, RuleContext ctx)`
  - `decimal NegH(DateTime day, string half, RuleContext ctx)`
  - `DayResult? Calc(DayInput? r, DateTime day, RuleContext ctx)`
  - `IReadOnlyList<DateTime> WeekSegment(DateTime day)`
  - `WeekPool WkPool(Func<DateTime, DayInput?> recOf, DateTime day, RuleContext ctx)`
  - `DayResult? CalcW(Func<DateTime, DayInput?> recOf, DateTime day, RuleContext ctx)`
  - `(string Status, string Mode) OtInfo(DayInput? r, RuleContext ctx)`
- `public sealed class WeekPool { IReadOnlyDictionary<DateTime,int> Credit; IReadOnlyList<(DateTime Day,int Mins)> Sources; DateTime End; int Left; }`
- `public static MonthSummary Summary(Func<DateTime, DayInput?> recOf, IReadOnlyList<DateTime> days, Func<DateTime,string> offWhy, RuleContext ctx)`
  - `MonthSummary` fields as the reference `s`: `Ph`, `Neg`, `Cong`, `Mins`, `Ot`, `Late`, `P`, `V`, `Lv` (`Dictionary<string,decimal>`), `OtWait`, `OtNo`, `Adj`, `Hol`, `Paid`, `Conv`, `OtAll`, `Hrs`, and computed `OtNet => OtAll - Neg`.
- `public static class LeaveRules { IReadOnlyList<(DateTime Day, decimal W)> LeaveDays(DateTime from, DateTime to, string part, RuleContext ctx); }`

Port the reference bodies line by line, keeping the same order of operations and the 30-minute floor `r30`. The reference text is in `reference/app-reference.html` (search `function calc(`).

- [ ] **Step 1: Write the failing tests.** Settings are the defaults. Holidays are empty unless a test says otherwise. `Today` is 2026-12-10 unless a test says otherwise.

  | Test | Input | Expected |
  |---|---|---|
  | `A1_on_time` | 2026-12-01, in 07:58, out 17:32 | `Mins==480`, `Cong==1`, `Late==0` |
  | `A2_within_grace` | 08:04 / 17:30 | `Mins==480`, `Late==0` |
  | `A3_late_20_no_pool` | 08:20 / 17:30, no other days | `CalcW`: `Mins==450`, `Late==20`, `Cls=="m"` |
  | `A4_same_day_makeup` | 08:15 / 17:45 | `Mins==480`, `Late==0`, `Mk==15` |
  | `A5_week_makeup` | Mon 2026-11-02 08:20/17:30; Wed 2026-11-04 08:00/17:50 | `CalcW(11-02)`: `Mins==480`, `Late==0`, `Wk==20`, `WkSrc` contains (2026-11-04, 20) |
  | `A6_over_30` | 2026-11-10 08:45/18:15 | `Mins==450`, `Late==15`, `Over==15` |
  | `A7_week_makeup_30` | Mon 2026-11-16 08:30/17:30; Fri 2026-11-20 08:00/18:00 | `CalcW(11-16).Mins==480`, `Late==0` |
  | `A8_only_30_makeable` | Tue 2026-11-24 09:00/17:30; Fri 2026-11-27 08:00/18:30 | `Mins==450`, `Late==30`, `Over==30` |
  | `A9_month_split_week` | Wed 2026-12-30 08:25/17:30; Thu 12-31 08:00/17:45; Fri 2027-01-01 08:00/18:00 | `CalcW(12-30)`: `Wk==15`, `Late==10`, `Mins==450` |
  | `A10_pending_until_sunday` | Today 2026-12-15; Mon 12-14 08:50/17:30 | `Over==20`, `WkEnd==2026-12-20` |
  | `A11_two_minutes_count` | Mon 2026-12-07 08:00/17:32 | `WkPool(12-07).Sources` contains (12-07, 2) |
  | `B1_paid_leave` | `Status "P"`, no in/out | `Lv==1`, `Ph==8`, `Abs==0` |
  | `B2_adjust_morning` | 2026-12-07, `Status "R"`, `LeaveFraction 0.5`, `HalfPart "am"`, 13:28/17:33 | `Neg==4`, `Mins==240`, `Cong==0.5` |
  | `B3_adjust_afternoon` | 2026-12-04, `Status "R"`, 0.5, `"pm"`, 07:57/12:02 | `Neg==4`, `Mins==240` |
  | `B4_ot_approved` | 2026-12-03 08:00/20:00, OT 17:30–20:00, `OtStatus "ok"`, `OtDecidedBy "NV002"` | `Ot==150`, `OtInfo.Status=="ok"` |
  | `B5_ot_waiting` | Same as B4 but OT 17:30–19:00, no decision | `Ot==90`, `OtInfo.Status=="wait"` |
  | `B6_summary_A_december` | Employee A's records from `sample-state.json`, days 2026-12-01..2026-12-09 | `Cong==4.5`, `Paid==6`, `OtAll==2.5`, `Neg==4`, `OtNet==-1.5` |
  | `B7_ot_expired` | Today 2026-12-06; `OtRequestDate` 2026-11-20, no decision | `OtInfo.Status=="exp"` |
  | `NoOut_past_day_counts_full` | 2026-12-02 in 08:00, out null, today 12-10 | `Mins==480`, `NoOut` |

  Run `dotnet test --filter "FullyQualifiedName~Rules"`. Expected: FAIL (types missing).
- [ ] **Step 2: Implement** the port.
  - If a test value contradicts the reference code, the reference wins. Change the test expectation and add an entry to `docs/QUESTIONS.md` with the case and both numbers.
  - If `sample-state.json` identifies employee A by a different id than the doc assumes, resolve it by the name "Nguyễn Văn A".
- [ ] **Step 3:** Run the tests. Expected: all PASS.
- [ ] **Step 4:** Commit `feat(core): port attendance, OT and leave rules from reference`.

### Task 5: Development seed

**Files:**
- Create: `src/KDSO.ChamCong.Data/Seed/DemoSeed.cs`
- Modify: `src/KDSO.ChamCong.Web/Program.cs`

**Interfaces:**
- **Produces:** `public static Task DemoSeed.EnsureAsync(AppDbContext db, UserManager<AppUser> users, string password)`. It runs only when `ASPNETCORE_ENVIRONMENT=Development` and `Demo:Enabled=true`.
- It creates, idempotently:
  - The owner from `Owner:Email`.
  - Employees `NV001` Admin (`is_admin`), `NV002` manager (`is_pm`, manager of NV003 and NV004), `NV003` staff, `NV004` staff.
  - Emails `nv001@demo.local` … `nv004@demo.local`.
  - Activated accounts with `Demo:Password`.
  - Project `DA001` "Dự án mẫu" with PM NV002.
- No attendance rows: the tester creates them by clicking.

- [ ] **Step 1:** Write test `DemoSeedTests.Seed_is_idempotent`: run it twice against LocalDB database `KdsoChamCong_Test`. Assert 4 employees and 1 project.
- [ ] **Step 2:** Run it. Expected: FAIL.
- [ ] **Step 3:** Implement the seed. `Program.cs` calls `Database.Migrate()`, then `DefaultSeed.EnsureAsync`, then `DemoSeed` (dev only).
- [ ] **Step 4:** Run it. Expected: PASS.
- [ ] **Step 5:** Commit `feat(data): add default and demo seed`.

### Task 6: Authentication, activation and AccessService

**Files:**
- Create: `src/KDSO.ChamCong.Data/Services/AccessService.cs`, `CurrentUser.cs`
- Create: `src/KDSO.ChamCong.Data/Services/AccountService.cs`
- Create: `src/KDSO.ChamCong.Web/Components/Account/Login.razor`, `Activate.razor`, `Logout.razor` (static SSR forms, as Identity requires)
- Test: `tests/KDSO.ChamCong.Tests/Services/AccessServiceTests.cs`, `AccountServiceTests.cs`

**Interfaces:**
- **Produces:**
  - `CurrentUser { Guid? UserId; string? EmployeeId; bool IsOwner; }`, a scoped service filled from the auth cookie.
  - `AccessService` (scoped), mirroring the SQL functions in `schema.sql`:
    - `string? MeEmp()`
    - `bool IsOwner()`, `bool IsAdmin()`
    - `bool Manages(string targetEmpId)`: walks up `manager_id` with a depth limit of 20, or the caller `is_gm`.
    - `bool CanViewEmp(string id)`
    - `bool MonthLocked(string empId, DateTime day)`: spec §9a item 1.
    - `bool IsSenior()`: admin, owner or gm.
    - `IQueryable<Employee> VisibleEmployees()`
  - `AccountService`:
    - `Task<string> IssueActivationCodeAsync(string employeeId)`: Admin only. Returns a 6-digit code, stores a hash plus expiry of 7 days on `AppUser` (columns `ActivationCodeHash`, `ActivationExpires`).
    - `Task<ActivationResult> ActivateAsync(string email, string code, string password)`
    - `Task ResetAsync(string employeeId)`: Admin only. Clears the password and issues a new code.
  - **Login refusal messages** (Vietnamese):
    - Left employee: "Tài khoản đã nghỉ việc, không thể đăng nhập."
    - Not activated: "Tài khoản chưa kích hoạt. Hãy nhập mã kích hoạt do Admin cung cấp."
    - Wrong email or password: "Email hoặc mật khẩu không đúng."
  - **Signed-in sessions:** every request re-checks `employee_exits` through a cookie validation event, and signs out a left user.

- [ ] **Step 1: Write the failing tests.**
  - `Staff_sees_only_self`: NV003 → `CanViewEmp("NV004")==false`, `CanViewEmp("NV003")==true`.
  - `Manager_sees_subordinates`: NV002 → `CanViewEmp("NV003")==true`.
  - `Admin_sees_all`.
  - `Left_employee_cannot_activate_or_login`.
  - `Activation_requires_valid_code` covers a wrong code, an expired code (clock moved past 7 days via `FakeTimeProvider`), and the success path.
  - `Staff_cannot_read_other_attendance`: calls `AttendanceService.GetMonthAsync("NV004", …)` as NV003 and expects `UnauthorizedAccessException`. This test is completed in Task 8 and is marked `Skip` until then.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement.
  - Identity uses cookie auth, with `RequireConfirmedAccount=false`.
  - Login is by email.
  - The Activate page asks for: Email, Mã kích hoạt, Mật khẩu, Nhập lại mật khẩu.
- [ ] **Step 4:** Run them. Expected: PASS (except the skipped one).
- [ ] **Step 5:** Commit `feat(auth): login, activation codes and access rules`.

### Task 7: UI shell, styling, tab visibility and realtime notifier

**Files:**
- Create: `src/KDSO.ChamCong.Web/wwwroot/css/app.css`. Port every `<style>` block of `reference/app-reference.html`, lines 11–59 and each block before its section (lines 70–106, 109–132, 136–169, 186–206, 217–296, 322, 332–422, 432–475, 510–528, 545–559, 589–594), in that order.
- Create: `Components/Layout/MainLayout.razor` (header `.top`, `.nav` with the "Chấm công" brand, tabs, bell button and user menu)
- Create: `Components/Layout/Tabs.cs` with the `TABS` list and visibility rules
- Create: `Components/Pages/{TongQuan,ChamCong,CongViec,BangCong,NghiPhep,TangCa,DuAn,ToChuc,NhanVien,CaiDat}.razor`, with routes `/tong-quan`, `/` (Chấm công), `/cong-viec`, `/bang-cong`, `/nghi-phep`, `/tang-ca`, `/du-an`, `/to-chuc`, `/nhan-vien`, `/cai-dat`
- Create: `src/KDSO.ChamCong.Data/Services/ChangeNotifier.cs`
- Test: `tests/KDSO.ChamCong.Tests/Web/TabsTests.cs`, `ChangeNotifierTests.cs`

**Interfaces:**
- **Produces:**
  - `Tabs.Visible(AccessService a) -> IReadOnlyList<(string Slug, string Label)>`
    - Order and labels: `tong-quan` "Tổng quan", `hom-nay` "Chấm công", `cong-viec` "Công việc", `bang-cong` "Bảng công", `nghi-phep` "Nghỉ phép", `tang-ca` "Tăng ca", `du-an` "Dự án", `to-chuc` "Tổ chức", `nhan-vien` "Nhân viên", `cai-dat` "Cài đặt".
    - "Tổng quan" requires `MeEmp()!=null`.
    - "Tổ chức" requires `IsSenior() || Manages any`.
    - "Nhân viên" and "Cài đặt" require `IsAdmin()`.
  - `ChangeNotifier` (singleton):
    - `event Action<ChangeEvent>? Changed`
    - `void Publish(ChangeEvent e)`
    - `record ChangeEvent(string Table, string EmployeeId, DateTime? Day)`
- All pages are `@attribute [Authorize]`, except the account pages.
- Pages outside Mốc 1 (Tổng quan, Công việc, Dự án, Tổ chức, Cài đặt) render the section heading from the reference plus the note "Chức năng này có ở đợt 2."
- The light/dark theme follows the OS, as the reference does with `light-dark()`.

- [ ] **Step 1: Write the failing tests.**
  - `Staff_does_not_see_org_staff_settings`: NV003 gets 7 tabs, without `to-chuc`, `nhan-vien`, `cai-dat`.
  - `Admin_sees_all_10`.
  - `Notifier_delivers_to_subscribers`.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement the layout, CSS and pages.
- [ ] **Step 4:** Run them. Expected: PASS.
- [ ] **Step 5:** Manual check. Run `dotnet run --project src/KDSO.ChamCong.Web`, log in as NV003 and as NV001, and confirm:
  - The tab sets match the rules above.
  - The look matches the reference header and tabs in light and dark mode.
  - A screenshot of each is saved under `docs/screens/`.
- [ ] **Step 6:** Commit `feat(web): layout, styling and tab visibility`.

### Task 8: Chấm công and Bảng công

**Files:**
- Create: `src/KDSO.ChamCong.Data/Services/AttendanceService.cs`
- Create: `Components/Pages/ChamCong.razor` (cards: check in/out button with time-confirmation dialog, today's status, "Chấm công hộ" dialog for Admin/managers with a required reason)
- Create: `Components/Pages/BangCong.razor` (month grid as `renderGrid`: one row per visible employee, one column per day, totals Công làm, Hưởng lương, Tổng giờ, Giờ âm, OT được tính, Vắng, Lần đi muộn)
- Create: `Components/Shared/EditDayDialog.razor` (edit in/out with a required reason)
- Create: `Components/Shared/AdjustmentLog.razor` ("Nhật ký chỉnh sửa giờ công tháng", filtered by employee)
- Test: `tests/KDSO.ChamCong.Tests/Services/AttendanceServiceTests.cs`

**Interfaces:**
- **Consumes:** `AccessService`, `ChangeNotifier`, `AttendanceRules`, `AppDbContext`.
- **Produces:** `AttendanceService`:
  - `Task CheckInAsync(TimeSpan at)`, `Task CheckOutAsync(TimeSpan at)`. Self, today (Asia/Bangkok).
  - `Task ProxyAsync(string empId, DateTime day, TimeSpan? @in, TimeSpan? @out, string reason)`
    - Requires `Manages(empId)` or `IsAdmin()`, and a non-empty reason.
    - Writes an adjustment of `kind="proxy"` and a notification to the employee.
  - `Task EditAsync(string empId, DateTime day, TimeSpan? @in, TimeSpan? @out, string reason)`
    - Requires a non-empty reason.
    - Refuses with "Tháng đã khoá" when `MonthLocked` applies to a self-edit.
    - Writes an adjustment with `from_text`/`to_text` formatted `"HH:mm–HH:mm"`.
  - `Task<MonthGrid> GetMonthAsync(string? empId, string ym)` returns only `CanViewEmp` employees. Rows carry `DayResult` per day from `CalcW` and the `MonthSummary`.
  - `Task<IReadOnlyList<AttendanceAdjustment>> GetAdjustmentsAsync(string ym, string? empId)`
  - Every write runs in one transaction, then calls `ChangeNotifier.Publish(new("attendance", empId, day))`.
- **Cell border colors:**
  - Orange: self-edit.
  - Purple: manager/Admin edit or proxy.
  - Blue: `staff_edit` not null.
  - Rule: the latest adjustment's `by_emp` versus `employee_id`.
- **Validation:** "Giờ ra phải sau giờ vào" when out ≤ in.

- [ ] **Step 1: Write the failing tests.**
  - `CheckIn_then_out_creates_one_row`.
  - `Edit_without_reason_is_refused`.
  - `Edit_writes_adjustment_with_old_and_new`: 08:20 → 08:00, `from_text "08:20–17:30"`, `to_text "08:00–17:30"`.
  - `Proxy_requires_manager_and_notifies`.
  - `Out_before_in_is_refused`.
  - Un-skip `Staff_cannot_read_other_attendance`.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement the service and pages. Pages subscribe to `ChangeNotifier` in `OnInitialized`, unsubscribe in `Dispose`, and call `InvokeAsync(StateHasChanged)` after reloading.
- [ ] **Step 4:** Run them. Expected: PASS.
- [ ] **Step 5:** Manual check with two browser windows (NV003 and NV002): NV003 checks in, and NV002's Bảng công cell updates within a few seconds.
- [ ] **Step 6:** Commit `feat: check in/out, timesheet grid and edit history`.

### Task 9: Nghỉ phép

**Files:**
- Create: `src/KDSO.ChamCong.Data/Services/LeaveService.cs`
- Create: `Components/Pages/NghiPhep.razor` (form, lists Chờ duyệt / Đã duyệt / Từ chối, Group Off feed grouped by month)
- Test: `tests/KDSO.ChamCong.Tests/Services/LeaveServiceTests.cs`

**Interfaces:**
- **Produces:** `LeaveService`:
  - `Task<IReadOnlyList<(string EmpId,string Name)>> ApproverChoicesAsync(string empId)`: port of `lApList`. Order: direct manager → upper managers → general managers → Admin. Left employees are excluded.
  - `Task<Guid> SubmitAsync(LeaveForm f)`, where `LeaveForm { string EmployeeId; string TypeCode; DateTime From; DateTime To; string Part; string? Reason; string ApproverId; }`. `EmployeeId` defaults to `MeEmp()`.
    - Refuses an overlap with "Đã có đơn nghỉ trùng ngày".
    - Requires a reason when `need_note`.
    - `days` comes from `LeaveRules.LeaveDays`.
    - Notifies the approver.
  - `Task ApproveAsync(Guid id)`, `RejectAsync(Guid id, string reason)`, `RevokeAsync(Guid id, string reason)` (Admin).
    - Approve, in one transaction: set status, write `attendance.status` / `leave_part` / `leave_id` for every day from `LeaveDays`, add a `group_feed` row and a notification.
    - Revoke reverses the attendance rows.
    - Approve or reject requires the chosen approver, `Manages(emp)` or Admin.
- **Visibility:** Group Off is visible to every employee.

- [ ] **Step 1: Write the failing tests.**
  - `Approve_writes_attendance_days`: P 2026-12-04 full gives the attendance row `status "P"`, `leave_part "full"`, `leave_id` set.
  - `Overlap_is_refused`.
  - `Reason_required_for_O_and_X`.
  - `Staff_cannot_approve_own`.
  - `Revoke_clears_days`.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement the service and page.
- [ ] **Step 4:** Run them. Expected: PASS.
- [ ] **Step 5:** Commit `feat: leave requests with approval flow`.

### Task 10: Tăng ca

**Files:**
- Create: `src/KDSO.ChamCong.Data/Services/OtService.cs`
- Create: `Components/Pages/TangCa.razor` (button "+ Gửi lệnh duyệt OT", list of my requests, "Chờ tôi duyệt" for approvers, OT timeline from `ot_feed`)
- Test: `tests/KDSO.ChamCong.Tests/Services/OtServiceTests.cs`

**Interfaces:**
- **Produces:** `OtService`:
  - `Task<IReadOnlyList<(string EmpId,string Name)>> ApproverChoicesAsync(string empId, string? projectId)`: port of `approvers`/`apChoices0`. Project PMs if a project is chosen, otherwise tree managers plus general managers; Admins and owner always included.
  - `Task SubmitAsync(string empId, DateTime day, TimeSpan from, TimeSpan to, string? projectId, string approverId, string? reason)`
    - Refuses after the deadline `reqDL`: day `ot_req_day` of the next month. Message: "Đã quá hạn gửi lệnh OT cho tháng này".
    - Writes `ot_feed` and a notification.
  - `Task DecideAsync(string empId, DateTime day, bool approve, string? reason)`
    - Refuses when `OtInfo` is `exp`.
    - Sets `decided_by`, `decided_as`, `decided_at`.
    - Writes `ot_feed` and a notification.
- The Bảng công cell shows "+2,5" in normal color when approved, and in the waiting color when pending, as the reference does.

- [ ] **Step 1: Write the failing tests.**
  - `Approved_ot_counts_in_summary` (B4).
  - `Waiting_ot_not_in_net` (B5).
  - `Expired_ot_cannot_be_decided` (B7).
  - `Manager_can_approve_subordinate` (C2).
  - `Submit_after_deadline_refused`.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run them. Expected: PASS.
- [ ] **Step 5:** Commit `feat: overtime requests and approval`.

### Task 11: Nhân viên (Admin) and run guide

**Files:**
- Create: `src/KDSO.ChamCong.Data/Services/EmployeeService.cs`
- Create: `Components/Pages/NhanVien.razor` (list with "Sửa" button, create/edit dialog with the fields from business-rules §8, status Đang làm / Tạm nghỉ / Nghỉ việc, "Cấp mã kích hoạt" and "Đặt lại mật khẩu" buttons showing the code once)
- Modify: `README.md` (Vietnamese "Chạy thử trên máy": requirements, `dotnet run`, URL, where the demo password is configured, how to log in as each demo role)
- Test: `tests/KDSO.ChamCong.Tests/Services/EmployeeServiceTests.cs`

**Interfaces:**
- **Produces:** `EmployeeService`:
  - `Task SaveAsync(EmployeeForm f)`: Admin only. Writes `employee_history` with the changed fields `[field, old, new]`.
  - `Task PauseAsync(...)`, `Task ExitAsync(string id, DateTime lastDay, string kind, string? reason)`
  - `Task<IReadOnlyList<EmployeeRow>> ListAsync()`

- [ ] **Step 1: Write the failing tests.**
  - `Edit_writes_history_diff`.
  - `Exit_blocks_login_keeps_data`: after `ExitAsync` with yesterday's date, login fails with the refusal message and attendance rows remain.
  - `Non_admin_cannot_save`.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement the service, page and README.
- [ ] **Step 4:** Run `dotnet build` and `dotnet test`. Expected: 0 errors, all tests pass.
- [ ] **Step 5:** Manual walkthrough as each demo role, following the README.
- [ ] **Step 6:** Commit `feat: employee admin and run guide`.

## Self-review notes

- **Spec coverage, Mốc 1:**
  - Spec §8.1: Tasks 1–3.
  - Spec §8.2: Tasks 2–3.
  - Spec §8.3: Task 6.
  - Spec §8.4: Tasks 6–8.
  - Spec §8.5: Tasks 4 and 8–10.
  - Spec §8.6: Task 7.
- **Deliberately left for the next plan:** the rest of Đợt 1 and Đợt 2:
  - Playwright E2E, notifications bell dialog polish, month submission (`month_submissions`).
  - Projects, tasks, overview, org chart, settings, month close.
  - Importer, Revit API.
