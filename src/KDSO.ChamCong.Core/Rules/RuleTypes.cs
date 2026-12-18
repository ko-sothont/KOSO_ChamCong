using System;
using System.Collections.Generic;
using System.Globalization;
using KDSO.ChamCong.Core.Entities;

namespace KDSO.ChamCong.Core.Rules;

/// <summary>Settings, leave types and "today" (Asia/Bangkok) the rules run against.</summary>
public sealed class RuleContext
{
    public RuleContext(CompanySettings settings, IEnumerable<LeaveType> leaveTypes, DateTime today)
    {
        Settings = settings;
        var d = new Dictionary<string, LeaveType>();
        foreach (var t in leaveTypes) d[t.Code] = t;
        LeaveTypes = d;
        Today = today.Date;
    }

    public CompanySettings Settings { get; }
    public IReadOnlyDictionary<string, LeaveType> LeaveTypes { get; }
    public DateTime Today { get; }

    public LeaveType? LeaveTypeOf(string? code) => code != null && LeaveTypes.TryGetValue(code, out var t) ? t : null;

    /// <summary>Reference lsymOf.</summary>
    public string LeaveSymbol(string code) => LeaveTypeOf(code)?.Symbol is { Length: > 0 } s ? s : code;
}

/// <summary>One attendance record in the shape the reference rules read (rec).</summary>
public sealed class DayInput
{
    /// <summary>st: leave code | 'L' | 'V' | null.</summary>
    public string? Status { get; set; }
    /// <summary>lv: 1 or 0.5.</summary>
    public decimal LeaveFraction { get; set; } = 1;
    /// <summary>half: 'am' | 'pm' | 'half'.</summary>
    public string? HalfPart { get; set; }
    /// <summary>Time range of a Nghỉ điều chỉnh when HalfPart == "hours".</summary>
    public TimeSpan? LeaveFrom { get; set; }
    public TimeSpan? LeaveTo { get; set; }
    public TimeSpan? In { get; set; }
    public TimeSpan? Out { get; set; }
    /// <summary>DECISIONS 36: second punch pair after check-out ("Vào ca tăng ca" / "Ra ca tăng ca").</summary>
    public TimeSpan? OtIn { get; set; }
    public TimeSpan? OtOut { get; set; }
    /// <summary>DECISIONS 37: đơn đi trễ 'wait' | 'ok' | 'no' | null. 'ok' = the day counts as on time.</summary>
    public string? LateStatus { get; set; }
    /// <summary>otReq present (with from/to).</summary>
    public TimeSpan? OtFrom { get; set; }
    public TimeSpan? OtTo { get; set; }
    public DateTime? OtRequestDate { get; set; }
    /// <summary>ot.s: 'wait' | 'ok' | 'no'.</summary>
    public string? OtStatus { get; set; }
    public string? OtDecidedBy { get; set; }
    public string? PayMode { get; set; }
    public int AdjCount { get; set; }

    public bool HasOtRequest => OtFrom != null || OtTo != null || OtRequestDate != null;
}

public sealed class ShiftInfo
{
    public int Start { get; set; }
    public int End { get; set; }
    public int Std { get; set; }
    public decimal Weight { get; set; }
}

/// <summary>Result of calc / calcW for one day (reference object o). Minutes are int.</summary>
public sealed class DayResult
{
    public int Mins { get; set; }
    public int Late { get; set; }
    /// <summary>DECISIONS 45: true when the late cut the day's hours (check-in at or after shift end, reference rule);
    /// such late is not owed in H âm tuần / Giờ âm.</summary>
    public bool LateCut { get; set; }
    /// <summary>Late minutes owed (H âm tuần, then Giờ âm): remaining late unless it already cut the day.</summary>
    public int LateOwed => LateCut ? 0 : Late;
    public int LateRaw { get; set; }
    public int Mk { get; set; }
    public int Ot { get; set; }
    public int Otn { get; set; }
    public decimal Cong { get; set; }
    public decimal Lv { get; set; }
    public decimal Abs { get; set; }
    public int Dt { get; set; }
    public string St { get; set; } = "";
    public decimal Neg { get; set; }
    public decimal Ph { get; set; }
    public int? Base { get; set; }
    public decimal Need { get; set; }
    public decimal Avail { get; set; }
    public decimal W { get; set; }
    public int Std { get; set; }
    public int Extra { get; set; }
    /// <summary>Minutes of the closed OT punch pair (OtIn–OtOut). Not part of Extra, so it never feeds the week late pool.</summary>
    public int OtSeg { get; set; }
    /// <summary>Part of Ot that comes from the OT pair (so the week pool only nets main-pair OT off Extra).</summary>
    public int OtSegOt { get; set; }
    public bool NoOut { get; set; }
    public bool Open { get; set; }
    public string Sym { get; set; } = "";
    public string Cls { get; set; } = "";
    public int Over { get; set; }
    public int Wk { get; set; }
    public int WkLate { get; set; }
    public DateTime? WkEnd { get; set; }
    public IReadOnlyList<(DateTime Day, int Mins)> WkSrc { get; set; } = Array.Empty<(DateTime, int)>();

