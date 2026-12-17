using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Seed;

namespace KDSO.ChamCong.Tests.Rules;

/// <summary>DECISIONS 37: an approved đơn đi trễ makes the day count as on time.</summary>
public class LateExcuseTests
{
    private static RuleContext Ctx() => new(new CompanySettings(), DefaultSeed.LeaveTypes(), new DateTime(2026, 12, 10));
    private static TimeSpan T(string s) => TimeSpan.Parse(s);
    private static readonly DateTime Day = new(2026, 12, 3);

    [Fact]
    public void Approved_late_request_counts_the_day_as_on_time()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("09:00"), Out = T("17:30"), LateStatus = "ok" }, Day, Ctx())!;
        Assert.Equal(0, c.Late);
        Assert.Equal(480, c.Mins);
        Assert.Equal(1, c.Cong);
        Assert.Equal("X", c.Sym);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wait")]
    [InlineData("no")]
    public void Late_without_approval_is_counted_as_before(string? status)
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("09:00"), Out = T("17:30"), LateStatus = status }, Day, Ctx())!;
        Assert.Equal(60, c.Late);
        Assert.Equal(480, c.Mins); // DECISIONS 45: the 60′ go to Giờ âm instead of cutting the day (was 420)
    }

    [Fact]
    public void Approved_late_request_is_not_in_the_week_late_pool()
    {
        var recs = new Dictionary<DateTime, DayInput>
        {
            [new DateTime(2026, 12, 1)] = new() { In = T("08:00"), Out = T("18:00") },
            [Day] = new() { In = T("09:00"), Out = T("17:30"), LateStatus = "ok" },
        };
        var p = AttendanceRules.WkPool(d => recs.GetValueOrDefault(d), Day, Ctx());
        Assert.False(p.Credit.ContainsKey(Day));
    }
}
