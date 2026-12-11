using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>One line of the Dự án list (reference renderProj).</summary>
public sealed class ProjectRow
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Client { get; init; }
    public string Status { get; init; } = "active";
    public decimal Budget { get; init; }
    /// <summary>false for the "Việc nội bộ, không thuộc dự án" line.</summary>
    public bool Real { get; init; }
    public IReadOnlyList<string> Managers { get; init; } = [];
    public decimal MonthHours { get; init; }
    /// <summary>All hours ever allocated to the project.</summary>
    public decimal Used { get; init; }
    /// <summary>Visible people → category → hours in the month.</summary>
    public IReadOnlyList<(string EmpId, IReadOnlyDictionary<string, decimal> Cats)> People { get; init; } = [];
    public IReadOnlyList<string> Cats { get; init; } = [];
    public IReadOnlyDictionary<string, decimal> CatTotals { get; init; } = new Dictionary<string, decimal>();
    public int TaskCount { get; init; }
    public int TaskDone { get; init; }
    public int TaskOverdue { get; init; }
}

public sealed record Unallocated(string EmpId, DateTime Day, decimal Hours);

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
    public IReadOnlyDictionary<string, decimal> Total { get; init; } = new Dictionary<string, decimal>();
    public IReadOnlyDictionary<string, decimal> Month { get; init; } = new Dictionary<string, decimal>();
    /// <summary>project → ym → hours for the last 6 months.</summary>
    public IReadOnlyDictionary<string, Dictionary<string, decimal>> By { get; init; } = new Dictionary<string, Dictionary<string, decimal>>();
    public IReadOnlyList<string> Months { get; init; } = [];
    public bool Full { get; init; }
}

public sealed class AllocInput
{
    public string? ProjectId { get; set; }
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
        return await db.Projects.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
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

