using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>One Group OT message. Status: 'wait' | 'ok' | 'no' | 'gone' (request no longer exists).</summary>
public sealed record OtMsg(OtFeed Msg, string ByName, string Status, IReadOnlyList<HistStep> Hist);

public sealed class OtRow
{
    public OtRequest Req { get; init; } = null!;
    public Attendance Rec { get; init; } = null!;
    public DayResult? Calc { get; init; }
    public string Status { get; init; } = "wait";
    public bool CanDecide { get; init; }
}

/// <summary>Overtime requests (tab Tăng ca): submit, decide, OT feed.</summary>
public sealed class OtService(AppDbContext db, AccessService access, AttendanceService att, ChangeNotifier notifier)
{
    public static readonly string[] Reasons = ["Kịp tiến độ dự án", "Khách hàng yêu cầu gấp", "Sửa lỗi / phát sinh", "Họp ngoài giờ", "Khác"];
    public static readonly Dictionary<string, string> StatusNames = new() { ["wait"] = "chờ duyệt", ["ok"] = "đã duyệt", ["no"] = "bị từ chối", ["exp"] = "hết hạn duyệt" };

    /// <summary>Reference apChoices0: project PMs when a project is chosen, else tree managers + general managers.</summary>
    public async Task<IReadOnlyList<Choice>> ApproverChoicesAsync(int empId, int? projectId)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var list = new List<Choice>();
        if (projectId != null)
        {
            var code = await db.Projects.Where(p => p.Id == projectId).Select(p => p.Code).FirstOrDefaultAsync();
            foreach (var pm in await db.Members.Where(p => p.ProjectId == projectId && p.RoleId == AppRoles.ProjectManager).OrderBy(p => p.Id).Select(p => p.UserId).ToListAsync())
                list.Add(new Choice(pm, "", "Người nắm chính " + code));
        }
        if (list.Count == 0)
        {
            var chain = access.ChainUp(empId).Where(x => !access.IsGm(x)).ToList();
            for (var i = 0; i < chain.Count; i++)
                list.Add(new Choice(chain[i], "", access.IsPm(chain[i]) ? "PM" : i > 0 ? "Cấp trên" : "Quản lý trực tiếp"));
            foreach (var s in access.Seniors()) list.Add(new Choice(s, "", "Quản lý chung"));
        }
        var seen = new HashSet<int>();
        return list.Where(x => x.EmpId != empId && access.Emp(x.EmpId) != null && !access.IsLeft(x.EmpId) && seen.Add(x.EmpId))
            .Select(x => x with { Name = access.Emp(x.EmpId)!.Name }).ToList();
    }

    public async Task<IReadOnlyList<Project>> ProjectsAsync() =>
        await db.Projects.AsNoTracking().Where(p => p.Status != "done").OrderBy(p => p.Id).ToListAsync();

    /// <summary>Code of every project, finished ones included, to label existing requests.</summary>
    public async Task<IReadOnlyDictionary<int, string>> ProjectCodesAsync() =>
        await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Code);

    public async Task SubmitAsync(int empId, DateTime day, TimeSpan from, TimeSpan to, int? projectId, int? approverId, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.DemandActive();
        var me = access.MeEmp();
        // Changed from the reference (DECISIONS 30): the employee files OT after doing it; nobody files on their behalf.
        access.Demand(empId == me, "Đơn OT do chính nhân viên gửi sau khi làm xong");
        if (to <= from) throw new InvalidOperationException("Giờ kết thúc phải sau giờ bắt đầu");
        var ctx = await att.RuleContextAsync();
        if (day.Date > ctx.Today) throw new InvalidOperationException("Chỉ gửi đơn OT cho ngày đã làm");
        if (ctx.Today > AttendanceRules.NextMonthDay(day, ctx.Settings.OtReqDay))
            throw new InvalidOperationException("Đã quá hạn gửi đơn OT cho tháng này");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do tăng ca");
        if (!access.IsAdmin() && await access.MonthLockedAsync(empId, day))
            throw new InvalidOperationException("Bảng công tháng này đã gửi và khoá");
        var choices = await ApproverChoicesAsync(empId, projectId);
        if (approverId != null && choices.All(c => c.EmpId != approverId) && !(access.Emp(approverId)?.IsAdmin ?? false))
            throw new InvalidOperationException("Người duyệt không hợp lệ");
        // DECISIONS 41: no approver chosen = Admin only (the reference defaulted to the first choice).

        var a = await db.Attendance.Include(x => x.Ot).FirstOrDefaultAsync(x => x.EmployeeId == empId && x.WorkDate == day.Date);
        if (a == null) { a = new Attendance { EmployeeId = empId, WorkDate = day.Date, UpdatedAt = DateTimeOffset.UtcNow }; db.Attendance.Add(a); }
        if (a.CheckIn == null)
            throw new InvalidOperationException("Ngày này chưa có giờ chấm công nên chưa tính được OT. Hãy chấm công hoặc sửa giờ ở Bảng công trước");
        if (a.CheckOut == null && AttendanceRules.Shift(day.Date, ctx) is { } sh)
        {
            // Not checked out yet: the OT window must lie outside office hours (no overlap with the shift).
            var s0 = TimeSpan.FromMinutes(sh.Start); var e0 = TimeSpan.FromMinutes(sh.End);
            if (from < e0 && to > s0)
                throw new InvalidOperationException($"Chưa chấm ra thì giờ OT phải ngoài giờ hành chính ({Fmt.Hm(s0)}–{Fmt.Hm(e0)}): bắt đầu từ {Fmt.Hm(e0)} trở đi");
        }
        // DECISIONS 36: with an OT punch pair the request may run to the OT check-out (open pair: no limit yet).
        var lastOut = a.OtIn != null ? a.OtOut : a.CheckOut;
        if (lastOut is { } outAt && to > outAt)
            throw new InvalidOperationException($"Giờ kết thúc OT không được sau giờ chấm ra ({Fmt.Hm(outAt)})");
        // A request already decided can be filed again (e.g. worked longer than first declared): it waits for approval again.
        var again = a.Ot != null;
        if (a.Ot == null) { a.Ot = new OtRequest { EmployeeId = empId, WorkDate = day.Date }; }
        var o = a.Ot;
        o.FromTime = from; o.ToTime = to; o.ProjectId = projectId;
        o.ApproverId = approverId; o.Reason = reason.Trim(); o.RequestedAt = DateTimeOffset.UtcNow;
        o.Status = "wait"; o.DecidedBy = null; o.DecidedAs = null; o.DecidedAt = null;
        var name = access.Emp(empId)!.Name;
        var text = $"{name} {(again ? "gửi lại đơn OT" : "gửi đơn OT")} {Fmt.Dmy(day)} {Fmt.Hm(from)}–{Fmt.Hm(to)} · {reason.Trim()}";
        db.OtFeed.Add(new OtFeed { Id = Guid.NewGuid(), Ym = Fmt.Ym(day), At = DateTimeOffset.UtcNow, ByEmp = me, Kind = "req", Ref = access.CodeOf(empId) + "|" + day.ToString("yyyy-MM-dd"), Text = text });
        // DECISIONS 41: Admins always get the request; the chosen approver too.
        foreach (var id in await DecidersAsync(empId, approverId, projectId))
            FeedService.Notify(db, id, me, "ot", text + ", chờ bạn duyệt", access.CodeOf(empId) + "|" + day.ToString("yyyy-MM-dd"));
        await db.SaveChangesAsync();
        await MonthCloseService.SyncReopenAsync(db, access, att, empId, day);
        Publish(empId, day, approverId);
    }

    /// <summary>Everyone who may decide (DECISIONS 41/42): active Admins, the chosen approver, the employee's managers
    /// (chain up + general managers) and the PM of the project; without the employee and people who left.</summary>
    private async Task<List<int>> DecidersAsync(int empId, int? approverId, int? projectId)
    {
        var to = access.Employees.Values.Where(e => e.IsAdmin).Select(e => e.Id).ToList();
        if (approverId is { } ap) to.Add(ap);
        to.AddRange(access.ChainUp(empId));
        to.AddRange(access.Seniors());
        if (projectId != null)
            to.AddRange(await db.Members.AsNoTracking().Where(m => m.ProjectId == projectId && m.RoleId == AppRoles.ProjectManager)
                .Select(m => m.UserId).ToListAsync());
        return to.Distinct().Where(x => x != empId && access.Emp(x) != null && !access.IsLeft(x)).ToList();
    }

    private HashSet<int> _myPmProjects = [];

    /// <summary>Projects where the signed-in user is PM (Người nắm chính); call before CanDecide.</summary>
    public async Task LoadDeciderScopeAsync()
    {
        await access.LoadAsync();
        var me = access.MeEmp();
        _myPmProjects = me == null ? [] : (await db.Members.AsNoTracking()
            .Where(m => m.UserId == me && m.RoleId == AppRoles.ProjectManager).Select(m => m.ProjectId).ToListAsync()).ToHashSet();
    }

    /// <summary>Only while waiting: the first decision settles it (DECISIONS 41). Who: Admin, the chosen approver,
    /// the employee's managers, the PM of the request's project (DECISIONS 42).</summary>
    public bool CanDecide(OtRequest o) =>
        o.EmployeeId != access.MeEmp() && o.Status == "wait" &&
        (access.IsAdmin() || o.ApproverId == access.MeEmp() || access.Manages(o.EmployeeId)
         || (o.ProjectId is { } p && _myPmProjects.Contains(p)));

    public async Task DecideAsync(int empId, DateTime day, bool approve, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var a = await db.Attendance.Include(x => x.Ot).FirstOrDefaultAsync(x => x.EmployeeId == empId && x.WorkDate == day.Date)
                ?? throw new InvalidOperationException("Không tìm thấy đơn OT");
        var o = a.Ot ?? throw new InvalidOperationException("Không tìm thấy đơn OT");
        await LoadDeciderScopeAsync();
        if (o.Status is "ok" or "no")
            throw new InvalidOperationException($"Đơn OT này đã được {access.Emp(o.DecidedBy)?.Name ?? "người khác"} xử lý");
        access.Demand(CanDecide(o), "Bạn không duyệt được đơn OT này");
        var ctx = await att.RuleContextAsync();
        if (AttendanceRules.OtInfo(AttendanceService.ToInput(a), ctx).Status == "exp")
            throw new InvalidOperationException("Lệnh OT đã hết hạn duyệt");
        if (!approve && string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do từ chối");
        var me = access.MeEmp();
        o.Status = approve ? "ok" : "no";
        o.DecidedBy = me;
        o.DecidedAs = access.IsAdmin() ? "Admin" : o.ApproverId == me ? "Người duyệt được chọn" : "Quản lý";
        o.DecidedAt = DateTimeOffset.UtcNow;
        var who = access.Emp(me)?.Name ?? "Admin";
        var name = access.Emp(empId)?.Name ?? "";
        var text = $"{who} {(approve ? "đã duyệt" : "từ chối")} OT {Fmt.Dmy(day)} của {name}{(approve ? "" : ": " + reason!.Trim())}";
        db.OtFeed.Add(new OtFeed { Id = Guid.NewGuid(), Ym = Fmt.Ym(day), At = DateTimeOffset.UtcNow, ByEmp = me, Kind = approve ? "ok" : "no", Ref = access.CodeOf(empId) + "|" + day.ToString("yyyy-MM-dd"), Text = text });
        FeedService.Notify(db, empId, me, approve ? "ot_ok" : "ot_no", text);
        foreach (var id in (await DecidersAsync(empId, o.ApproverId, o.ProjectId)).Where(x => x != me))
            FeedService.Notify(db, id, me, "ot", text + ", bạn không cần duyệt nữa", access.CodeOf(empId) + "|" + day.ToString("yyyy-MM-dd"));
        await db.SaveChangesAsync();
        await MonthCloseService.SyncReopenAsync(db, access, att, empId, day);
        Publish(empId, day, empId);
    }

    public async Task<IReadOnlyList<OtRow>> ListAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var ctx = await att.RuleContextAsync();
        var first = DateTime.Parse(ym + "-01");
        var last = first.AddMonths(1).AddDays(-1);
        var me = access.MeEmp();
        await LoadDeciderScopeAsync();
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => a.Ot != null && a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        return recs.Where(a => access.CanViewEmp(a.EmployeeId) || a.Ot!.ApproverId == me || CanDecide(a.Ot!)
                               || (a.Ot!.ProjectId is { } pp && _myPmProjects.Contains(pp)))
            .Select(a =>
            {
                var input = AttendanceService.ToInput(a);
                return new OtRow
                {
                    Req = a.Ot!, Rec = a, Calc = AttendanceRules.Calc(input, a.WorkDate, ctx),
                    Status = AttendanceRules.OtInfo(input, ctx).Status, CanDecide = CanDecide(a.Ot!),
                };
            })
            .OrderBy(r => r.Status == "wait" ? 0 : 1).ThenByDescending(r => r.Rec.WorkDate).ToList();
    }

    public async Task<IReadOnlyList<OtFeed>> FeedAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsMember());
        return await db.OtFeed.AsNoTracking().Where(f => f.Ym == ym).OrderByDescending(f => f.At).Take(200).ToListAsync();
    }

    /// <summary>
    /// Group OT like Group Off: one message per OT request (its latest "gửi đơn" item), the request's current state and the
    /// steps taken (gửi, duyệt / từ chối, chờ duyệt).
    /// </summary>
    public async Task<IReadOnlyList<OtMsg>> MessagesAsync(string ym)
    {
        var items = await FeedAsync(ym);
        var refs = items.Select(i => i.Ref).Where(r => r != null).Distinct().ToList();
        var keys = refs.Select(r => r!.Split('|')).Where(p => p.Length == 2 && DateTime.TryParse(p[1], out _))
            .Select(p => (Emp: IdOf(p[0]), Day: DateTime.Parse(p[1]).Date)).Where(k => k.Emp != null).ToList();
        var emps = keys.Select(k => k.Emp!.Value).Distinct().ToList();
        var days = keys.Select(k => k.Day).Distinct().ToList();
        var reqs = (await db.OtRequests.AsNoTracking().Where(o => emps.Contains(o.EmployeeId) && days.Contains(o.WorkDate)).ToListAsync())
            .ToDictionary(o => access.CodeOf(o.EmployeeId) + "|" + o.WorkDate.ToString("yyyy-MM-dd"));
        string Name(int? id) => id == null ? "Admin" : access.Emp(id)?.Name ?? "";
        int? IdOf(string code) => access.Employees.Values.FirstOrDefault(e => e.Code == code)?.Id;

        var list = new List<OtMsg>();
        foreach (var g in items.GroupBy(i => i.Ref ?? i.Id.ToString()))
        {
            var steps = g.OrderBy(i => i.At).ToList();
            var head = steps.LastOrDefault(i => i.Kind == "req") ?? steps[0];
            var req = reqs.GetValueOrDefault(g.Key);
            var empId = IdOf(g.Key.Split('|')[0]);
            var hist = new List<HistStep>();
            var lastDecision = steps.LastOrDefault(i => i.Kind is "ok" or "no");
            var sent = 0;
            foreach (var i in steps)
            {
                if (i.Kind == "req")
                    hist.Add(new HistStep("c", sent++ == 0 ? "Gửi đơn" : "Gửi lại đơn", Name(i.ByEmp) + (i.ByEmp != null && i.ByEmp != empId ? " (gửi hộ " + Name(empId) + ")" : ""), i.At));
                else if (i.Kind is "ok" or "no")
                    hist.Add(new HistStep(i.Kind == "ok" ? "o" : "n",
                        (i.Kind == "ok" ? "Duyệt" : "Từ chối") + (i == lastDecision && req?.DecidedAs is { } r ? " · " + r : ""), Name(i.ByEmp), i.At));
            }
            var status = req?.Status ?? (steps.LastOrDefault(i => i.Kind is "ok" or "no")?.Kind ?? "gone");
            if (status == "wait") hist.Add(new HistStep("w", "Chờ duyệt", req?.ApproverId != null ? Name(req.ApproverId) + " hoặc Admin" : "Admin", null));
            list.Add(new OtMsg(head, Name(head.ByEmp), status, hist));
        }
        return list.OrderByDescending(m => m.Msg.At).ToList();
    }

    private void Publish(int empId, DateTime day, int? to)
    {
        notifier.Publish(new ChangeEvent("ot_requests", empId, day.Date));
        notifier.Publish(new ChangeEvent("attendance", empId, day.Date));
        notifier.Publish(new ChangeEvent("notifications", null, null)); // several recipients (DECISIONS 41)
    }
}
