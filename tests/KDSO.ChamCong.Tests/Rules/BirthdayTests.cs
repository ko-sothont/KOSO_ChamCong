using KDSO.ChamCong.Core.Rules;

namespace KDSO.ChamCong.Tests.Rules;

/// <summary>DECISIONS 65: under 10' nothing, 10–30' đơn đi trễ, over 30' Nghỉ điều chỉnh.</summary>
public class LateActionTests
{
    [Theory]
    [InlineData(0, "")]
    [InlineData(9, "")]
    [InlineData(10, "request")]
    [InlineData(30, "request")]
    [InlineData(31, "offdc")]
    [InlineData(337, "offdc")]
    public void Late_minutes_pick_the_action(int late, string action) =>
        Assert.Equal(action, AttendanceRules.LateAction(late, 30));
}

/// <summary>DECISIONS 63: late minutes of an hour or more read as hours and minutes.</summary>
public class DurationTextTests
{
    [Theory]
    [InlineData(0, "0 phút")]
    [InlineData(45, "45 phút")]
    [InlineData(59, "59 phút")]
    [InlineData(60, "1 giờ")]
    [InlineData(75, "1 giờ 15 phút")]
    [InlineData(337, "5 giờ 37 phút")]
    [InlineData(120, "2 giờ")]
    public void Minutes_read_as_hours_when_long(int m, string text) =>
        Assert.Equal(text, KDSO.ChamCong.Core.Rules.Fmt.Dur(m));
}

/// <summary>DECISIONS 61: Nhân viên list ordered by employee code, numbers compared as numbers.</summary>
public class CodeOrderTests
{
    [Fact]
    public void Codes_sort_by_prefix_then_number()
    {
        var codes = new[] { "NV010", "NV002", "NV1", "NV001", "AB5", "NV003" };
        Assert.Equal(["AB5", "NV001", "NV1", "NV002", "NV003", "NV010"],
            codes.OrderBy(c => c, KDSO.ChamCong.Data.Services.EmployeeService.CodeOrder).ToArray());
    }
}

/// <summary>DECISIONS 60: birthdays (Admin monthly notice, greeting on the day).</summary>
public class BirthdayTests
{
    [Fact]
    public void Birthday_matches_day_and_month_any_year()
    {
        Assert.True(Birthdays.IsOn(new DateTime(1990, 12, 18), new DateTime(2026, 12, 18)));
        Assert.False(Birthdays.IsOn(new DateTime(1990, 12, 18), new DateTime(2026, 12, 19)));
        Assert.False(Birthdays.IsOn(null, new DateTime(2026, 12, 18)));
    }

    [Fact]
    public void Feb_29_birthday_is_on_Feb_28_in_common_years()
    {
        var dob = new DateTime(1996, 2, 29);
        Assert.True(Birthdays.IsOn(dob, new DateTime(2027, 2, 28)));
        Assert.False(Birthdays.IsOn(dob, new DateTime(2028, 2, 28)));
        Assert.True(Birthdays.IsOn(dob, new DateTime(2028, 2, 29)));
        Assert.Equal(new DateTime(2027, 2, 28), Birthdays.DayIn(dob, 2027));
    }

    [Fact]
    public void Month_notice_lists_people_by_day_or_is_null_when_nobody()
    {
        var people = new (string Name, DateTime? Dob)[]
        {
            ("Trần B", new DateTime(1992, 1, 20)), ("Lê A", new DateTime(1990, 1, 5)), ("Võ C", new DateTime(1991, 3, 1)), ("Không ngày", null),
        };
        Assert.Equal("Tháng 1/2027 có 2 nhân viên sinh nhật: Lê A (05/01), Trần B (20/01).", Birthdays.MonthNotice(people, 2027, 1));
        Assert.Null(Birthdays.MonthNotice(people, 2027, 2));
    }
}
