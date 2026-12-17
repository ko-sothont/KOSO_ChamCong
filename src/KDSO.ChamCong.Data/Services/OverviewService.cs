using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>One line of the to-do list (reference todoHTML): bold text, rest, link.</summary>
public sealed record TodoItem(string Bold, string Rest, string LinkText, string Href);

/// <summary>Reference subInfo.</summary>
public sealed record SubInfo(string State, DateTime Deadline, DateTime From, int Left);

public sealed record WeekDay(DateTime Day, DayResult? Calc, bool Missing, bool HasShift);

public sealed record MyProject(Project Project, decimal MineMonth, decimal MineTotal, decimal Total, IReadOnlyList<string> PmNames, bool IAmPm);

public sealed record RecentItem(string Text, string Chip, string ChipClass, DateTimeOffset At);

/// <summary>Today's company / team counters (reference renderTop #kpi).</summary>
public sealed record TeamKpi(int In, int Late, int NotYet, int Off);

public sealed class Overview
{
    public Employee Me { get; init; } = null!;
    public DateTime Today { get; init; }
    public string Ym { get; init; } = "";
    public RuleContext Ctx { get; init; } = null!;
    public MonthSummary Month { get; init; } = null!;
    public decimal StdDays { get; init; }
    public decimal LeaveLeft { get; init; }
    public decimal OtWaitHours { get; init; }
    public int OtWaitCount { get; init; }
    public Attendance? TodayRec { get; init; }
    public DayResult? TodayCalc { get; init; }
    public ShiftInfo? TodayShift { get; init; }
    public IReadOnlyList<TodoItem> Todo { get; init; } = [];
    public IReadOnlyList<WeekDay> Week { get; init; } = [];
    public SubInfo Sub { get; init; } = null!;
    public IReadOnlyList<TaskItem> OpenTasks { get; init; } = [];
    /// <summary>projects.id → code (DA001), for display.</summary>
    public IReadOnlyDictionary<int, string> ProjectCodes { get; init; } = new Dictionary<int, string>();
    public int TasksOverdue { get; init; }
    public int TasksSoon { get; init; }
    public IReadOnlyList<MyProject> Projects { get; init; } = [];
    public IReadOnlyList<RecentItem> Recent { get; init; } = [];
    /// <summary>Null for staff: company KPIs are only for Admin / general managers, team KPIs for managers.</summary>
    public TeamKpi? Kpi { get; init; }
    public bool KpiIsCompany { get; init; }
}

/// <summary>Tab Tổng quan (reference renderOv + todoHTML). Personal data of the signed-in employee.</summary>
public sealed class OverviewService(AppDbContext db, AccessService access, AttendanceService att, LeaveService leaves, OtService ots)
{
    public static readonly string[] Stages = ["Cần làm", "Đang làm", "Chờ kiểm tra", "Hoàn thành"];
    public static readonly Dictionary<string, string> ProjectStates = new() { ["active"] = "Đang thực hiện", ["hold"] = "Tạm dừng", ["done"] = "Hoàn thành" };
    public static readonly Dictionary<string, string> SubStates = new()
    {
        ["reopen"] = "Đang mở cho sửa", ["sent"] = "Đã gửi", ["auto"] = "Hệ thống tự gửi", ["open"] = "Chưa gửi", ["early"] = "Chưa đến kỳ gửi",
    };

    private static decimal Q4(decimal x) => Math.Round(x * 4, MidpointRounding.AwayFromZero) / 4;

    /// <summary>Reference subInfo(id, ym).</summary>
    public async Task<SubInfo> SubInfoAsync(int empId, string ym, RuleContext ctx)
    {
        var y = int.Parse(ym[..4]);
        var m = int.Parse(ym[5..7]);
        var next = new DateTime(y, m, 1).AddMonths(1);
        var dl = next.AddDays(ctx.Settings.SubDay - 1);
        var from = new DateTime(y, m, Math.Min(Math.Max(1, ctx.Settings.SubFrom), DateTime.DaysInMonth(y, m)));
        var today = ctx.Today;
        var ro = await db.MonthReopens.AsNoTracking().FirstOrDefaultAsync(r => r.EmployeeId == empId && r.Ym == ym);
        if (ro != null && ro.ClosedEarlyAt == null && today <= ro.UntilDate)
            return new SubInfo("reopen", ro.UntilDate, from, (int)(ro.UntilDate - today).TotalDays);
        var sent = await db.MonthSubmissions.AsNoTracking().AnyAsync(s => s.EmployeeId == empId && s.Ym == ym);
        var st = sent ? "sent" : today > dl ? "auto" : today >= from ? "open" : "early";
        return new SubInfo(st, dl, from, (int)(dl - today).TotalDays);
    }