        var projects = await db.Projects.AsNoTracking().Include(p => p.Managers).OrderBy(p => p.Id).ToListAsync();
        var used = (await db.TimeAllocations.AsNoTracking().GroupBy(a => a.ProjectId)
                .Select(g => new { g.Key, H = g.Sum(x => x.Hours) }).ToListAsync())
            .ToDictionary(x => x.Key ?? "", x => x.H);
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
        void Add(string id, string name, string? client, string status, decimal budget, bool real, IReadOnlyList<string> pms)
        {
            var ms = mon.Where(a => (a.ProjectId ?? "") == id).ToList();
            var people = ms.GroupBy(a => a.EmployeeId)
                .Where(g => scope.Full || me != null && pms.Contains(me) || access.CanViewEmp(g.Key))
                .Select(g => (g.Key, (IReadOnlyDictionary<string, decimal>)g.GroupBy(a => a.Category ?? "").ToDictionary(c => c.Key, c => c.Sum(x => x.Hours))))
                .OrderBy(x => access.Emp(x.Key)?.Sort ?? int.MaxValue).ThenBy(x => x.Key).ToList();
            var catTot = ms.GroupBy(a => a.Category ?? "").ToDictionary(c => c.Key, c => c.Sum(x => x.Hours));
            var pt = tasks.Where(t => (t.ProjectId ?? "") == id && real).ToList();
            rows.Add(new ProjectRow
            {
                Id = id, Name = name, Client = client, Status = status, Budget = budget, Real = real, Managers = pms,
                MonthHours = ms.Sum(a => a.Hours), Used = used.TryGetValue(id, out var u) ? u : 0,
                People = people,
                Cats = cats.Where(catTot.ContainsKey).Concat(catTot.Keys.Where(c => !cats.Contains(c))).ToList(),
                CatTotals = catTot,
                TaskCount = pt.Count, TaskDone = pt.Count(t => t.Stage == 3),
                TaskOverdue = pt.Count(t => t.Due != null && t.Due < ctx.Today && t.Stage < 3),
            });
        }
        foreach (var p in projects.Where(p => scope.SeeProject(p.Id)))
            Add(p.Id, p.Name, p.Client, p.Status, p.Budget ?? 0, true, p.Managers.Select(m => m.EmployeeId).ToList());
        if (scope.Full && (mon.Any(a => a.ProjectId == null) || used.ContainsKey("")))
            Add("", "Việc nội bộ, không thuộc dự án", null, "active", 0, false, []);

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
        var projects = (await db.Projects.AsNoTracking().Include(p => p.Managers).OrderBy(p => p.Id).ToListAsync())
            .Where(p => scope.SeeProject(p.Id)).ToList();
        var agg = await db.TimeAllocations.AsNoTracking().Where(a => a.ProjectId != null)
            .GroupBy(a => new { a.ProjectId, a.WorkDate.Year, a.WorkDate.Month })
            .Select(g => new { g.Key.ProjectId, g.Key.Year, g.Key.Month, H = g.Sum(x => x.Hours) }).ToListAsync();
        var tot = new Dictionary<string, decimal>();
        var mon = new Dictionary<string, decimal>();
        var by = new Dictionary<string, Dictionary<string, decimal>>();
        var ym = Fmt.Ym(today);
        foreach (var x in agg)
        {
            var p = x.ProjectId!;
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

    public async Task<string> CreateAsync(string id, string name, string? client, decimal? budget)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        id = (id ?? "").Trim().ToUpperInvariant();
        if (id == "") throw new InvalidOperationException("Cần ghi mã dự án");
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Cần ghi tên dự án");
        if (await db.Projects.AnyAsync(p => p.Id == id)) throw new InvalidOperationException("Mã dự án đã có");
        db.Projects.Add(new Project
        {
            Id = id, Name = name.Trim(), Client = string.IsNullOrWhiteSpace(client) ? null : client.Trim(),
            Budget = Math.Max(0, budget ?? 0), Status = "active", CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        Publish();
        return "Đã thêm dự án " + id;
    }

    public async Task SetStatusAsync(string id, string status)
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

    public async Task SetBudgetAsync(string id, decimal? budget)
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
    public async Task<string> SetManagerAsync(string projectId, string empId, bool on)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.CanLead());
        var p = await db.Projects.Include(x => x.Managers).FirstOrDefaultAsync(x => x.Id == projectId)
                ?? throw new InvalidOperationException("Không tìm thấy dự án");
        if (access.Emp(empId) == null) throw new InvalidOperationException("Không tìm thấy nhân viên");
        var cur = p.Managers.FirstOrDefault(m => m.EmployeeId == empId);
        if (on && cur == null) p.Managers.Add(new ProjectManager { ProjectId = projectId, EmployeeId = empId });
        if (!on && cur != null) p.Managers.Remove(cur);
        await db.SaveChangesAsync();
        Publish();
        var names = p.Managers.Select(m => access.Emp(m.EmployeeId)?.Name).Where(n => n != null).ToList();
        return $"Người nắm chính {projectId}: {(names.Count > 0 ? string.Join(", ", names) : "chưa có")}";
    }

    /// <summary>Deletes a project. Hours already logged stay (as internal work); tasks keep no project.</summary>
    public async Task<string> DeleteAsync(string id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.OtRequests.Where(o => o.ProjectId == id).ExecuteUpdateAsync(s => s.SetProperty(o => o.ProjectId, (string?)null));
        var n = await db.Projects.Where(p => p.Id == id).ExecuteDeleteAsync();
        if (n == 0) throw new InvalidOperationException("Không tìm thấy dự án");
        await tx.CommitAsync();
        Publish();
        notifier.Publish(new ChangeEvent("tasks", null, null));
        return "Đã xoá dự án " + id;
    }

