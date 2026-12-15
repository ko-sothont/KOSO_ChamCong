# ERD-aligned users and projects Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace `employees` / `projects` (text keys) with the old module's `users`, `group_users`, `roles`, `projects`, `members` (int keys) plus timesheet-only `employee_profiles` / `project_profiles`, and point every timesheet table at `users.id` / `projects.id`.

**Architecture:** EF Core entity splitting keeps one C# `Employee` (→ `users` + `employee_profiles`) and one `Project` (→ `projects` + `project_profiles`), so services and pages keep their shape; only the key type changes from `string` to `int` and a display `Code` appears. Old migrations are replaced by one new `Init` migration; the dev database is recreated and reloaded from `DemoSeed` and the artifact importer.

**Tech Stack:** .NET 10, EF Core 10 (SQL Server LocalDB), Blazor Server, ASP.NET Identity, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-15-erd-users-projects-design.md`, ERD `docs/erd/ERD-website.html` (column list is the source of truth for names and types).

## Global Constraints

- Shared tables keep the ERD's exact table and column names: `users`, `group_users`, `roles`, `projects`, `members`. No `project_groups`; `projects.project_group_id` is a nullable int with no FK.
- No timesheet-only column is added to a shared table; it goes to `employee_profiles` / `project_profiles`.
- Types: ERD `INTEGER` → `int` (flags too, 0/1, not `bit`); `TEXT(n)` → `nvarchar(n)`; `TEXT`/JSON → `nvarchar(max)`; ERD text timestamps → `datetimeoffset`; `start_date`/`end_date` → `date`.
- `employee_exits` is removed; leaving data lives in `employee_profiles.left_on`, `left_kind`, `left_reason`.
- `users.status`: 1 active, 3 locked; locked = signed in refused. Set to 3 once `left_on` < today (same moment sign-in is refused today).
- Admin rights come only from `users.admin`. Owners (`owners` table) stay as they are.
- Role "Quản lý dự án" is seeded with `id = 1`, `builtin = 1`; a project's PMs are `members` rows with `role_id = 1`; `projects.manager_id` = first PM.
- No numeric user/project id is stored inside text or JSON (history `changes`, `default_work`, month-close `snapshot`, notification `ref`): store `NV…` / `DA…` codes instead.
- UI text stays Vietnamese and unchanged; screens show `Code` (`NV001`, `DA001`) wherever they showed the old id.
- Code, identifiers and commits in English; commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. A left employee (`left_on` yesterday) tries to sign in → refused, and their history still shows on Bảng công.
2. Re-running the importer on `reference/sample-state.json` → no duplicate users or projects (matched by `mail_normalized` / `identifier`).
3. A one-word name ("An") → `lastname` empty, `firstname` "An", shown as "An" (no leading space).
4. A project with no PM → `manager_id` null, project still listed and selectable for time allocation.
5. Editing an employee's line manager → history `changes` shows codes (`NV002 → NV003`), not numeric ids.

---

## File Structure

- Modify `src/KDSO.ChamCong.Core/Entities/People.cs`: `Employee` (int `Id`, users + profile props), drop `EmployeeExit`, add `Role`, `GroupUser`.
- Modify `src/KDSO.ChamCong.Core/Entities/Work.cs`: `Project` (int `Id`, ERD props + profile props), `ProjectManager` → `Member`; `TaskAssignee.EmployeeId` → `UserId` (int).
- Modify every other entity in `src/KDSO.ChamCong.Core/Entities/*.cs`: employee/project key props become `int` / `int?`; `EmployeeId` → `UserId`.
- Modify `src/KDSO.ChamCong.Data/AppDbContext.cs`: mappings, entity splitting, seeds for role 1; `AppUser.UserId` (int?).
- Replace `src/KDSO.ChamCong.Data/Migrations/*` with one `Init`.
- Modify all `src/KDSO.ChamCong.Data/Services/*.cs`, `Seed/*.cs`, `src/KDSO.ChamCong.Import/*.cs`, `src/KDSO.ChamCong.Web/**/*.razor|.cs`, tests.
- Create `tests/KDSO.ChamCong.Tests/Services/ErdShapeTests.cs`.
- Modify `docs/DECISIONS.md` (row 35), `docs/QUESTIONS.md`, `docs/DEPLOY.md` (merge section).

---

### Task 1: Entities and mapping

**Files:**
- Modify: `src/KDSO.ChamCong.Core/Entities/*.cs`, `src/KDSO.ChamCong.Data/AppDbContext.cs`
- Delete + create: `src/KDSO.ChamCong.Data/Migrations/*` (new `Init`)
- Test: `tests/KDSO.ChamCong.Tests/Services/ErdShapeTests.cs`

**Interfaces:**
- Produces:
  - `Employee { int Id; string Code; string Firstname; string Lastname; string Name {get; set;} /* not mapped: get = (Lastname + " " + Firstname).Trim(); set splits at last space */; string? Email /* → users.mail */; bool IsAdmin /* → users.admin int */; int Status /* users.status */; Phone, Dob, Dept, JobTitle, int? ManagerId, IsGm, IsPm, DefaultWork, JoinDate, ContractType, ContractSigned, ContractEnd, Sort, CreatedAt, DateTime? LeftOn, string? LeftKind, string? LeftReason /* → employee_profiles */ }` plus the users-only columns of the ERD as props.
  - `Project { int Id; string Code /* → projects.identifier */; string Name; string? Client; decimal? Budget; string Status /* 'active'|'hold'|'done' → project_profiles */; DateTimeOffset CreatedAt; int? ManagerId; List<Member> Members }` plus ERD-only project columns.
  - `Member { int Id; int ProjectId; int UserId; int RoleId; ... }`, `Role { int Id; string Name; ... }`, `GroupUser { int Id; int GroupId; int UserId }`.
  - `public static class Roles { public const int ProjectManager = 1; public const string ProjectManagerName = "Quản lý dự án"; }` in `People.cs`.
  - `AppUser.UserId : int?` (unique, FK → users.id).
  - `Employee.IsLeftOn(DateTime day) => LeftOn != null && day > LeftOn`.

- [ ] **Step 1: Write failing `ErdShapeTests.Shared_tables_match_the_old_module_erd`** — creates a fresh LocalDB DB (same helper style as other service tests), reads `INFORMATION_SCHEMA.COLUMNS` and asserts, per table, the exact column-name set from the ERD (`users` 18 columns, `group_users` 3, `roles` 8, `projects` 25, `members` 9, as listed in `docs/erd/ERD-website.html`), that `users.id`, `projects.id`, `roles.id`, `members.id`, `group_users.id` are `int` identity, that unique indexes exist on `users.login_normalized`, `users.mail_normalized`, `projects.identifier`, `roles.name`, and that tables `employees`, `employee_exits`, `project_managers`, `project_groups` do not exist.
- [ ] **Step 2: Write failing `ErdShapeTests.Name_split_and_join`**: `new Employee { Name = "Nguyễn Văn An" }` → `Lastname == "Nguyễn Văn"`, `Firstname == "An"`, `Name == "Nguyễn Văn An"`; `Name = "An"` → `Lastname == ""`, `Name == "An"`.
- [ ] **Step 3: Run** `dotnet test --filter ErdShapeTests` → FAIL (build errors are expected).
- [ ] **Step 4: Change entities and `AppDbContext`** as in Interfaces. Use `SplitToTable("employee_profiles", ...)` / `SplitToTable("project_profiles", ...)` with key columns `user_id` / `project_id`; explicit `HasColumnName` where the snake-case of the C# name differs from the ERD (`IsAdmin`→`admin`, `Email`→`mail`, `Code`→`identifier` on projects, `ManagerId`→`manager_user_id` on profiles). Seed role 1 via `HasData`. Every timesheet entity's `EmployeeId` → `int UserId` (column `user_id`); actor columns (`ByEmp`, `ToEmp`, `ApproverId`, `CreatedBy`, `DecidedBy`, `UpdatedBy`, `ClosedBy`) → `int?` with FK to users (no cascade). `ProjectId` → `int`/`int?` with FK to projects.
- [ ] **Step 5: Delete old migrations, add** `dotnet ef migrations add Init --project src/KDSO.ChamCong.Data --startup-project src/KDSO.ChamCong.Web`. The Core and Data projects must build (`dotnet build src/KDSO.ChamCong.Data`); Web and tests may still fail until Tasks 2–4.
- [ ] **Step 6: Commit** `refactor(db): users/projects aligned with the old module's ERD`.

