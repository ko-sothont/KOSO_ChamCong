using System;
using System.Collections.Generic;
using System.Linq;

namespace KDSO.ChamCong.Core.Rules;

/// <summary>
/// Faithful port of the reference attendance rules (reference/app-reference.html):
/// isHol, baseW, dayKind, dtype, shift, fullStdH, negH, calc, wkSeg, wkPool, calcW, otInfo, summary.
/// Minutes are int; day weights and hours are decimal.
/// </summary>
public static class AttendanceRules
{
    public static int Tm(TimeSpan t) => (int)t.TotalMinutes;
    private static int? Tm(TimeSpan? t) => t is { } v ? (int)v.TotalMinutes : null;
    private static int R30(int m) => Math.Max(0, m) / 30 * 30;

    public static bool IsHol(DateTime d, RuleContext ctx) => ctx.Settings.Holidays.Any(h => h.Date == d.Date);

    /// <summary>DECISIONS 52: short label for a narrow day cell: "Bù" (make-up day), "Tết", else "Lễ".</summary>
    public static string HolidayShort(string name) =>
        name.StartsWith("Nghỉ bù", StringComparison.Ordinal) ? "Bù" : name.StartsWith("Tết", StringComparison.Ordinal) ? "Tết" : "Lễ";

    /// <summary>DECISIONS 52: name of the holiday on <paramref name="d"/> ("Nghỉ lễ" when unnamed), null when not a holiday.</summary>
    public static string? HolidayName(DateTime d, RuleContext ctx) =>
        !IsHol(d, ctx) ? null : ctx.Settings.HolidayNames.FirstOrDefault(h => h.Date.Date == d.Date && h.Name != "")?.Name ?? "Nghỉ lễ";

    public static decimal BaseW(DateTime d, RuleContext ctx)
    {
        var w = d.DayOfWeek;
        if (w == DayOfWeek.Sunday) return 0;
        if (w == DayOfWeek.Saturday)
            return ctx.Settings.SaturdayMode == "nghi" ? 0 : ctx.Settings.SaturdayMode == "sang" ? 0.5m : 1;
        return 1;
    }

    /// <summary>'hol' | 'off' | 'half' | 'full'</summary>
    public static string DayKind(DateTime d, RuleContext ctx)
    {
        if (IsHol(d, ctx)) return "hol";
        var w = BaseW(d, ctx);
        return w == 0 ? "off" : w == 0.5m ? "half" : "full";
    }

    /// <summary>0 working day, 1 weekly day off, 2 holiday.</summary>
    public static int Dtype(DateTime d, RuleContext ctx)
    {
        var k = DayKind(d, ctx);
        return k == "hol" ? 2 : k == "off" ? 1 : 0;
    }

    public static ShiftInfo? Shift(DateTime d, RuleContext ctx)
    {
        var k = DayKind(d, ctx);
        if (k is "off" or "hol") return null;
        var c = ctx.Settings;
        var start = Tm(c.WorkStart);
        var end = k == "half" ? Tm(c.LunchStart) : Tm(c.WorkEnd);
        var lunch = k == "half" ? 0 : Math.Max(0, Tm(c.LunchEnd) - Tm(c.LunchStart));
        return new ShiftInfo { Start = start, End = end, Std = Math.Max(30, end - start - lunch), Weight = k == "half" ? 0.5m : 1 };
    }

    public static decimal FullStdH(RuleContext ctx)
    {
        var c = ctx.Settings;
        return Math.Max(0.5m, (Tm(c.WorkEnd) - Tm(c.WorkStart) - Math.Max(0, Tm(c.LunchEnd) - Tm(c.LunchStart))) / 60m);
    }

