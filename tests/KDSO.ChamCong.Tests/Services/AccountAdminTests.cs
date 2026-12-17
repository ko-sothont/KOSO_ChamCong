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

    [Fact]
    public async Task Left_employee_signs_in_read_only_and_sees_only_own_history()
    {
        var today = new VnClock(_time).Today; // 2026-12-11
        await using (var db = Db())
        {
            var e = await db.Employees.FindAsync(E("NV002"));
            e!.LeftOn = today.AddDays(-1);
            e.LeftKind = "TN";
            e.IsAdmin = true; // admin rights end with the job
            db.Attendance.Add(new Attendance { EmployeeId = e.Id, WorkDate = today.AddDays(-2), CheckIn = new(8, 0, 0), CheckOut = new(17, 30, 0) });
            await db.SaveChangesAsync();
        }
        await using (var db = Db()) Assert.Equal(1, await EmployeeService.LockLeftAsync(db, today));
        await using (var db = Db()) Assert.Equal(UserStatus.Locked, (await db.Employees.FindAsync(E("NV002")))!.Status);

        // DECISIONS 46: the account is not locked.
        Assert.Equal(LoginCheck.Ok, await As("NV001").CheckAsync("nv002@demo.local"));
        var me = new AccessService(Db(), new User("nv002@demo.local"), new VnClock(_time));
        await me.LoadAsync();
        Assert.Equal(E("NV002"), me.MeEmp());
        Assert.True(me.MeLeft());
        Assert.False(me.IsAdmin());
        Assert.False(me.IsMember());
        Assert.True(me.CanViewEmp(E("NV002")));
        Assert.False(me.CanViewEmp(E("NV001")));

        // Own history is readable, nothing can be written.
        var mine = await new AttendanceService(Db(), me, new ChangeNotifier()).GetMonthAsync("2026-12");
        Assert.Equal(E("NV002"), mine.Rows.Single().Emp.Id);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new AttendanceService(Db(), me, new ChangeNotifier()).PunchAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new AttendanceService(Db(), me, new ChangeNotifier()).SubmitLateAsync("kẹt xe"));

        // History stays: the admin still sees the day on Bảng công, row marked left.
        var admin = new AccessService(Db(), new User("nv001@demo.local"), new VnClock(_time));
        var grid = await new AttendanceService(Db(), admin, new ChangeNotifier()).GetMonthAsync("2026-12", E("NV002"));
        Assert.Equal("left", grid.Rows.Single().EmpState);
        Assert.Equal(new TimeSpan(8, 0, 0), grid.Rows.Single().Cells.Single(c => c.Day == today.AddDays(-2)).Rec?.CheckIn);
        var acc = (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV002"));
        Assert.Equal(AccountState.Active, acc.State);
        Assert.True(acc.Left);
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
        Assert.Equal(AccountState.NoCode, row.State); // DECISIONS 46: the account itself is not locked
        Assert.True(row.Left);
    }

    [Fact]
    public async Task Last_login_is_recorded()
    {
        await As("NV001").RecordLoginAsync("NV002@demo.local");
        var row = (await As("NV001").AccountsAsync()).Single(r => r.EmpId == E("NV002"));
        Assert.Equal(_time.GetUtcNow(), row.LastLogin);
    }
}
