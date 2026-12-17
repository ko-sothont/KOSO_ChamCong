using System;
using System.Collections.Generic;
using System.Linq;

namespace KDSO.ChamCong.Core.Rules;

/// <summary>Frozen payroll numbers of one employee for a closed month (reference S.close[ym].rows[id]).</summary>
public sealed class CloseRow
{
    public decimal Cong { get; set; }
    public decimal Paid { get; set; }
    public decimal Hrs { get; set; }
    public decimal Ph { get; set; }
    public decimal Mins { get; set; }
    public decimal Hol { get; set; }
    public decimal Neg { get; set; }
    /// <summary>Giờ âm from late not made up (DECISIONS 45).</summary>
    public decimal LateNeg { get; set; }
    public decimal OtAll { get; set; }
    public decimal? OtNet { get; set; }
    public decimal OtWait { get; set; }
    public decimal Conv { get; set; }
    public decimal V { get; set; }
    public decimal P { get; set; }
    public decimal Late { get; set; }
    public decimal Adj { get; set; }
    public Dictionary<string, decimal> Lv { get; set; } = new();
    /// <summary>Submission stamp "yyyy-MM-dd HH:mm" or "".</summary>
    public string Sub { get; set; } = "";
    public bool SubAuto { get; set; }
    /// <summary>Admin adjustments per field (reference row.ed).</summary>
    public Dictionary<string, CloseEdit>? Ed { get; set; }

    public decimal NetOt => OtNet ?? Math.Max(0, OtAll - Neg);
    /// <summary>Giờ âm (DECISIONS 47/48): late not made up + Giờ âm ĐC not covered by OT.</summary>
    public decimal NegAll => LateNeg + Math.Max(0, Neg - OtAll);
    /// <summary>Tổng giờ công (DECISIONS 48): Giờ công + OT được tính.</summary>
    public decimal TotalHrs => Hrs + NetOt;

    public static CloseRow From(MonthSummary s, string sub, bool subAuto) => new()
    {
        Cong = s.Cong, Paid = s.Paid, Hrs = s.Hrs, Ph = s.Ph, Mins = s.Mins, Hol = s.Hol, Neg = s.Neg, LateNeg = s.LateNeg,
        OtAll = s.OtAll, OtNet = s.OtNet, OtWait = s.OtWait, Conv = s.Conv, V = s.V, P = s.P,
        Late = s.Late, Adj = s.Adj, Lv = new Dictionary<string, decimal>(s.Lv), Sub = sub, SubAuto = subAuto,
    };

    /// <summary>Value of a CAF field.</summary>
    public decimal Get(string f) => f switch
    {
        "cong" => Cong, "paid" => Paid, "hrs" => Hrs, "neg" => Neg, "lateNeg" => LateNeg, "otAll" => OtAll, "otNet" => NetOt,
        "v" => V, "late" => Late, _ => 0,
    };

    public void Set(string f, decimal v)
    {
        switch (f)
        {
            case "cong": Cong = v; break;
            case "paid": Paid = v; break;
            case "hrs": Hrs = v; break;
            case "neg": Neg = v; break;
            case "lateNeg": LateNeg = v; break;
            case "otAll": OtAll = v; break;
            case "otNet": OtNet = v; break;
            case "v": V = v; break;
            case "late": Late = v; break;
        }
    }
}

/// <summary>One admin adjustment of a closed field (reference row.ed[f]).</summary>
public sealed class CloseEdit
{
    public string Old { get; set; } = "";
    public string At { get; set; } = "";
    public string By { get; set; } = "";
    public string Why { get; set; } = "";
}

/// <summary>A field changed by a staff edit while the month was reopened (reference row.se[f]).</summary>
public sealed class StaffEditMark
{
    public string Old { get; set; } = "";
    public string At { get; set; } = "";
}

/// <summary>Submission state of one employee for one month (reference subInfo).</summary>
public sealed class SubState
{
    /// <summary>'reopen' | 'sent' | 'auto' | 'open' | 'early'</summary>
    public string St { get; set; } = "early";
    /// <summary>Deadline (submission deadline, or the reopen end date when reopened).</summary>
    public DateTime Dl { get; set; }
    public DateTime From { get; set; }
    public int Left { get; set; }
    public bool Locked => St == "sent" || St == "auto";
}

/// <summary>Month submission and close rules (reference subInfo, locked, closeDay, isClosed, autoClose, CAF).</summary>
public static class MonthCloseRules
{
    /// <summary>Reference SST.</summary>
    public static readonly IReadOnlyDictionary<string, string> StateNames = new Dictionary<string, string>
    {
        ["reopen"] = "Đang mở cho sửa", ["sent"] = "Đã gửi", ["auto"] = "Hệ thống tự gửi", ["open"] = "Chưa gửi", ["early"] = "Chưa đến kỳ gửi",
    };