    /// <summary>Hours of a negative (or paid) leave part: am | pm | half | full.</summary>
    public static decimal NegH(DateTime d, string half, RuleContext ctx)
    {
        var sh = Shift(d, ctx);
        if (sh == null) return 0;
        var c = ctx.Settings;
        int st = Tm(c.WorkStart), en = Tm(c.WorkEnd), ls = Tm(c.LunchStart), le = Tm(c.LunchEnd);
        if (sh.Weight < 1) return Math.Max(0, Math.Min(en, ls) - st) / 60m * (half == "full" ? 1 : 0.5m);
        return half == "am" ? (ls - st) / 60m : half == "pm" ? (en - le) / 60m : half == "half" ? FullStdH(ctx) / 2 : FullStdH(ctx);
    }

    /// <summary>DECISIONS 34: hours of a Nghỉ điều chỉnh time range inside the shift, lunch excluded.</summary>
    public static decimal NegRange(DateTime d, TimeSpan from, TimeSpan to, RuleContext ctx)
    {
        var sh = Shift(d, ctx);
        if (sh == null) return 0;
        int s = Math.Max((int)from.TotalMinutes, sh.Start), e = Math.Min((int)to.TotalMinutes, sh.End);
        if (e <= s) return 0;
        var m = e - s;
        if (sh.Weight == 1)
        {
            int ls = Tm(ctx.Settings.LunchStart), le = Tm(ctx.Settings.LunchEnd);
            m -= Math.Max(0, Math.Min(e, le) - Math.Max(s, ls));
        }
        return Math.Max(0, m) / 60m;
    }