### Task 2: Services and access

**Files:**
- Modify: `src/KDSO.ChamCong.Data/Services/*.cs`, `src/KDSO.ChamCong.Data/Seed/*.cs`

**Interfaces:**
- Consumes: Task 1 entities.
- Produces:
  - `AccessService`: `int? MeEmp()`, `Employee? Emp(int? id)`, `IReadOnlyDictionary<int, Employee> Employees`, `bool IsLeft(int id, DateTime? day = null)`, all `string id` params → `int`; me is matched by `AppUser.UserId == users.id` or email, and refused when `Status == 3` or `IsLeftOn(today)`.
  - `ChangeEvent(string Table, int? UserId, DateTime? Day)`.
  - `EmployeeService`: exit writes `LeftOn/LeftKind/LeftReason` and sets `Status = 3` when `LeftOn < today`; a daily check (in `MonthCloseWorker` loop) sets `Status = 3` for employees whose `LeftOn` has passed. New employees get `Code` = next `NV###`.
  - `ProjectService`: PM list = `Members.Where(m => m.RoleId == Roles.ProjectManager)`; save keeps `ManagerId` = first PM or null. New projects get `Code` = next `DA###`.
  - `DemoSeed.EmailOf(string code)` keeps `code.ToLower() + "@demo.local"`.
  - History / snapshot / notification text stores codes, never ids (helper `string CodeOf(int? id)` on `AccessService`).

