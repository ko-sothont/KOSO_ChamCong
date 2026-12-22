using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>Đơn OT: the employee files it after the work (DECISIONS 30), a manager approves (SQL Server LocalDB).</summary>
public sealed class OtSubmitTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_ot_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(7)));
    private static readonly DateTime Yesterday = new(2026, 12, 10), Today = new(2026, 12, 11);

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    private sealed class User(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private OtService As(string empId)
    {
        var access = new AccessService(Db(), new User(empId.ToLowerInvariant() + "@t.local"), new VnClock(_time));
        var notifier = new ChangeNotifier();
        return new OtService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
    }

    private static TimeSpan T(string s) => TimeSpan.Parse(s);

    public async Task InitializeAsync()
    {
        await using var db = Db();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        db.Employees.AddRange(
            new Employee { Id = E("NV001"), Code = "NV001", Name = "Quản trị", Email = "nv001@t.local", IsAdmin = true, Sort = 1, JoinDate = new DateTime(2025, 1, 1) },
            new Employee { Id = E("NV002"), Code = "NV002", Name = "Quản lý", Email = "nv002@t.local", Sort = 2, JoinDate = new DateTime(2025, 1, 1) },
            new Employee { Id = E("NV003"), Code = "NV003", Name = "Nhân viên A", Email = "nv003@t.local", ManagerId = E("NV002"), Sort = 3, JoinDate = new DateTime(2025, 1, 1) });
        await db.SaveWithIdsAsync("users");
        db.Attendance.AddRange(
            new Attendance { EmployeeId = E("NV003"), WorkDate = Yesterday, CheckIn = T("08:00"), CheckOut = T("20:30") },
            new Attendance { EmployeeId = E("NV003"), WorkDate = Today, CheckIn = T("08:00") });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Half_day_off_is_only_adjustment_leave()
    {
        var access = new AccessService(Db(), new User("nv003@t.local"), new VnClock(_time));
        var notifier = new ChangeNotifier();
        var leave = new LeaveService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
        var day = new DateTime(2026, 12, 15);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            leave.SubmitAsync(new LeaveForm { TypeCode = "P", From = day, To = day, Part = "am" }));
        Assert.Contains("Nghỉ điều chỉnh", ex.Message);
        await leave.SubmitAsync(new LeaveForm { TypeCode = "R", From = day, To = day, Part = "am", Reason = "việc riêng" });
    }

    [Fact]
    public async Task Leave_without_reason_is_refused()
    {
        var access = new AccessService(Db(), new User("nv003@t.local"), new VnClock(_time));
        var notifier = new ChangeNotifier();
        var leave = new LeaveService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
        var day = new DateTime(2026, 12, 21);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            leave.SubmitAsync(new LeaveForm { TypeCode = "P", From = day, To = day, Reason = "   " }));
        Assert.Equal("Nhập lý do nghỉ", ex.Message);
        Assert.False(Db().LeaveRequests.Any());
    }

    [Fact]
    public async Task Annual_balance_splits_used_and_pending()
    {
        LeaveService Svc(string emp)
        {
            var access = new AccessService(Db(), new User(emp.ToLowerInvariant() + "@t.local"), new VnClock(_time));
            var notifier = new ChangeNotifier();
            return new LeaveService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
        }
        // 21/12/2026 is a Monday: one approved day, then two waiting days.
        var ok = await Svc("NV003").SubmitAsync(new LeaveForm { TypeCode = "P", From = new(2026, 12, 21), To = new(2026, 12, 21), Reason = "việc nhà" });
        await Svc("NV002").ApproveAsync(ok);
        await Svc("NV003").SubmitAsync(new LeaveForm { TypeCode = "P", From = new(2026, 12, 22), To = new(2026, 12, 23), Reason = "về quê" });

        var b = await Svc("NV003").AnnualBalanceAsync(E("NV003"), 2026);
        Assert.Equal(12m, b.Quota);
        Assert.Equal(1m, b.Used);
        Assert.Equal(2m, b.Pending);
        Assert.Equal(11m, b.Left);
    }

    [Fact]
    public async Task Creator_withdraws_a_waiting_request_only()
    {
        LeaveService Svc(string emp)
        {
            var access = new AccessService(Db(), new User(emp.ToLowerInvariant() + "@t.local"), new VnClock(_time));
            var notifier = new ChangeNotifier();
            return new LeaveService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
        }
        var id = await Svc("NV003").SubmitAsync(new LeaveForm { TypeCode = "P", From = new(2026, 12, 22), To = new(2026, 12, 23), Reason = "về quê" });
        async Task<bool> Can(string emp) { var s = Svc(emp); await s.ListAsync(); return s.CanWithdraw(Db().LeaveRequests.Single(x => x.Id == id)); }
        Assert.True(await Can("NV003"));
        Assert.False(await Can("NV002"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Svc("NV002").WithdrawAsync(id));

        await Svc("NV003").WithdrawAsync(id);
        var l = Db().LeaveRequests.Single(x => x.Id == id);
        Assert.Equal("revoked", l.Status);
        Assert.Equal(E("NV003"), l.DecidedBy);
        Assert.Equal(0m, (await Svc("NV003").AnnualBalanceAsync(E("NV003"), 2026)).Pending);
        Assert.Contains(Db().Notifications.ToList(), n => n.ToEmp == E("NV002") && n.Kind == "leave_wd");
        // Already handled: cannot withdraw again; an approved request is only revoked by Admin.
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc("NV003").WithdrawAsync(id));
        var ok = await Svc("NV003").SubmitAsync(new LeaveForm { TypeCode = "P", From = new(2026, 12, 28), To = new(2026, 12, 28), Reason = "x" });
        await Svc("NV002").ApproveAsync(ok);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc("NV003").WithdrawAsync(ok));
    }

    [Fact]
    public async Task Todays_hours_cannot_be_edited_to_a_time_still_ahead()
    {
        AttendanceService Att(string emp)
        {
            var access = new AccessService(Db(), new User(emp.ToLowerInvariant() + "@t.local"), new VnClock(_time));
            return new AttendanceService(Db(), access, new ChangeNotifier());
        }
        // Now is 11/12/2026 10:00. Leaving at 17:30 today has not happened yet.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Att("NV003").EditAsync(E("NV003"), Today, T("08:00"), T("17:30"), "về muộn"));
        Assert.Contains("17:30", ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Att("NV001").ProxyAsync(E("NV003"), Today, T("08:00"), T("17:30"), "hộ"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Att("NV003").EditAsync(E("NV003"), Today, T("10:30"), null, "x"));
        Assert.Null(Db().Attendance.Single(a => a.EmployeeId == E("NV003") && a.WorkDate == Today).CheckOut);
        // Times already past are fine today; yesterday any time is fine.
        await Att("NV003").EditAsync(E("NV003"), Today, T("08:00"), T("09:30"), "ra sớm");
        await Att("NV003").EditAsync(E("NV003"), Yesterday, T("08:00"), T("17:30"), "sửa hôm qua");
    }

    [Fact]
    public void Late_notice_needs_two_working_days_ahead()
    {
        // Wednesday 16/12/2026: Thu 17 and Fri 18 are the two working days, so Fri is on time, Thu is late.
        var today = new DateTime(2026, 12, 16);
        bool Work(DateTime d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        Assert.True(LeaveService.IsLateNotice(today, new(2026, 12, 17), Work));
        Assert.False(LeaveService.IsLateNotice(today, new(2026, 12, 18), Work));
        // Friday 18/12 → Monday 21 has only one working day ahead; Tuesday 22 has two.
        Assert.True(LeaveService.IsLateNotice(new(2026, 12, 18), new(2026, 12, 21), Work));
        Assert.False(LeaveService.IsLateNotice(new(2026, 12, 18), new(2026, 12, 22), Work));
    }

    [Fact]
    public async Task Adjustment_leave_by_time_range_counts_those_hours()
    {
        LeaveService Svc(string emp)
        {
            var access = new AccessService(Db(), new User(emp.ToLowerInvariant() + "@t.local"), new VnClock(_time));
            var notifier = new ChangeNotifier();
            return new LeaveService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
        }
        var day = new DateTime(2026, 12, 16);
        Assert.Equal(1.5m, await Svc("NV003").CountHoursAsync(day, new(16, 0), new(17, 30)));
        // 11:00–14:30 crosses the 12:00–13:30 lunch: 3,5 h − 1,5 h = 2 h.
        Assert.Equal(2m, await Svc("NV003").CountHoursAsync(day, new(11, 0), new(14, 30)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc("NV003").SubmitAsync(new LeaveForm
            { TypeCode = "R", From = day, To = day, Part = "hours", FromTime = new(18, 0), ToTime = new(19, 0), Reason = "x" }));

        var id = await Svc("NV003").SubmitAsync(new LeaveForm
            { TypeCode = "R", From = day, To = day, Part = "hours", FromTime = new(16, 0), ToTime = new(17, 30), Reason = "việc riêng" });
        var l = Db().LeaveRequests.Single(x => x.Id == id);
        Assert.Equal(1.5m, l.Days);
        Assert.Contains("16:00–17:30", LeaveService.Range(l));
        Assert.Equal("1,5 giờ", LeaveService.Amount(l));

        await Svc("NV002").ApproveAsync(id);
        var a = Db().Attendance.Single(x => x.EmployeeId == E("NV003") && x.WorkDate == day);
        Assert.Equal(new TimeSpan(16, 0, 0), a.LeaveFrom);
        a.CheckIn = new TimeSpan(8, 0, 0); a.CheckOut = new TimeSpan(16, 0, 0);
        var ctx = await new AttendanceService(Db(), new AccessService(Db(), new User("nv003@t.local"), new VnClock(_time)), new ChangeNotifier()).RuleContextAsync();
        var c = AttendanceRules.Calc(AttendanceService.ToInput(a), day, ctx)!;
        Assert.Equal(1.5m, c.Neg);
        Assert.Equal(1m, c.Cong + c.Lv); // worked part + adjusted part make a full paid day
        Assert.Equal(0.8125m, c.Cong); // 6,5 of 8 h worked in full
    }

    [Fact]
    public async Task Only_admin_changes_another_employees_hours()
    {
        AttendanceService Att(string emp)
        {
            var access = new AccessService(Db(), new User(emp.ToLowerInvariant() + "@t.local"), new VnClock(_time));
            return new AttendanceService(Db(), access, new ChangeNotifier());
        }
        // NV002 manages NV003 but may no longer edit or punch for them.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Att("NV002").EditAsync(E("NV003"), Yesterday, T("08:00"), T("17:30"), "sửa"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Att("NV002").ProxyAsync(E("NV003"), Yesterday, T("08:00"), T("17:30"), "hộ"));
        await Att("NV003").EditAsync(E("NV003"), Yesterday, T("08:00"), T("20:30"), "tự sửa");
        await Att("NV001").EditAsync(E("NV003"), Yesterday, T("08:00"), T("20:30"), "Admin sửa");
    }

    [Fact]
    public async Task Only_the_employee_files_their_own_OT()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            As("NV001").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("20:30"), null, null, "Kịp tiến độ dự án"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            As("NV002").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("20:30"), null, null, "Kịp tiến độ dự án"));
    }

    [Fact]
    public async Task Before_check_out_OT_must_be_outside_office_hours_and_window_cannot_pass_check_out()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            As("NV003").SubmitAsync(E("NV003"), Today, T("17:00"), T("19:30"), null, null, "Kịp tiến độ dự án"));
        Assert.Contains("ngoài giờ hành chính", ex.Message);
        await As("NV003").SubmitAsync(E("NV003"), Today, T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án");

        ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("21:00"), null, null, "Kịp tiến độ dự án"));
        Assert.Contains("20:30", ex.Message);
    }

    [Fact]
    public async Task Project_codes_include_finished_projects_for_old_requests()
    {
        await using (var db = Db())
        {
            db.Projects.Add(new Project { Code = "DA009", Name = "Đã xong", Status = "done" });
            await db.SaveChangesAsync();
        }
        var ot = As("NV001");
        Assert.DoesNotContain(await ot.ProjectsAsync(), p => p.Code == "DA009"); // not offered for new requests
        Assert.Contains("DA009", (await ot.ProjectCodesAsync()).Values);       // still labels existing ones
    }

    [Fact]
    public async Task Day_without_punches_cannot_get_OT_and_no_approver_falls_to_admin()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            As("NV003").SubmitAsync(E("NV003"), new DateTime(2026, 12, 9), T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án"));
        Assert.Contains("chưa có giờ chấm", ex.Message);

        // NV002 has no manager and no project PM: the request goes to Admin, who can approve it.
        await using (var db = Db())
        {
            db.Attendance.Add(new Attendance { EmployeeId = E("NV002"), WorkDate = Yesterday, CheckIn = T("08:00"), CheckOut = T("19:30") });
            await db.SaveChangesAsync();
        }
        await As("NV002").SubmitAsync(E("NV002"), Yesterday, T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án");
        await As("NV001").DecideAsync(E("NV002"), Yesterday, true, null);
        await using var check = Db();
        Assert.Equal("ok", (await check.OtRequests.SingleAsync(x => x.EmployeeId == E("NV002"))).Status);
    }

    [Fact]
    public async Task Approved_OT_can_be_filed_again_with_more_hours_and_waits_again()
    {
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án");
        await As("NV002").DecideAsync(E("NV003"), Yesterday, true, null);

        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("20:30"), null, null, "Kịp tiến độ dự án");
        await using var db = Db();
        var o = await db.OtRequests.SingleAsync(x => x.EmployeeId == E("NV003") && x.WorkDate == Yesterday);
        Assert.Equal("wait", o.Status);
        Assert.Equal(T("20:30"), o.ToTime);
        Assert.Null(o.DecidedBy);

        var msgs = await As("NV003").MessagesAsync("2026-12");
        var m = Assert.Single(msgs);
        Assert.Equal("wait", m.Status);
        Assert.Contains("gửi lại đơn OT", m.Msg.Text);
        Assert.Equal(["Gửi đơn", "Duyệt", "Gửi lại đơn", "Chờ duyệt"], m.Hist.Select(h => h.Label.Split(" · ")[0]));
    }

    // ===== DECISIONS 41: like đơn đi trễ, Admin always gets the request, the chosen approver too; first decision wins. =====

    private async Task<List<int?>> OtNotesTo(string contains)
    {
        await using var db = Db();
        return await db.Notifications.Where(n => n.Kind == "ot" && n.Text.Contains(contains)).Select(n => n.ToEmp).ToListAsync();
    }

    [Fact]
    public async Task Chosen_approver_and_admin_both_get_the_request()
    {
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, E("NV002"), "Kịp tiến độ dự án");
        var to = await OtNotesTo("chờ bạn duyệt");
        Assert.Contains(E("NV001"), to);
        Assert.Contains(E("NV002"), to);
    }

    [Fact]
    public async Task No_approver_chosen_goes_to_admin_and_managers()
    {
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án");
        Assert.Equal([E("NV001"), E("NV002")], (await OtNotesTo("chờ bạn duyệt")).OrderBy(x => x).ToList());
        await using var db = Db();
        Assert.Null((await db.OtRequests.SingleAsync(x => x.EmployeeId == E("NV003"))).ApproverId);
    }

    [Fact]
    public async Task Approver_decides_first_and_admin_no_longer_needs_to()
    {
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, E("NV002"), "Kịp tiến độ dự án");
        await As("NV002").DecideAsync(E("NV003"), Yesterday, true, null);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV001").DecideAsync(E("NV003"), Yesterday, false, "không"));
        Assert.Contains("đã được", ex.Message);
        Assert.Contains(E("NV001"), await OtNotesTo("không cần duyệt nữa"));
        Assert.False((await As("NV001").ListAsync("2026-12")).Single().CanDecide);
    }

    [Fact]
    public async Task Admin_decides_first_and_approver_no_longer_needs_to()
    {
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, E("NV002"), "Kịp tiến độ dự án");
        await As("NV001").DecideAsync(E("NV003"), Yesterday, false, "chưa cần");
        await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV002").DecideAsync(E("NV003"), Yesterday, true, null));
        Assert.Contains(E("NV002"), await OtNotesTo("không cần duyệt nữa"));
    }

    // ===== DECISIONS 42: besides Admin and the chosen approver, the employee's managers and the project's PM decide. =====

    private async Task AddPmProject()
    {
        await using var db = Db();
        db.Employees.AddRange(
            new Employee { Id = E("NV004"), Code = "NV004", Name = "PM dự án", Email = "nv004@t.local", Sort = 4, JoinDate = new DateTime(2025, 1, 1) },
            new Employee { Id = E("NV005"), Code = "NV005", Name = "Nhân viên khác", Email = "nv005@t.local", Sort = 5, JoinDate = new DateTime(2025, 1, 1) });
        await db.SaveWithIdsAsync("users");
        db.Projects.Add(new Project { Id = E("DA001"), Code = "DA001", Name = "Một", Members = [new Member { ProjectId = E("DA001"), UserId = E("NV004"), RoleId = AppRoles.ProjectManager }] });
        await db.SaveWithIdsAsync("projects");
    }

    [Fact]
    public async Task Project_pm_can_decide_without_being_chosen()
    {
        await AddPmProject();
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), E("DA001"), null, "Kịp tiến độ dự án");
        var row = Assert.Single(await As("NV004").ListAsync("2026-12"));
        Assert.True(row.CanDecide);
        await As("NV004").DecideAsync(E("NV003"), Yesterday, true, null);
        await using var db = Db();
        Assert.Equal("ok", (await db.OtRequests.SingleAsync(x => x.EmployeeId == E("NV003"))).Status);
    }

    [Fact]
    public async Task Manager_can_decide_without_being_chosen()
    {
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án");
        Assert.True((await As("NV002").ListAsync("2026-12")).Single().CanDecide);
        await As("NV002").DecideAsync(E("NV003"), Yesterday, true, null);
    }

    [Fact]
    public async Task Pm_of_another_project_or_other_staff_cannot_decide()
    {
        await AddPmProject();
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As("NV004").DecideAsync(E("NV003"), Yesterday, true, null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As("NV005").DecideAsync(E("NV003"), Yesterday, true, null));
    }

    [Fact]
    public async Task Managers_and_project_pm_are_notified_too()
    {
        await AddPmProject();
        await As("NV003").SubmitAsync(E("NV003"), Yesterday, T("17:30"), T("19:30"), E("DA001"), null, "Kịp tiến độ dự án");
        var to = await OtNotesTo("chờ bạn duyệt");
        Assert.Contains(E("NV001"), to);   // Admin
        Assert.Contains(E("NV002"), to);   // direct manager
        Assert.Contains(E("NV004"), to);   // PM of DA001
        Assert.DoesNotContain(E("NV005"), to);
        Assert.Equal(to.Count, to.Distinct().Count());

        await As("NV004").DecideAsync(E("NV003"), Yesterday, true, null);
        var done = await OtNotesTo("không cần duyệt nữa");
        Assert.Contains(E("NV001"), done);
        Assert.Contains(E("NV002"), done);
        Assert.DoesNotContain(E("NV004"), done);
    }
}
