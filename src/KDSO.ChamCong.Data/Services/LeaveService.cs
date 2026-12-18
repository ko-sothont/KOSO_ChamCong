using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed class LeaveForm
{
    public int EmployeeId { get; set; }
    public string TypeCode { get; set; } = "P";
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string Part { get; set; } = "full";
    /// <summary>Nghỉ điều chỉnh on one day: time range (Part = "hours").</summary>
    public TimeOnly? FromTime { get; set; }
    public TimeOnly? ToTime { get; set; }
    public string? Reason { get; set; }
    public int? ApproverId { get; set; }
}

public sealed record Choice(int EmpId, string Name, string As);

/// <summary>Annual leave of one year: Left = Quota − Used (approved); Pending is waiting for approval.</summary>
public sealed record AnnualBalance(decimal Quota, decimal Used, decimal Pending)
{
    public decimal Left => Quota - Used;
}

/// <summary>One line of a leave request history (reference lHist): Kind c/o/n/w.</summary>
public sealed record HistStep(string Kind, string Label, string Who, DateTimeOffset? At);

/// <summary>A Group Off message with its author name, month (grouping) and request history.</summary>
public sealed record OffMsg(GroupFeed Msg, string ByName, DateTime Month, IReadOnlyList<HistStep> Hist);

/// <summary>Leave requests: submit, approve / reject / revoke, Group Off feed.</summary>
public sealed class LeaveService(AppDbContext db, AccessService access, AttendanceService att, ChangeNotifier notifier)
{
    public static readonly Dictionary<string, string> PartNames = new() { ["full"] = "cả ngày", ["am"] = "buổi sáng", ["pm"] = "buổi chiều" };
    public static readonly Dictionary<string, string> StatusNames = new() { ["wait"] = "Chờ duyệt", ["ok"] = "Đã duyệt", ["no"] = "Từ chối", ["revoked"] = "Đã thu hồi" };

