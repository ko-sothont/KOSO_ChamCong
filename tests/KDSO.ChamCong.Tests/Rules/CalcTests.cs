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
        // DECISIONS 45: late not made up no longer cuts the day (reference: 450); it goes to Giờ âm.
        Assert.Equal(480, c.Mins); Assert.Equal(1, c.Cong); Assert.Equal(20, c.Late); Assert.Equal("m", c.Cls);
    }

    [Fact]
    public void A4_same_day_makeup()
    {
        var c = AttendanceRules.Calc(Rec("08:15", "17:45"), D("2026-12-01"), Ctx())!;
        Assert.Equal(480, c.Mins); Assert.Equal(0, c.Late); Assert.Equal(15, c.Mk);
    }

    [Fact]
    public void Week_negative_hours_show_late_not_yet_made_up()
    {
        // Mon 07/12/2026: in 08:15, out 17:30 → 15′ owed this week = 0,25 h.
        var late = Recs(("2026-12-07", Rec("08:15", "17:30")));
        Assert.Equal(0.25m, AttendanceRules.WeekNeg(late, D("2026-12-09"), Ctx()));
        // Wed 09/12 stays until 17:45 → the 15′ is made up, the week is back to 0.
        var madeUp = Recs(("2026-12-07", Rec("08:15", "17:30")), ("2026-12-09", Rec("08:00", "17:45")));
        Assert.Equal(0m, AttendanceRules.WeekNeg(madeUp, D("2026-12-09"), Ctx()));
        // Only the week counts: last week's debt is not carried into Mon 14/12.
        Assert.Equal(0m, AttendanceRules.WeekNeg(late, D("2026-12-14"), Ctx()));
    }

    [Fact]
    public void Check_in_after_shift_end_is_not_a_full_day_with_negative_hours()
    {
        // Came only for the evening (in 22:49 on a working day): no công, nothing owed in Giờ âm.
        var recs = Recs(("2026-12-08", Rec("22:49", "23:30")));
        var c = AttendanceRules.CalcW(recs, D("2026-12-08"), Ctx())!;
        Assert.Equal(0, c.Cong);
        Assert.True(c.LateCut);
        Assert.Equal(0m, AttendanceRules.WeekNeg(recs, D("2026-12-08"), Ctx()));
    }

    [Fact]
    public void Late_not_made_up_moves_to_month_negative_hours_once_the_week_ends()
    {
        // Mon 07/12 late 15′ (never made up) and Mon 14/12 late 20′ (week still running on 16/12).
        var recs = Recs(("2026-12-07", Rec("08:15", "17:30")), ("2026-12-14", Rec("08:20", "17:30")));
        var days = AttendanceRules.MonthDays(2026, 12);
        var s = AttendanceRules.Summary(recs, days, _ => "", Ctx("2026-12-16"));
        Assert.Equal(0.25m, s.LateNeg);            // only the ended week (07–13/12)
        Assert.Equal(0m, s.Neg);                   // Giờ âm ĐC is the adjustment-leave hours only
        Assert.Equal(2, s.Late);                   // both still count as late
        Assert.Equal(2, s.Cong);                   // full công on both days
        Assert.Equal(1m / 3m, AttendanceRules.WeekNeg(recs, D("2026-12-16"), Ctx("2026-12-16")));
    }

    [Fact]
    public void Late_cannot_be_made_up_by_days_of_the_next_month_even_in_the_same_week()
    {
        // Mon 30/11 late 20′, Tue 01/12 (same Mon–Sun week) stays 20′ longer: 30/11 still owes 20′.
        var recs = Recs(("2026-11-30", Rec("08:20", "17:30")), ("2026-12-01", Rec("08:00", "17:50")));
        var c = AttendanceRules.CalcW(recs, D("2026-11-30"), Ctx("2026-12-17"))!;
        Assert.Equal(20, c.Late);
        Assert.Equal(1m / 3m, AttendanceRules.WeekNeg(recs, D("2026-11-30"), Ctx("2026-12-17")));
        Assert.Equal(0m, AttendanceRules.WeekNeg(recs, D("2026-12-01"), Ctx("2026-12-17")));
    }

    [Fact]
    public void Ot_smaller_than_adjustment_leave_offsets_hour_for_hour_and_the_rest_stays_in_negative_hours()
    {
        // DECISIONS 48: 1 h OT = 1 h Giờ âm ĐC. OT 2.5 h vs ĐC 4 h: 1.5 h ĐC left in Giờ âm, no OT left, Tổng giờ công = Giờ công.
        var recs = Recs(
            ("2026-12-07", Rec("08:15", "17:30")),                                                  // late 15′, never made up
            ("2026-12-08", new DayInput { Status = "R", LeaveFraction = 0.5m, HalfPart = "am", In = T("13:28"), Out = T("17:33") }), // ĐC 4 h
            ("2026-12-09", new DayInput
            {
                In = T("08:00"), Out = T("20:00"), OtFrom = T("17:30"), OtTo = T("20:00"), OtRequestDate = D("2026-12-09"),
                OtStatus = "ok", OtDecidedBy = "NV002",
            }));                                                                                    // OT 2.5 h approved
        var s = AttendanceRules.Summary(recs, AttendanceRules.MonthDays(2026, 12), _ => "", Ctx("2026-12-16"));
        Assert.Equal(0.25m, s.LateNeg);
        Assert.Equal(4m, s.Neg);
        Assert.Equal(2.5m, s.OtAll);
        Assert.Equal(1.5m, s.NegLeft);
        Assert.Equal(1.75m, s.NegAll);             // late 0.25 + ĐC left 1.5
        Assert.Equal(0m, s.OtNet);
        Assert.Equal(0m, s.Conv);
        Assert.Equal(s.Mins / 60m + s.Ph + 4m, s.Hrs);   // DECISIONS 49: Giờ công keeps the 4 h ĐC
        Assert.Equal(s.Hrs, s.TotalHrs);
        var row = KDSO.ChamCong.Core.Rules.CloseRow.From(s, "", false);
        Assert.Equal(1.75m, row.NegAll);
        Assert.Equal(row.Hrs, row.TotalHrs);
    }

    [Fact]
    public void Ot_larger_than_adjustment_leave_adds_the_surplus_to_total_hours()
    {
        // DECISIONS 48: OT 5 h vs ĐC 4 h: ĐC fully covered, 1 h OT left goes to Tổng giờ công (and Quy đổi OT).
        var recs = Recs(
            ("2026-12-08", new DayInput { Status = "R", LeaveFraction = 0.5m, HalfPart = "am", In = T("13:28"), Out = T("17:33") }), // ĐC 4 h
            ("2026-12-09", new DayInput
            {
                In = T("08:00"), Out = T("22:30"), OtFrom = T("17:30"), OtTo = T("22:30"), OtRequestDate = D("2026-12-09"),
                OtStatus = "ok", OtDecidedBy = "NV002",
            }));                                                                                    // OT 5 h approved
        var ctx = Ctx("2026-12-16");
        var s = AttendanceRules.Summary(recs, AttendanceRules.MonthDays(2026, 12), _ => "", ctx);
        var fullConv = 5m * ctx.Settings.OtRatesDay[0] / 100m;
        Assert.Equal(5m, s.OtAll);
        Assert.Equal(0m, s.NegLeft);
        Assert.Equal(0m, s.NegAll);
        Assert.Equal(1m, s.OtNet);
        Assert.Equal(fullConv / 5m, s.Conv);       // conversion on the 1 h left
        Assert.Equal(s.Mins / 60m + s.Ph + 4m, s.Hrs);   // DECISIONS 49: Giờ công keeps the 4 h ĐC
        Assert.Equal(s.Hrs + 1m, s.TotalHrs);
        var row = KDSO.ChamCong.Core.Rules.CloseRow.From(s, "", false);
        Assert.Equal(row.Hrs + 1m, row.TotalHrs);
        Assert.Equal(0m, row.NegAll);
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
        Assert.Equal(480, c.Mins); Assert.Equal(15, c.Late); Assert.Equal(15, c.Over); // DECISIONS 45 (reference 450)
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
        Assert.Equal(480, c.Mins); Assert.Equal(30, c.Late); Assert.Equal(30, c.Over); // DECISIONS 45 (reference 450)
    }

    [Fact]
    public void A9_month_split_week()
    {
        var recs = Recs(("2026-12-30", Rec("08:25", "17:30")), ("2026-12-31", Rec("08:00", "17:45")),
            ("2027-01-01", Rec("08:00", "18:00")));
        var c = AttendanceRules.CalcW(recs, D("2026-12-30"), Ctx("2027-01-05"))!;
        Assert.Equal(15, c.Wk); Assert.Equal(10, c.Late); Assert.Equal(480, c.Mins); // DECISIONS 45 (reference 450)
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

    // DECISIONS 39: a working day left without check-out counts nothing until the check-out is fixed.
    [Fact]
    public void NoOut_past_day_counts_nothing_until_fixed()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("08:00") }, D("2026-12-02"), Ctx())!;
        Assert.True(c.NoOut);
        Assert.Equal(0, c.Mins);
        Assert.Equal(0, c.Cong);
        Assert.Equal("?", c.Sym);
    }

    [Fact]
    public void NoOut_late_arrival_counts_nothing_and_no_late_until_fixed()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("11:47") }, D("2026-12-02"), Ctx())!;
        Assert.True(c.NoOut);
        Assert.Equal(0, c.Mins);
        Assert.Equal(0, c.Cong);
        Assert.Equal(0, c.Late);
    }

    [Fact]
    public void NoOut_has_no_ot_even_with_a_request()
    {
        var r = new DayInput { In = T("08:00"), OtFrom = T("17:30"), OtTo = T("19:30"), OtRequestDate = D("2026-12-02") };
        var c = AttendanceRules.Calc(r, D("2026-12-02"), Ctx())!;
        Assert.True(c.NoOut);
        Assert.Equal(0, c.Ot);
        Assert.Equal(0, c.Mins);
    }

    [Fact]
    public void NoOut_today_is_still_open()
    {
        var c = AttendanceRules.Calc(new DayInput { In = T("08:00") }, D("2026-12-06"), Ctx("2026-12-06"))!;
        Assert.False(c.NoOut);
        Assert.True(c.Open);
    }

    [Fact]
    public void Leave_days_skip_weekend()
    {
        var days = AttendanceRules.LeaveDays(D("2026-12-04"), D("2026-12-07"), "full", Ctx());
        Assert.Equal([D("2026-12-04"), D("2026-12-07")], days.Select(x => x.Day));
    }
}