    public DayResult Clone() => (DayResult)MemberwiseClone();
}

public sealed class WeekPool
{
    public Dictionary<DateTime, int> Credit { get; } = new();
    public List<(DateTime Day, int Mins)> Sources { get; } = new();
    public DateTime End { get; set; }
    public int Left { get; set; }
}

/// <summary>Month totals for one employee (reference summary s).</summary>
public sealed class MonthSummary
{
    public decimal Ph { get; set; }
    /// <summary>Giờ âm ĐC: hours of Nghỉ điều chỉnh (adjustment leave).</summary>
    public decimal Neg { get; set; }
    /// <summary>Late hours not made up in weeks that have ended (DECISIONS 45).</summary>
    public decimal LateNeg { get; set; }
    /// <summary>Giờ âm (DECISIONS 47/48): late not made up + Giờ âm ĐC left after OT offset.</summary>
    public decimal NegAll => LateNeg + NegLeft;
    /// <summary>DECISIONS 48: Giờ âm ĐC not covered by approved OT (1 h OT = 1 h ĐC).</summary>
    public decimal NegLeft => Math.Max(0, Neg - OtAll);
    /// <summary>Tổng giờ công (DECISIONS 48): Giờ công + OT left after covering Giờ âm ĐC.</summary>
    public decimal TotalHrs => Hrs + OtNet;
    public decimal Cong { get; set; }
    public int Mins { get; set; }
    public int Ot { get; set; }
    public int Late { get; set; }
    public decimal P { get; set; }
    public decimal V { get; set; }
    public Dictionary<string, decimal> Lv { get; } = new();
    public decimal[] OtH { get; } = new decimal[3];
    public decimal[] OtN { get; } = new decimal[3];
    public decimal OtWait { get; set; }
    public decimal OtNo { get; set; }
    public int Adj { get; set; }
    public decimal Hol { get; set; }
    public decimal Paid { get; set; }
    public decimal Conv { get; set; }
    public decimal OtAll { get; set; }
    public decimal Hrs { get; set; }
    /// <summary>OT được tính (DECISIONS 48): approved OT left after covering Giờ âm ĐC hour for hour, never below 0.</summary>
    public decimal OtNet => Math.Max(0, OtAll - Neg);
}

public static class Fmt
{
    private static readonly CultureInfo Vi = new("vi-VN");

    /// <summary>Reference num(): round to 1 decimal, Vietnamese format (comma).</summary>
    public static string Num(decimal x) => (Math.Floor(x * 10m + 0.5m) / 10m).ToString("#,0.#", Vi);

    /// <summary>Hours with up to 2 decimals (15′ = 0,25).</summary>
    public static string Num2(decimal x) => Math.Round(x, 2, MidpointRounding.AwayFromZero).ToString("#,0.##", Vi);
    public static string Hm(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";
    /// <summary>DECISIONS 63: "45 phút", "1 giờ", "5 giờ 37 phút".</summary>
    public static string Dur(int minutes) => minutes < 60 ? $"{minutes} phút"
        : minutes % 60 == 0 ? $"{minutes / 60} giờ" : $"{minutes / 60} giờ {minutes % 60} phút";
    public static string Hm(TimeSpan? t) => t is { } v ? $"{(int)v.TotalHours:00}:{v.Minutes:00}" : "";
    public static string Ym(DateTime d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public static string Dmy(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    public static string Dm(DateTime d) => d.ToString("dd/MM", CultureInfo.InvariantCulture);

    public static readonly string[] Wd = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];
    public static readonly string[] Wdl = ["Chủ nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy"];

    /// <summary>Reference fmtD: "Thứ Hai, 07/12/2026".</summary>
    public static string LongDate(DateTime d) => $"{Wdl[(int)d.DayOfWeek]}, {Dmy(d)}";
}