    /// <summary>Reference cState: contract alert text, or null when fine / no contract.</summary>
    public static (string Level, string Text)? ContractState(Employee e, DateTime today)
    {
        var ct = (e.ContractType ?? "").Trim();
        if (ct == "") return null;
        var lower = ct.ToLowerInvariant();
        if (lower == "kx" || lower.Contains("không thời hạn") || lower.Contains("không xác định")) return ("ok", "HĐ không thời hạn");
        if (e.ContractEnd == null) return ("warn", "Chưa nhập ngày hết hạn HĐ");
        var n = (int)(e.ContractEnd.Value.Date - today).TotalDays;
        return n < 0 ? ("bad", $"HĐ đã hết hạn {-n} ngày")
            : n <= 30 ? (n <= 7 ? "bad" : "warn", $"HĐ còn {n} ngày (hết {Fmt.Dm(e.ContractEnd.Value)})")
            : ("ok", $"HĐ đến {Fmt.Dm(e.ContractEnd.Value)}");
    }

    public async Task<Overview?> GetAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var meId = access.MeEmp();
        if (meId == null) return null;
        var id = meId.Value;
        var me = access.Emp(id)!;
        var ctx = await att.RuleContextAsync();
        var today = ctx.Today;
        var ym = Fmt.Ym(today);
        var s = ctx.Settings;

