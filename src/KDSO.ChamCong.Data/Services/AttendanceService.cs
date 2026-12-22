using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed class DayCell
{
    public DateTime Day { get; init; }
    public DayResult? Result { get; init; }
    public Attendance? Rec { get; init; }
    public string OffWhy { get; init; } = "";
    public bool Missing { get; init; }
    /// <summary>"" | "adjS" (self edit, orange) | "adjA" (manager/admin, purple).</summary>
    public string AdjClass { get; init; } = "";
    public bool StaffEdit { get; init; }
    public string Tip { get; init; } = "";
    public bool HasShift { get; init; }
}

public sealed class GridRow
{
    public Employee Emp { get; init; } = null!;
    public string EmpState { get; init; } = "active";
    public IReadOnlyList<DayCell> Cells { get; init; } = [];
    public MonthSummary Summary { get; init; } = null!;
    /// <summary>H âm tuần: hours of late not yet made up in <see cref="MonthGrid.WeekDays"/>.</summary>
    public decimal WeekNeg { get; init; }
}

public sealed class MonthGrid
{
    public string Ym { get; init; } = "";
    public IReadOnlyList<DateTime> Days { get; init; } = [];
    public decimal StdDays { get; init; }
    public IReadOnlyList<GridRow> Rows { get; init; } = [];
    public bool AnyNegativeType { get; init; }
    /// <summary>The week shown in the H âm tuần column: this week in the current month, else the month's last week.</summary>
    public IReadOnlyList<DateTime> WeekDays { get; init; } = [];
    public RuleContext Ctx { get; init; } = null!;
}

/// <summary>Check in/out, proxy, edits with history, month grid.</summary>
public sealed class AttendanceService(AppDbContext db, AccessService access, ChangeNotifier notifier)
{
    public static readonly string[] ProxyReasons = ["Quên chấm công", "Máy tính hỏng / mất mạng", "Đi công trình, gặp khách", "Làm tại nhà", "Khác"];

    public async Task<RuleContext> RuleContextAsync()
    {
        var s = await db.CompanySettings.AsNoTracking().FirstAsync();
        var lt = await db.LeaveTypes.AsNoTracking().ToListAsync();
        return new RuleContext(s, lt, access.Clock.Today);
    }

    public static DayInput ToInput(Attendance a, int adjCount = 0) => new()
    {
        Status = a.Status,
        LeaveFraction = a.LeavePart is "am" or "pm" or "half" ? 0.5m : 1,
        HalfPart = a.LeavePart,
        LeaveFrom = a.LeaveFrom,
        LeaveTo = a.LeaveTo,
        In = a.CheckIn,
        Out = a.CheckOut,
        OtIn = a.OtIn,
        OtOut = a.OtOut,
        LateStatus = a.LateStatus,
        OtFrom = a.Ot?.FromTime,
        OtTo = a.Ot?.ToTime,
        OtRequestDate = a.Ot?.RequestedAt.Date,
        OtStatus = a.Ot?.Status,
        OtDecidedBy = a.Ot?.DecidedBy?.ToString() ?? (a.Ot?.DecidedAt != null ? "owner" : null),
        PayMode = a.Ot?.PayMode,
        AdjCount = adjCount,
    };

