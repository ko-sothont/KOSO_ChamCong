using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>Tab Tài khoản: account states, Admin lock / unlock, history, permission (SQL Server LocalDB).</summary>
public sealed class AccountAdminTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_acc_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 3, 0, 0, TimeSpan.Zero));
    private ServiceProvider _sp = null!;

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    private sealed class User(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private AccountService As(string empId)
    {
        var scope = _sp.CreateScope();
        var access = new AccessService(Db(), new User(empId.ToLowerInvariant() + "@demo.local"), new VnClock(_time));
        return new AccountService(Db(), scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), access, _time);
    }

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(_cs), ServiceLifetime.Transient);
        services.AddSingleton<TimeProvider>(_time);
        services.AddIdentityCore<AppUser>(o => { o.Password.RequireNonAlphanumeric = false; o.Password.RequireUppercase = false; })
            .AddEntityFrameworkStores<AppDbContext>();
        _sp = services.BuildServiceProvider();

        await using var db = Db();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        var i = 0;
        foreach (var (id, admin) in new[] { ("NV001", true), ("NV002", false), ("NV003", false) })
            db.Employees.Add(new Employee { Id = E(id), Code = id, Name = "Người " + id, Email = id.ToLowerInvariant() + "@demo.local", IsAdmin = admin, Sort = ++i });
        db.Employees.Add(new Employee { Id = E("NV004"), Code = "NV004", Name = "Không email", Sort = ++i });
        await db.SaveWithIdsAsync("users");

        var users = _sp.CreateScope().ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        foreach (var id in new[] { "NV001", "NV002" })
        {
            var email = id.ToLowerInvariant() + "@demo.local";
            Assert.True((await users.CreateAsync(new AppUser { UserName = email, Email = email, EmailConfirmed = true }, "matkhau123")).Succeeded);
        }
    }

    public async Task DisposeAsync()
    {
        await _sp.DisposeAsync();
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Lists_every_employee_with_account_state()
    {
        var rows = await As("NV001").AccountsAsync();
        Assert.Equal(AccountState.Active, rows.Single(r => r.EmpId == E("NV002")).State);
        Assert.Equal(AccountState.NoCode, rows.Single(r => r.EmpId == E("NV003")).State);
        Assert.Equal(AccountState.NoEmail, rows.Single(r => r.EmpId == E("NV004")).State);

        await As("NV001").IssueActivationCodeAsync(E("NV003"));
        Assert.Equal(AccountState.Pending, (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV003")).State);
        _time.Advance(TimeSpan.FromDays(8));
        Assert.Equal(AccountState.Expired, (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV003")).State);
    }

    [Fact]
    public async Task Lock_blocks_sign_in_until_unlocked_and_is_logged()
    {
        var admin = As("NV001");
        await admin.LockAsync(E("NV002"));
        Assert.Equal(LoginCheck.Disabled, await As("NV001").CheckAsync("nv002@demo.local"));
        Assert.Equal(AccountState.Disabled, (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV002")).State);
        Assert.Equal("Tài khoản đã bị Admin khoá. Liên hệ Admin.", await As("NV001").ActivateAsync("nv002@demo.local", "000000", "abc12345", "abc12345"));

        await As("NV001").UnlockAsync(E("NV002"));
        Assert.Equal(LoginCheck.Ok, await As("NV001").CheckAsync("nv002@demo.local"));

        await using var db = Db();
        var hist = await db.EmployeeHistory.Where(h => h.EmployeeId == E("NV002") && h.Action == "account").OrderBy(h => h.At).ToListAsync();
        Assert.Equal(2, hist.Count);
        Assert.Contains("Đã khoá", hist[0].Changes);
        Assert.All(hist, h => Assert.Equal(E("NV001"), h.ByEmp));
    }

    [Fact]
    public async Task Only_admin_manages_accounts_and_admin_cannot_lock_self()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As("NV002").AccountsAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As("NV002").LockAsync(E("NV001")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV001").LockAsync(E("NV001")));
    }

    // DECISIONS 54: Admin sets the password directly, no activation code.
    [Fact]
    public async Task Admin_sets_a_password_and_the_account_is_active_without_a_code()
    {
        Assert.Equal(LoginCheck.NotActivated, await As("NV001").CheckAsync("nv003@demo.local"));
        Assert.Null(await As("NV001").SetPasswordAsync(E("NV003"), "matkhau456", "matkhau456"));
        Assert.Equal(LoginCheck.Ok, await As("NV001").CheckAsync("nv003@demo.local"));
        var users = _sp.CreateScope().ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var u = await users.FindByEmailAsync("nv003@demo.local");
        Assert.True(await users.CheckPasswordAsync(u!, "matkhau456"));
        Assert.Equal(E("NV003"), u!.UserId);
        Assert.Equal(AccountState.Active, (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV003")).State);

        // Changing it again replaces the old password.
        Assert.Null(await As("NV001").SetPasswordAsync(E("NV002"), "moi123456", "moi123456"));
        u = await users.FindByEmailAsync("nv002@demo.local");
        Assert.False(await users.CheckPasswordAsync(u!, "matkhau123"));
        Assert.True(await users.CheckPasswordAsync(u!, "moi123456"));
    }

    // DECISIONS 55 / 59: Admin deletes a (soft-)deleted employee forever, with every row about them and their account.
    [Fact]
    public async Task Delete_forever_removes_the_employee_their_data_and_account_but_keeps_others()
    {
        int n3 = E("NV003"), n2 = E("NV002");
        Assert.Null(await As("NV001").SetPasswordAsync(n3, "matkhau456", "matkhau456"));
        await using (var db = Db())
        {
            var p = await db.Employees.FindAsync(n2);
            p!.ManagerId = n3; // NV002 reports to NV003
            var day = new DateTime(2026, 12, 10);
            var leave = new LeaveRequest { Id = Guid.NewGuid(), EmployeeId = n3, TypeCode = "P", FromDate = day, ToDate = day, Days = 1, ApproverId = n2, CreatedAt = DateTimeOffset.UtcNow };
            db.LeaveRequests.Add(leave);
            db.Attendance.Add(new Attendance { EmployeeId = n3, WorkDate = day, Status = "P", LeaveId = leave.Id, LeavePart = "full" });
            db.Attendance.Add(new Attendance { EmployeeId = n3, WorkDate = day.AddDays(-1), CheckIn = TimeSpan.FromHours(8),
                Ot = new OtRequest { FromTime = TimeSpan.FromHours(18), ToTime = TimeSpan.FromHours(20), ApproverId = n2 } });
            db.LeaveRequests.Add(new LeaveRequest { Id = Guid.NewGuid(), EmployeeId = n2, TypeCode = "P", FromDate = day, ToDate = day, Days = 1, ApproverId = n3, DecidedBy = n3, CreatedAt = DateTimeOffset.UtcNow });
            db.Attendance.Add(new Attendance { EmployeeId = n2, WorkDate = day, CheckIn = TimeSpan.FromHours(9), LateStatus = "ok", LateApproverId = n3, LateDecidedBy = n3, UpdatedBy = n3 });
            db.Notifications.Add(new Notification { Id = Guid.NewGuid(), ToEmp = n3, At = DateTimeOffset.UtcNow, Kind = "x", Text = "cho NV003" });
            db.Notifications.Add(new Notification { Id = Guid.NewGuid(), ToEmp = n2, ByEmp = n3, At = DateTimeOffset.UtcNow, Kind = "x", Text = "NV003 gửi" });
            db.GroupFeed.Add(new GroupFeed { Id = Guid.NewGuid(), ByEmp = n3, At = DateTimeOffset.UtcNow, Kind = "in", Text = "NV003 vào ca" });
            db.EmployeeHistory.Add(new EmployeeHistory { Id = Guid.NewGuid(), EmployeeId = n2, ByEmp = n3, At = DateTimeOffset.UtcNow, Action = "edit", Changes = "[]" });
            await db.SaveChangesAsync();
        }

        // DECISIONS 59: only someone already in "Đã xoá" can be deleted forever.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV001").DeleteForeverAsync(n3));
        Assert.Contains("Xoá nhân viên", ex.Message);
        await using (var db = Db())
        {
            (await db.Employees.FindAsync(n3))!.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        Assert.Equal("Người NV003", await As("NV001").DeleteForeverAsync(n3));

        await using (var db = Db())
        {
            Assert.False(await db.Employees.AnyAsync(e => e.Id == n3));
            Assert.False(await db.Users.AnyAsync(u => u.NormalizedEmail == "NV003@DEMO.LOCAL" || u.UserId == n3));
            Assert.False(await db.Attendance.AnyAsync(a => a.EmployeeId == n3));
            Assert.False(await db.OtRequests.AnyAsync(a => a.EmployeeId == n3));
            Assert.False(await db.LeaveRequests.AnyAsync(a => a.EmployeeId == n3));
            Assert.False(await db.EmployeeHistory.AnyAsync(h => h.EmployeeId == n3 || h.ByEmp == n3));
            Assert.False(await db.Notifications.AnyAsync(x => x.ToEmp == n3 || x.ByEmp == n3));
            Assert.False(await db.GroupFeed.AnyAsync(x => x.ByEmp == n3));
            // Other people's records stay; links to the deleted person are cleared.
            Assert.Null((await db.Employees.FindAsync(n2))!.ManagerId);
            var l2 = await db.LeaveRequests.SingleAsync(x => x.EmployeeId == n2);
            Assert.Null(l2.ApproverId); Assert.Null(l2.DecidedBy);
            var a2 = await db.Attendance.SingleAsync(x => x.EmployeeId == n2);
            Assert.Null(a2.LateApproverId); Assert.Null(a2.LateDecidedBy); Assert.Null(a2.UpdatedBy);
            Assert.True(await db.EmployeeHistory.AnyAsync(h => h.EmployeeId == n2));
            Assert.True(await db.DataEdits.AnyAsync(d => d.TableName == "users" && d.Action == "delete"));
        }
        Assert.Equal(LoginCheck.Unknown, await As("NV001").CheckAsync("nv003@demo.local"));
    }

    [Fact]
    public async Task Delete_forever_needs_admin_and_cannot_delete_yourself()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => As("NV002").DeleteForeverAsync(E("NV003")));
        await Assert.ThrowsAnyAsync<Exception>(() => As("NV001").DeleteForeverAsync(E("NV001")));
        await using var db = Db();
        Assert.True(await db.Employees.AnyAsync(e => e.Id == E("NV003")));
        Assert.True(await db.Employees.AnyAsync(e => e.Id == E("NV001")));
    }


    // DECISIONS 57: a deleted (hidden) employee cannot sign in, password or Google.
    [Fact]
    public async Task Deleted_employee_cannot_sign_in()
    {
        await using (var db = Db())
        {
            (await db.Employees.FindAsync(E("NV002")))!.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        Assert.Equal(LoginCheck.Unknown, await As("NV001").CheckAsync("nv002@demo.local"));
        Assert.Equal(LoginCheck.Unknown, (await As("NV001").ExternalSignInAsync("nv002@demo.local", "Google", "g-2")).Check);
    }

    // DECISIONS 58: the "Thêm nhân viên mới" form checks the password before the employee is saved.
    [Fact]
    public async Task Password_problem_is_checked_before_saving()
    {
        var acc = As("NV001");
        Assert.Null(await acc.PasswordProblemAsync("matkhau456", "matkhau456"));
        Assert.Equal("Mật khẩu nhập lại không khớp", await acc.PasswordProblemAsync("matkhau456", "khac12345"));
        Assert.NotNull(await acc.PasswordProblemAsync("abc", "abc"));
        Assert.NotNull(await acc.PasswordProblemAsync("matkhauchu", "matkhauchu")); // needs a digit
    }

    [Fact]
    public async Task Set_password_checks_confirmation_policy_and_admin_rights()
    {
        Assert.Equal("Mật khẩu nhập lại không khớp", await As("NV001").SetPasswordAsync(E("NV003"), "matkhau456", "khac12345"));
        Assert.NotNull(await As("NV001").SetPasswordAsync(E("NV003"), "abc", "abc"));
        Assert.Equal(LoginCheck.NotActivated, await As("NV001").CheckAsync("nv003@demo.local"));
        await Assert.ThrowsAnyAsync<Exception>(() => As("NV002").SetPasswordAsync(E("NV003"), "matkhau456", "matkhau456"));
    }

    // DECISIONS 53: Google sign-in, matched by the verified Google email against the employee list.
    [Fact]
    public async Task Google_sign_in_creates_and_links_the_account_without_activation_code()
    {
        var acc = As("NV001");
        Assert.Equal(LoginCheck.NotActivated, await acc.CheckAsync("nv003@demo.local"));
        var (check, user) = await acc.ExternalSignInAsync("NV003@Demo.Local", "Google", "g-3");
        Assert.Equal(LoginCheck.Ok, check);
        Assert.NotNull(user);
        Assert.Equal(E("NV003"), user!.UserId);
        Assert.Equal(LoginCheck.Ok, await acc.CheckAsync("nv003@demo.local")); // cookie stays valid without a password
        Assert.Equal(AccountState.Active, (await acc.AccountsAsync()).Single(r => r.EmpId == E("NV003")).State);

        var (again, same) = await As("NV001").ExternalSignInAsync("nv003@demo.local", "Google", "g-3");
        Assert.Equal(LoginCheck.Ok, again);
        Assert.Equal(user.Id, same!.Id);
    }

    [Fact]
    public async Task Google_sign_in_links_an_existing_password_account()
    {
        var (check, user) = await As("NV001").ExternalSignInAsync("nv002@demo.local", "Google", "g-2");
        Assert.Equal(LoginCheck.Ok, check);
        var users = _sp.CreateScope().ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var u = await users.FindByEmailAsync("nv002@demo.local");
        Assert.Equal(u!.Id, user!.Id);
        Assert.Single(await users.GetLoginsAsync(u));
        Assert.True(await users.HasPasswordAsync(u));
    }

    [Fact]
    public async Task Google_sign_in_refuses_unknown_left_and_locked_accounts()
    {
        Assert.Equal(LoginCheck.Unknown, (await As("NV001").ExternalSignInAsync("la@gmail.com", "Google", "g-x")).Check);
        await using (var db = Db())
        {
            var e = await db.Employees.FindAsync(E("NV003"));
            e!.LeftOn = new VnClock(_time).Today.AddDays(-1);
            await db.SaveChangesAsync();
        }
        var (left, none) = await As("NV001").ExternalSignInAsync("nv003@demo.local", "Google", "g-3");
        Assert.Equal(LoginCheck.Left, left);
        Assert.Null(none);
        await As("NV001").LockAsync(E("NV002"));
        Assert.Equal(LoginCheck.Disabled, (await As("NV001").ExternalSignInAsync("nv002@demo.local", "Google", "g-2")).Check);
    }

    [Fact]
    public async Task Left_employee_is_locked_and_cannot_sign_in()
    {
        var today = new VnClock(_time).Today; // 2026-12-11
        await using (var db = Db())
        {
            var e = await db.Employees.FindAsync(E("NV002"));
            e!.LeftOn = today.AddDays(-1);
            e.LeftKind = "TN";
            db.Attendance.Add(new Attendance { EmployeeId = e.Id, WorkDate = today.AddDays(-2), CheckIn = new(8, 0, 0), CheckOut = new(17, 30, 0) });
            await db.SaveChangesAsync();
        }
        await using (var db = Db()) Assert.Equal(1, await EmployeeService.LockLeftAsync(db, today));
        await using (var db = Db()) Assert.Equal(UserStatus.Locked, (await db.Employees.FindAsync(E("NV002")))!.Status);

        var me = new AccessService(Db(), new User("nv002@demo.local"), new VnClock(_time));
        await me.LoadAsync();
        Assert.Null(me.MeEmp());

        // History stays: the admin still sees the day on Bảng công.
        var admin = new AccessService(Db(), new User("nv001@demo.local"), new VnClock(_time));
        var grid = await new AttendanceService(Db(), admin, new ChangeNotifier()).GetMonthAsync("2026-12", E("NV002"));
        Assert.Equal(new TimeSpan(8, 0, 0), grid.Rows.Single().Cells.Single(c => c.Day == today.AddDays(-2)).Rec?.CheckIn);
        Assert.Equal("left", grid.Rows.Single().EmpState); // DECISIONS 46: row shown faded
        Assert.Equal(LoginCheck.Left, await As("NV001").CheckAsync("nv002@demo.local"));
    }

    [Fact]
    public async Task Code_can_be_issued_again_after_the_email_changes()
    {
        await As("NV001").IssueActivationCodeAsync(E("NV003"));
        await using (var db = Db())
        {
            (await db.Employees.FindAsync(E("NV003")))!.Email = "moi@demo.local";
            await db.SaveChangesAsync();
        }
        await As("NV001").IssueActivationCodeAsync(E("NV003"));
        await using (var db = Db())
        {
            var linked = await db.Users.Where(u => u.UserId == E("NV003")).Select(u => u.Email).ToListAsync();
            Assert.Equal(["moi@demo.local"], linked);
        }
    }

    [Fact]
    public async Task Locked_status_shows_as_left_everywhere()
    {
        await using (var db = Db())
        {
            (await db.Employees.FindAsync(E("NV003")))!.Status = UserStatus.Locked; // e.g. set by the old module
            await db.SaveChangesAsync();
        }
        var admin = new AccessService(Db(), new User("nv001@demo.local"), new VnClock(_time));
        await admin.LoadAsync();
        Assert.True(admin.IsLeft(E("NV003")));
        Assert.False(admin.IsLeft(E("NV003"), new VnClock(_time).Today.AddDays(-30))); // history days still count
        var row = (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV003"));
        Assert.Equal(AccountState.Left, row.State);
        Assert.True(row.Left); // DECISIONS 46: row shown faded
    }

    [Fact]
    public async Task Last_login_is_recorded()
    {
        await As("NV001").RecordLoginAsync("NV002@demo.local");
        var row = (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV002"));
        Assert.Equal(_time.GetUtcNow(), row.LastLogin);
    }
}