    /// <summary>Reference pcsv: CSV of the month's allocations (FULL only).</summary>
    public async Task<string> CsvAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.Full());
        var first = DateTime.Parse(ym + "-01");
        var last = first.AddMonths(1).AddDays(-1);
        var names = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name);
        var rows = await db.TimeAllocations.AsNoTracking().Where(a => a.WorkDate >= first && a.WorkDate <= last)
            .OrderBy(a => a.EmployeeId).ThenBy(a => a.WorkDate).ToListAsync();
        static string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
        var lines = new List<string> { string.Join(",", new[] { "Ngày", "Mã NV", "Họ tên", "Mã dự án", "Tên dự án", "Công việc", "Hạng mục", "Giờ" }.Select(Q)) };
        foreach (var a in rows.OrderBy(a => a.EmployeeId + "|" + a.WorkDate.ToString("yyyy-MM-dd"), StringComparer.Ordinal))
            lines.Add(string.Join(",", new object?[]
            {
                a.WorkDate.ToString("yyyy-MM-dd"), a.EmployeeId, access.Emp(a.EmployeeId)?.Name ?? a.EmployeeId, a.ProjectId ?? "",
                a.ProjectId != null ? (names.TryGetValue(a.ProjectId, out var n) ? n : "(đã xoá)") : "Nội bộ", "", a.Category,
                a.Hours.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','),
            }.Select(Q)));
        return string.Join("\n", lines);
    }

    // ===== Time allocations of one day (reference openEd allocation rows) =====

    public async Task<IReadOnlyList<TimeAllocation>> GetAllocationsAsync(string empId, DateTime day)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.CanViewEmp(empId));
        return await db.TimeAllocations.AsNoTracking().Where(a => a.EmployeeId == empId && a.WorkDate == day.Date)
            .OrderBy(a => a.Id).ToListAsync();
    }

    /// <summary>Hours of a day that must be allocated (rule "tổng phân bổ = giờ làm"); 0 without attendance.</summary>
    public async Task<decimal> WorkedHoursAsync(string empId, DateTime day)
    {
        await access.LoadAsync();
        access.Demand(access.CanViewEmp(empId));
        day = day.Date;
        var ctx = await att.RuleContextAsync();
        var rec = await db.Attendance.AsNoTracking().Include(a => a.Ot).FirstOrDefaultAsync(a => a.EmployeeId == empId && a.WorkDate == day);
        if (rec == null) return 0;
        var input = AttendanceService.ToInput(rec);
        return AllocationRules.Total(input.Status, input.LeaveFraction, input.HalfPart, input.In, input.Out, day, ctx);
    }

    /// <summary>Reference mine(): Admin or the employee edits the allocation (schema policy on time_allocations).</summary>
    public bool CanAllocate(string empId) => access.IsAdmin() || access.MeEmp() == empId;

    /// <summary>
    /// Replaces the allocation of a day. Rows with 0 hours are dropped; when rows remain their total must equal
    /// the worked hours of the stored record (rule "tổng phân bổ = giờ làm").
    /// </summary>
    public async Task SaveAllocationsAsync(string empId, DateTime day, IReadOnlyList<AllocInput> rows)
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
        var ids = list.Where(r => !string.IsNullOrEmpty(r.ProjectId)).Select(r => r.ProjectId!).Distinct().ToList();
        if (ids.Count > 0 && await db.Projects.CountAsync(p => ids.Contains(p.Id)) != ids.Count)
            throw new InvalidOperationException("Không tìm thấy dự án");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.TimeAllocations.Where(a => a.EmployeeId == empId && a.WorkDate == day).ExecuteDeleteAsync();
        foreach (var r in list)
            db.TimeAllocations.Add(new TimeAllocation
            {
                Id = Guid.NewGuid(), EmployeeId = empId, WorkDate = day,
                ProjectId = string.IsNullOrEmpty(r.ProjectId) ? null : r.ProjectId,
                Category = string.IsNullOrWhiteSpace(r.Category) ? null : r.Category, Hours = r.H,
            });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.Publish(new ChangeEvent("time_allocations", empId, day));
    }

    private void Publish() => notifier.Publish(new ChangeEvent("projects", null, null));
}
