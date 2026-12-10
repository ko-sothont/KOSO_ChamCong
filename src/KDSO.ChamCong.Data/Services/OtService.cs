using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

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
    public async Task<IReadOnlyList<Choice>> ApproverChoicesAsync(string empId, string? projectId)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var list = new List<Choice>();
        if (!string.IsNullOrEmpty(projectId))
            foreach (var pm in await db.ProjectManagers.Where(p => p.ProjectId == projectId).Select(p => p.EmployeeId).ToListAsync())
                list.Add(new Choice(pm, "", "Người nắm chính " + projectId));
        if (list.Count == 0)
        {
            var chain = access.ChainUp(empId).Where(x => !access.IsGm(x)).ToList();
            for (var i = 0; i < chain.Count; i++)
                list.Add(new Choice(chain[i], "", access.IsPm(chain[i]) ? "PM" : i > 0 ? "Cấp trên" : "Quản lý trực tiếp"));
            foreach (var s in access.Seniors()) list.Add(new Choice(s, "", "Quản lý chung"));
        }
        var seen = new HashSet<string>();
        return list.Where(x => x.EmpId != empId && access.Emp(x.EmpId) != null && !access.IsLeft(x.EmpId) && seen.Add(x.EmpId))
            .Select(x => x with { Name = access.Emp(x.EmpId)!.Name }).ToList();
    }

    public async Task<IReadOnlyList<Project>> ProjectsAsync() =>
        await db.Projects.AsNoTracking().Where(p => p.Status != "done").OrderBy(p => p.Id).ToListAsync();

    public async Task SubmitAsync(string empId, DateTime day, TimeSpan from, TimeSpan to, string? projectId, string? approverId, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        access.Demand(empId == me || access.IsAdmin(), "Bạn chỉ gửi lệnh OT cho chính mình");
        if (to <= from) throw new InvalidOperationException("Giờ kết thúc phải sau giờ bắt đầu");
        var ctx = await att.RuleContextAsync();
        if (day.Date > ctx.Today) throw new InvalidOperationException("Chỉ gửi lệnh OT cho ngày đã làm");
        if (ctx.Today > AttendanceRules.NextMonthDay(day, ctx.Settings.OtReqDay))
            throw new InvalidOperationException("Đã quá hạn gửi lệnh OT cho tháng này");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do tăng ca");
        if (!access.IsAdmin() && await access.MonthLockedAsync(empId, day))
            throw new InvalidOperationException("Bảng công tháng này đã gửi và khoá");
        var choices = await ApproverChoicesAsync(empId, projectId);
        if (approverId != null && choices.All(c => c.EmpId != approverId) && !(access.Emp(approverId)?.IsAdmin ?? false))
            throw new InvalidOperationException("Người duyệt không hợp lệ");
        approverId ??= choices.FirstOrDefault()?.EmpId;

        var a = await db.Attendance.Include(x => x.Ot).FirstOrDefaultAsync(x => x.EmployeeId == empId && x.WorkDate == day.Date);
        if (a == null) { a = new Attendance { EmployeeId = empId, WorkDate = day.Date, UpdatedAt = DateTimeOffset.UtcNow }; db.Attendance.Add(a); }
        if (a.Ot is { Status: "ok" }) throw new InvalidOperationException("Lệnh OT ngày này đã được duyệt");
        if (a.Ot == null) { a.Ot = new OtRequest { EmployeeId = empId, WorkDate = day.Date }; }
        var o = a.Ot;
        o.FromTime = from; o.ToTime = to; o.ProjectId = string.IsNullOrEmpty(projectId) ? null : projectId;
        o.ApproverId = approverId; o.Reason = reason.Trim(); o.RequestedAt = DateTimeOffset.UtcNow;
        o.Status = "wait"; o.DecidedBy = null; o.DecidedAs = null; o.DecidedAt = null;
        var name = access.Emp(empId)!.Name;
        var text = $"{name} gửi lệnh OT {Fmt.Dmy(day)} {Fmt.Hm(from)}–{Fmt.Hm(to)} · {reason.Trim()}";
        db.OtFeed.Add(new OtFeed { Id = Guid.NewGuid(), Ym = Fmt.Ym(day), At = DateTimeOffset.UtcNow, ByEmp = me, Kind = "req", Ref = empId + "|" + day.ToString("yyyy-MM-dd"), Text = text });
        FeedService.Notify(db, approverId, me, "ot", text + ", chờ bạn duyệt", empId + "|" + day.ToString("yyyy-MM-dd"));
        await db.SaveChangesAsync();
        await MonthCloseService.SyncReopenAsync(db, access, att, empId, day);
        Publish(empId, day, approverId);
    }

    public bool CanDecide(OtRequest o) =>
        o.EmployeeId != access.MeEmp() &&
        (access.IsAdmin() || o.ApproverId == access.MeEmp() || access.Manages(o.EmployeeId));

    public async Task DecideAsync(string empId, DateTime day, bool approve, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var a = await db.Attendance.Include(x => x.Ot).FirstOrDefaultAsync(x => x.EmployeeId == empId && x.WorkDate == day.Date)
                ?? throw new InvalidOperationException("Không tìm thấy lệnh OT");
        var o = a.Ot ?? throw new InvalidOperationException("Không tìm thấy lệnh OT");
        access.Demand(CanDecide(o), "Bạn không duyệt được lệnh OT này");
        var ctx = await att.RuleContextAsync();
        if (AttendanceRules.OtInfo(AttendanceService.ToInput(a), ctx).Status == "exp")
            throw new InvalidOperationException("Lệnh OT đã hết hạn duyệt");
        if (!approve && string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do từ chối");
        var me = access.MeEmp();
        o.Status = approve ? "ok" : "no";
        o.DecidedBy = me ?? "owner";
        o.DecidedAs = access.IsAdmin() ? "Admin" : o.ApproverId == me ? "Người duyệt được chọn" : "Quản lý";
        o.DecidedAt = DateTimeOffset.UtcNow;
        var who = access.Emp(me)?.Name ?? "Admin";
        var name = access.Emp(empId)?.Name ?? empId;
        var text = $"{who} {(approve ? "đã duyệt" : "từ chối")} OT {Fmt.Dmy(day)} của {name}{(approve ? "" : ": " + reason!.Trim())}";
        db.OtFeed.Add(new OtFeed { Id = Guid.NewGuid(), Ym = Fmt.Ym(day), At = DateTimeOffset.UtcNow, ByEmp = me, Kind = approve ? "ok" : "no", Ref = empId + "|" + day.ToString("yyyy-MM-dd"), Text = text });
        FeedService.Notify(db, empId, me, approve ? "ot_ok" : "ot_no", text);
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
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => a.Ot != null && a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        return recs.Where(a => access.CanViewEmp(a.EmployeeId) || a.Ot!.ApproverId == me)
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

    private void Publish(string empId, DateTime day, string? to)
    {
        notifier.Publish(new ChangeEvent("ot_requests", empId, day.Date));
        notifier.Publish(new ChangeEvent("attendance", empId, day.Date));
        notifier.Publish(new ChangeEvent("notifications", to, null));
    }
}
