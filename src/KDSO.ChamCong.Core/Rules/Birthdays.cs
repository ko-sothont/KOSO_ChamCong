using System;
using System.Collections.Generic;
using System.Linq;

namespace KDSO.ChamCong.Core.Rules;

/// <summary>DECISIONS 60: employee birthdays (Admin monthly notice, greeting popup on the day).</summary>
public static class Birthdays
{
    /// <summary>The birthday in a given year; 29/02 falls on 28/02 in common years.</summary>
    public static DateTime DayIn(DateTime dob, int year) =>
        dob.Month == 2 && dob.Day == 29 && !DateTime.IsLeapYear(year) ? new DateTime(year, 2, 28) : new DateTime(year, dob.Month, dob.Day);

    public static bool IsOn(DateTime? dob, DateTime day) => dob is { } d && DayIn(d, day.Year) == day.Date;

    /// <summary>Text of the Admin notice for a month, or null when nobody has a birthday in it.</summary>
    public static string? MonthNotice(IEnumerable<(string Name, DateTime? Dob)> people, int year, int month)
    {
        var list = people.Where(p => p.Dob != null).Select(p => (p.Name, Day: DayIn(p.Dob!.Value, year)))
            .Where(p => p.Day.Month == month).OrderBy(p => p.Day).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
        if (list.Count == 0) return null;
        return $"Tháng {month}/{year} có {list.Count} nhân viên sinh nhật: "
            + string.Join(", ", list.Select(p => $"{p.Name} ({p.Day:dd/MM})")) + ".";
    }
}
