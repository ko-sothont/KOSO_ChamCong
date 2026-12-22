using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>DECISIONS 36: after check-out the punch button records a second pair, "Vào ca tăng ca" / "Ra ca tăng ca".</summary>
public sealed class OtPunchTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_otp_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.FromHours(7)));
    private static readonly DateTime Today = new(2026, 12, 11);

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    private sealed class User(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private AttendanceService Svc() =>
        new(Db(), new AccessService(Db(), new User("nv003@t.local"), new VnClock(_time)), new ChangeNotifier());

    private async Task<string> PunchAt(string hm)
    {
        var t = TimeSpan.Parse(hm);
        _time.SetUtcNow(new DateTimeOffset(Today.Add(t), TimeSpan.FromHours(7)));
        return await Svc().PunchAsync();
    }

    public async Task InitializeAsync()
    {
        await using var db = Db();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        db.Employees.Add(new Employee { Id = E("NV003"), Code = "NV003", Name = "Nhân viên A", Email = "nv003@t.local", Sort = 3, JoinDate = new DateTime(2025, 1, 1) });
        await db.SaveWithIdsAsync("users");
    }

    public async Task DisposeAsync()
    {
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Fourth_and_fifth_punch_record_the_ot_pair()
    {
        await PunchAt("08:00");
        await PunchAt("17:30");
        Assert.StartsWith("Vào ca tăng ca", await PunchAt("19:00"));
        Assert.StartsWith("Ra ca tăng ca", await PunchAt("22:00"));
        var r = await Svc().GetDayAsync(E("NV003"), Today);
        Assert.Equal(TimeSpan.Parse("17:30"), r!.CheckOut);
        Assert.Equal(TimeSpan.Parse("19:00"), r.OtIn);
        Assert.Equal(TimeSpan.Parse("22:00"), r.OtOut);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => PunchAt("22:30"));
        Assert.Contains("tăng ca", ex.Message);
    }

    [Fact]
    public async Task Ot_request_may_run_to_the_ot_check_out()
    {
        await PunchAt("08:00");
        await PunchAt("17:30");
        await PunchAt("19:00");
        await PunchAt("22:00");
        var access = new AccessService(Db(), new User("nv003@t.local"), new VnClock(_time));
        var notifier = new ChangeNotifier();
        var ot = new OtService(Db(), access, new AttendanceService(Db(), access, notifier), notifier);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ot.SubmitAsync(E("NV003"), Today, TimeSpan.Parse("19:00"), TimeSpan.Parse("22:30"), null, null, "dự án gấp"));
        Assert.Contains("22:00", ex.Message);
        await ot.SubmitAsync(E("NV003"), Today, TimeSpan.Parse("19:00"), TimeSpan.Parse("22:00"), null, null, "dự án gấp");
        var r = await Svc().GetDayAsync(E("NV003"), Today);
        var c = Core.Rules.AttendanceRules.Calc(AttendanceService.ToInput(r!), Today, await Svc().RuleContextAsync())!;
        Assert.Equal(180, c.Ot);
    }

    // ===== DECISIONS 37: đơn đi trễ =====

    private AttendanceService As(string email) =>
        new(Db(), new AccessService(Db(), new User(email), new VnClock(_time)), new ChangeNotifier());

    private async Task AddAdminAsync()
    {
        await using var db = Db();
        db.Employees.Add(new Employee { Id = E("NV001"), Code = "NV001", Name = "Quản trị", Email = "nv001@t.local", IsAdmin = true, Sort = 1, JoinDate = new DateTime(2025, 1, 1) });
        await db.SaveWithIdsAsync("users");
    }

    [Fact]
    public async Task Late_under_10_minutes_needs_no_request()
    {
        await PunchAt("08:08");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().SubmitLateAsync("kẹt xe"));
        Assert.Contains("10 phút", ex.Message);
    }

    [Fact]
    public async Task Late_over_30_minutes_goes_to_adjustment_leave_not_a_late_request()
    {
        await PunchAt("08:40");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().SubmitLateAsync("kẹt xe"));
        Assert.Contains("nghỉ điều chỉnh", ex.Message);
    }

    [Fact]
    public async Task Checking_out_before_the_late_is_made_up_is_warned()
    {
        await PunchAt("08:15");
        _time.SetUtcNow(new DateTimeOffset(Today.Add(TimeSpan.Parse("17:35")), TimeSpan.FromHours(7)));
        var s = await Svc().CheckoutShortAsync();
        Assert.NotNull(s);
        Assert.Equal((15, 5, 10), (s.Late, s.Done, s.Owed));
        _time.SetUtcNow(new DateTimeOffset(Today.Add(TimeSpan.Parse("17:45")), TimeSpan.FromHours(7)));
        Assert.Null(await Svc().CheckoutShortAsync());
    }

    [Fact]
    public async Task No_make_up_warning_when_on_time_or_over_30_minutes_late()
    {
        await PunchAt("08:40");
        _time.SetUtcNow(new DateTimeOffset(Today.Add(TimeSpan.Parse("17:30")), TimeSpan.FromHours(7)));
        Assert.Null(await Svc().CheckoutShortAsync());
    }

    [Fact]
    public async Task Admin_approves_late_request_and_the_day_is_on_time()
    {
        await AddAdminAsync();
        await PunchAt("08:20");
        await Svc().SubmitLateAsync("kẹt xe");
        Assert.Equal("wait", (await Svc().GetDayAsync(E("NV003"), Today))!.LateStatus);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Svc().DecideLateAsync(E("NV003"), Today, true));
        var admin = As("nv001@t.local");
        Assert.Single(await admin.PendingLateAsync());
        await admin.DecideLateAsync(E("NV003"), Today, true);

        await PunchAt("17:30");
        var r = (await Svc().GetDayAsync(E("NV003"), Today))!;
        Assert.Equal("ok", r.LateStatus);
        Assert.Equal(E("NV001"), r.LateDecidedBy);
        var c = Core.Rules.AttendanceRules.Calc(AttendanceService.ToInput(r), Today, await Svc().RuleContextAsync())!;
        Assert.Equal(0, c.Late);
        Assert.Equal(1, c.Cong);
        Assert.Empty(await admin.PendingLateAsync());
    }

    [Fact]
    public async Task Rejected_late_request_keeps_the_late_minutes()
    {
        await AddAdminAsync();
        await PunchAt("08:20");
        await Svc().SubmitLateAsync("ngủ quên");
        await As("nv001@t.local").DecideLateAsync(E("NV003"), Today, false);
        await PunchAt("17:30");
        var r = (await Svc().GetDayAsync(E("NV003"), Today))!;
        var c = Core.Rules.AttendanceRules.Calc(AttendanceService.ToInput(r), Today, await Svc().RuleContextAsync())!;
        Assert.Equal("no", r.LateStatus);
        Assert.Equal(20, c.Late);
    }

    [Fact]
    public async Task Ot_pair_cannot_start_before_shift_end()
    {
        await PunchAt("08:00");
        await PunchAt("16:00");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => PunchAt("16:30"));
        Assert.Contains("17:30", ex.Message);
    }
}
