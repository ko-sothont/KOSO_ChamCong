using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed class LeaveForm
{
    public string EmployeeId { get; set; } = "";
    public string TypeCode { get; set; } = "P";
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string Part { get; set; } = "full";
    public string? Reason { get; set; }
    public string? ApproverId { get; set; }
}

public sealed record Choice(string EmpId, string Name, string As);

/// <summary>Leave requests: submit, approve / reject / revoke, Group Off feed.</summary>
public sealed class LeaveService(AppDbContext db, AccessService access, AttendanceService att, ChangeNotifier notifier)
{
    public static readonly Dictionary<string, string> PartNames = new() { ["full"] = "cả ngày", ["am"] = "buổi sáng", ["pm"] = "buổi chiều" };
    public static readonly Dictionary<string, string> StatusNames = new() { ["wait"] = "Chờ duyệt", ["ok"] = "Đã duyệt", ["no"] = "Từ chối", ["revoked"] = "Đã thu hồi" };

    /// <summary>Reference lApList: direct manager → upper managers → general managers → Admin; excludes self and left.</summary>
    public async Task<IReadOnlyList<Choice>> ApproverChoicesAsync(string empId)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var list = new List<Choice>();
        var chain = access.ChainUp(empId).Where(x => !access.IsGm(x)).ToList();
        for (var i = 0; i < chain.Count; i++)
            list.Add(new Choice(chain[i], "", access.IsPm(chain[i]) ? "PM" : i > 0 ? "Cấp trên" : "Quản lý trực tiếp"));
        foreach (var s in access.Seniors()) list.Add(new Choice(s, "", "Quản lý chung"));
        foreach (var a in access.Employees.Values.Where(e => e.IsAdmin).OrderBy(e => e.Sort)) list.Add(new Choice(a.Id, "", "Admin"));
        var seen = new HashSet<string>();
        return list.Where(x => x.EmpId != empId && !access.IsLeft(x.EmpId) && seen.Add(x.EmpId))
            .Select(x => x with { Name = access.Emp(x.EmpId)!.Name }).ToList();
    }

    public async Task<decimal> AnnualLeftAsync(string empId, int year)
    {
        var s = await db.CompanySettings.AsNoTracking().FirstAsync();
        var from = new DateTime(year, 1, 1);
        var to = new DateTime(year, 12, 31);
        var used = await db.LeaveRequests.Where(l => l.EmployeeId == empId && l.TypeCode == "P" && l.Status == "ok" && l.FromDate >= from && l.FromDate <= to)
            .SumAsync(l => (decimal?)l.Days) ?? 0;
        return s.AnnualLeaveDays - used;
    }

    public async Task<decimal> CountDaysAsync(DateTime from, DateTime to, string part)
    {
        var ctx = await att.RuleContextAsync();
        return AttendanceRules.LeaveDays(from, to, part, ctx).Sum(x => x.W);
    }

    public async Task<Guid> SubmitAsync(LeaveForm f)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        if (string.IsNullOrEmpty(f.EmployeeId)) f.EmployeeId = me ?? throw new InvalidOperationException("Chọn người nghỉ");
        access.Demand(f.EmployeeId == me || access.IsAdmin() || access.Manages(f.EmployeeId));
        var type = await db.LeaveTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Code == f.TypeCode && t.Active)
                   ?? throw new InvalidOperationException("Chọn loại nghỉ");
        if (f.To < f.From) throw new InvalidOperationException("Ngày kết thúc phải sau ngày bắt đầu");
        var part = f.From.Date == f.To.Date ? f.Part : "full";
        if (type.NeedNote && string.IsNullOrWhiteSpace(f.Reason)) throw new InvalidOperationException("Loại nghỉ này cần ghi rõ nội dung");
        var days = await CountDaysAsync(f.From, f.To, part);
        if (days <= 0) throw new InvalidOperationException("Khoảng ngày đã chọn không có ngày làm việc");
        if (type.MaxDays is { } mx && days > mx) throw new InvalidOperationException($"{type.Name}: tối đa {Fmt.Num(mx)} ngày mỗi lần");
        var overlap = await db.LeaveRequests.AnyAsync(l => l.EmployeeId == f.EmployeeId && (l.Status == "wait" || l.Status == "ok")
                                                          && l.FromDate <= f.To.Date && l.ToDate >= f.From.Date);
        if (overlap) throw new InvalidOperationException("Đã có đơn nghỉ trùng ngày");
        var choices = await ApproverChoicesAsync(f.EmployeeId);
        if (f.ApproverId != null && choices.All(c => c.EmpId != f.ApproverId)) throw new InvalidOperationException("Người duyệt không hợp lệ");
        var l = new LeaveRequest
        {
            Id = Guid.NewGuid(), EmployeeId = f.EmployeeId, TypeCode = type.Code, FromDate = f.From.Date, ToDate = f.To.Date,
            Part = part, Days = days, Reason = f.Reason?.Trim(), ApproverId = f.ApproverId ?? choices.FirstOrDefault()?.EmpId,
            CreatedBy = me, CreatedAt = DateTimeOffset.UtcNow,
        };
        db.LeaveRequests.Add(l);
        var name = access.Emp(f.EmployeeId)!.Name;
        FeedService.Notify(db, l.ApproverId, me, "leave", $"{name} xin nghỉ {type.Name} {Range(l)} ({Fmt.Num(days)} ngày), chờ bạn duyệt", l.Id.ToString());
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("leave_requests", f.EmployeeId, null));
        notifier.Publish(new ChangeEvent("notifications", l.ApproverId, null));
        return l.Id;
    }

    public static string Range(LeaveRequest l) =>
        l.FromDate == l.ToDate ? $"{Fmt.Dmy(l.FromDate)}{(l.Part != "full" ? " " + PartNames[l.Part] : "")}" : $"{Fmt.Dm(l.FromDate)}–{Fmt.Dmy(l.ToDate)}";

    /// <summary>Reference lCan: chosen approver, a manager of the employee, or Admin; never self.</summary>
    public bool CanDecide(LeaveRequest l) =>
        l.EmployeeId != access.MeEmp() && (access.IsAdmin() || l.ApproverId == access.MeEmp() || access.Manages(l.EmployeeId));

    public async Task<IReadOnlyList<LeaveRequest>> ListAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        var all = await db.LeaveRequests.AsNoTracking().OrderByDescending(l => l.CreatedAt).Take(300).ToListAsync();
        return all.Where(l => access.CanViewEmp(l.EmployeeId) || l.ApproverId == me).ToList();
    }

    public async Task<IReadOnlyList<GroupFeed>> GroupOffAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsMember());
        return await db.GroupFeed.AsNoTracking().OrderByDescending(x => x.At).Take(200).ToListAsync();
    }

    public async Task ApproveAsync(Guid id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var l = await db.LeaveRequests.FirstAsync(x => x.Id == id);
        access.Demand(CanDecide(l), "Bạn không duyệt được đơn này");
        if (l.Status != "wait") throw new InvalidOperationException("Đơn đã được xử lý");
        var ctx = await att.RuleContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var (day, _) in AttendanceRules.LeaveDays(l.FromDate, l.ToDate, l.Part, ctx))
        {
            var a = await db.Attendance.FirstOrDefaultAsync(x => x.EmployeeId == l.EmployeeId && x.WorkDate == day);
            if (a == null) { a = new Attendance { EmployeeId = l.EmployeeId, WorkDate = day }; db.Attendance.Add(a); }
            a.Status = l.TypeCode;
            a.LeavePart = l.Part;
            a.LeaveId = l.Id;
            a.UpdatedAt = DateTimeOffset.UtcNow;
            a.UpdatedBy = access.MeEmp();
        }
        Decide(l, "ok", null);
        var type = await db.LeaveTypes.AsNoTracking().FirstAsync(t => t.Code == l.TypeCode);
        var name = access.Emp(l.EmployeeId)?.Name ?? l.EmployeeId;
        db.GroupFeed.Add(new GroupFeed
        {
            Id = Guid.NewGuid(), At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Kind = "leave", Ref = l.Id.ToString(),
            Text = $"{name} nghỉ {type.Name} {Range(l)} ({Fmt.Num(l.Days)} ngày)",
        });
        FeedService.Notify(db, l.EmployeeId, access.MeEmp(), "leave_ok", $"Đơn nghỉ {type.Name} {Range(l)} đã được duyệt", l.Id.ToString());
        await db.SaveChangesAsync();
        await SyncMonthsAsync(l);
        await tx.CommitAsync();
        Publish(l);
    }

    public async Task RejectAsync(Guid id, string reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var l = await db.LeaveRequests.FirstAsync(x => x.Id == id);
        access.Demand(CanDecide(l), "Bạn không duyệt được đơn này");
        if (l.Status != "wait") throw new InvalidOperationException("Đơn đã được xử lý");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do từ chối");
        Decide(l, "no", reason.Trim());
        FeedService.Notify(db, l.EmployeeId, access.MeEmp(), "leave_no", $"Đơn nghỉ {Range(l)} bị từ chối: {reason.Trim()}", l.Id.ToString());
        await db.SaveChangesAsync();
        Publish(l);
    }

    /// <summary>Admin revokes an approved request; the attendance days are cleared.</summary>
    public async Task RevokeAsync(Guid id, string reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var l = await db.LeaveRequests.FirstAsync(x => x.Id == id);
        if (l.Status != "ok") throw new InvalidOperationException("Chỉ thu hồi được đơn đã duyệt");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cần ghi lý do thu hồi");
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var a in await db.Attendance.Where(x => x.LeaveId == l.Id).ToListAsync())
        {
            a.Status = null; a.LeavePart = null; a.LeaveId = null;
            a.UpdatedAt = DateTimeOffset.UtcNow; a.UpdatedBy = access.MeEmp();
        }
        Decide(l, "revoked", reason.Trim());
        FeedService.Notify(db, l.EmployeeId, access.MeEmp(), "leave_rv", $"Đơn nghỉ {Range(l)} đã bị thu hồi: {reason.Trim()}", l.Id.ToString());
        await db.SaveChangesAsync();
        await SyncMonthsAsync(l);
        await tx.CommitAsync();
        Publish(l);
    }

    /// <summary>Closed rows follow the change while the month is reopened for the employee (syncReopen).</summary>
    private async Task SyncMonthsAsync(LeaveRequest l)
    {
        for (var m = new DateTime(l.FromDate.Year, l.FromDate.Month, 1); m <= l.ToDate; m = m.AddMonths(1))
            await MonthCloseService.SyncReopenAsync(db, access, att, l.EmployeeId, m);
    }

    private void Decide(LeaveRequest l, string status, string? reason)
    {
        var me = access.MeEmp();
        l.Status = status;
        l.DecidedBy = me;
        l.DecidedAs = access.IsAdmin() ? "Admin" : l.ApproverId == me ? "Người duyệt được chọn" : "Quản lý";
        l.DecidedAt = DateTimeOffset.UtcNow;
        l.DecidedReason = reason;
    }

    private void Publish(LeaveRequest l)
    {
        notifier.Publish(new ChangeEvent("leave_requests", l.EmployeeId, null));
        notifier.Publish(new ChangeEvent("attendance", l.EmployeeId, null));
        notifier.Publish(new ChangeEvent("notifications", l.EmployeeId, null));
    }
}
