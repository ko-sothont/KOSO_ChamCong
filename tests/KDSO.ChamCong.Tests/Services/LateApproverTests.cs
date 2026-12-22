using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>
/// DECISIONS 40: đơn đi trễ may name an approver. Admins always get it; the chosen approver too.
/// Whoever decides first settles it, the other no longer needs to.
/// </summary>
public sealed class LateApproverTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_lap_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 8, 25, 0, TimeSpan.FromHours(7)));
    private static readonly DateTime Today = new(2026, 12, 11);

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    private sealed class User(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private AttendanceService As(string code) =>
        new(Db(), new AccessService(Db(), new User(code.ToLowerInvariant() + "@t.local"), new VnClock(_time)), new ChangeNotifier());

    public async Task InitializeAsync()
    {
        await using var db = Db();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        db.Employees.Add(new Employee { Id = E("NV001"), Code = "NV001", Name = "Admin Một", Email = "nv001@t.local", Sort = 1, IsAdmin = true, JoinDate = new DateTime(2025, 1, 1) });
        db.Employees.Add(new Employee { Id = E("NV002"), Code = "NV002", Name = "Quản lý Hai", Email = "nv002@t.local", Sort = 2, JoinDate = new DateTime(2025, 1, 1) });
        db.Employees.Add(new Employee { Id = E("NV003"), Code = "NV003", Name = "Nhân viên Ba", Email = "nv003@t.local", Sort = 3, ManagerId = E("NV002"), JoinDate = new DateTime(2025, 1, 1) });
        db.Employees.Add(new Employee { Id = E("NV004"), Code = "NV004", Name = "Nhân viên Bốn", Email = "nv004@t.local", Sort = 4, JoinDate = new DateTime(2025, 1, 1) });
        await db.SaveWithIdsAsync("users");
        // NV003 checks in 08:25, 25' late (DECISIONS 65: đơn đi trễ is for 10–30').
        await As("NV003").PunchAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    private async Task<List<int?>> LateNotesTo()
    {
        await using var db = Db();
        return await db.Notifications.Where(n => n.Kind == "late").Select(n => n.ToEmp).ToListAsync();
    }

    [Fact]
    public async Task Choices_are_managers_without_admins()
    {
        var c = await As("NV003").LateApproverChoicesAsync();
        Assert.Contains(c, x => x.EmpId == E("NV002"));
        Assert.DoesNotContain(c, x => x.EmpId == E("NV001"));
        Assert.DoesNotContain(c, x => x.EmpId == E("NV004"));
    }

    [Fact]
    public async Task Chosen_approver_and_admin_are_both_notified()
    {
        await As("NV003").SubmitLateAsync("kẹt xe", E("NV002"));
        var to = await LateNotesTo();
        Assert.Contains(E("NV001"), to);
        Assert.Contains(E("NV002"), to);
        Assert.Single(await As("NV002").PendingLateAsync());
        Assert.Single(await As("NV001").PendingLateAsync());
    }

    [Fact]
    public async Task Without_approver_only_admin_gets_it()
    {
        await As("NV003").SubmitLateAsync("kẹt xe", null);
        Assert.Equal([E("NV001")], await LateNotesTo());
        Assert.Empty(await As("NV002").PendingLateAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As("NV002").DecideLateAsync(E("NV003"), Today, true));
    }

    [Fact]
    public async Task Approver_decides_and_admin_no_longer_needs_to()
    {
        await As("NV003").SubmitLateAsync("kẹt xe", E("NV002"));
        await As("NV002").DecideLateAsync(E("NV003"), Today, true);
        Assert.Empty(await As("NV001").PendingLateAsync());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV001").DecideLateAsync(E("NV003"), Today, false));
        Assert.Contains("đã được", ex.Message);
        var r = await As("NV003").GetDayAsync(E("NV003"), Today);
        Assert.Equal("ok", r!.LateStatus);
        Assert.Equal(E("NV002"), r.LateDecidedBy);
    }

    [Fact]
    public async Task Admin_decides_and_approver_no_longer_needs_to()
    {
        await As("NV003").SubmitLateAsync("kẹt xe", E("NV002"));
        await As("NV001").DecideLateAsync(E("NV003"), Today, true);
        Assert.Empty(await As("NV002").PendingLateAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV002").DecideLateAsync(E("NV003"), Today, false));
    }

    [Fact]
    public async Task Approver_outside_the_choices_is_refused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV003").SubmitLateAsync("kẹt xe", E("NV004")));
        Assert.Contains("Người duyệt không hợp lệ", ex.Message);
    }

    [Fact]
    public async Task Other_staff_cannot_decide()
    {
        await As("NV003").SubmitLateAsync("kẹt xe", E("NV002"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As("NV004").DecideLateAsync(E("NV003"), Today, true));
    }
}