    public async Task<Attendance?> GetDayAsync(int empId, DateTime day)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.CanViewEmp(empId));
        return await db.Attendance.AsNoTracking().Include(a => a.Ot).FirstOrDefaultAsync(a => a.EmployeeId == empId && a.WorkDate == day.Date);
    }

    /// <summary>Check in (no record or no check-in yet) or check out (checked in, not out). Self, today.</summary>
    public async Task<string> PunchAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp() ?? throw new UnauthorizedAccessException("Bạn chưa được liên kết với nhân viên nào");
        var today = access.Clock.Today;
        var now = access.Clock.TimeOfDay;
        var r = await db.Attendance.FirstOrDefaultAsync(a => a.EmployeeId == me && a.WorkDate == today);
        string msg;
        if (r == null || r.CheckIn == null)
        {
            if (r == null) { r = new Attendance { EmployeeId = me, WorkDate = today }; db.Attendance.Add(r); }
            r.CheckIn = now;
            msg = $"Vào ca lúc {Fmt.Hm(now)}";
        }
        else if (r.CheckOut == null)
        {
            if (now <= r.CheckIn) throw new InvalidOperationException("Giờ ra phải sau giờ vào");
            r.CheckOut = now;
            msg = $"Ra ca lúc {Fmt.Hm(now)}";
            await AddDefaultAllocationAsync(r);
        }
        else if (r.OtIn == null)
        {
            // DECISIONS 36: coming back after check-out is OT, from the shift end on (any time on a day off).
            var sh = AttendanceRules.Shift(today, await RuleContextAsync());
            if (sh != null && now.TotalMinutes < sh.End)
                throw new InvalidOperationException($"Bạn đã ra ca. Vào ca tăng ca được từ {Fmt.Hm(TimeSpan.FromMinutes(sh.End))} (sau giờ hết ca)");
            r.OtIn = now;
            msg = $"Vào ca tăng ca lúc {Fmt.Hm(now)}";
        }
        else if (r.OtOut == null)
        {
            if (now <= r.OtIn) throw new InvalidOperationException("Giờ ra phải sau giờ vào");
            r.OtOut = now;
            msg = $"Ra ca tăng ca lúc {Fmt.Hm(now)}";
        }
        else throw new InvalidOperationException("Hôm nay bạn đã chấm vào, ra và ca tăng ca. Muốn đổi giờ hãy sửa ở Bảng công.");
        r.UpdatedAt = DateTimeOffset.UtcNow;
        r.UpdatedBy = me;
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("attendance", me, today));
        return msg;
    }

    // ===== DECISIONS 37: đơn đi trễ =====

    /// <summary>Late minutes of today's check-in for the signed-in employee (0 when on time or no check-in).</summary>
    public async Task<int> TodayLateAsync()
    {
        await access.LoadAsync();
        var me = access.MeEmp();
        if (me == null) return 0;
        var today = access.Clock.Today;
        var r = await db.Attendance.AsNoTracking().FirstOrDefaultAsync(a => a.EmployeeId == me && a.WorkDate == today);
        var ctx = await RuleContextAsync();
        if (r?.CheckIn is not { } i || !string.IsNullOrEmpty(r.Status) || AttendanceRules.Shift(today, ctx) is not { } sh) return 0;
        var late = (int)i.TotalMinutes - sh.Start;
        return late > ctx.Settings.GraceMin ? late : 0;
    }

    /// <summary>DECISIONS 40: managers the employee may pick as approver (direct manager, upper managers, general
    /// managers). Admins are left out: they always get the request.</summary>
    public async Task<IReadOnlyList<Choice>> LateApproverChoicesAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        return access.MeEmp() is { } me ? LateChoices(me) : [];
    }

    private List<Choice> LateChoices(int empId) => LeaveService.Choices(access, empId).Where(c => c.As != "Admin").ToList();

    /// <summary>The employee files đơn đi trễ for today's check-in, when more than the make-up limit (30') late.
    /// Admins always get it; approverId (optional) is one of LateApproverChoicesAsync and gets it too.</summary>
    public async Task SubmitLateAsync(string reason, int? approverId = null)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp() ?? throw new UnauthorizedAccessException("Bạn chưa được liên kết với nhân viên nào");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do đi trễ");
        if (approverId != null && LateChoices(me).All(c => c.EmpId != approverId))
            throw new InvalidOperationException("Người duyệt không hợp lệ");
        var today = access.Clock.Today;
        var ctx = await RuleContextAsync();
        var late = await TodayLateAsync();
        var lim = ctx.Settings.LateMakeupMax;
        switch (AttendanceRules.LateAction(late, lim))
        {
            case "": throw new InvalidOperationException($"Muộn dưới {AttendanceRules.LateRequestMin} phút không cần gửi đơn đi trễ");
            case "offdc": throw new InvalidOperationException($"Muộn quá {lim} phút thì không gửi đơn đi trễ, hãy xin nghỉ điều chỉnh cho phần đến muộn");
        }
        var r = await db.Attendance.FirstAsync(a => a.EmployeeId == me && a.WorkDate == today);
        if (r.LateStatus is "ok") throw new InvalidOperationException("Đơn đi trễ hôm nay đã được duyệt");
        r.LateStatus = "wait"; r.LateReason = reason.Trim(); r.LateRequestedAt = DateTimeOffset.UtcNow;
        r.LateApproverId = approverId;
        r.LateDecidedBy = null; r.LateDecidedAt = null;
        var text = $"{access.Emp(me)!.Name} gửi đơn đi trễ {Fmt.Dmy(today)}: vào ca {Fmt.Hm(r.CheckIn)}, muộn {Fmt.Dur(late)} · {reason.Trim()}";
        var refKey = access.CodeOf(me) + "|" + today.ToString("yyyy-MM-dd");
        var to = access.Employees.Values.Where(e => e.IsAdmin && e.Id != me && !access.IsLeft(e.Id)).Select(e => e.Id).ToList();
        if (approverId is { } ap && !to.Contains(ap)) to.Add(ap);
        foreach (var id in to) FeedService.Notify(db, id, me, "late", text + LateNoteSuffix, refKey);
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("attendance", me, today));
        notifier.Publish(new ChangeEvent("notifications", null, null));
    }

    public sealed record LateShort(int Late, int Done, int Owed)
    {
        public string Text =>
            $"Hôm nay bạn vào muộn {Fmt.Dur(Late)}, {(Done > 0 ? "mới bù " + Fmt.Dur(Done) : "chưa bù phút nào")}, còn thiếu {Fmt.Dur(Owed)}. " +
            "Bạn chưa bù đủ giờ, bạn có chắc muốn ra ca lúc này không? Phần thiếu chỉ bù được trong tuần này, sang tuần sau không bù được nữa.";
    }

    /// <summary>DECISIONS 65: checking out now, how much of today's late (up to the 30′ make-up limit) would still be
    /// owed after today's stay and the week's spare time. Null when nothing is owed, or the late needs no make-up
    /// (approved đơn đi trễ, a leave, or more than 30′ late, which goes to Nghỉ điều chỉnh).</summary>
    public async Task<LateShort?> CheckoutShortAsync()
    {
        await access.LoadAsync();
        var me = access.MeEmp();
        if (me == null) return null;
        var ctx = await RuleContextAsync();
        var today = ctx.Today;
        var seg = AttendanceRules.WeekSegment(today);
        DateTime wa = seg[0], wb = seg[seg.Count - 1];
        var recs = await db.Attendance.AsNoTracking().Include(r => r.Ot)
            .Where(r => r.EmployeeId == me && r.WorkDate >= wa && r.WorkDate <= wb).ToListAsync();
        var r = recs.FirstOrDefault(x => x.WorkDate == today);
        if (r?.CheckIn == null || r.CheckOut != null || !string.IsNullOrEmpty(r.Status) || r.LateStatus is "ok" or "wait") return null;
        var inputs = recs.ToDictionary(x => x.WorkDate, x => ToInput(x));
        inputs[today].Out = access.Clock.TimeOfDay;
        var c = AttendanceRules.CalcW(d => inputs.TryGetValue(d, out var x) ? x : null, today, ctx);
        if (c == null || c.LateRaw <= 0 || c.LateRaw > ctx.Settings.LateMakeupMax || c.Late <= 0) return null;
        return new LateShort(c.LateRaw, c.Mk + c.Wk, c.Late);
    }

    /// <summary>End of the "please approve" notification; the bell links these to the approval table.</summary>
    public const string LateNoteSuffix = ", chờ bạn duyệt";

    public sealed record LateItem(int EmpId, string Name, DateTime Day, TimeSpan? In, int LateMin, string Reason, DateTimeOffset? At, int? ApproverId = null);

    /// <summary>Who may decide: any Admin, or the chosen approver; never the employee themself.</summary>
    private bool CanDecideLate(Attendance a, int? me) =>
        a.EmployeeId != me && (access.IsAdmin() || (me != null && a.LateApproverId == me));

    /// <summary>Đơn đi trễ waiting for me: all of them for an Admin, the ones naming me otherwise.</summary>
    public async Task<IReadOnlyList<LateItem>> PendingLateAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        if (!access.IsAdmin() && me == null) return [];
        var admin = access.IsAdmin();
        var ctx = await RuleContextAsync();
        var rows = await db.Attendance.AsNoTracking()
            .Where(a => a.LateStatus == "wait" && a.EmployeeId != me && (admin || a.LateApproverId == me))
            .OrderBy(a => a.WorkDate).ThenBy(a => a.LateRequestedAt).ToListAsync();
        return rows.Select(a => new LateItem(a.EmployeeId, access.Emp(a.EmployeeId)?.Name ?? "", a.WorkDate, a.CheckIn,
            AttendanceRules.Shift(a.WorkDate, ctx) is { } sh && a.CheckIn is { } i ? Math.Max(0, (int)i.TotalMinutes - sh.Start) : 0,
            a.LateReason ?? "", a.LateRequestedAt, a.LateApproverId)).ToList();
    }

    /// <summary>Admin or the chosen approver approves (the day counts as on time) or rejects (late counted as usual).
    /// The first decision settles it. Notifies the employee, and the other side that it no longer needs them.</summary>
    public async Task DecideLateAsync(int empId, DateTime day, bool ok)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        access.Demand(empId != me, "Không tự duyệt đơn đi trễ của chính mình");
        var r = await db.Attendance.FirstOrDefaultAsync(a => a.EmployeeId == empId && a.WorkDate == day.Date)
                ?? throw new InvalidOperationException("Không tìm thấy ngày công");
        if (r.LateStatus is "ok" or "no")
            throw new InvalidOperationException($"Đơn đi trễ này đã được {access.Emp(r.LateDecidedBy)?.Name ?? "người khác"} xử lý");
        access.Demand(r.LateStatus == "wait" && CanDecideLate(r, me), "Bạn không duyệt được đơn đi trễ này");
        var ym = Fmt.Ym(day);
        if (await db.MonthCloses.AnyAsync(c => c.Ym == ym))
            throw new InvalidOperationException("Tháng này đã chốt công, không duyệt được nữa");
        r.LateStatus = ok ? "ok" : "no";
        r.LateDecidedBy = me; r.LateDecidedAt = DateTimeOffset.UtcNow;
        r.UpdatedAt = DateTimeOffset.UtcNow; r.UpdatedBy = me;
        var who = access.Emp(me)?.Name ?? "Admin";
        var refKey = access.CodeOf(empId) + "|" + day.ToString("yyyy-MM-dd");
        FeedService.Notify(db, empId, me, "late",
            $"{who} đã {(ok ? "duyệt" : "từ chối")} đơn đi trễ ngày {Fmt.Dmy(day)}{(ok ? ": ngày này tính như đến đúng giờ" : ": vẫn tính đi muộn")}", refKey);
        // The others who got the request: it is settled, nothing left for them to do.
        var others = access.Employees.Values.Where(e => e.IsAdmin && !access.IsLeft(e.Id)).Select(e => e.Id).ToList();
        if (r.LateApproverId is { } ap && !others.Contains(ap)) others.Add(ap);
        foreach (var id in others.Where(x => x != me && x != empId))
            FeedService.Notify(db, id, me, "late",
                $"{who} đã {(ok ? "duyệt" : "từ chối")} đơn đi trễ ngày {Fmt.Dmy(day)} của {access.Emp(empId)?.Name}, bạn không cần duyệt nữa", refKey);
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("attendance", empId, day.Date));
        notifier.Publish(new ChangeEvent("notifications", null, null));
    }

    /// <summary>DECISIONS 64: today's hours cannot be set to a time that has not come yet; from the next day they can.</summary>
    private void NotAhead(DateTime day, TimeSpan? @in, TimeSpan? @out)
    {
        if (day.Date != access.Clock.Today) return;
        var now = access.Clock.TimeOfDay;
        foreach (var (t, what) in new[] { (@in, "giờ vào"), (@out, "giờ ra") })
            if (t is { } v && v > now)
                throw new InvalidOperationException($"Chưa tới {Fmt.Hm(v)} nên chưa sửa {what} thành {Fmt.Hm(v)} được. Không sửa giờ trước cho tương lai, qua ngày mai mới sửa được");
    }

    private static void Validate(TimeSpan? @in, TimeSpan? @out)
    {
        if (@in == null && @out != null) throw new InvalidOperationException("Cần có giờ vào");
        if (@in != null && @out != null && @out <= @in) throw new InvalidOperationException("Giờ ra phải sau giờ vào");
    }

    private static string Span(TimeSpan? i, TimeSpan? o) => i == null && o == null ? "—" : $"{Fmt.Hm(i)}–{Fmt.Hm(o)}";

    /// <summary>Admin or a manager records check in/out for an employee. Reason required; notifies the employee.</summary>
    public async Task ProxyAsync(int empId, DateTime day, TimeSpan? @in, TimeSpan? @out, string reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        // DECISIONS 31: only the Admin changes another employee's hours (managers no longer can).
        access.Demand(access.IsAdmin(), "Chỉ Admin mới chấm công hộ được");
        access.Demand(empId != me, "Không chấm công hộ cho chính mình");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do chấm công hộ");
        if (day.Date > access.Clock.Today) throw new InvalidOperationException("Không chấm công cho ngày tương lai");
        NotAhead(day, @in, @out);
        await using var tx = await db.Database.BeginTransactionAsync();
        var rec = await SaveTimesAsync(empId, day.Date, @in, @out, reason.Trim(), "proxy");
        await AddDefaultAllocationAsync(rec);
        var who = access.Emp(me)?.Name ?? "Admin";
        FeedService.Notify(db, empId, me, "proxy", $"{who} đã chấm công hộ ngày {Fmt.Dmy(day)}: {Span(@in, @out)} · {reason.Trim()}");
        await db.SaveChangesAsync();
        await MonthCloseService.SyncReopenAsync(db, access, this, empId, day);
        await tx.CommitAsync();
        notifier.Publish(new ChangeEvent("attendance", empId, day.Date));
        notifier.Publish(new ChangeEvent("notifications", empId, null));
    }

    /// <summary>Edit in/out of a day. Self (when month not locked), manager or Admin. Reason required, history kept.</summary>
    public async Task EditAsync(int empId, DateTime day, TimeSpan? @in, TimeSpan? @out, string reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        var self = empId == me;
        access.Demand(self || access.IsAdmin(), "Bạn chỉ sửa được giờ của chính mình. Sửa giờ nhân viên khác do Admin làm");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do sửa giờ");
        if (day.Date > access.Clock.Today) throw new InvalidOperationException("Không sửa giờ cho ngày tương lai");
        NotAhead(day, @in, @out);
        if (self && !access.IsAdmin() && await access.MonthLockedAsync(empId, day))
            throw new InvalidOperationException("Bảng công tháng này đã gửi và khoá. Cần sửa hãy liên hệ Admin");
        await using var tx = await db.Database.BeginTransactionAsync();
        var prev = await db.Attendance.AsNoTracking().FirstOrDefaultAsync(a => a.EmployeeId == empId && a.WorkDate == day.Date);
        var r = await SaveTimesAsync(empId, day.Date, @in, @out, reason.Trim(), "edit");
        // Reference: a staff edit while the month is reopened marks the cell (rse, blue border) for the Admin to check.
        if (!access.IsAdmin() && await access.ActiveReopenAsync(empId, Fmt.Ym(day)) != null)
            r.StaffEdit = MonthCloseService.StaffEditJson(prev, access.CodeOf(me), access.Clock.Now, await RuleContextAsync());
        if (!self)
            FeedService.Notify(db, empId, me, "edit", $"{access.Emp(me)?.Name ?? "Admin"} đã sửa giờ ngày {Fmt.Dmy(day)}: {Span(@in, @out)} · {reason.Trim()}");
        await db.SaveChangesAsync();
        await MonthCloseService.SyncReopenAsync(db, access, this, empId, day);
        await tx.CommitAsync();
        notifier.Publish(new ChangeEvent("attendance", empId, day.Date));
    }

    /// <summary>
    /// Reference punch / proxy: when a day gets its check-out and has no allocation yet, its worked hours go to the
    /// employee's default work (defA). Caller saves.
    /// </summary>
    private async Task AddDefaultAllocationAsync(Attendance r)
    {
        if (r.CheckOut == null) return;
        if (await db.TimeAllocations.AnyAsync(a => a.EmployeeId == r.EmployeeId && a.WorkDate == r.WorkDate)) return;
        var ctx = await RuleContextAsync();
        var ot = await db.OtRequests.AsNoTracking().FirstOrDefaultAsync(o => o.EmployeeId == r.EmployeeId && o.WorkDate == r.WorkDate);
        var input = ToInput(r);
        if (ot != null) { input.OtFrom = ot.FromTime; input.OtTo = ot.ToTime; input.OtRequestDate = ot.RequestedAt.Date; }
        var h = AllocationRules.WorkedHours(input, r.WorkDate, ctx);
        var e = access.Emp(r.EmployeeId);
        if (h <= 0 || e == null) return;
        var codes = await db.Projects.AsNoTracking().Select(p => new { p.Code, p.Id }).ToDictionaryAsync(p => p.Code, p => p.Id);
        var a = AllocationRules.Default(e, ctx.Settings.Categories, h, c => codes.TryGetValue(c, out var pid) ? pid : null);
        a.Id = Guid.NewGuid();
        a.WorkDate = r.WorkDate;
        if (a.ProjectId != null && !await db.Projects.AnyAsync(p => p.Id == a.ProjectId)) a.ProjectId = null;
        db.TimeAllocations.Add(a);
    }

    private async Task<Attendance> SaveTimesAsync(int empId, DateTime day, TimeSpan? @in, TimeSpan? @out, string reason, string kind)
    {
        Validate(@in, @out);
        var r = await db.Attendance.FirstOrDefaultAsync(a => a.EmployeeId == empId && a.WorkDate == day);
        var from = Span(r?.CheckIn, r?.CheckOut);
        if (r == null) { r = new Attendance { EmployeeId = empId, WorkDate = day }; db.Attendance.Add(r); }
        r.CheckIn = @in;
        r.CheckOut = @out;
        r.UpdatedAt = DateTimeOffset.UtcNow;
        r.UpdatedBy = access.MeEmp();
        db.AttendanceAdjustments.Add(new AttendanceAdjustment
        {
            Id = Guid.NewGuid(), EmployeeId = empId, WorkDate = day, Kind = kind,
            FromText = from, ToText = Span(@in, @out), Reason = reason, ByEmp = access.MeEmp(), At = DateTimeOffset.UtcNow,
        });
        return r;
    }

    public string OffWhy(int empId, DateTime d)
    {
        var e = access.Emp(empId);
        if (e == null) return "";
        if (e.JoinDate != null && d < e.JoinDate) return "Chưa vào làm";
        if (e.IsLeftOn(d)) return "Đã nghỉ việc";
        var p = access.PauseOn(empId, d);
        return p == null ? "" : PauseTypes.TryGetValue(p.Kind, out var n) ? n : "Tạm nghỉ";
    }

    public static readonly Dictionary<string, string> PauseTypes = new()
    {
        ["TS"] = "Nghỉ thai sản", ["KL"] = "Nghỉ không lương dài hạn", ["OM"] = "Nghỉ ốm dài ngày",
        ["QS"] = "Nghĩa vụ quân sự", ["K"] = "Tạm nghỉ khác",
    };

    public string EmpState(Employee e) =>
        access.IsLeft(e.Id) ? "left" : access.PauseOn(e.Id, access.Clock.Today) != null ? "pause" : "active";

    /// <summary>Month grid for visible employees (reference renderGrid + summary). Optional single employee.</summary>
    /// <summary>H âm tuần (hours) of each employee for the week segment of <c>ctx.Today</c>, only those above 0.</summary>
    public static async Task<Dictionary<int, decimal>> WeekNegOfAsync(AppDbContext db, RuleContext ctx, IReadOnlyCollection<int> ids)
    {
        var seg = AttendanceRules.WeekSegment(ctx.Today);
        DateTime a = seg[0], b = seg[^1];
        var recs = await db.Attendance.AsNoTracking().Include(r => r.Ot)
            .Where(r => ids.Contains(r.EmployeeId) && r.WorkDate >= a && r.WorkDate <= b).ToListAsync();
        var res = new Dictionary<int, decimal>();
        foreach (var g in recs.GroupBy(r => r.EmployeeId))
        {
            var inputs = g.ToDictionary(r => r.WorkDate, r => ToInput(r));
            var h = AttendanceRules.WeekNeg(d => inputs.TryGetValue(d, out var r) ? r : null, ctx.Today, ctx);
            if (h > 0) res[g.Key] = h;
        }
        return res;
    }

    public static string WeekNegWarnText(decimal hours) =>
        $"Giờ âm tuần này bạn còn {Fmt.Num2(hours)} giờ, bạn phải bù {(int)Math.Round(hours * 60)} phút. " +
        "Tuần sau sẽ không bù được (số giờ này sẽ chuyển vào Giờ âm).";

    /// <summary>DECISIONS 51: H âm tuần of the signed-in employee when today is the week's last working day, else null
    /// (popup on opening the web).</summary>
    public async Task<decimal?> MyWeekNegWarnAsync()
    {
        await access.LoadAsync();
        if (access.MeEmp() is not { } me) return null;
        var ctx = await RuleContextAsync();
        if (!AttendanceRules.IsWeekNegWarnDay(ctx.Today, ctx)) return null;
        return (await WeekNegOfAsync(db, ctx, [me])).TryGetValue(me, out var h) ? h : null;
    }

    /// <summary>DECISIONS 51: on the week's last working day, one bell notification per employee with H âm tuần left.
    /// Run by the hourly worker; returns how many were added.</summary>
    public static async Task<int> RemindWeekNegAsync(AppDbContext db, RuleContext ctx)
    {
        var today = ctx.Today;
        if (!AttendanceRules.IsWeekNegWarnDay(today, ctx)) return 0;
        var emps = await db.Employees.AsNoTracking().Where(e => e.Status != UserStatus.Locked && e.DeletedAt == null).ToListAsync();
        var ids = emps.Where(e => !e.IsLeftOn(today)).Select(e => e.Id).ToList();
        var owed = await WeekNegOfAsync(db, ctx, ids);
        var key = "weekneg:" + today.ToString("yyyy-MM-dd");
        var done = await db.Notifications.Where(n => n.Kind == "weekneg" && n.Ref == key).Select(n => n.ToEmp).ToListAsync();
        var n0 = 0;
        foreach (var (id, h) in owed)
        {
            if (done.Contains(id)) continue;
            FeedService.Notify(db, id, null, "weekneg", WeekNegWarnText(h), key);
            n0++;
        }
        if (n0 > 0) await db.SaveChangesAsync();
        return n0;
    }

    public async Task<MonthGrid> GetMonthAsync(string ym, int? empId = null)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        if (empId != null) access.Demand(access.CanViewEmp(empId.Value));
        var ctx = await RuleContextAsync();
        var y = int.Parse(ym[..4]);
        var m = int.Parse(ym[5..7]);
        var days = AttendanceRules.MonthDays(y, m);
        var first = days[0];
        var last = days[^1];
        var weekAnchor = ctx.Today >= first && ctx.Today <= last ? ctx.Today : last;
        var monthStart = first.ToString("yyyy-MM-dd");
        var emps = access.VisibleEmployees()
            .Where(e => empId == null || e.Id == empId)
            .Where(e => !(e.LeftOn != null && e.LeftOn < first) && !(e.JoinDate != null && e.JoinDate > last))
            .ToList();
        var ids = emps.Select(e => e.Id).ToList();
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        var adjs = await db.AttendanceAdjustments.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= first && a.WorkDate <= last)
            .OrderBy(a => a.At).ToListAsync();
        var lt = ctx.LeaveTypes;
        var rows = new List<GridRow>();
        foreach (var e in emps)
        {
            var mine = recs.Where(r => r.EmployeeId == e.Id).ToDictionary(r => r.WorkDate);
            var adjBy = adjs.Where(a => a.EmployeeId == e.Id).GroupBy(a => a.WorkDate).ToDictionary(g => g.Key, g => g.ToList());
            var inputs = mine.ToDictionary(kv => kv.Key, kv => ToInput(kv.Value, adjBy.TryGetValue(kv.Key, out var l) ? l.Count : 0));
            DayInput? RecOf(DateTime d) => inputs.TryGetValue(d, out var r) ? r : null;
            var cells = new List<DayCell>();
            foreach (var d in days)
            {
                var c = AttendanceRules.CalcW(RecOf, d, ctx);
                var sh = AttendanceRules.Shift(d, ctx);
                var ow = c == null ? OffWhy(e.Id, d) : "";
                mine.TryGetValue(d, out var rec);
                adjBy.TryGetValue(d, out var al);
                var lastAdj = al?.LastOrDefault();
                var tip = new List<string>();
                if (rec != null)
                {
                    if (!string.IsNullOrEmpty(rec.Status))
                        tip.Add((lt.TryGetValue(rec.Status!, out var t) ? t.Name : rec.Status == "L" ? "Lễ" : rec.Status == "V" ? "Vắng" : rec.Status!)
                                + (rec.LeavePart is "am" or "pm" or "half" ? " (nửa ngày)" : ""));
                    if (rec.CheckIn != null) tip.Add($"{Fmt.Hm(rec.CheckIn)}{(rec.CheckOut != null ? "–" + Fmt.Hm(rec.CheckOut) : "")}");
                    if (c?.NoOut == true && c.Mins == 0) tip.Add("Quên chấm ra: chưa tính giờ, công. Sửa giờ ra để được tính.");
                    if (rec.LateStatus != null) tip.Add($"Đơn đi trễ{(string.IsNullOrEmpty(rec.LateReason) ? "" : " (" + rec.LateReason + ")")}: {(rec.LateStatus == "ok" ? $"{access.Emp(rec.LateDecidedBy)?.Name ?? "Admin"} đã duyệt, tính như đến đúng giờ" : rec.LateStatus == "no" ? $"{access.Emp(rec.LateDecidedBy)?.Name ?? "Admin"} từ chối" : "chờ " + (access.Emp(rec.LateApproverId) is { } lap ? lap.Name + " hoặc Admin" : "Admin") + " duyệt")}");
                    if (rec.OtIn != null) tip.Add($"Chấm tăng ca {Fmt.Hm(rec.OtIn)}–{(rec.OtOut != null ? Fmt.Hm(rec.OtOut) : "chưa ra")}");
                    if (MonthCloseService.ParseStaffEdit(rec.StaffEdit) is { } se)
                        tip.Add($"Nhân viên sửa khi được mở lại ({se.Ft}), trước đó: {se.From} — chờ Admin kiểm tra");
                    if (c?.Neg > 0) tip.Add($"Giờ âm ĐC −{Fmt.Num(c.Neg)} giờ ({ctx.LeaveTypeOf(rec.Status)?.Name}{(rec.LeavePart == "am" ? ", buổi sáng" : rec.LeavePart == "pm" ? ", buổi chiều" : rec.LeavePart == "hours" ? $", {Fmt.Hm(rec.LeaveFrom)}–{Fmt.Hm(rec.LeaveTo)}" : "")})");
                    if (c?.Mk > 0) tip.Add($"Vào muộn {Fmt.Dur(c.LateRaw)}, đã làm bù {Fmt.Dur(c.Mk)} sau giờ ra");
                    var wk = AttendanceRules.WeekText(c, ctx); if (wk != "") tip.Add(wk);
                    var ov = AttendanceRules.OverText(c, ctx); if (ov != "") tip.Add(ov);
                    if (c?.Ot > 0)
                    {
                        var oi = AttendanceRules.OtInfo(RecOf(d), ctx).Status;
                        tip.Add($"Tăng ca {Fmt.Num(c.Ot / 60m)} giờ · {(oi == "ok" ? "đã duyệt" : oi == "no" ? "bị từ chối" : oi == "exp" ? "hết hạn duyệt" : "chờ duyệt")}");
                    }
                    if (!string.IsNullOrEmpty(rec.Note)) tip.Add(rec.Note!);
                    foreach (var a in al ?? [])
                        tip.Add($"✎ {a.At.ToOffset(TimeSpan.FromHours(7)):dd/MM HH:mm} {access.Emp(a.ByEmp)?.Name ?? "Admin"}{(a.Kind == "proxy" ? " chấm hộ" : " sửa")}: {a.FromText} → {a.ToText} · {a.Reason}");
                }
                cells.Add(new DayCell
                {
                    Day = d, Result = c, Rec = rec, OffWhy = ow, HasShift = sh != null,
                    Missing = c == null && ow == "" && d < ctx.Today && sh != null,
                    AdjClass = lastAdj == null ? "" : lastAdj.ByEmp == e.Id ? "adjS" : "adjA",
                    StaffEdit = rec?.StaffEdit != null,
                    Tip = ow != "" ? ow : string.Join("\n", tip),
                });
            }
            rows.Add(new GridRow
            {
                Emp = e, EmpState = EmpState(e), Cells = cells,
                Summary = AttendanceRules.Summary(RecOf, days, d => OffWhy(e.Id, d), ctx),
                WeekNeg = AttendanceRules.WeekNeg(RecOf, weekAnchor, ctx),
            });
        }
        return new MonthGrid
        {
            Ym = ym, Days = days, Rows = rows, Ctx = ctx, WeekDays = AttendanceRules.WeekSegment(weekAnchor),
            StdDays = days.Sum(d => AttendanceRules.Shift(d, ctx)?.Weight ?? 0),
            AnyNegativeType = lt.Values.Any(t => t.Negative),
        };
    }

    /// <summary>
    /// Month summaries (reference summary) for the given employees, without a visibility check:
    /// used by month close (snapshot, reopen sync) which runs as the system. dbx = the caller's context, so the
    /// summary sees the caller's uncommitted changes inside its transaction.
    /// </summary>
    internal async Task<Dictionary<int, MonthSummary>> SummariesAsync(AppDbContext dbx, IReadOnlyCollection<int> ids, string ym, RuleContext ctx)
    {
        var (y, m) = MonthCloseRules.ParseYm(ym);
        var days = AttendanceRules.MonthDays(y, m);
        var first = days[0];
        var last = days[^1];
        var recs = await dbx.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        var adjs = await dbx.AttendanceAdjustments.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= first && a.WorkDate <= last)
            .GroupBy(a => new { a.EmployeeId, a.WorkDate }).Select(g => new { g.Key.EmployeeId, g.Key.WorkDate, N = g.Count() })
            .ToListAsync();
        var res = new Dictionary<int, MonthSummary>();
        foreach (var id in ids)
        {
            var inputs = recs.Where(r => r.EmployeeId == id).ToDictionary(r => r.WorkDate,
                r => ToInput(r, adjs.FirstOrDefault(a => a.EmployeeId == id && a.WorkDate == r.WorkDate)?.N ?? 0));
            res[id] = AttendanceRules.Summary(d => inputs.TryGetValue(d, out var r) ? r : null, days, d => OffWhy(id, d), ctx);
        }
        return res;
    }

    /// <summary>Today for every visible active employee (cards and KPI of tab Chấm công).</summary>
    public async Task<IReadOnlyList<(Employee Emp, Attendance? Rec, DayResult? Calc)>> GetTodayAsync()
    {
        await access.LoadAsync();
        var ctx = await RuleContextAsync();
        var today = ctx.Today;
        var emps = access.VisibleEmployees().Where(e => !access.IsLeft(e.Id) && !(e.JoinDate > today)).ToList();
        var ids = emps.Select(e => e.Id).ToList();
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate == today).ToDictionaryAsync(a => a.EmployeeId);
        return emps.Select(e =>
        {
            recs.TryGetValue(e.Id, out var r);
            return (e, r, r == null ? null : AttendanceRules.Calc(ToInput(r), today, ctx));
        }).ToList();
    }

    public async Task<IReadOnlyList<AttendanceAdjustment>> GetAdjustmentsAsync(string ym, int? empId = null)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var y = int.Parse(ym[..4]);
        var m = int.Parse(ym[5..7]);
        var first = new DateTime(y, m, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var ids = access.VisibleEmployees().Select(e => e.Id).Where(id => empId == null || id == empId).ToList();
        return await db.AttendanceAdjustments.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= first && a.WorkDate <= last)
            .OrderByDescending(a => a.At).ToListAsync();
    }
}
