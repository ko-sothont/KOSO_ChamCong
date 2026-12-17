using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>One line of the Dự án list (reference renderProj).</summary>
public sealed class ProjectRow
{
    public int Id { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Client { get; init; }
    public string Status { get; init; } = "active";
    public decimal Budget { get; init; }
    /// <summary>false for the "Việc nội bộ, không thuộc dự án" line.</summary>
    public bool Real { get; init; }
    public IReadOnlyList<int> Managers { get; init; } = [];
    public decimal MonthHours { get; init; }
    /// <summary>All hours ever allocated to the project.</summary>
    public decimal Used { get; init; }
    /// <summary>Visible people → category → hours in the month.</summary>
    public IReadOnlyList<(int EmpId, IReadOnlyDictionary<string, decimal> Cats)> People { get; init; } = [];
    public IReadOnlyList<string> Cats { get; init; } = [];
    public IReadOnlyDictionary<string, decimal> CatTotals { get; init; } = new Dictionary<string, decimal>();
    public int TaskCount { get; init; }
    public int TaskDone { get; init; }
    public int TaskOverdue { get; init; }
}

public sealed record Unallocated(int EmpId, DateTime Day, decimal Hours);

public sealed class ProjectPage
{
    public IReadOnlyList<ProjectRow> Rows { get; init; } = [];
    public IReadOnlyList<Unallocated> Unallocated { get; init; } = [];
    public IReadOnlyList<Employee> Employees { get; init; } = [];
}

/// <summary>Data of the project dashboard on tab Chấm công (reference renderPDash).</summary>
public sealed class ProjectDash
{
    public IReadOnlyList<Project> Projects { get; init; } = [];
    public IReadOnlyDictionary<int, decimal> Total { get; init; } = new Dictionary<int, decimal>();
    public IReadOnlyDictionary<int, decimal> Month { get; init; } = new Dictionary<int, decimal>();
    /// <summary>project → ym → hours for the last 6 months.</summary>
    public IReadOnlyDictionary<int, Dictionary<string, decimal>> By { get; init; } = new Dictionary<int, Dictionary<string, decimal>>();
    public IReadOnlyList<string> Months { get; init; } = [];
    public bool Full { get; init; }
}

public sealed class AllocInput
{
    public int? ProjectId { get; set; }
    public string? Category { get; set; }
    public decimal? Hours { get; set; }
}

/// <summary>Projects (tab Dự án), the project dashboard and time allocations of a day.</summary>
public sealed class ProjectService(AppDbContext db, AccessService access, AttendanceService att, ChangeNotifier notifier)
{
    public async Task<IReadOnlyList<string>> CategoriesAsync()
    {
        await access.LoadAsync();
        return (await db.CompanySettings.AsNoTracking().FirstAsync()).Categories;
    }

    /// <summary>All projects, for selects (reference popts / wopts).</summary>
    public async Task<IReadOnlyList<Project>> OptionsAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        return await db.Projects.AsNoTracking().OrderBy(p => p.Code).ToListAsync();
    }

    public async Task<ProjectPage> ListAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var scope = await access.ProjectScopeAsync();
        var me = access.MeEmp();
        var ctx = await att.RuleContextAsync();
        var first = DateTime.Parse(ym + "-01");
        var last = first.AddMonths(1).AddDays(-1);

        var projects = await db.Projects.AsNoTracking().Include(p => p.Members).OrderBy(p => p.Code).ToListAsync();
        var used = (await db.TimeAllocations.AsNoTracking().GroupBy(a => a.ProjectId)
                .Select(g => new { g.Key, H = g.Sum(x => x.Hours) }).ToListAsync())
            .ToDictionary(x => x.Key ?? 0, x => x.H);
        var mon = await db.TimeAllocations.AsNoTracking().Where(a => a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        var tasks = await db.Tasks.AsNoTracking().Select(t => new { t.ProjectId, t.Stage, t.Due }).ToListAsync();
        var cats = ctx.Settings.Categories;

        // Days of the month with unallocated worked hours (reference ua)
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => a.WorkDate >= first && a.WorkDate <= last && (a.Status == null || a.Status == "") && a.CheckOut != null).ToListAsync();
        var sums = mon.GroupBy(a => (a.EmployeeId, a.WorkDate)).ToDictionary(g => g.Key, g => g.Sum(x => x.Hours));
        var ua = recs.Where(r => access.Emp(r.EmployeeId) != null && access.CanViewEmp(r.EmployeeId))
            .Select(r => new Unallocated(r.EmployeeId, r.WorkDate,
                AllocationRules.WorkedHours(AttendanceService.ToInput(r), r.WorkDate, ctx) - (sums.TryGetValue((r.EmployeeId, r.WorkDate), out var s) ? s : 0)))
            .Where(x => x.Hours > 0.01m).OrderBy(x => x.Day).ThenBy(x => x.EmpId).ToList();