    /// <summary>Reference lApList: direct manager → upper managers → general managers → Admin; excludes self and left.</summary>
    public async Task<IReadOnlyList<Choice>> ApproverChoicesAsync(int empId)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        return Choices(empId);
    }

    /// <summary>Reference lApList (no database access; access must be loaded).</summary>
    private List<Choice> Choices(int empId) => Choices(access, empId);

    internal static List<Choice> Choices(AccessService access, int empId)
    {
        var list = new List<Choice>();
        var chain = access.ChainUp(empId).Where(x => !access.IsGm(x)).ToList();
        for (var i = 0; i < chain.Count; i++)
            list.Add(new Choice(chain[i], "", access.IsPm(chain[i]) ? "PM" : i > 0 ? "Cấp trên" : "Quản lý trực tiếp"));
        foreach (var s in access.Seniors()) list.Add(new Choice(s, "", "Quản lý chung"));
        foreach (var a in access.Employees.Values.Where(e => e.IsAdmin).OrderBy(e => e.Sort)) list.Add(new Choice(a.Id, "", "Admin"));
        var seen = new HashSet<int>();
        return list.Where(x => x.EmpId != empId && !access.IsLeft(x.EmpId) && seen.Add(x.EmpId))
            .Select(x => x with { Name = access.Emp(x.EmpId)!.Name }).ToList();
    }

    public async Task<decimal> AnnualLeftAsync(int empId, int year) => (await AnnualBalanceAsync(empId, year)).Left;

    /// <summary>Reference balOf: quota, approved days (Used) and waiting days (Pending) of annual leave in a year.</summary>
    public async Task<AnnualBalance> AnnualBalanceAsync(int empId, int year)
    {
        var s = await db.CompanySettings.AsNoTracking().FirstAsync();
        var from = new DateTime(year, 1, 1);
        var to = new DateTime(year, 12, 31);
        var rows = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == empId && l.TypeCode == "P" && (l.Status == "ok" || l.Status == "wait") && l.FromDate >= from && l.FromDate <= to)
            .GroupBy(l => l.Status).Select(g => new { g.Key, Days = g.Sum(l => l.Days) }).ToListAsync();
        return new AnnualBalance(s.AnnualLeaveDays,
            rows.FirstOrDefault(r => r.Key == "ok")?.Days ?? 0,
            rows.FirstOrDefault(r => r.Key == "wait")?.Days ?? 0);
    }

    /// <summary>Company rule: a leave must be filed at least <see cref="NoticeDays"/> working days ahead
    /// (working days after today, up to and including the first day off). Only a warning, the request still goes.</summary>
    public const int NoticeDays = 2;

    public static bool IsLateNotice(DateTime today, DateTime from, Func<DateTime, bool> isWorkDay)
    {
        var n = 0;
        for (var d = today.Date.AddDays(1); d <= from.Date && n < NoticeDays; d = d.AddDays(1))
            if (isWorkDay(d)) n++;
        return n < NoticeDays;
    }

    public async Task<bool> IsLateNoticeAsync(DateTime from)
    {
        var ctx = await att.RuleContextAsync();
        return IsLateNotice(ctx.Today, from, d => AttendanceRules.LeaveDays(d, d, "full", ctx).Sum(x => x.W) > 0);
    }

    public async Task<decimal> CountDaysAsync(DateTime from, DateTime to, string part)
    {
        var ctx = await att.RuleContextAsync();
        return AttendanceRules.LeaveDays(from, to, part, ctx).Sum(x => x.W);
    }

    public async Task<decimal> CountHoursAsync(DateTime day, TimeOnly from, TimeOnly to) =>
        to <= from ? 0 : AttendanceRules.NegRange(day.Date, from.ToTimeSpan(), to.ToTimeSpan(), await att.RuleContextAsync());

    public async Task<Guid> SubmitAsync(LeaveForm f)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        if (f.EmployeeId == 0) f.EmployeeId = me ?? throw new InvalidOperationException("Chọn người nghỉ");
        access.Demand(f.EmployeeId == me || access.IsAdmin() || access.Manages(f.EmployeeId));
        var type = await db.LeaveTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Code == f.TypeCode && t.Active)
                   ?? throw new InvalidOperationException("Chọn loại nghỉ");
        if (f.To < f.From) throw new InvalidOperationException("Ngày kết thúc phải sau ngày bắt đầu");
        var part = f.From.Date == f.To.Date ? f.Part : "full";
        // DECISIONS 32: half a day off is only "Nghỉ điều chỉnh" (negative hours); every other type is whole days.
        if (part != "full" && !type.Negative)
            throw new InvalidOperationException("Nghỉ nửa ngày chỉ dùng loại Nghỉ điều chỉnh. Các loại nghỉ khác tính cả ngày");
        // DECISIONS 34: Nghỉ điều chỉnh on one day is chosen by time range; Days then holds the hours.
        decimal? hours = null;
        if (part == "hours")
        {
            if (f.FromTime is not { } ft || f.ToTime is not { } tt) throw new InvalidOperationException("Chọn giờ bắt đầu và giờ kết thúc nghỉ");
            if (tt <= ft) throw new InvalidOperationException("Giờ kết thúc nghỉ phải sau giờ bắt đầu");
            hours = AttendanceRules.NegRange(f.From.Date, ft.ToTimeSpan(), tt.ToTimeSpan(), await att.RuleContextAsync());
            if (hours <= 0) throw new InvalidOperationException("Khoảng giờ đã chọn không nằm trong giờ làm của ca");
        }
        if (string.IsNullOrWhiteSpace(f.Reason)) throw new InvalidOperationException("Nhập lý do nghỉ");
        var days = hours ?? await CountDaysAsync(f.From, f.To, part);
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
            Part = part, FromTime = hours != null ? f.FromTime!.Value.ToTimeSpan() : null, ToTime = hours != null ? f.ToTime!.Value.ToTimeSpan() : null, Days = days, Reason = f.Reason?.Trim(), ApproverId = f.ApproverId ?? choices.FirstOrDefault()?.EmpId,
            CreatedBy = me, CreatedAt = DateTimeOffset.UtcNow,
        };
        db.LeaveRequests.Add(l);
        var name = access.Emp(f.EmployeeId)!.Name;
        FeedService.Notify(db, l.ApproverId, me, "leave", $"{name} xin nghỉ {type.Name} {Range(l)} ({Amount(l)}), chờ bạn duyệt", l.Id.ToString());
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("leave_requests", f.EmployeeId, null));
        notifier.Publish(new ChangeEvent("notifications", l.ApproverId, null));
        return l.Id;
    }

    public static string Range(LeaveRequest l) =>
        // Reference lRange.
        l.FromDate == l.ToDate ? $"{Fmt.LongDate(l.FromDate)}{(l.Part == "hours" ? $" · {Fmt.Hm(l.FromTime)}–{Fmt.Hm(l.ToTime)}" : l.Part != "full" ? " · " + PartNames[l.Part] : "")}" : $"{Fmt.Dm(l.FromDate)} – {Fmt.LongDate(l.ToDate)}";

    /// <summary>"1,5 giờ" for a Nghỉ điều chỉnh by time range, otherwise "1 ngày".</summary>
    public static string Amount(LeaveRequest l) => l.Part == "hours" ? $"{Fmt.Num(l.Days)} giờ" : $"{Fmt.Num(l.Days)} ngày";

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

    /// <summary>Group Off messages, newest first, each with its leave request history (reference fmsg + lHist).</summary>
    public async Task<IReadOnlyList<OffMsg>> GroupOffAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsMember());
        var feed = await db.GroupFeed.AsNoTracking().OrderByDescending(x => x.At).Take(300).ToListAsync();
        var ids = feed.Select(x => Guid.TryParse(x.Ref, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        var leaves = await db.LeaveRequests.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id.ToString());
        return feed.Select(m =>
        {
            var l = m.Ref != null ? leaves.GetValueOrDefault(m.Ref) : null;
            var day = l?.FromDate ?? m.At.ToOffset(Vn).Date;
            return new OffMsg(m, Who(m.ByEmp), new DateTime(day.Year, day.Month, 1), l == null ? [] : History(l, feed));
        }).ToList();
    }

    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    /// <summary>Reference lHist: created, then approved / rejected, revoked, or waiting.</summary>
    private List<HistStep> History(LeaveRequest l, IReadOnlyList<GroupFeed> feed)
    {
        var cb = l.CreatedBy ?? l.EmployeeId;
        var h = new List<HistStep> { new("c", "Tạo đơn", Who(cb) + (cb != l.EmployeeId ? $" (tạo hộ {access.Emp(l.EmployeeId)?.Name ?? ""})" : ""), l.CreatedAt) };
        switch (l.Status)
        {
            case "ok" or "no":
                var who = Who(l.DecidedBy);
                h.Add(new(l.Status == "no" ? "n" : "o", l.Status == "no" ? "Từ chối" : "Duyệt",
                    who + (l.DecidedAs != null && l.DecidedAs != who ? " · " + l.DecidedAs : ""), l.DecidedAt));
                break;
            case "revoked":
                // The revoke overwrote the decision fields; the approval is still in the feed.
                if (feed.FirstOrDefault(x => x.Ref == l.Id.ToString() && x.Kind == "leave") is { } ok)
                    h.Add(new("o", "Duyệt", Who(ok.ByEmp), ok.At));
                h.Add(new("n", "Thu hồi", Who(l.DecidedBy), l.DecidedAt));
                break;
            case "wait":
                h.Add(new("w", "Chờ duyệt", access.Emp(l.ApproverId) is { } ap ? "Người duyệt: " + ap.Name : "", null));
                break;
        }
        return h;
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
            a.LeaveFrom = l.FromTime;
            a.LeaveTo = l.ToTime;
            a.LeaveId = l.Id;
            a.UpdatedAt = DateTimeOffset.UtcNow;
            a.UpdatedBy = access.MeEmp();
        }
        Decide(l, "ok", null);
        var type = await db.LeaveTypes.AsNoTracking().FirstAsync(t => t.Code == l.TypeCode);
        var name = access.Emp(l.EmployeeId)?.Name ?? "";
        db.GroupFeed.Add(new GroupFeed
        {
            Id = Guid.NewGuid(), At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Kind = "leave", Ref = l.Id.ToString(),
            // Reference: "… (n ngày): lý do. Duyệt bởi X, quản lý trực tiếp."
            Text = $"{name} nghỉ {type.Name} {Range(l)} ({Amount(l)}){(string.IsNullOrWhiteSpace(l.Reason) ? "" : ": " + l.Reason)}. Duyệt bởi {Who(l.DecidedBy)}{(l.DecidedAs == "Admin cao nhất" ? "" : ", " + l.DecidedAs!.ToLowerInvariant())}.",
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

    /// <summary>DECISIONS 62: whoever created the request (or the person on leave) may withdraw it while it still waits.</summary>
    public bool CanWithdraw(LeaveRequest l) =>
        l.Status == "wait" && access.MeEmp() is { } me && ((l.CreatedBy ?? l.EmployeeId) == me || l.EmployeeId == me);

    /// <summary>DECISIONS 62: withdraw a waiting request. No attendance rows exist yet; the approver is told.</summary>
    public async Task WithdrawAsync(Guid id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var l = await db.LeaveRequests.FirstAsync(x => x.Id == id);
        if (l.Status != "wait") throw new InvalidOperationException("Đơn đã được xử lý, không thu hồi được nữa");
        access.Demand(CanWithdraw(l), "Chỉ người tạo đơn mới thu hồi được");
        var me = access.MeEmp();
        l.Status = "revoked";
        l.DecidedBy = me;
        l.DecidedAs = "Người tạo đơn";
        l.DecidedAt = DateTimeOffset.UtcNow;
        l.DecidedReason = "Người tạo đơn tự thu hồi";
        var type = await db.LeaveTypes.AsNoTracking().FirstAsync(t => t.Code == l.TypeCode);
        if (l.ApproverId != me)
            FeedService.Notify(db, l.ApproverId, me, "leave_wd",
                $"{access.Emp(l.EmployeeId)?.Name ?? ""} đã thu hồi đơn nghỉ {type.Name} {Range(l)}, không cần duyệt nữa", l.Id.ToString());
        await db.SaveChangesAsync();
        Publish(l);
        notifier.Publish(new ChangeEvent("notifications", l.ApproverId, null));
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
            a.Status = null; a.LeavePart = null; a.LeaveFrom = null; a.LeaveTo = null; a.LeaveId = null;
            a.UpdatedAt = DateTimeOffset.UtcNow; a.UpdatedBy = access.MeEmp();
        }
        Decide(l, "revoked", reason.Trim());
        var rvType = await db.LeaveTypes.AsNoTracking().FirstAsync(t => t.Code == l.TypeCode);
        db.GroupFeed.Add(new GroupFeed
        {
            Id = Guid.NewGuid(), At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Kind = "undo", Ref = l.Id.ToString(),
            Text = $"{access.Emp(l.EmployeeId)?.Name ?? ""} không nghỉ {rvType.Name} {Range(l)} nữa, đơn đã bị thu hồi.",
        });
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

    /// <summary>Reference lWho.</summary>
    public string Who(int? empId) => empId == null ? "Admin cao nhất" : access.Emp(empId)?.Name ?? "";

    /// <summary>Role the decider acts as (reference lCan: lApList role, else Quản lý chung / Admin / Admin cao nhất).</summary>
    private string Role(LeaveRequest l)
    {
        var me = access.MeEmp();
        if (me != null)
        {
            var c = Choices(l.EmployeeId).FirstOrDefault(x => x.EmpId == me);
            if (c != null && (l.ApproverId == me || l.ApproverId == null || access.Emp(l.ApproverId) == null)) return c.As;
            if (access.IsSenior()) return "Quản lý chung";
            if (access.IsAdmin()) return "Admin";
            if (c != null) return c.As;
        }
        return access.IsOwner() ? "Admin cao nhất" : "Quản lý";
    }

    private void Decide(LeaveRequest l, string status, string? reason)
    {
        var me = access.MeEmp();
        var role = Role(l);
        l.Status = status;
        l.DecidedBy = me;
        l.DecidedAs = role;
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
