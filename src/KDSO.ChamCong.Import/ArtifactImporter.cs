using System.Text.Json;
using System.Text.Json.Nodes;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Import;

/// <summary>Rows touched per table: total in the export, and how many were new in the database.</summary>
public sealed class TableCount
{
    public int Total { get; set; }
    public int New { get; set; }
}

public sealed class ImportReport
{
    /// <summary>Table name → counts, in import order.</summary>
    public Dictionary<string, TableCount> Tables { get; } = new();
    /// <summary>What was skipped and why → count.</summary>
    public Dictionary<string, int> Skipped { get; } = new();
    public List<string> Warnings { get; } = new();

    internal void Skip(string why) => Skipped[why] = Skipped.GetValueOrDefault(why) + 1;
}

/// <summary>
/// Loads the JSON exported by the old artifact (Cài đặt → "Xuất toàn bộ dữ liệu (JSON)") into every table.
/// Idempotent: rows are upserted by natural keys (employee code or email, project code, (employee, date), request ids, ...);
/// codes from the export (NV001, DA001) are mapped to users.id / projects.id;
/// rows without a natural key in SQL get a deterministic id derived from their key in the export.
/// Nothing is deleted. Login accounts are not created.
/// </summary>
public sealed class ArtifactImporter(AppDbContext db)
{
    private const string Owner = "owner";

    /// <summary>Reference EFLB: labels of employee fields in the change history.</summary>
    private static readonly Dictionary<string, string> FieldLabels = new()
    {
        ["status"] = "Tình trạng làm việc", ["id"] = "Mã", ["name"] = "Họ tên", ["email"] = "Email", ["dept"] = "Bộ phận",
        ["role"] = "Chức danh", ["tier"] = "Quản lý trực tiếp", ["phone"] = "Số điện thoại", ["dob"] = "Ngày sinh",
        ["join"] = "Ngày vào công ty", ["ctype"] = "Loại hợp đồng", ["csign"] = "Ngày ký HĐ", ["cend"] = "Ngày hết hạn HĐ",
        ["adm"] = "Admin", ["sen"] = "Quản lý cấp cao",
    };

    /// <summary>Reference LV: names of built-in status codes, used for missing leave types.</summary>
    private static readonly Dictionary<string, string> Lv = new()
    {
        ["P"] = "Phép năm", ["B"] = "Nghỉ bù", ["CT"] = "Công tác", ["O"] = "Nghỉ ốm", ["K"] = "Không lương",
        ["R"] = "Việc riêng có lương", ["X"] = "Khác", ["L"] = "Nghỉ lễ", ["V"] = "Vắng không phép",
    };

