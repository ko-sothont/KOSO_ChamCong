using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Seed;

namespace KDSO.ChamCong.Tests.Rules;

public class CalcTests
{
    private static RuleContext Ctx(string today = "2026-12-10") =>
        new(new CompanySettings(), DefaultSeed.LeaveTypes(), D(today));

    private static DateTime D(string s) => DateTime.Parse(s);
    private static TimeSpan T(string s) => TimeSpan.Parse(s);
    private static DayInput Rec(string i, string? o) => new() { In = T(i), Out = o == null ? null : T(o) };

    private static Func<DateTime, DayInput?> Recs(params (string Day, DayInput Rec)[] rs)
    {
        var map = rs.ToDictionary(x => D(x.Day), x => x.Rec);
        return d => map.TryGetValue(d, out var r) ? r : null;
    }

    [Fact]
    public void A1_on_time()
    {
        var c = AttendanceRules.Calc(Rec("07:58", "17:32"), D("2026-12-01"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.Equal(1, c.Cong); Assert.Equal(0, c.Late);
    }

    [Fact]
    public void A2_within_grace()
    {
        var c = AttendanceRules.Calc(Rec("08:04", "17:30"), D("2026-12-01"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.Equal(0, c.Late);
    }

    [Fact]
    public void A3_late_20_no_pool()
    {
        var recs = Recs(("2026-12-01", Rec("08:20", "17:30")));
        var c = AttendanceRules.CalcW(recs, D("2026-12-01"), Ctx())!;
        Assert.Equal(450, c.Mins); Assert.Equal(20, c.Late); Assert.Equal("m", c.Cls);
    }

    [Fact]
    public void A4_same_day_makeup()
    {
        var c = AttendanceRules.Calc(Rec("08:15", "17:45"), D("2026-12-01"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.Equal(0, c.Late); Assert.Equal(15, c.Mk);
    }

    [Fact]
    public void A5_week_makeup()
    {
        var recs = Recs(("2026-11-02", Rec("08:20", "17:30")), ("2026-11-04", Rec("08:00", "17:50")));
        var c = AttendanceRules.CalcW(recs, D("2026-11-02"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.Equal(0, c.Late); Assert.Equal(20, c.Wk);
        Assert.Contains((D("2026-11-04"), 20), c.WkSrc);
    }

    [Fact]
    public void A6_over_30()
    {
        var recs = Recs(("2026-11-10", Rec("08:45", "18:15")));
        var c = AttendanceRules.CalcW(recs, D("2026-11-10"), Ctx())!;
        Assert.Equal(450, c.Mins); Assert.Equal(15, c.Late); Assert.Equal(15, c.Over);
    }

    [Fact]
    public void A7_week_makeup_30()
    {
        var recs = Recs(("2026-11-16", Rec("08:30", "17:30")), ("2026-11-20", Rec("08:00", "18:00")));
        var c = AttendanceRules.CalcW(recs, D("2026-11-16"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.Equal(0, c.Late);
    }

    [Fact]
    public void A8_only_30_makeable()
    {
        var recs = Recs(("2026-11-24", Rec("09:00", "17:30")), ("2026-11-27", Rec("08:00", "18:30")));
        var c = AttendanceRules.CalcW(recs, D("2026-11-24"), Ctx())!;
        Assert.Equal(450, c.Mins); Assert.Equal(30, c.Late); Assert.Equal(30, c.Over);
    }

    [Fact]
    public void A9_month_split_week()
    {
        var recs = Recs(("2026-12-30", Rec("08:25", "17:30")), ("2026-12-31", Rec("08:00", "17:45")),
            ("2027-01-01", Rec("08:00", "18:00")));
        var c = AttendanceRules.CalcW(recs, D("2026-12-30"), Ctx("2027-01-05"))!;
        Assert.Equal(15, c.Wk); Assert.Equal(10, c.Late); Assert.Equal(450, c.Mins);
    }

    [Fact]
    public void A10_pending_until_sunday()
    {
        var recs = Recs(("2026-12-14", Rec("08:50", "17:30")));
        var c = AttendanceRules.CalcW(recs, D("2026-12-14"), Ctx("2026-12-15"))!;
        Assert.Equal(20, c.Over); Assert.Equal(D("2026-12-20"), c.WkEnd);
    }

    [Fact]
    public void A11_two_minutes_count()
    {
        var recs = Recs(("2026-12-07", Rec("08:00", "17:32")));
        var p = AttendanceRules.WkPool(recs, D("2026-12-07"), Ctx());
        Assert.Contains((D("2026-12-07"), 2), p.Sources);
    }

    [Fact]
    public void B1_paid_leave()
    {
        var c = AttendanceRules.Calc(new DayInput { Status = "P" }, D("2026-12-04"), Ctx())!;
        Assert.Equal(1, c.Lv); Assert.Equal(8, c.Ph); Assert.Equal(0, c.Abs);
    }

    [Fact]
    public void B2_adjust_morning()
    {
        var r = new DayInput { Status = "R", LeaveFraction = 0.5m, HalfPart = "am", In = T("13:28"), Out = T("17:33") };
        var c = AttendanceRules.Calc(r, D("2026-12-07"), Ctx())!;
        Assert.Equal(4, c.Neg); Assert.Equal(240, c.Mins); Assert.Equal(0.5m, c.Cong);
    }

    [Fact]
    public void B3_adjust_afternoon()
    {
        var r = new DayInput { Status = "R", LeaveFraction = 0.5m, HalfPart = "pm", In = T("07:57"), Out = T("12:02") };
        var c = AttendanceRules.Calc(r, D("2026-12-04"), Ctx())!;
        Assert.Equal(4, c.Neg); Assert.Equal(240, c.Mins);
    }

    [Fact]
    public void B4_ot_approved()
    {
        var r = new DayInput
        {
            In = T("08:00"), Out = T("20:00"), OtFrom = T("17:30"), OtTo = T("20:00"), OtRequestDate = D("2026-12-03"),
            OtStatus = "ok", OtDecidedBy = "NV002",
        };
        var c = AttendanceRules.Calc(r, D("2026-12-03"), Ctx())!;
        Assert.Equal(150, c.Ot);
        Assert.Equal("ok", AttendanceRules.OtInfo(r, Ctx()).Status);
    }

    [Fact]
    public void B5_ot_waiting()
    {
        var r = new DayInput { In = T("08:00"), Out = T("19:00"), OtFrom = T("17:30"), OtTo = T("19:00"), OtRequestDate = D("2026-12-03") };
        var c = AttendanceRules.Calc(r, D("2026-12-03"), Ctx())!;
        Assert.Equal(90, c.Ot);
        Assert.Equal("wait", AttendanceRules.OtInfo(r, Ctx()).Status);
    }

    [Fact]
    public void B7_ot_expired()
    {
        var r = new DayInput { In = T("08:00"), Out = T("19:00"), OtFrom = T("17:30"), OtTo = T("19:00"), OtRequestDate = D("2026-11-20") };
        Assert.Equal("exp", AttendanceRules.OtInfo(r, Ctx("2026-12-06")).Status);
    }

    [Fact]
    public void NoOut_past_day_counts_full()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("08:00") }, D("2026-12-02"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.True(c.NoOut);
    }

    // DECISIONS 39: a forgotten check-out still counts to shift end, but late minutes are deducted like any day.
    [Fact]
    public void NoOut_late_arrival_loses_the_late_minutes()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("11:47") }, D("2026-12-02"), Ctx())!;
        Assert.True(c.NoOut);
        Assert.Equal(227, c.Late);
        Assert.Equal(240, c.Mins);   // 11:47–17:30 minus lunch 12:00–13:30 = 253 → rounded down to 30'
        Assert.Equal(0.5m, c.Cong);
        Assert.Equal("½", c.Sym);
    }

    [Fact]
    public void NoOut_with_approved_late_request_counts_full()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("11:47"), LateStatus = "ok" }, D("2026-12-02"), Ctx())!;
        Assert.True(c.NoOut);
        Assert.Equal(0, c.Late);
        Assert.Equal(480, c.Mins);
        Assert.Equal(1, c.Cong);
    }

    [Fact]
    public void NoOut_keeps_ot_of_the_request()
    {
        var r = new DayInput { In = T("08:00"), OtFrom = T("17:30"), OtTo = T("19:30"), OtRequestDate = D("2026-12-02") };
        var c = AttendanceRules.Calc(r, D("2026-12-02"), Ctx())!;
        Assert.True(c.NoOut);
        Assert.Equal(120, c.Ot);
        Assert.Equal(480, c.Mins);
    }

    [Fact]
    public void Leave_days_skip_weekend()
    {
        var days = AttendanceRules.LeaveDays(D("2026-12-04"), D("2026-12-07"), "full", Ctx());
        Assert.Equal([D("2026-12-04"), D("2026-12-07")], days.Select(x => x.Day));
    }
}