    /// <summary>Reference CAF: closed fields the Admin may adjust, in display order.</summary>
    public static readonly IReadOnlyList<KeyValuePair<string, string>> Fields = new[]
    {
        new KeyValuePair<string, string>("cong", "Công làm"), new KeyValuePair<string, string>("paid", "Hưởng lương"),
        new KeyValuePair<string, string>("hrs", "Tổng giờ công"), new KeyValuePair<string, string>("neg", "Giờ âm ĐC"),
        new KeyValuePair<string, string>("lateNeg", "Giờ âm đi trễ"),
        new KeyValuePair<string, string>("otAll", "OT đã duyệt"), new KeyValuePair<string, string>("otNet", "OT được tính"),
        new KeyValuePair<string, string>("v", "Vắng"), new KeyValuePair<string, string>("late", "Lần đi muộn"),
    };

    public static string FieldName(string f) => Fields.FirstOrDefault(x => x.Key == f).Value ?? f;

    public static (int Year, int Month) ParseYm(string ym) => (int.Parse(ym.Substring(0, 4)), int.Parse(ym.Substring(5, 2)));

    /// <summary>JS new Date(y, m, day) with m = month number: day "day" of the next month (overflow rolls over).</summary>
    public static DateTime NextMonthDay(string ym, int day)
    {
        var (y, m) = ParseYm(ym);
        return new DateTime(y, m, 1).AddMonths(1).AddDays(day - 1);
    }

    /// <summary>Reference closeDay: ot_close_day (default 5) of the next month.</summary>
    public static DateTime CloseDay(string ym, int otCloseDay) => NextMonthDay(ym, otCloseDay > 0 ? otCloseDay : 5);

    /// <summary>Reference isClosed: the close day has passed.</summary>
    public static bool IsClosed(string ym, DateTime today, int otCloseDay) => today > CloseDay(ym, otCloseDay);

    /// <summary>Reference subInfo. reopenUntil = active reopen end date (null if none or closed early).</summary>
    public static SubState SubInfo(string ym, DateTime today, int subDay, int subFrom, bool submitted, DateTime? reopenUntil)
    {
        var (y, m) = ParseYm(ym);
        var dl = NextMonthDay(ym, subDay);
        var from = new DateTime(y, m, Math.Min(subFrom, DateTime.DaysInMonth(y, m)));
        if (reopenUntil is { } until && today <= until)
            return new SubState { St = "reopen", Dl = until, From = from, Left = (int)Math.Round((until - today).TotalDays) };
        var st = submitted ? "sent" : today > dl ? "auto" : today >= from ? "open" : "early";
        return new SubState { St = st, Dl = dl, From = from, Left = (int)Math.Round((dl - today).TotalDays) };
    }

    /// <summary>
    /// Reference autoClose: months 1..3 before the current one that passed their close day, are not closed yet
    /// and have at least one attendance record.
    /// </summary>
    public static IReadOnlyList<string> MonthsToClose(DateTime today, int otCloseDay, Func<string, bool> isClosedAlready, Func<string, bool> hasRecords)
    {
        var list = new List<string>();
        var cur = new DateTime(today.Year, today.Month, 1);
        for (var i = 1; i <= 3; i++)
        {
            var ym = cur.AddMonths(-i).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            if (IsClosed(ym, today, otCloseDay) && !isClosedAlready(ym) && hasRecords(ym)) list.Add(ym);
        }
        return list;
    }

    /// <summary>Changed CAF fields between two rows: (field, old text, new text), reference num() formatting.</summary>
    public static List<string[]> Diff(CloseRow? old, CloseRow now)
    {
        var ch = new List<string[]>();
        if (old == null) return ch;
        foreach (var f in Fields)
        {
            decimal a = old.Get(f.Key), b = now.Get(f.Key);
            if (a != b) ch.Add(new[] { f.Key, Fmt.Num(a), Fmt.Num(b) });
        }
        return ch;
    }

    /// <summary>Reference fT: "HH:mm · dd/MM".</summary>
    public static string Ft(DateTimeOffset at)
    {
        var v = at.ToOffset(TimeSpan.FromHours(7));
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return v.ToString("HH:mm", inv) + " · " + v.ToString("dd/MM", inv);
    }

    /// <summary>Reference stamp(): "yyyy-MM-dd HH:mm" in Asia/Bangkok.</summary>
    public static string Stamp(DateTimeOffset at) =>
        at.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