    private static DateTime Today => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Data.Services.VnClock.Zone).Date;

    private readonly ImportReport _r = new();
    private bool _withTest;
    private readonly Dictionary<string, int> _emps = new();     // employee code → users.id, after import
    private readonly Dictionary<string, int> _projects = new(); // project code → projects.id
    private readonly Dictionary<string, int?> _taskProject = new();
    private readonly HashSet<string> _testLeaves = new(); // leave ids skipped as test data
    private readonly HashSet<Guid> _leaves = new();

    public static async Task<ImportReport> ImportFileAsync(AppDbContext db, string path, bool withTestData)
    {
        var node = JsonNode.Parse(await File.ReadAllTextAsync(path)) as JsonObject
                   ?? throw new InvalidDataException("Tệp không phải JSON xuất từ trang chấm công cũ.");
        return await new ArtifactImporter(db).ImportAsync(node, withTestData);
    }

    public async Task<ImportReport> ImportAsync(JsonObject state, bool withTestData)
    {
        if (state["cfg"] is not JsonObject || state["emps"] is not JsonArray)
            throw new InvalidDataException("Tệp không có cfg/emps: không phải dữ liệu xuất từ trang chấm công cũ.");
        _withTest = withTestData;
        StateNormalizer.Normalize(state);

        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        db.ChangeTracker.Clear();

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await SettingsAsync(state);
            await LeaveTypesAsync(state);
            await EmployeesAsync(state);
            await ProjectsAsync(state);
            await TasksAsync(state);
            await LeavesAsync(state);
            await AttendanceAsync(state);
            await FeedsAsync(state);
            await MonthsAsync(state);
            await tx.CommitAsync();
        });
        return _r;
    }

    // ---------- helpers ----------

    private TableCount Count(string table) => _r.Tables.TryGetValue(table, out var c) ? c : _r.Tables[table] = new TableCount();

    /// <summary>Find-or-create by key in a preloaded tracked map.</summary>
    private T Upsert<TKey, T>(string table, Dictionary<TKey, T> map, TKey key, Func<T> create) where TKey : notnull where T : class
    {
        var c = Count(table);
        c.Total++;
        if (map.TryGetValue(key, out var x)) return x;
        x = create();
        db.Add(x);
        map[key] = x;
        c.New++;
        return x;
    }

    private bool Skip(JsonNode? n, string what)
    {
        if (_withTest || !n.IsTest()) return false;
        _r.Skip($"{what}: dữ liệu thử (sim/sample)");
        return true;
    }

    /// <summary>Employee reference for by/created_by columns: "owner" (and unknown) → null = owner.</summary>
    private int? By(JsonNode? n) => n.Text() is { } s && s != Owner && _emps.TryGetValue(s, out var id) ? id : null;

    /// <summary>Employee reference for a foreign key column: only employees that exist.</summary>
    private int? EmpRef(JsonNode? n) => n.Text() is { } s && _emps.TryGetValue(s, out var id) ? id : null;

    private int? ProjectRef(string? code) => code != null && _projects.TryGetValue(code, out var id) ? id : null;

    /// <summary>"NV001|2026-12-07" → ("NV001", "2026-12-07").</summary>
    private static bool SplitKey(string? k, out string emp, out string rest)
    {
        var i = k?.IndexOf('|') ?? -1;
        emp = i > 0 ? k![..i] : "";
        rest = i > 0 ? k![(i + 1)..] : "";
        return i > 0;
    }

    // ---------- settings & catalogs ----------

    private async Task SettingsAsync(JsonObject s)
    {
        var c = s["cfg"]!;
        var x = await db.CompanySettings.FirstAsync(r => r.Id == 1);
        Count("company_settings").Total++;
        x.WorkStart = c["start"].Time() ?? x.WorkStart;
        x.WorkEnd = c["end"].Time() ?? x.WorkEnd;
        x.LunchStart = c["ls"].Time() ?? x.LunchStart;
        x.LunchEnd = c["le"].Time() ?? x.LunchEnd;
        x.GraceMin = c["grace"].Int() ?? x.GraceMin;
        x.LateMakeupMax = c["lateMax"].Int() ?? x.LateMakeupMax;
        x.SaturdayMode = c["sat"].Text() is "nghi" or "sang" or "ca" ? c["sat"].Text()! : x.SaturdayMode;
        x.NightStart = c["ns"].Time() ?? x.NightStart;
        x.NightEnd = c["ne"].Time() ?? x.NightEnd;
        x.OtMin = c["otMin"].Int() ?? x.OtMin;
        x.OtCapMonth = c["otCap"].Int() ?? x.OtCapMonth;
        if (c["rates"]?["d"] is JsonArray d && d.Count == 3) x.OtRatesDay = d.Select(v => v.Int() ?? 0).ToList();
        if (c["rates"]?["n"] is JsonArray n && n.Count == 3) x.OtRatesNight = n.Select(v => v.Int() ?? 0).ToList();
        x.AnnualLeaveDays = c["al"].Dec() ?? x.AnnualLeaveDays;
        x.OtReqDay = c["otReqDay"].Int() ?? x.OtReqDay;
        x.OtCloseDay = c["otCloseDay"].Int() ?? x.OtCloseDay;
        x.SubDay = c["subDay"].Int() ?? x.SubDay;
        x.SubFrom = c["subFrom"].Int() ?? x.SubFrom;
        x.OtReqDays = c["otReqDays"].Int() ?? x.OtReqDays;
        x.OtApprDays = c["otApprDays"].Int() ?? x.OtApprDays;
        if (c["cats"] is JsonArray) x.Categories = c["cats"].Items().Select(v => v.Str() ?? "").Where(v => v != "").ToList();
        if (c["roles"] is JsonArray) x.JobTitles = c["roles"].Items().Select(v => v.Str() ?? "").Where(v => v != "").ToList();
        if (c["hol"] is JsonArray)
            x.Holidays = c["hol"].Items().Select(v => v.Date()).OfType<DateTime>().Distinct().OrderBy(v => v).ToList();
        x.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private async Task LeaveTypesAsync(JsonObject s)
    {
        var map = await db.LeaveTypes.ToDictionaryAsync(t => t.Code);
        var i = 0;
        foreach (var t in s["cfg"]!["ltypes"].Items())
        {
            i++;
            var k = t["k"].Text();
            if (k == null) { _r.Skip("leave_types: thiếu mã"); continue; }
            var x = Upsert("leave_types", map, k, () => new LeaveType { Code = k });
            x.Name = t["n"].Text() ?? k;
            x.Symbol = t["sym"].Text() ?? k;
            x.Paid = t["paid"].Truthy();
            x.Negative = t["neg"].Truthy();
            x.MaxDays = t["maxd"].Dec() is > 0 and var m ? m : null;
            x.NeedNote = t["note"].Truthy();
            x.Bhxh = t["bhxh"].Truthy();
            x.Hint = t["hint"].Text();
            x.Active = !(t["on"] is JsonValue on && on.GetValueKind() == JsonValueKind.False); // reference: on!==false
            x.Sort = i;
        }
        // Types used by leave requests but no longer in the catalog: keep the requests, add an inactive type.
        foreach (var l in s["leaves"].Items())
        {
            var k = l["type"].Text();
            if (k == null || map.ContainsKey(k)) continue;
            map[k] = new LeaveType { Code = k, Name = Lv.GetValueOrDefault(k, k), Symbol = k, Active = false, Sort = ++i };
            db.LeaveTypes.Add(map[k]);
            Count("leave_types").Total++;
            Count("leave_types").New++;
            _r.Warnings.Add($"Loại nghỉ {k} có trong đơn nghỉ nhưng không có trong danh mục: đã thêm dạng ngừng dùng.");
        }
        await db.SaveChangesAsync();
    }

    // ---------- people ----------

    private async Task EmployeesAsync(JsonObject s)
    {
        var cfg = s["cfg"]!;
        var admins = cfg["admins"].Items().Select(x => x.Str()).ToHashSet();
        var mgrs = cfg["mgrs"].Items().Select(x => x.Str()).ToHashSet();
        var map = await db.Employees.ToDictionaryAsync(e => e.Code);
        var emails = map.Values.Where(e => e.Email != null).ToDictionary(e => e.Email!.ToLowerInvariant(), e => e.Code);
        var src = new List<(JsonNode Node, Employee Emp)>();
        var i = 0;
        foreach (var n in s["emps"].Items())
        {
            i++;
            var id = n["id"].Text();
            if (id == null) { _r.Skip("employees: thiếu mã"); continue; }
            if (Skip(n, "employees")) continue;
            if (src.Any(x => x.Emp.Code == id)) { _r.Skip("employees: trùng mã"); continue; }
            // Same person already in the database under another code (matched by email): update that row.
            if (!map.ContainsKey(id) && n["email"].Text()?.ToLowerInvariant() is { } em0 && emails.TryGetValue(em0, out var oldCode)
                && map.TryGetValue(oldCode, out var same) && src.All(x => x.Emp != same))
            {
                map.Remove(oldCode);
                same.Code = id;
                map[id] = same;
                emails[em0] = id;
            }
            var x = Upsert("users", map, id, () => new Employee { Code = id, CreatedAt = DateTimeOffset.UtcNow });
            x.Name = n["name"].Text() ?? id;
            var email = n["email"].Text()?.ToLowerInvariant();
            if (email != null && emails.TryGetValue(email, out var other) && other != id)
            {
                _r.Warnings.Add($"Email {email} của {id} đã thuộc về {other}: bỏ email của {id}.");
                email = null;
            }
            email ??= x.Email?.ToLowerInvariant(); // no email in the export: keep the one set in the web
            if (x.Email != null && x.Email.ToLowerInvariant() != email) emails.Remove(x.Email.ToLowerInvariant());
            if (email != null) emails[email] = id;
            x.Email = email;
            x.Phone = n["phone"].Text();
            x.Dob = n["dob"].Date();
            x.Dept = n["dept"].Text();
            x.JobTitle = n["role"].Text();
            x.IsAdmin = admins.Contains(id);
            x.IsGm = n["gm"].Truthy() || mgrs.Contains(id);
            x.IsPm = n["pm"].Truthy();
            x.DefaultWork = n["work"].Text();
            x.JoinDate = n["join"].Date();
            x.ContractType = n["ctype"].Text();
            x.ContractSigned = n["csign"].Date();
            x.ContractEnd = n["cend"].Date();
            x.Sort = i;
            x.ManagerId = null; // set below, once every employee exists
            src.Add((n, x));
        }
        await db.SaveChangesAsync();
        foreach (var (code, e) in map) _emps[code] = e.Id;

        foreach (var (n, x) in src)
        {
            var m = n["mgr"].Text();
            x.ManagerId = m != null && m != x.Code && _emps.TryGetValue(m, out var mid) ? mid : null;
            if (m != null && x.ManagerId == null) _r.Warnings.Add($"{x.Code}: quản lý {m} không có trong dữ liệu, bỏ trống.");
        }
        await db.SaveChangesAsync();

        // pauses, exits, history
        var pauses = await db.EmployeePauses.ToDictionaryAsync(p => p.Id);
        var hist = await db.EmployeeHistory.ToDictionaryAsync(p => p.Id);
        foreach (var (n, x) in src)
        {
            var j = 0;
            foreach (var p in n["pause"].Items())
            {
                j++;
                var from = p["from"].Date();
                if (from == null) { _r.Skip("employee_pauses: thiếu ngày bắt đầu"); continue; }
                var id = J.Gid("pause", x.Code, j, from.Value.ToString("yyyy-MM-dd"));
                var y = Upsert("employee_pauses", pauses, id, () => new EmployeePause { Id = id, EmployeeId = x.Id });
                y.Kind = p["type"].Text() ?? "K";
                y.FromDate = from.Value;
                y.ToDate = p["to"].Date();
                y.EndedOn = p["end"].Date();
                y.Reason = p["why"].Text();
                if (p["at"].Stamp() is { } at) y.CreatedAt = at;
                y.CreatedBy = By(p["by"]);
            }
            if (n["left"] is JsonObject left && left["date"].Date() is { } last)
            {
                x.LeftOn = last;
                x.LeftKind = left["type"].Text() ?? "K";
                x.LeftReason = left["why"].Text();
                x.Status = last < Today ? UserStatus.Locked : UserStatus.Active;
            }
            // No departure in the export: keep a departure recorded in the web (nothing is undone by an import).
            j = 0;
            foreach (var h in n["hist"].Items())
            {
                j++;
                var id = J.Gid("emphist", x.Code, j, h["at"].Str());
                var y = Upsert("employee_history", hist, id, () => new EmployeeHistory { Id = id, EmployeeId = x.Id });
                y.At = h["at"].Stamp() ?? DateTimeOffset.UtcNow;
                y.ByEmp = By(h["by"]);
                y.Action = h["act"].Text() switch { "leave" => "exit", "rehire" => "return", null => "edit", var a => a };
                y.Changes = JsonSerializer.Serialize(
                    h["ch"].Items().OfType<JsonArray>().Select(c =>
                    {
                        var f = c.Count > 0 ? c[0].Str() ?? "" : "";
                        return new[] { FieldLabels.GetValueOrDefault(f, f), c.Count > 1 ? c[1].Str() ?? "" : "", c.Count > 2 ? c[2].Str() ?? "" : "" };
                    }).ToList(), J.Out);
                y.Reason = h["why"].Text();
            }
        }
        await db.SaveChangesAsync();
    }

    // ---------- projects & tasks ----------

    private async Task ProjectsAsync(JsonObject s)
    {
        var map = await db.Projects.ToDictionaryAsync(p => p.Code);
        var pms = await db.Members.Where(m => m.RoleId == AppRoles.ProjectManager).ToDictionaryAsync(p => (p.ProjectId, p.UserId));
        var src = new List<(JsonNode, Project)>();
        foreach (var n in s["projects"].Items())
        {
            var id = n["id"].Text();
            if (id == null) { _r.Skip("projects: thiếu mã"); continue; }
            if (Skip(n, "projects")) continue;
            var x = Upsert("projects", map, id, () => new Project { Code = id, CreatedAt = DateTimeOffset.UtcNow });
            x.Name = n["name"].Text() ?? id;
            x.Client = n["client"].Text();
            x.Budget = n["budget"].Dec();
            x.Status = n["status"].Text() is "active" or "hold" or "done" ? n["status"].Text()! : "active";
            src.Add((n, x));
        }
        await db.SaveChangesAsync();
        foreach (var (code, p) in map) _projects[code] = p.Id;
        foreach (var (n, x) in src)
        {
            int? first = null;
            foreach (var e in n["pm"].Items().Select(v => v.Text()).Distinct())
            {
                if (e == null || !_emps.TryGetValue(e, out var uid)) { _r.Skip("members: nhân viên không tồn tại"); continue; }
                Upsert("members", pms, (x.Id, uid), () => new Member { ProjectId = x.Id, UserId = uid, RoleId = AppRoles.ProjectManager, CreatedAt = DateTimeOffset.UtcNow });
                first ??= uid;
            }
            x.ManagerId = first; // projects.manager_id = first PM
        }
        await db.SaveChangesAsync();
    }

    private async Task TasksAsync(JsonObject s)
    {
        var map = await db.Tasks.ToDictionaryAsync(t => t.Id);
        var who = await db.TaskAssignees.ToDictionaryAsync(t => (t.TaskId, t.EmployeeId));
        var src = new List<(JsonNode, TaskItem)>();
        foreach (var n in s["tasks"].Items())
        {
            var id = n["id"].Text();
            if (id == null) { _r.Skip("tasks: thiếu mã"); continue; }
            if (Skip(n, "tasks")) continue;
            var x = Upsert("tasks", map, id, () => new TaskItem { Id = id });
            x.ProjectId = ProjectRef(n["p"].Text());
            x.Title = n["title"].Text() ?? id;
            x.Stage = Math.Clamp(n["stage"].Int() ?? 0, 0, 3);
            x.Due = n["due"].Date();
            x.EstHours = n["est"].Dec() is > 0 and var est ? est : null;
            x.Category = n["cat"].Text();
            x.Priority = n["pri"].Int();
            x.Tags = n["tags"].Items().Select(v => v.Text()).OfType<string>().ToList();
            x.Description = n["desc"].Text();
            x.Checklist = n["cl"] is JsonArray cl ? J.Json(cl) : "[]";
            x.StageLog = n["log"] is JsonArray lg ? J.Json(lg) : "[]";
            x.CreatedOn = n["created"].Date();
            x.DoneAt = n["doneAt"].Date();
            _taskProject[id] = x.ProjectId;
            src.Add((n, x));
        }
        await db.SaveChangesAsync();
        foreach (var (n, x) in src)
            foreach (var e in n["who"].Items().Select(v => v.Text()).Distinct())
            {
                if (e == null || !_emps.TryGetValue(e, out var uid)) { _r.Skip("task_assignees: nhân viên không tồn tại"); continue; }
                Upsert("task_assignees", who, (x.Id, uid), () => new TaskAssignee { TaskId = x.Id, EmployeeId = uid });
            }
        await db.SaveChangesAsync();
    }

    // ---------- leave, attendance, OT ----------

    private async Task LeavesAsync(JsonObject s)
    {
        var map = await db.LeaveRequests.ToDictionaryAsync(l => l.Id);
        foreach (var n in s["leaves"].Items())
        {
            var lid = n["id"].Text();
            if (lid == null) { _r.Skip("leave_requests: thiếu mã"); continue; }
            if (!_withTest && n.IsTest()) { _testLeaves.Add(lid); Skip(n, "leave_requests"); continue; }
            if (EmpRef(n["emp"]) is not { } emp) { _r.Skip("leave_requests: nhân viên không tồn tại"); continue; }
            DateTime? from = n["from"].Date(), to = n["to"].Date();
            var type = n["type"].Text();
            if (from == null || to == null || type == null) { _r.Skip("leave_requests: thiếu ngày hoặc loại"); continue; }
            var id = J.Gid("leave", lid);
            var x = Upsert("leave_requests", map, id, () => new LeaveRequest { Id = id });
            var st = n["st"].Text();
            x.EmployeeId = emp;
            x.TypeCode = type;
            x.FromDate = from.Value;
            x.ToDate = to.Value;
            x.Part = n["part"].Text() is "am" or "pm" ? n["part"].Text()! : "full";
            x.Days = n["days"].Dec() ?? 0;
            x.Reason = n["reason"].Text();
            x.Status = st switch { "ok" => "ok", "no" => "no", "rv" or "revoked" => "revoked", _ => "wait" };
            x.ApproverId = EmpRef(n["ap"]);
            x.CreatedBy = By(n["cb"]);
            x.CreatedAt = n["at"].Stamp() ?? new DateTimeOffset(from.Value, J.Vn);
            var revoked = x.Status == "revoked";
            x.DecidedBy = x.Status == "wait" ? null : By(revoked ? n["rvBy"] : n["by"]);
            x.DecidedAs = x.Status == "wait" ? null : n["as"].Text();
            x.DecidedAt = x.Status == "wait" ? null : (revoked ? n["rvAt"] : n["dAt"]).Stamp();
            x.DecidedReason = n["note"].Text();
            _leaves.Add(id);
        }
        await db.SaveChangesAsync();
    }

    private async Task AttendanceAsync(JsonObject s)
    {
        var att = await db.Attendance.ToDictionaryAsync(a => (a.EmployeeId, a.WorkDate));
        var ots = await db.OtRequests.ToDictionaryAsync(a => (a.EmployeeId, a.WorkDate));
        var adjs = await db.AttendanceAdjustments.ToDictionaryAsync(a => a.Id);
        var allocs = await db.TimeAllocations.ToDictionaryAsync(a => a.Id);
        foreach (var (k, r0) in s["recs"].Props())
        {
            if (!SplitKey(k, out var code, out var ds) || ds.Length != 10 || J.Date(ds) is not { } day)
            { _r.Skip("attendance: khoá không hợp lệ"); continue; }
            if (!_emps.TryGetValue(code, out var emp)) { _r.Skip("attendance: nhân viên không tồn tại"); continue; }
            if (Skip(r0, "attendance")) continue;
            var r = r0.DeepClone().AsObject();
            // Reference lApply(l,false) for a test leave that is not imported: drop the leave part of the day.
            if (r["leave"].Text() is { } lv && _testLeaves.Contains(lv))
            {
                foreach (var f in new[] { "st", "lv", "half", "leave" }) r.Remove(f);
                if (r.Count == 0) { _r.Skip("attendance: ngày nghỉ của đơn thử"); continue; }
            }
            var x = Upsert("attendance", att, (emp, day), () => new Attendance { EmployeeId = emp, WorkDate = day });
            var st = r["st"].Text();
            x.Status = st;
            x.LeavePart = st == null ? null
                : r["lv"].Dec() == 0.5m ? (r["half"].Text() is "am" or "pm" ? r["half"].Text() : "half")
                : "full";
            x.LeaveId = r["leave"].Text() is { } lid && _leaves.Contains(J.Gid("leave", lid)) ? J.Gid("leave", lid) : null;
            x.CheckIn = r["in"].Time();
            x.CheckOut = r["out"].Time();
            x.Note = r["note"].Text();
            x.StaffEdit = r["rse"] is JsonObject rse ? J.Json(rse) : null;
            var adjList = r["adj"].Items().ToList();
            if (adjList.Count > 0 && adjList[^1]["at"].Stamp() is { } lastAt)
            {
                x.UpdatedAt = lastAt;
                x.UpdatedBy = By(adjList[^1]["by"]);
            }

            var i = 0;
            foreach (var a in adjList)
            {
                i++;
                var id = J.Gid("adj", k, i, a["at"].Str());
                var y = Upsert("attendance_adjustments", adjs, id, () => new AttendanceAdjustment { Id = id, EmployeeId = emp, WorkDate = day });
                var why = a["why"].Str() ?? "";
                y.Kind = why.StartsWith("Chấm công hộ", StringComparison.Ordinal) ? "proxy" : "edit";
                y.FromText = a["from"].Str();
                y.ToText = a["to"].Str();
                y.Reason = why;
                y.ByEmp = By(a["by"]);
                y.At = a["at"].Stamp() ?? new DateTimeOffset(day, J.Vn);
            }
            i = 0;
            foreach (var a in r["alloc"].Items())
            {
                i++;
                var id = J.Gid("alloc", k, i);
                var y = Upsert("time_allocations", allocs, id, () => new TimeAllocation { Id = id, EmployeeId = emp, WorkDate = day });
                y.ProjectId = a["p"].Text() is { } p ? ProjectRef(p) : a["t"].Text() is { } t ? _taskProject.GetValueOrDefault(t) : null;
                y.Category = a["c"].Text();
                y.Hours = Math.Max(0, a["h"].Dec() ?? 0);
            }

            if (r["otReq"] is JsonObject q)
            {
                TimeSpan? f = q["f"].Time(), t = q["t"].Time();
                if (f == null || t == null) { _r.Skip("ot_requests: thiếu giờ từ/đến"); continue; }
                var y = Upsert("ot_requests", ots, (emp, day), () => new OtRequest { EmployeeId = emp, WorkDate = day });
                var o = r["ot"] as JsonObject;
                y.FromTime = f.Value;
                y.ToTime = t.Value;
                y.ProjectId = ProjectRef(q["p"].Text());
                y.ApproverId = EmpRef(q["ap"]);
                y.Reason = q["why"].Text();
                y.RequestedAt = q["at"].Stamp() ?? new DateTimeOffset(day, J.Vn);
                y.RemindedAt = r["otRem"].Stamp();
                y.Status = o?["s"].Text() is "ok" or "no" ? o["s"].Text()! : "wait";
                y.PayMode = y.Status == "ok" && o?["m"].Text() == "bank" ? "bank" : "pay";
                // The owner ("owner") is decided_by = null with decided_at set.
                y.DecidedBy = o == null ? null : By(o["by"]);
                y.DecidedAs = o?["as"].Text();
                y.DecidedAt = o?["at"].Stamp();
            }
        }
        await db.SaveChangesAsync();
    }

    // ---------- feeds ----------

    private async Task FeedsAsync(JsonObject s)
    {
        var feed = await db.GroupFeed.ToDictionaryAsync(x => x.Id);
        foreach (var n in s["feed"].Items())
        {
            if (Skip(n, "group_feed")) continue;
            var id = J.Gid("feed", n["id"].Str() ?? J.Json(n));
            var x = Upsert("group_feed", feed, id, () => new GroupFeed { Id = id });
            x.At = n["at"].Stamp() ?? DateTimeOffset.UtcNow;
            x.ByEmp = By(n["by"]);
            x.Kind = n["kind"].Text() ?? "";
            x.Ref = n["ref"].Text();
            x.Text = n["text"].Str() ?? "";
        }
        var notes = await db.Notifications.ToDictionaryAsync(x => x.Id);
        foreach (var n in s["notes"].Items())
        {
            if (Skip(n, "notifications")) continue;
            var id = J.Gid("note", n["id"].Str() ?? J.Json(n));
            var x = Upsert("notifications", notes, id, () => new Notification { Id = id });
            x.ToEmp = EmpRef(n["to"]); // "admin" / unknown → null = to Admin
            x.At = n["at"].Stamp() ?? DateTimeOffset.UtcNow;
            x.ByEmp = By(n["by"]);
            x.Kind = n["kind"].Text() ?? "";
            x.Ref = n["ref"].Text();
            x.Text = n["text"].Str() ?? "";
            x.ReadAt = n["read"].Truthy() ? x.ReadAt ?? x.At : null;
        }
        var otf = await db.OtFeed.ToDictionaryAsync(x => x.Id);
        foreach (var n in s["otfeed"].Items())
        {
            if (Skip(n, "ot_feed")) continue;
            var id = J.Gid("otfeed", n["id"].Str() ?? J.Json(n));
            var at = n["at"].Stamp() ?? DateTimeOffset.UtcNow;
            var ym = n["ym"].Text() is { Length: 7 } y ? y : at.ToString("yyyy-MM");
            var x = Upsert("ot_feed", otf, id, () => new OtFeed { Id = id });
            x.Ym = ym;
            x.At = at;
            x.ByEmp = By(n["by"]);
            x.Kind = n["kind"].Text() ?? "";
            x.Ref = n["ref"].Text();
            x.Text = n["text"].Str() ?? "";
        }
        await db.SaveChangesAsync();
    }

    // ---------- month submission / close / reopen ----------

    private static bool IsYm(string? ym) => ym is { Length: 7 } && J.Date(ym + "-01") != null;

    private async Task MonthsAsync(JsonObject s)
    {
        var subs = await db.MonthSubmissions.ToDictionaryAsync(x => (x.EmployeeId, x.Ym));
        foreach (var (k, n) in s["subs"].Props())
        {
            if (!SplitKey(k, out var code, out var ym) || !IsYm(ym)) { _r.Skip("month_submissions: khoá không hợp lệ"); continue; }
            if (!_emps.TryGetValue(code, out var emp)) { _r.Skip("month_submissions: nhân viên không tồn tại"); continue; }
            if (Skip(n, "month_submissions")) continue;
            var x = Upsert("month_submissions", subs, (emp, ym), () => new MonthSubmission { EmployeeId = emp, Ym = ym });
            x.SubmittedAt = n["at"].Stamp() ?? DateTimeOffset.UtcNow;
            x.Auto = false;
        }

        var closes = await db.MonthCloses.ToDictionaryAsync(x => x.Ym);
        var rows = await db.MonthCloseRows.ToDictionaryAsync(x => (x.Ym, x.EmployeeId));
        var hist = await db.MonthCloseHistory.ToDictionaryAsync(x => x.Id);
        foreach (var (ym, c) in s["close"].Props())
        {
            if (!IsYm(ym)) { _r.Skip("month_closes: tháng không hợp lệ"); continue; }
            var x = Upsert("month_closes", closes, ym, () => new MonthClose { Ym = ym });
            x.ClosedAt = c["at"].Stamp() ?? DateTimeOffset.UtcNow;
            x.ClosedBy = By(c["by"]);
            foreach (var (code, row) in c["rows"].Props())
            {
                if (!_emps.TryGetValue(code, out var emp)) { _r.Skip("month_close_rows: nhân viên không tồn tại"); continue; }
                var y = Upsert("month_close_rows", rows, (ym, emp), () => new MonthCloseRow { Ym = ym, EmployeeId = emp });
                var snap = row.DeepClone().AsObject();
                snap.Remove("se");
                y.Snapshot = J.Json(snap);
                y.StaffEdits = row["se"] is JsonObject se ? J.Json(se) : "{}";
            }
            var i = 0;
            foreach (var h in c["hist"].Items())
            {
                i++;
                var id = J.Gid("closehist", ym, i, h["at"].Str());
                var y = Upsert("month_close_history", hist, id, () => new MonthCloseHistory { Id = id, Ym = ym });
                y.EmployeeId = EmpRef(h["emp"]);
                y.At = h["at"].Stamp() ?? x.ClosedAt;
                y.ByEmp = By(h["by"]);
                y.Action = h["act"].Text() ?? "adjust";
                y.Changes = h["ch"] is JsonArray ch ? J.Json(ch) : null;
                y.Reason = string.Join(" · ", new[] { h["why"].Text(), h["ref"].Text() is { } rf ? "Căn cứ: " + rf : null }.OfType<string>());
                if (y.Reason == "") y.Reason = null;
            }
        }
        // Submission log (sent / resent / reopen / roclose / request) goes into the same per-month history.
        var j = 0;
        foreach (var n in s["subLog"].Items())
        {
            j++;
            var k = n["k"].Text();
            if (!SplitKey(k, out var code, out var ym) || !IsYm(ym)) { _r.Skip("month_close_history: subLog không hợp lệ"); continue; }
            var emp = _emps.TryGetValue(code, out var eid) ? eid : (int?)null;
            var id = J.Gid("sublog", j, k, n["at"].Str(), n["act"].Str());
            var y = Upsert("month_close_history", hist, id, () => new MonthCloseHistory { Id = id, Ym = ym });
            y.EmployeeId = emp;
            y.At = n["at"].Stamp() ?? DateTimeOffset.UtcNow;
            y.ByEmp = By(n["by"]);
            y.Action = n["act"].Text() ?? "sent";
            var extra = new JsonObject();
            if (n["until"].Text() is { } until) extra["until"] = until;
            if (n["prev"].Text() is { } prev) extra["prev"] = prev;
            y.Changes = extra.Count > 0 ? J.Json(extra) : null;
            y.Reason = n["why"].Text();
        }

        var reopens = await db.MonthReopens.ToDictionaryAsync(x => (x.EmployeeId, x.Ym));
        foreach (var (k, n) in s["reopen"].Props())
        {
            if (!SplitKey(k, out var code, out var ym) || !IsYm(ym)) { _r.Skip("month_reopens: khoá không hợp lệ"); continue; }
            if (!_emps.TryGetValue(code, out var emp)) { _r.Skip("month_reopens: nhân viên không tồn tại"); continue; }
            if (n["until"].Date() is not { } until) { _r.Skip("month_reopens: thiếu hạn"); continue; }
            var x = Upsert("month_reopens", reopens, (emp, ym), () => new MonthReopen { EmployeeId = emp, Ym = ym });
            x.UntilDate = until;
            x.Reason = n["why"].Text();
            x.At = n["at"].Stamp() ?? DateTimeOffset.UtcNow;
            x.ByEmp = By(n["by"]);
        }
        await db.SaveChangesAsync();
    }
}