    public static DayResult? Calc(DayInput? r, DateTime ds, RuleContext ctx)
    {
        if (r == null) return null;
        var sh = Shift(ds, ctx);
        var w = sh?.Weight ?? 0;
        var g = ctx.Settings.GraceMin;
        var st = r.Status ?? "";
        decimal? hrs = r.HalfPart == "hours" && r.LeaveFrom is { } lf && r.LeaveTo is { } lt0 && sh != null ? NegRange(ds, lf, lt0, ctx) : null;
        var part = hrs != null ? Math.Min(1, hrs.Value * 60 / sh!.Std) : r.LeaveFraction == 0.5m ? 0.5m : 1;
        var o = new DayResult { Dt = Dtype(ds, ctx), St = st };
        if (st == "V") o.Abs = w * part;
        else if (st != "") o.Lv = w * part;
        var lt = st != "" ? ctx.LeaveTypeOf(st) : null;
        var ng = lt?.Negative == true;
        var halfKey = part < 1 ? (r.HalfPart ?? "half") : "full";
        if (ng) o.Neg = hrs ?? NegH(ds, halfKey, ctx);
        if (st != "" && !ng && (st == "L" || lt?.Paid == true)) o.Ph = hrs ?? NegH(ds, halfKey, ctx);
        var lsym = st != "" ? (ng ? "−" + Fmt.Num(o.Neg) : (part < 1 ? "½" : "") + ctx.LeaveSymbol(st)) : "";
        var a = Tm(r.In);
        // DECISIONS 37: an approved đơn đi trễ counts the day as on time (no late, full hours from shift start).
        if (r.LateStatus == "ok" && sh != null && st == "" && a > sh.Start) a = sh.Start;
        var b = Tm(r.Out);
        if (a == null)
        {
            if (st == "") return null;
            o.Sym = lsym;
            o.Cls = st == "V" ? "v" : st == "CT" ? "x" : ng ? "ng" : "p";
            return o;
        }
        if (sh != null && st == "" && a > sh.Start + g) o.Late = a.Value - sh.Start;

        var q = r.HasOtRequest;
        var qf = Tm(r.OtFrom);
        var qt = Tm(r.OtTo);
        var ls = Tm(ctx.Settings.LunchStart);
        var le = Tm(ctx.Settings.LunchEnd);
        int ReqRaw(int lo, int? hi)
        {
            if (!q || qf == null || qt == null || hi == null) return 0;
            var s = Math.Max(qf.Value, lo);
            var e = Math.Min(qt.Value, hi.Value);
            var m = Math.Max(0, e - s);
            if (sh == null || sh.Weight == 1) m -= Math.Max(0, Math.Min(e, le) - Math.Max(s, ls));
            return Math.Max(0, m);
        }
        // DECISIONS 36: the OT punch pair after check-out. Left open on a past day it runs to the request end,
        // like a missing check-out (NoOut) does for the main pair.
        var oi = Tm(r.OtIn);
        var oo = Tm(r.OtOut) ?? (ds < ctx.Today ? qt : null);
        var segOt = oi != null ? ReqRaw(oi.Value, oo) : 0;
        int ReqOt(int lo, int? hi) => R30(ReqRaw(lo, hi) + segOt);
        if (oi != null && Tm(r.OtOut) is { } oc) o.OtSeg = Math.Max(0, oc - oi.Value);

        // DECISIONS 39: a past working day without check-out counts nothing (no hours, no công, no OT, no late)
        // until the check-out is fixed in Bảng công. The reference gave the full shift. Leave days keep the reference rule.
        if (b == null && sh != null && ds < ctx.Today && st == "")
        {
            o.NoOut = true;
            o.Late = 0;
            o.Sym = "?";
            o.Cls = "h";
            return o;
        }
        if (b == null)
        {
            if (sh != null && ds < ctx.Today)
            {
                o.Ot = q ? ReqOt(sh.End, qt) : 0;
                o.NoOut = true;
                o.Mins = sh.Std;
                var av = Math.Max(0, w - o.Lv - o.Abs);
                o.Cong = av;
                o.Sym = st != "" ? lsym : o.Late > 0 ? "M" : "X";
                o.Cls = st != "" ? "h" : o.Late > 0 ? "m" : "x";
                return o;
            }
            if (sh == null && q && ds < ctx.Today)
            {
                o.Ot = ReqOt(a.Value, qt);
                o.Sym = o.Dt == 2 ? "L+" : "+";
                o.Cls = "o";
                return o;
            }
            o.Sym = "•";
            o.Cls = "w";
            o.Open = true;
            return o;
        }

        var mins = Math.Max(0, b.Value - (sh != null && a > sh.Start && a <= sh.Start + g ? sh.Start : a.Value));
        if (sh == null || sh.Weight == 1) mins -= Math.Max(0, Math.Min(b.Value, le) - Math.Max(a.Value, ls));
        if (sh == null)
        {
            o.Ot = ReqOt(a.Value, b);
            o.Extra = mins;
            o.Sym = o.Dt == 2 ? "L+" : "+";
            o.Cls = "o";
            return o;
        }
        var lm = ctx.Settings.LateMakeupMax;
        var mk = o.Late > 0 ? Math.Min(o.Late, Math.Min(lm, Math.Max(0, b.Value - sh.End))) : 0;
        var oe = sh.End + mk;
        o.LateRaw = o.Late;
        o.Mk = mk;
        o.Late -= mk;
        var ot = ReqOt(oe, b);
        var mainOt = R30(ReqRaw(oe, b)); // OT inside the main pair; the OT pair is outside mins
        o.Ot = ot;
        o.OtSegOt = ot - mainOt;
        o.Otn = 0;
        o.Extra = Math.Max(0, b.Value - oe);
        // DECISIONS 45: late not made up no longer cuts the day's hours (reference: cap at Std − late);
        // the minutes are counted back here and owed in H âm tuần, then Giờ âm once the week ends.
        // Check-in at or after shift end (e.g. only the evening OT) keeps the reference rule: the late cuts the day.
        o.LateCut = o.Late > 0 && a.Value >= sh.End;
        var baseM = o.LateCut
            ? Math.Min(Math.Max(0, mins - mainOt), sh.Std - o.Late)
            : Math.Min(Math.Max(0, mins - mainOt) + o.Late, sh.Std);
        var avail = Math.Max(0, w - o.Lv - o.Abs);
        var need = sh.Std * avail / w;
        var ratio = need != 0 ? Math.Min(baseM, need) / need : 0;
        o.Base = baseM;
        o.Need = need;
        o.Avail = avail;
        o.W = w;
        o.Std = sh.Std;
        o.Mins = R30(baseM);
        o.Cong = avail != 0 ? (ratio >= 0.875m ? avail : ratio >= 0.4m ? avail / 2 : 0) : 0;
        if (st != "")
        {
            o.Sym = lsym;
            o.Cls = "h";
            return o;
        }
        o.Sym = o.Cong == w ? (o.Late > 0 ? "M" : "X") : o.Cong > 0 ? "½" : "–";
        o.Cls = o.Cong == w ? (o.Late > 0 ? "m" : "x") : "h";
        return o;
    }

