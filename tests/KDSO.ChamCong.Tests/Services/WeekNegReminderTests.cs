using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>DECISIONS 51: on the last working day of the week (Friday, or the month's last working day when the
/// week is cut by the month end) an employee with H âm tuần left is warned it will not be made up next week.</summary>
public sealed class WeekNegReminderTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_wnr_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    private static RuleContext Ctx(string today) => new(new CompanySettings(), DefaultSeed.LeaveTypes(), DateTime.Parse(today));

    [Theory]
    [InlineData("2026-12-18", true)]   // Friday
    [InlineData("2026-12-17", false)]  // Thursday
    [InlineData("2026-12-19", false)]  // Saturday, no shift
    [InlineData("2026-11-30", true)]   // Monday, but the week is cut by the month end
    public void Warn_day_is_the_last_working_day_of_the_week_in_the_month(string day, bool warn) =>
        Assert.Equal(warn, AttendanceRules.IsWeekNegWarnDay(DateTime.Parse(day), Ctx(day)));

    public async Task InitializeAsync()
    {
        await using var db = Db();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        db.Employees.Add(new Employee { Id = E("NV003"), Code = "NV003", Name = "Trễ", Email = "nv003@t.local", Sort = 3 });
        db.Employees.Add(new Employee { Id = E("NV004"), Code = "NV004", Name = "Đúng giờ", Email = "nv004@t.local", Sort = 4 });
        await db.SaveWithIdsAsync("users");
        db.Attendance.Add(new Attendance { EmployeeId = E("NV003"), WorkDate = new(2026, 12, 14), CheckIn = new(8, 30, 0), CheckOut = new(17, 30, 0) });
        db.Attendance.Add(new Attendance { EmployeeId = E("NV004"), WorkDate = new(2026, 12, 14), CheckIn = new(8, 0, 0), CheckOut = new(17, 30, 0) });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Friday_warns_once_only_employees_with_week_negative_hours()
    {
        await using (var db = Db()) Assert.Equal(0, await AttendanceService.RemindWeekNegAsync(db, Ctx("2026-12-17")));
        await using (var db = Db()) Assert.Equal(1, await AttendanceService.RemindWeekNegAsync(db, Ctx("2026-12-18")));
        await using (var db = Db()) Assert.Equal(0, await AttendanceService.RemindWeekNegAsync(db, Ctx("2026-12-18"))); // once per week
        await using (var db = Db())
        {
            var n = await db.Notifications.SingleAsync();
            Assert.Equal(E("NV003"), n.ToEmp);
            Assert.Equal("weekneg", n.Kind);
            Assert.Contains("0,5 giờ", n.Text);
            Assert.Contains("tuần sau sẽ không được bù", n.Text);
        }
    }
}