        var rows = new List<ProjectRow>();
        void Add(int id, string code, string name, string? client, string status, decimal budget, bool real, IReadOnlyList<int> pms)
        {
            var ms = mon.Where(a => (a.ProjectId ?? 0) == id).ToList();
            var people = ms.GroupBy(a => a.EmployeeId)
                .Where(g => scope.Full || me != null && pms.Contains(me.Value) || access.CanViewEmp(g.Key))
                .Select(g => (g.Key, (IReadOnlyDictionary<string, decimal>)g.GroupBy(a => a.Category ?? "").ToDictionary(c => c.Key, c => c.Sum(x => x.Hours))))
                .OrderBy(x => access.Emp(x.Key)?.Sort ?? int.MaxValue).ThenBy(x => x.Key).ToList();
            var catTot = ms.GroupBy(a => a.Category ?? "").ToDictionary(c => c.Key, c => c.Sum(x => x.Hours));
            var pt = tasks.Where(t => (t.ProjectId ?? 0) == id && real).ToList();
            rows.Add(new ProjectRow
            {
                Id = id, Code = code, Name = name, Client = client, Status = status, Budget = budget, Real = real, Managers = pms,
                MonthHours = ms.Sum(a => a.Hours), Used = used.TryGetValue(id, out var u) ? u : 0,
                People = people,
                Cats = cats.Where(catTot.ContainsKey).Concat(catTot.Keys.Where(c => !cats.Contains(c))).ToList(),
                CatTotals = catTot,
                TaskCount = pt.Count, TaskDone = pt.Count(t => t.Stage == 3),
                TaskOverdue = pt.Count(t => t.Due != null && t.Due < ctx.Today && t.Stage < 3),
            });
        }
        foreach (var p in projects.Where(p => scope.SeeProject(p.Id)))
            Add(p.Id, p.Code, p.Name, p.Client, p.Status, p.Budget ?? 0, true, PmIds(p));
        if (scope.Full && (mon.Any(a => a.ProjectId == null) || used.ContainsKey(0)))
            Add(0, "", "Việc nội bộ, không thuộc dự án", null, "active", 0, false, []);