    /// <summary>DECISIONS 65: below this many minutes late no đơn đi trễ is needed.</summary>
    public const int LateRequestMin = 10;

    /// <summary>DECISIONS 65: what a late check-in calls for. "" under 10′; "request" (đơn đi trễ) from 10′ up to the
    /// make-up limit (30′); "offdc" (Nghỉ điều chỉnh) beyond it, like leaving more than 30′ late counts as OT.</summary>
    public static string LateAction(int late, int limit) =>
        late < LateRequestMin ? "" : late <= limit ? "request" : "offdc";

    /// <summary>Monday..Sunday week of the day, limited to days in the same month.</summary>
    public static IReadOnlyList<DateTime> WeekSegment(DateTime ds)
    {
        var d = ds.Date;
        var k = ((int)d.DayOfWeek + 6) % 7;
        var list = new List<DateTime>();
        for (var i = 0; i < 7; i++)
        {
            var x = d.AddDays(i - k);
            if (x.Year == d.Year && x.Month == d.Month) list.Add(x);
        }
        return list;
    }

    public static WeekPool WkPool(Func<DateTime, DayInput?> recOf, DateTime ds, RuleContext ctx)
    {
        var seg = WeekSegment(ds);
        var cs = seg.Select(d => (d, c: Calc(recOf(d), d, ctx))).ToList();
        var p = new WeekPool { End = seg[seg.Count - 1] };
        var pool = 0;
        foreach (var (d, c) in cs)
        {
            var sp = c != null && c.St == "" && c.Late == 0 && c.Base != null ? Math.Max(0, c.Extra - (c.Ot - c.OtSegOt)) : 0;
            if (sp > 0) { pool += sp; p.Sources.Add((d, sp)); }
        }
        var lm = ctx.Settings.LateMakeupMax;
        foreach (var (d, c) in cs)
        {
            if (c != null && c.Late > 0 && c.Base != null)
            {
                var u = Math.Min(c.Late, Math.Min(Math.Max(0, lm - c.Mk), pool));
                pool -= u;
                p.Credit[d] = u;
            }
        }
        p.Left = pool;
        return p;
    }

    /// <summary>H âm tuần (DECISIONS 44): late minutes still not made up in the week of <paramref name="ds"/>
    /// (Monday–Sunday, same month), in hours. Back to 0 once the week's extra time covers them; never carried over.</summary>
    public static decimal WeekNeg(Func<DateTime, DayInput?> recOf, DateTime ds, RuleContext ctx) =>
        WeekSegment(ds).Sum(d => CalcW(recOf, d, ctx)?.LateOwed ?? 0) / 60m;

    /// <summary>DECISIONS 51: the last working day of the week segment (Friday, or the last working day of the month when
    /// the month ends mid-week): the day an employee is warned that H âm tuần will not be made up next week.</summary>
    public static bool IsWeekNegWarnDay(DateTime d, RuleContext ctx) =>
        Shift(d, ctx) != null && WeekSegment(d).Where(x => x > d.Date).All(x => Shift(x, ctx) == null);