- [ ] **Step 1: Fix compile errors in `src/KDSO.ChamCong.Data`** service by service following Interfaces; run `dotnet build src/KDSO.ChamCong.Data` until clean.
- [ ] **Step 2: Update `DataBrowserService` / `DataEditService` / `SchemaService` table lists** to the new tables (`users`, `employee_profiles`, `projects`, `project_profiles`, `members`, `roles`, `group_users`); `hashed_password`, `salt`, `security_stamp` are hidden from the data viewer and never editable.
- [ ] **Step 3: Commit** `refactor(services): int user and project ids`.

### Task 3: Importer and seeds

**Files:**
- Modify: `src/KDSO.ChamCong.Import/ArtifactImporter.cs`, `StateNormalizer.cs`, `src/KDSO.ChamCong.Data/Seed/DemoSeed.cs`, `DefaultSeed.cs`
- Test: `tests/KDSO.ChamCong.Tests/Import/ImportTests.cs`

**Interfaces:**
- Consumes: Task 1–2.
- Produces: importer keeps an in-run map `Dictionary<string code, int id>` for employees and projects; upsert keys are `mail_normalized` (fallback `employee_profiles.code`) and `projects.identifier`.

- [ ] **Step 1: Write failing tests** in `ImportTests`:
  - `Import_twice_creates_no_duplicate_users_or_projects`: import sample state twice → `Users.Count()` and `Projects.Count()` equal after the first and second run.
  - `Import_maps_pms_to_members_and_codes`: after import, project `DA001` (by `Code`) has `Members` with `RoleId == 1` for each artifact `pmIds` entry, `ManagerId` equals the first; employee `NV001` has `Code == "NV001"`; a project with empty `pmIds` has `ManagerId == null`.
- [ ] **Step 2: Run** `dotnet test --filter ImportTests` → FAIL.
- [ ] **Step 3: Update importer and seeds** per Interfaces; `default_work` keeps `p:<code>`.
- [ ] **Step 4: Run** `dotnet test --filter "ImportTests|ParityTests"` → PASS (parity: Bảng công 12/2026 unchanged).
- [ ] **Step 5: Commit** `refactor(import): codes map to int ids, idempotent by email / identifier`.

### Task 4: Web pages

**Files:**
- Modify: `src/KDSO.ChamCong.Web/**/*.razor`, `*.cs`

**Interfaces:**
- Consumes: Task 2 signatures.
- Produces: pages show `Employee.Code` / `Project.Code` where they showed `Id`; query strings and `<option value>` carry int ids.

- [ ] **Step 1: Fix compile errors** page by page; run `dotnet build src/KDSO.ChamCong.Web` until clean.
- [ ] **Step 2: Fix remaining tests** to int ids; run `dotnet test` → all PASS.
- [ ] **Step 3: Commit** `refactor(web): int ids, codes on screen`.

### Task 5: Behaviour tests for Review Focus

**Files:**
- Test: `tests/KDSO.ChamCong.Tests/Services/ErdShapeTests.cs`, `AccountAdminTests.cs`, `OrgSettingsTests.cs`

- [ ] **Step 1: Write tests**:
  - `Left_employee_is_locked_and_cannot_sign_in`: employee with `LeftOn = yesterday` → after `EmployeeService` daily check `Status == 3`; `AccessService` for that email → `MeEmp() == null`; their attendance rows still in `AttendanceService.GetMonthAsync` grid for that month.
  - `Manager_change_history_stores_codes`: change NV003's manager NV002 → NV001 → latest `employee_history.changes` contains `"NV002"` and `"NV001"`, and no bare numeric id string.
  - `Project_without_pm_has_no_manager`: save project with empty PM list → `ManagerId == null`, project in `ProjectService` list.
- [ ] **Step 2: Run** `dotnet test` → PASS (fix code if a test fails).
- [ ] **Step 3: Commit** `test: left lock, history codes, project without PM`.

### Task 6: Database rebuild, docs, browser check

**Files:**
- Modify: `docs/DECISIONS.md`, `docs/QUESTIONS.md`, `docs/DEPLOY.md`

- [ ] **Step 1: Docs**: DECISIONS row 35 (summary of the spec's choices); QUESTIONS: ERD nullability/defaults, `status_code` meaning, old module password hashing; DEPLOY: section "Ghép vào database module cũ" (match users by `mail_normalized`, projects by `identifier`, roles by `name`, then rewrite `user_id` / `project_id` in timesheet tables).
- [ ] **Step 2: Recreate dev DB**: stop the server, `dotnet ef database drop -f` then start the web (migrations + DemoSeed run on start); import `reference/sample-state.json` with `--with-test-data`.
- [ ] **Step 3: Browser check** as nv001 / nv002 / nv003 (`@demo.local`): Chấm công, Bảng công (codes shown), Nghỉ phép, Tăng ca, Dự án (PM list), Tổ chức, Nhân viên, Tài khoản, Dữ liệu.
- [ ] **Step 4: Commit** `docs: ERD alignment decisions and merge notes`.
