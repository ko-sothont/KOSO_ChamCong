using System;
using System.Collections.Generic;
using System.Linq;
using KDSO.ChamCong.Core.Entities;

namespace KDSO.ChamCong.Core.Rules;

/// <summary>
/// DECISIONS 52: public holidays of Viet Nam with pay (Bộ luật Lao động 2019, Điều 112): Tết Dương lịch 1 day,
/// Tết Nguyên đán 5 days (29 Tết .. mùng 4), Giỗ Tổ Hùng Vương (10/3 âm lịch), 30/4, 1/5, Quốc khánh 2/9 + 1 adjacent day.
/// A holiday on Saturday/Sunday gets a make-up day ("Nghỉ bù …") on the next free Monday–Friday. The Government's
/// yearly schedule for officials may move days; the Admin edits the list in Cài đặt.
/// </summary>
public static class VnHolidays
{
    /// <summary>Solar date of mùng 1 Tết and of 10/3 âm lịch (Giỗ Tổ), known years only.</summary>
    private static readonly Dictionary<int, (DateTime Tet, DateTime GioTo)> Lunar = new()
    {
        [2025] = (new(2025, 1, 29), new(2025, 4, 7)),
        [2026] = (new(2026, 2, 17), new(2026, 4, 26)),
        [2027] = (new(2027, 2, 6), new(2027, 4, 16)),
        [2028] = (new(2028, 1, 26), new(2028, 4, 4)),
        [2029] = (new(2029, 2, 13), new(2029, 4, 23)),
        [2030] = (new(2030, 2, 3), new(2030, 4, 12)),
    };

    public static IReadOnlyList<int> KnownLunarYears => Lunar.Keys.OrderBy(y => y).ToList();

    public static IReadOnlyList<NamedDay> For(int year)
    {
        var days = new List<NamedDay> { new() { Date = new(year, 1, 1), Name = "Tết Dương lịch" } };
        if (Lunar.TryGetValue(year, out var l))
        {
            for (var i = -1; i <= 3; i++) days.Add(new() { Date = l.Tet.AddDays(i), Name = "Tết Nguyên đán" });
            days.Add(new() { Date = l.GioTo, Name = "Giỗ Tổ Hùng Vương" });
        }
        days.Add(new() { Date = new(year, 4, 30), Name = "Ngày Giải phóng miền Nam" });
        days.Add(new() { Date = new(year, 5, 1), Name = "Ngày Quốc tế Lao động" });
        var qk = new DateTime(year, 9, 2);
        days.Add(new() { Date = qk, Name = "Quốc khánh" });
        // The extra Quốc khánh day joins the weekend: 1/9 when 2/9 is a Tuesday, else 3/9.
        days.Add(new() { Date = qk.DayOfWeek == DayOfWeek.Tuesday ? qk.AddDays(-1) : qk.AddDays(1), Name = "Quốc khánh" });

        var taken = new HashSet<DateTime>(days.Select(d => d.Date));
        foreach (var d in days.Where(d => IsWeekend(d.Date)).OrderBy(d => d.Date).ToList())
        {
            var x = d.Date.AddDays(1);
            while (IsWeekend(x) || taken.Contains(x)) x = x.AddDays(1);
            taken.Add(x);
            days.Add(new() { Date = x, Name = "Nghỉ bù " + d.Name });
        }
        return days.OrderBy(d => d.Date).ToList();
    }

    private static bool IsWeekend(DateTime d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