    /// <summary>calc plus week make-up of late minutes.</summary>
    public static DayResult? CalcW(Func<DateTime, DayInput?> recOf, DateTime ds, RuleContext ctx)
    {
        var c0 = Calc(recOf(ds), ds, ctx);
        if (c0 == null || c0.Late == 0 || c0.Base == null) return c0;
        var lm = ctx.Settings.LateMakeupMax;
        var o = c0.Clone();
        o.Over = Math.Max(0, c0.LateRaw - lm);
        var p = WkPool(recOf, ds, ctx);
        var u = p.Credit.TryGetValue(ds.Date, out var x) ? x : 0;
        o.WkLate = o.Late;
        o.WkEnd = p.End;
        o.WkSrc = p.Sources.Where(s => s.Day != ds.Date).ToList();
        if (u == 0) return o;
        o.Wk = u;
        o.Late -= u;
        var b = Math.Min(c0.Base.Value + u, c0.Std);
        o.Mins = b / 30 * 30;
        var ratio = o.Need != 0 ? Math.Min(b, o.Need) / o.Need : 0;
        o.Cong = o.Avail != 0 ? (ratio >= 0.875m ? o.Avail : ratio >= 0.4m ? o.Avail / 2 : 0) : 0;
        if (o.St == "")
        {
            o.Sym = o.Cong == o.W ? (o.Late > 0 ? "M" : "X") : o.Cong > 0 ? "½" : "–";
            o.Cls = o.Cong == o.W ? (o.Late > 0 ? "m" : "x") : "h";
        }
        return o;
    }

    /// <summary>Approval deadline: day ot_close_day of the month after the request date.</summary>
    public static DateTime NextMonthDay(DateTime d, int day)
    {
        var first = new DateTime(d.Year, d.Month, 1).AddMonths(1);
        return first.AddDays(day - 1);
    }

    /// <summary>Status 'wait' | 'ok' | 'no' | 'exp' and pay mode.</summary>
    public static (string Status, string Mode) OtInfo(DayInput? r, RuleContext ctx)
    {
        var s = r?.OtDecidedBy != null && (r.OtStatus == "ok" || r.OtStatus == "no") ? r.OtStatus! : "wait";
        if (s == "wait" && r?.OtRequestDate is { } rd &&
            ctx.Today > NextMonthDay(rd, ctx.Settings.OtCloseDay > 0 ? ctx.Settings.OtCloseDay : 5))
            s = "exp";
        return (s, r?.PayMode ?? "pay");
    }

    public static IReadOnlyList<DateTime> MonthDays(int year, int month) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(d => new DateTime(year, month, d)).ToList();

    public static MonthSummary Summary(Func<DateTime, DayInput?> recOf, IReadOnlyList<DateTime> days,
        Func<DateTime, string> offWhy, RuleContext ctx)
    {
        var s = new MonthSummary();
        foreach (var d in days)
        {
            var r = recOf(d);
            var c = CalcW(recOf, d, ctx);
            if (IsHol(d, ctx) && !(r?.Status is { Length: > 0 } rs && rs != "L"))
            {
                s.Hol += BaseW(d, ctx);
                s.Ph += BaseW(d, ctx) * FullStdH(ctx);
            }
            if (c == null)
            {
                if (d < ctx.Today && Shift(d, ctx) != null && offWhy(d) == "") s.V++;
                continue;
            }
            s.Cong += c.Cong;
            s.Mins += c.Mins;
            if (c.Late > 0) s.Late++;
            if (c.Neg != 0) s.Neg += c.Neg;
            // DECISIONS 45: late still not made up when its week has ended moves to Giờ âm.
            if (c.LateOwed > 0 && WeekSegment(d).Last() < ctx.Today) s.LateNeg += c.LateOwed / 60m;
            if (c.Ph != 0) s.Ph += c.Ph;
            if (c.St != "" && c.St != "V" && !(c.St == "L" && IsHol(d, ctx)))
                s.Lv[c.St] = (s.Lv.TryGetValue(c.St, out var v) ? v : 0) + c.Lv;
            if (c.Abs != 0) s.V += c.Abs;
            s.Adj += r?.AdjCount ?? 0;
            if (c.Ot > 0)
            {
                var oi = OtInfo(r, ctx).Status;
                var hh = c.Ot / 60m;
                var n = c.Otn / 60m;
                if (oi == "wait") s.OtWait += hh;
                else if (oi is "no" or "exp") s.OtNo += hh;
                else
                {
                    s.OtAll += hh;
                    s.OtH[c.Dt] += hh - n;
                    s.OtN[c.Dt] += n;
                    s.Ot += c.Ot;
                }
            }
        }
        var rd = ctx.Settings.OtRatesDay;
        var rn = ctx.Settings.OtRatesNight;
        for (var i = 0; i < 3; i++)
            s.Conv += s.OtH[i] * (i < rd.Count ? rd[i] : 0) / 100m + s.OtN[i] * (i < rn.Count ? rn[i] : 0) / 100m;
        s.Paid = s.Cong + s.Lv.Where(kv => kv.Key == "B" || kv.Key == "L" || ctx.LeaveTypeOf(kv.Key)?.Paid == true
                                          || ctx.LeaveTypeOf(kv.Key)?.Negative == true).Sum(kv => kv.Value) + s.Hol;
        s.P = s.Lv.TryGetValue("P", out var p) ? p : 0;
        // DECISIONS 49: Giờ công keeps the Nghỉ điều chỉnh hours; they are taken back only in Tổng giờ công.
        s.Hrs = s.Mins / 60m + s.Ph + s.Neg;
        // DECISIONS 48: OT used to cover Giờ âm ĐC is not converted; Quy đổi OT is on the OT left.
        if (s.OtAll > 0) s.Conv = s.Conv * s.OtNet / s.OtAll;
        return s;
    }

