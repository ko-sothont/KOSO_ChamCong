using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Core.Entities;

namespace KDSO.ChamCong.Tests.Rules;

/// <summary>DECISIONS 36: second punch pair after check-out ("Vào ca tăng ca" / "Ra ca tăng ca").</summary>
public class OtSegmentTests
{
    private static RuleContext Ctx(string today = "2026-12-10") =>
        new(new CompanySettings(), DefaultSeed.LeaveTypes(), D(today));

    private static DateTime D(string s) => DateTime.Parse(s);
    private static TimeSpan T(string s) => TimeSpan.Parse(s);

    [Fact]
    public void Ot_segment_after_check_out_counts_inside_the_request()
    {
        var r = new DayInput
        {
            In = T("08:00"), Out = T("17:30"), OtIn = T("19:00"), OtOut = T("22:00"),
            OtFrom = T("19:00"), OtTo = T("22:00"), OtRequestDate = D("2026-12-03"),
        };
        var c = AttendanceRules.Calc(r, D("2026-12-03"), Ctx())!;
        Assert.Equal(180, c.Ot);
        Assert.Equal(480, c.Mins);
        Assert.Equal(1, c.Cong);
    }

    [Fact]
    public void Gap_between_check_out_and_ot_segment_is_not_ot()
    {
        var r = new DayInput
        {
            In = T("08:00"), Out = T("18:00"), OtIn = T("19:00"), OtOut = T("21:00"),
            OtFrom = T("17:30"), OtTo = T("21:00"), OtRequestDate = D("2026-12-03"),
        };
        var c = AttendanceRules.Calc(r, D("2026-12-03"), Ctx())!;
        Assert.Equal(150, c.Ot); // 17:30–18:00 + 19:00–21:00
    }

    [Fact]
    public void Ot_segment_without_request_is_not_ot_but_is_reported()
    {
        var r = new DayInput { In = T("08:00"), Out = T("17:30"), OtIn = T("19:00"), OtOut = T("22:00") };
        var c = AttendanceRules.Calc(r, D("2026-12-03"), Ctx())!;
        Assert.Equal(0, c.Ot);
        Assert.Equal(180, c.OtSeg);
        Assert.Equal(0, c.Extra);
    }

    [Fact]
    public void Ot_segment_does_not_feed_the_week_late_pool()
    {
        var recs = new Dictionary<DateTime, DayInput>
        {
            [D("2026-12-07")] = new() { In = T("08:00"), Out = T("17:30"), OtIn = T("19:00"), OtOut = T("22:00") },
            [D("2026-12-08")] = new() { In = T("08:20"), Out = T("17:30") },
        };
        var p = AttendanceRules.WkPool(d => recs.GetValueOrDefault(d), D("2026-12-08"), Ctx());
        Assert.Equal(0, p.Left + p.Credit.Values.Sum());
    }

    [Fact]
    public void Ot_pair_request_does_not_eat_the_unrequested_late_stay_of_the_main_pair()
    {
        var recs = new Dictionary<DateTime, DayInput>
        {
            [D("2026-12-07")] = new()
            {
                In = T("08:00"), Out = T("18:30"), OtIn = T("19:00"), OtOut = T("22:00"),
                OtFrom = T("19:00"), OtTo = T("22:00"), OtRequestDate = D("2026-12-07"),
            },
        };
        var p = AttendanceRules.WkPool(d => recs.GetValueOrDefault(d), D("2026-12-07"), Ctx());
        Assert.Equal(60, p.Left);
    }

    [Fact]
    public void Ot_segment_left_open_on_a_past_day_counts_to_request_end()
    {
        var r = new DayInput
        {
            In = T("08:00"), Out = T("17:30"), OtIn = T("19:00"),
            OtFrom = T("19:00"), OtTo = T("21:00"), OtRequestDate = D("2026-12-03"),
        };
        var c = AttendanceRules.Calc(r, D("2026-12-03"), Ctx())!;
        Assert.Equal(120, c.Ot);
    }

    [Fact]
    public void Ot_segment_on_a_day_off_adds_to_the_day_off_ot()
    {
        var r = new DayInput
        {
            In = T("08:00"), Out = T("11:00"), OtIn = T("14:00"), OtOut = T("16:00"),
            OtFrom = T("08:00"), OtTo = T("16:00"), OtRequestDate = D("2026-12-06"),
        };
        var c = AttendanceRules.Calc(r, D("2026-12-06"), Ctx())!; // Sunday
        Assert.Equal(300, c.Ot);
    }
}