        return new ProjectPage
        {
            Rows = rows, Unallocated = ua,
            Employees = access.Employees.Values.OrderBy(e => e.Sort).ThenBy(e => e.Id).ToList(),
        };
    }

    /// <summary>Reference renderPDash data: visible projects, hours total / this month / last 6 months.</summary>
    public async Task<ProjectDash> DashboardAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var scope = await access.ProjectScopeAsync();
        var today = access.Clock.Today;
        var months = Enumerable.Range(0, 6).Select(i => Fmt.Ym(new DateTime(today.Year, today.Month, 1).AddMonths(i - 5))).ToList();
        var projects = (await db.Projects.AsNoTracking().Include(p => p.Members).OrderBy(p => p.Code).ToListAsync())
            .Where(p => scope.SeeProject(p.Id)).ToList();
        var agg = await db.TimeAllocations.AsNoTracking().Where(a => a.ProjectId != null)
            .GroupBy(a => new { a.ProjectId, a.WorkDate.Year, a.WorkDate.Month })
            .Select(g => new { g.Key.ProjectId, g.Key.Year, g.Key.Month, H = g.Sum(x => x.Hours) }).ToListAsync();
        var tot = new Dictionary<int, decimal>();
        var mon = new Dictionary<int, decimal>();
        var by = new Dictionary<int, Dictionary<string, decimal>>();
        var ym = Fmt.Ym(today);
        foreach (var x in agg)
        {
            var p = x.ProjectId!.Value;
            var m = $"{x.Year:0000}-{x.Month:00}";
            tot[p] = (tot.TryGetValue(p, out var t) ? t : 0) + x.H;
            if (m == ym) mon[p] = (mon.TryGetValue(p, out var v) ? v : 0) + x.H;
            if (months.Contains(m))
            {
                if (!by.TryGetValue(p, out var d)) by[p] = d = new();
                d[m] = (d.TryGetValue(m, out var w) ? w : 0) + x.H;
            }
        }
        return new ProjectDash { Projects = projects, Total = tot, Month = mon, By = by, Months = months, Full = scope.Full };
    }

    public async Task<string> CreateAsync(string code, string name, string? client, decimal? budget)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code == "") throw new InvalidOperationException("Cần ghi mã dự án");
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Cần ghi tên dự án");
        if (await db.Projects.AnyAsync(p => p.Code == code)) throw new InvalidOperationException("Mã dự án đã có");
        db.Projects.Add(new Project
        {
            Code = code, Name = name.Trim(), Client = string.IsNullOrWhiteSpace(client) ? null : client.Trim(),
            Budget = Math.Max(0, budget ?? 0), Status = "active", CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        Publish();
        return "Đã thêm dự án " + code;
    }

    public async Task SetStatusAsync(int id, string status)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        if (!TaskRules.ProjectStatus.ContainsKey(status)) throw new InvalidOperationException("Trạng thái không hợp lệ");
        var p = await db.Projects.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy dự án");
        p.Status = status;
        await db.SaveChangesAsync();
        Publish();
    }

    public async Task SetBudgetAsync(int id, decimal? budget)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        var p = await db.Projects.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy dự án");
        p.Budget = Math.Max(0, budget ?? 0);
        await db.SaveChangesAsync();
        Publish();
    }

    /// <summary>Adds or removes a "người nắm chính" (Admin or senior). Returns the toast text.</summary>
    public async Task<string> SetManagerAsync(int projectId, int empId, bool on)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.CanLead());
        var p = await db.Projects.Include(x => x.Members).FirstOrDefaultAsync(x => x.Id == projectId)
                ?? throw new InvalidOperationException("Không tìm thấy dự án");
        if (access.Emp(empId) == null) throw new InvalidOperationException("Không tìm thấy nhân viên");
        var cur = p.Members.FirstOrDefault(m => m.RoleId == AppRoles.ProjectManager && m.UserId == empId);
        if (on && cur == null) p.Members.Add(new Member { ProjectId = projectId, UserId = empId, RoleId = AppRoles.ProjectManager, CreatedAt = DateTimeOffset.UtcNow });
        if (!on && cur != null) p.Members.Remove(cur);
        await db.SaveChangesAsync();
        p.ManagerId = PmIds(p).Cast<int?>().FirstOrDefault();
        p.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        Publish();
        var names = PmIds(p).Select(m => access.Emp(m)?.Name).Where(n => n != null).ToList();
        return $"Người nắm chính {p.Code}: {(names.Count > 0 ? string.Join(", ", names) : "chưa có")}";
    }

    /// <summary>Deletes a project. Hours already logged stay (as internal work); tasks keep no project.</summary>
    public async Task<string> DeleteAsync(int id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.OtRequests.Where(o => o.ProjectId == id).ExecuteUpdateAsync(s => s.SetProperty(o => o.ProjectId, (int?)null));
        var code = await db.Projects.Where(p => p.Id == id).Select(p => p.Code).FirstOrDefaultAsync()
                   ?? throw new InvalidOperationException("Không tìm thấy dự án");
        await db.Projects.Where(p => p.ParentId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.ParentId, (int?)null));
        // Entity splitting: ExecuteDelete is not supported; members, project_profiles cascade, tasks/allocations set null.
        db.Projects.Remove(await db.Projects.SingleAsync(p => p.Id == id));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Publish();
        notifier.Publish(new ChangeEvent("tasks", null, null));
        return "Đã xoá dự án " + code;
    }

    /// <summary>Reference pcsv: CSV of the month's allocations (FULL only).</summary>
    public async Task<string> CsvAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.Full());
        var first = DateTime.Parse(ym + "-01");
        var last = first.AddMonths(1).AddDays(-1);
        var projs = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id);
        var rows = await db.TimeAllocations.AsNoTracking().Where(a => a.WorkDate >= first && a.WorkDate <= last)
            .OrderBy(a => a.EmployeeId).ThenBy(a => a.WorkDate).ToListAsync();
        static string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
        var lines = new List<string> { string.Join(",", new[] { "Ngày", "Mã NV", "Họ tên", "Mã dự án", "Tên dự án", "Công việc", "Hạng mục", "Giờ" }.Select(Q)) };
        foreach (var a in rows.OrderBy(a => access.CodeOf(a.EmployeeId) + "|" + a.WorkDate.ToString("yyyy-MM-dd"), StringComparer.Ordinal))
            lines.Add(string.Join(",", new object?[]
            {
                a.WorkDate.ToString("yyyy-MM-dd"), access.CodeOf(a.EmployeeId), access.Emp(a.EmployeeId)?.Name ?? "",
                a.ProjectId is { } pj && projs.TryGetValue(pj, out var pr) ? pr.Code : "",
                a.ProjectId != null ? (projs.TryGetValue(a.ProjectId.Value, out var n) ? n.Name : "(đã xoá)") : "Nội bộ", "", a.Category,
                a.Hours.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','),
            }.Select(Q)));
        return string.Join("\n", lines);
    }

    // ===== Time allocations of one day (reference openEd allocation rows) =====

    public async Task<IReadOnlyList<TimeAllocation>> GetAllocationsAsync(int empId, DateTime day)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.CanViewEmp(empId));
        return await db.TimeAllocations.AsNoTracking().Where(a => a.EmployeeId == empId && a.WorkDate == day.Date)
            .OrderBy(a => a.Id).ToListAsync();
    }

    /// <summary>Reference mine(): Admin or the employee edits the allocation (schema policy on time_allocations).</summary>
    public bool CanAllocate(int empId) => access.IsAdmin() || !access.MeLeft() && access.MeEmp() == empId;

    /// <summary>
    /// Replaces the allocation of a day. Rows with 0 hours are dropped; when rows remain their total must equal
    /// the worked hours of the stored record (rule "tổng phân bổ = giờ làm").
    /// </summary>
    public async Task SaveAllocationsAsync(int empId, DateTime day, IReadOnlyList<AllocInput> rows)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(CanAllocate(empId), "Chỉ Admin hoặc chính nhân viên đó mới phân bổ giờ được");
        day = day.Date;
        if (!access.IsAdmin() && await access.MonthLockedAsync(empId, day))
            throw new InvalidOperationException("Tháng đã khoá, không sửa được. Liên hệ Admin để mở lại.");
        var ctx = await att.RuleContextAsync();
        var rec = await db.Attendance.AsNoTracking().Include(a => a.Ot).FirstOrDefaultAsync(a => a.EmployeeId == empId && a.WorkDate == day);
        var list = rows.Select(r => new { r.ProjectId, r.Category, H = AllocationRules.Q4(r.Hours ?? 0) }).Where(r => r.H > 0).ToList();
        if (list.Any(r => r.H > 24)) throw new InvalidOperationException("Số giờ không hợp lệ");
        var input = rec == null ? null : AttendanceService.ToInput(rec);
        var total = input == null ? 0 : AllocationRules.Total(input.Status, input.LeaveFraction, input.HalfPart, input.In, input.Out, day, ctx);
        if (list.Count > 0 && rec == null) throw new InvalidOperationException("Ngày này chưa có giờ làm để phân bổ");
        if (list.Count > 0 && !AllocationRules.Matches(list.Select(r => r.H), total))
            throw new InvalidOperationException($"Tổng phân bổ phải bằng giờ làm: đã phân bổ {Fmt.Num(list.Sum(r => r.H))} / {Fmt.Num(total)} giờ");
        var ids = list.Where(r => r.ProjectId != null).Select(r => r.ProjectId!.Value).Distinct().ToList();
        if (ids.Count > 0 && await db.Projects.CountAsync(p => ids.Contains(p.Id)) != ids.Count)
            throw new InvalidOperationException("Không tìm thấy dự án");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.TimeAllocations.Where(a => a.EmployeeId == empId && a.WorkDate == day).ExecuteDeleteAsync();
        foreach (var r in list)
            db.TimeAllocations.Add(new TimeAllocation
            {
                Id = Guid.NewGuid(), EmployeeId = empId, WorkDate = day,
                ProjectId = r.ProjectId,
                Category = string.IsNullOrWhiteSpace(r.Category) ? null : r.Category, Hours = r.H,
            });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.Publish(new ChangeEvent("time_allocations", empId, day));
    }

    /// <summary>PMs of a project: members with role "Quản lý dự án", in insertion order.</summary>
    public static IReadOnlyList<int> PmIds(Project p) =>
        p.Members.Where(m => m.RoleId == AppRoles.ProjectManager).OrderBy(m => m.Id).Select(m => m.UserId).ToList();

    private void Publish() => notifier.Publish(new ChangeEvent("projects", null, null));
}