        // My attendance (all months: pending OT, late days and leave balance scan every record, as in the reference).
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot).Where(a => a.EmployeeId == id).ToListAsync();
        var byDay = recs.ToDictionary(r => r.WorkDate);
        var inputs = recs.ToDictionary(r => r.WorkDate, r => AttendanceService.ToInput(r));
        DayInput? RecOf(DateTime d) => inputs.TryGetValue(d, out var r) ? r : null;
        var allocs = await db.TimeAllocations.AsNoTracking().Where(a => a.EmployeeId == id).ToListAsync();
        var allocByDay = allocs.GroupBy(a => a.WorkDate).ToDictionary(g => g.Key, g => g.Sum(a => a.Hours));

        var days = AttendanceRules.MonthDays(today.Year, today.Month);
        var past = days.Where(d => d <= today).ToList();
        var month = AttendanceRules.Summary(RecOf, past, d => att.OffWhy(id, d), ctx);
        var std = past.Sum(d => AttendanceRules.Shift(d, ctx)?.Weight ?? 0);

        // balOf: quota − used (P this year) − waiting P requests this year.
        decimal pu = 0;
        foreach (var r in recs.Where(r => r.Status == "P" && r.WorkDate.Year == today.Year))
            pu += AttendanceRules.Calc(inputs[r.WorkDate], r.WorkDate, ctx)?.Lv ?? 0;
        var pw = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == id && l.Status == "wait" && l.TypeCode == "P" && l.FromDate.Year == today.Year)
            .SumAsync(l => (decimal?)l.Days) ?? 0;
        var leaveLeft = s.AnnualLeaveDays - pu - pw;

        // pendOT(id): my OT not decided yet.
        var pend = recs.Select(r => (r, c: AttendanceRules.Calc(inputs[r.WorkDate], r.WorkDate, ctx)))
            .Where(x => x.c is { Ot: > 0, Open: false } && AttendanceRules.OtInfo(inputs[x.r.WorkDate], ctx).Status == "wait")
            .ToList();

        var todayRec = byDay.GetValueOrDefault(today);
        var todayCalc = todayRec == null ? null : AttendanceRules.Calc(inputs[today], today, ctx);

        // Week (Monday first).
        var off = ((int)today.DayOfWeek + 6) % 7;
        var week = Enumerable.Range(0, 7).Select(i => today.AddDays(i - off)).Select(d =>
        {
            var k = AttendanceRules.CalcW(RecOf, d, ctx);
            var sh = AttendanceRules.Shift(d, ctx);
            return new WeekDay(d, k, k == null && d < today && sh != null, sh != null);
        }).ToList();

        // Tasks assigned to me.
        var myTasks = await db.Tasks.AsNoTracking().Include(t => t.Assignees)
            .Where(t => t.Assignees.Any(a => a.EmployeeId == id)).ToListAsync();
        var open = myTasks.Where(t => t.Stage < 3)
            .OrderByDescending(t => t.Priority ?? 0).ThenBy(t => t.Due ?? DateTime.MaxValue).ToList();
        bool Overdue(TaskItem t) => t.Due != null && t.Due < today && t.Stage < 3;
        var soon = today.AddDays(3);

        // myProj: PM of, tasks with a project, allocations, OT requests.
        var projects = await db.Projects.AsNoTracking().Include(p => p.Members).ToListAsync();
        var mine = new HashSet<int>();
        foreach (var p in projects.Where(p => p.Members.Any(m => m.RoleId == AppRoles.ProjectManager && m.UserId == id))) mine.Add(p.Id);
        foreach (var t in myTasks.Where(t => t.ProjectId != null)) mine.Add(t.ProjectId!.Value);
        foreach (var a in allocs.Where(a => a.ProjectId != null)) mine.Add(a.ProjectId!.Value);
        foreach (var r in recs.Where(r => r.Ot?.ProjectId != null)) mine.Add(r.Ot!.ProjectId!.Value);
        var mineIds = mine.ToList();
        var totals = await db.TimeAllocations.AsNoTracking().Where(a => a.ProjectId != null && mineIds.Contains(a.ProjectId!.Value))
            .GroupBy(a => a.ProjectId!).Select(g => new { g.Key, H = g.Sum(a => a.Hours) }).ToDictionaryAsync(x => x.Key, x => x.H);
        var myProjects = projects.Where(p => mine.Contains(p.Id))
            .OrderBy(p => p.Status == "done").ThenBy(p => p.Code, StringComparer.Ordinal)
            .Select(p => new MyProject(p,
                allocs.Where(a => a.ProjectId == p.Id && Fmt.Ym(a.WorkDate) == ym).Sum(a => a.Hours),
                allocs.Where(a => a.ProjectId == p.Id).Sum(a => a.Hours),
                totals.GetValueOrDefault(p.Id),
                p.Members.Where(m => m.RoleId == AppRoles.ProjectManager).Select(m => access.Emp(m.UserId)?.Name).Where(n => n != null).Select(n => n!).ToList(),
                p.Members.Any(m => m.RoleId == AppRoles.ProjectManager && m.UserId == id)))
            .ToList();

        // Recent requests: 3 leaves + 3 OT.
        var lt = ctx.LeaveTypes;
        var recent = new List<RecentItem>();
        var myLeaves = await db.LeaveRequests.AsNoTracking().Where(l => l.EmployeeId == id).OrderByDescending(l => l.CreatedAt).Take(3).ToListAsync();
        foreach (var l in myLeaves)
        {
            var (chip, cls) = Chip(l.Status);
            recent.Add(new RecentItem($"{(lt.TryGetValue(l.TypeCode, out var t) ? t.Name : l.TypeCode)}|{LeaveService.Amount(l)} · {LeaveService.Range(l)}", chip, cls, l.CreatedAt));
        }
        foreach (var r in recs.Where(r => r.Ot != null).OrderByDescending(r => r.WorkDate).Take(3))
        {
            var cc = AttendanceRules.Calc(inputs[r.WorkDate], r.WorkDate, ctx);
            var (chip, cls) = Chip(AttendanceRules.OtInfo(inputs[r.WorkDate], ctx).Status);
            recent.Add(new RecentItem($"OT|{Fmt.Dm(r.WorkDate)} · {Fmt.Hm(r.Ot!.FromTime)}–{Fmt.Hm(r.Ot.ToTime)}{(cc?.Ot > 0 ? " · " + Fmt.Num(cc.Ot / 60m) + " giờ" : "")} · {(r.Ot.ProjectId is { } pj ? projects.FirstOrDefault(p => p.Id == pj)?.Code : null) ?? "Nội bộ"}", chip, cls, r.Ot.RequestedAt));
        }

        var sub = await SubInfoAsync(id, ym, ctx);
        var todo = await TodoAsync(id, ctx, recs, inputs, allocByDay, pend.Count);

        // Company KPIs for Admin / general managers, team KPIs for managers; none for staff.
        TeamKpi? kpi = null;
        var full = access.Full();
        if (full || access.ManagesAnyone())
        {
            var all = await att.GetTodayAsync();
            var hasShift = AttendanceRules.Shift(today, ctx) != null;
            int inN = 0, lateN = 0, notN = 0, pN = 0;
            foreach (var x in all)
            {
                if (access.PauseOn(x.Emp.Id, today) != null) { pN++; continue; }
                var r = x.Rec;
                if (!string.IsNullOrEmpty(r?.Status) && r!.Status != "V" && r.CheckIn == null) pN++;
                else if (r?.CheckIn != null) { inN++; if (x.Calc?.Late > 0) lateN++; }
                else if (hasShift) notN++;
            }
            kpi = new TeamKpi(inN, lateN, notN, pN);
        }

        return new Overview
        {
            Me = me, Today = today, Ym = ym, Ctx = ctx, Month = month, StdDays = std, LeaveLeft = leaveLeft,
            OtWaitHours = pend.Sum(x => x.c!.Ot) / 60m, OtWaitCount = pend.Count,
            TodayRec = todayRec, TodayCalc = todayCalc, TodayShift = AttendanceRules.Shift(today, ctx),
            Todo = todo, Week = week, Sub = sub, OpenTasks = open, ProjectCodes = projects.ToDictionary(p => p.Id, p => p.Code),
            TasksOverdue = open.Count(Overdue), TasksSoon = open.Count(t => t.Due != null && t.Due >= today && t.Due <= soon),
            Projects = myProjects, Recent = recent, Kpi = kpi, KpiIsCompany = full,
        };
    }

    private static (string, string) Chip(string st) => st switch
    {
        "wait" => ("Chờ duyệt", "wait"),
        "ok" => ("Đã duyệt", "ok"),
        "no" => ("Từ chối", "no"),
        "revoked" => ("Đã thu hồi", "no"),
        "exp" => ("Hết hạn duyệt", "no"),
        _ => (st, ""),
    };

    /// <summary>Reference todoHTML (order and wording kept).</summary>
    private async Task<List<TodoItem>> TodoAsync(int id, RuleContext ctx, List<Attendance> recs, Dictionary<DateTime, DayInput> inputs,
        Dictionary<DateTime, decimal> allocByDay, int myPending)
    {
        var today = ctx.Today;
        var s = ctx.Settings;
        var list = new List<TodoItem>();
        var admin = access.IsAdmin();
        DateTime ReqDl(DateTime d) => AttendanceRules.NextMonthDay(d, s.OtReqDay > 0 ? s.OtReqDay : 3);
        DateTime ApprDl(DateTime d) => AttendanceRules.NextMonthDay(d, s.OtCloseDay > 0 ? s.OtCloseDay : 5);

        // Contract alerts (Admin).
        if (admin)
        {
            var ca = access.Employees.Values.OrderBy(e => e.Sort).Select(e => (e, st: ContractState(e, today)))
                .Where(x => x.st is { } v && v.Level != "ok").ToList();
            if (ca.Count > 0)
                list.Add(new TodoItem($"{ca.Count} hợp đồng cần xử lý:",
                    " " + string.Join("; ", ca.Take(4).Select(x => x.e.Name + " · " + x.st!.Value.Text)) + (ca.Count > 4 ? "…" : ""),
                    "Mở Nhân viên", "/nhan-vien"));
        }

        // Leave requests waiting for me.
        var lw = (await leaves.ListAsync()).Count(l => l.Status == "wait" && leaves.CanDecide(l));
        if (lw > 0) list.Add(new TodoItem($"{lw} đơn nghỉ đang chờ bạn duyệt.", "", "Mở Nghỉ phép", "/nghi-phep"));

        // Hours not allocated to projects.
        var ua = new List<(DateTime Day, decimal D)>();
        foreach (var r in recs.Where(r => string.IsNullOrEmpty(r.Status) && r.CheckIn != null).OrderBy(r => r.WorkDate))
        {
            var c = AttendanceRules.Calc(inputs[r.WorkDate], r.WorkDate, ctx);
            if (c == null || c.Open) continue;
            var d = Q4((c.Mins + c.Ot) / 60m) - allocByDay.GetValueOrDefault(r.WorkDate);
            if (d > 0.01m) ua.Add((r.WorkDate, d));
        }
        if (ua.Count > 0)
            list.Add(new TodoItem($"{Fmt.Num(ua.Sum(x => x.D))} giờ công chưa phân bổ vào dự án",
                $" ({string.Join(", ", ua.Take(6).Select(x => Fmt.Dm(x.Day) + " · " + Fmt.Num(x.D) + "h"))}{(ua.Count > 6 ? "…" : "")}).",
                "Phân bổ trong Bảng công tháng của tôi", "/bang-cong"));

        // Late check-outs without an OT request, still within the request deadline.
        var otMin = s.OtMin > 0 ? s.OtMin : 30;
        var ld = recs.Where(r => r.Ot == null && string.IsNullOrEmpty(r.Status))
            .Select(r => (r.WorkDate, c: AttendanceRules.Calc(inputs[r.WorkDate], r.WorkDate, ctx)))
            .Where(x => x.c != null && x.c.Extra + x.c.OtSeg >= otMin && today <= ReqDl(x.WorkDate))
            .OrderBy(x => x.WorkDate).ToList();
        if (ld.Count > 0)
            list.Add(new TodoItem($"{ld.Count} ngày ra muộn chưa xác nhận OT",
                $" ({string.Join(", ", ld.Select(x => Fmt.Dm(x.WorkDate)))}). Hạn gần nhất: hết {Fmt.Dm(ReqDl(ld[0].WorkDate))}.",
                "Xác nhận trong Bảng công tháng", "/bang-cong"));

        // OT waiting for my approval (waitForMe) and approvals about to close.
        var otWait = await db.Attendance.AsNoTracking().Include(a => a.Ot).Where(a => a.Ot != null && a.Ot.Status == "wait").ToListAsync();
        await ots.LoadDeciderScopeAsync();
        bool ApprLate(Attendance a) => a.Ot != null && AttendanceRules.OtInfo(AttendanceService.ToInput(a), ctx).Status == "wait"
                                       && (ApprDl(a.WorkDate) - today).TotalDays <= 1;
        var w = otWait.Where(a =>
        {
            var c = AttendanceRules.Calc(AttendanceService.ToInput(a), a.WorkDate, ctx);
            return c is { Ot: > 0, Open: false } && access.Emp(a.EmployeeId) != null
                   && AttendanceRules.OtInfo(AttendanceService.ToInput(a), ctx).Status == "wait" && ots.CanDecide(a.Ot!);
        }).ToList();
        var wl = w.Count(ApprLate);
        var al = admin ? otWait.Count(ApprLate) : 0;
        if (al > 0 && wl == 0)
            list.Add(new TodoItem($"{al} đơn OT toàn công ty sắp đóng duyệt mà chưa được duyệt.", "", "Xem danh sách", "/tang-ca"));
        if (w.Count > 0)
            list.Add(new TodoItem($"{w.Count} lượt OT đang chờ bạn duyệt{(wl > 0 ? $", {wl} lượt sắp đóng duyệt" : "")}.", "",
                "Mở mục Tăng ca & nghỉ để duyệt", "/tang-ca"));
        // DECISIONS 37/40: đơn đi trễ waiting for me: every one for an Admin, the ones naming me for a manager.
        {
            var lateWait = await db.Attendance.AsNoTracking().CountAsync(a => a.LateStatus == "wait" && a.EmployeeId != id && (admin || a.LateApproverId == id));
            if (lateWait > 0)
                list.Add(new TodoItem($"{lateWait} đơn đi trễ đang chờ bạn duyệt.", "", "Mở để duyệt", "/#duyet-di-tre"));
        }
        // DECISIONS 51: last working day of the week with H âm tuần left.
        if (AttendanceRules.IsWeekNegWarnDay(today, ctx) && (await AttendanceService.WeekNegOfAsync(db, ctx, [id])).TryGetValue(id, out var wn))
            list.Add(new TodoItem($"Giờ âm tuần của bạn vẫn còn {Fmt.Num2(wn)} giờ.", " Hôm nay là ngày làm cuối của tuần: không bù thì tuần sau sẽ không được bù (chuyển vào Giờ âm).", "Xem Bảng công", "/bang-cong"));
        if (myPending > 0)
            list.Add(new TodoItem($"{myPending} lượt OT của bạn chưa được duyệt.", " Hãy nhắc người duyệt.", "Mở Bảng công tháng", "/bang-cong"));

        // Month sheets not sent yet (previous and current month).
        foreach (var ym in new[] { Fmt.Ym(today.AddMonths(-1)), Fmt.Ym(today) })
        {
            var si = await SubInfoAsync(id, ym, ctx);
            if (si.State == "open")
                list.Add(new TodoItem($"Bạn chưa chốt giờ công tháng {int.Parse(ym[5..])}/{ym[..4]}.", $" Hạn: hết {Fmt.Dm(si.Deadline)}.",
                    "Chốt giờ công", "/bang-cong"));
        }
        return list;
    }
}