    /// <summary>Reference lDays: working days of a leave with their weight (half when one day and not full).</summary>
    public static IReadOnlyList<(DateTime Day, decimal W)> LeaveDays(DateTime from, DateTime to, string part, RuleContext ctx)
    {
        var list = new List<(DateTime, decimal)>();
        if (to < from) return list;
        var d = from.Date;
        for (var g = 0; d <= to.Date && g < 370; g++, d = d.AddDays(1))
        {
            var sh = Shift(d, ctx);
            if (sh != null) list.Add((d, part != "full" && from.Date == to.Date ? sh.Weight / 2 : sh.Weight));
        }
        return list;
    }

    /// <summary>Text under the cell: week make-up explanation (reference wkTxt).</summary>
    public static string WeekText(DayResult? c, RuleContext ctx)
    {
        if (c == null) return "";
        var lm = ctx.Settings.LateMakeupMax;
        if (c.Wk > 0)
            return $"{(c.Mk > 0 ? "Muộn còn lại" : "Muộn")} {c.WkLate}′, đã bù {c.Wk}′ bằng giờ ở lại thêm trong tuần ({string.Join(", ", c.WkSrc.Select(x => Fmt.Dm(x.Day) + " +" + x.Mins + "′"))})"
                   + (c.Late > 0 && c.Over == 0 ? $" · còn {c.Late}′ chưa bù" : "");
        if (c.WkLate > 0 && c.WkEnd >= ctx.Today && lm - c.Mk > 0)
            return $"Muộn {c.WkLate}′ chưa bù — có thể ở lại thêm tối đa {Math.Min(c.WkLate, lm - c.Mk)}′ đến hết {Fmt.Dm(c.WkEnd!.Value)} để bù";
        if (c.WkLate > 0 && c.Over == 0) return $"Muộn {c.WkLate}′, trong tuần không có giờ ở lại thêm để bù: {c.Late}′ chuyển vào Giờ âm";
        return "";
    }

    /// <summary>Reference overTxt.</summary>
    public static string OverText(DayResult? c, RuleContext ctx) =>
        c != null && c.Over > 0 && c.Late > 0
            ? $"⚠ Muộn {c.LateRaw}′, vượt mức được bù {ctx.Settings.LateMakeupMax}′: {c.Over}′ vượt không được bù, sẽ vào Giờ âm (hoặc làm đơn Nghỉ điều chỉnh)"
            : "";
}
