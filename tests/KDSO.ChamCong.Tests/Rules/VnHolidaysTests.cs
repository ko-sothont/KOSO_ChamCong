using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;

namespace KDSO.ChamCong.Tests.Rules;

/// <summary>DECISIONS 52: public holidays of Viet Nam (Labor Code 2019, art. 112) with names, and make-up days.</summary>
public class VnHolidaysTests
{
    private static string? NameOn(IReadOnlyList<NamedDay> list, string d) =>
        list.FirstOrDefault(x => x.Date == DateTime.Parse(d))?.Name;

    [Fact]
    public void Year_2026_weekday_holidays()
    {
        var h = VnHolidays.For(2026);
        Assert.Equal("Tết Dương lịch", NameOn(h, "2026-01-01"));
        foreach (var d in new[] { "2026-02-16", "2026-02-17", "2026-02-18", "2026-02-19", "2026-02-20" })
            Assert.Equal("Tết Nguyên đán", NameOn(h, d));            // 29 Tết .. mùng 4 (mùng 1 = 17/02/2026)
        Assert.Equal("Giỗ Tổ Hùng Vương", NameOn(h, "2026-04-26"));  // 10/3 âm lịch, a Sunday
        Assert.Equal("Nghỉ bù Giỗ Tổ Hùng Vương", NameOn(h, "2026-04-27"));
        Assert.Equal("Ngày Giải phóng miền Nam", NameOn(h, "2026-04-30"));
        Assert.Equal("Ngày Quốc tế Lao động", NameOn(h, "2026-05-01"));
        Assert.Equal("Quốc khánh", NameOn(h, "2026-09-02"));
        Assert.Equal(2, h.Count(x => x.Name == "Quốc khánh"));
    }

    [Fact]
    public void Holidays_on_the_weekend_get_make_up_days_on_the_next_free_working_days()
    {
        var h = VnHolidays.For(2027);                                // mùng 1 = 06/02/2027 (Saturday)
        Assert.Equal("Tết Nguyên đán", NameOn(h, "2027-02-05"));
        Assert.Equal("Tết Nguyên đán", NameOn(h, "2027-02-09"));
        Assert.Equal("Nghỉ bù Tết Nguyên đán", NameOn(h, "2027-02-10"));
        Assert.Equal("Nghỉ bù Tết Nguyên đán", NameOn(h, "2027-02-11"));
        Assert.Equal("Nghỉ bù Ngày Quốc tế Lao động", NameOn(h, "2027-05-03")); // 01/05/2027 is a Saturday
        Assert.Equal(h.Count, h.Select(x => x.Date).Distinct().Count());
    }

    [Fact]
    public void Unknown_lunar_year_still_gets_the_solar_holidays()
    {
        var h = VnHolidays.For(2040);
        Assert.Equal("Tết Dương lịch", NameOn(h, "2040-01-01"));
        Assert.DoesNotContain(h, x => x.Name.Contains("Tết Nguyên đán"));
    }

    [Fact]
    public void Settings_lines_keep_the_holiday_name()
    {
        var l = SettingsService.ParseHolidayLines("30/04/2027 Ngày Giải phóng miền Nam\n2027-05-01\nrác");
        Assert.Equal(2, l.Count);
        Assert.Equal("Ngày Giải phóng miền Nam", l[0].Name);
        Assert.Equal("", l[1].Name);
    }

    [Fact]
    public void Holiday_name_shows_for_the_day()
    {
        var s = new CompanySettings
        {
            Holidays = [new DateTime(2026, 9, 2), new DateTime(2026, 9, 3)],
            HolidayNames = [new NamedDay { Date = new DateTime(2026, 9, 2), Name = "Quốc khánh" }],
        };
        var ctx = new RuleContext(s, DefaultSeed.LeaveTypes(), new DateTime(2026, 12, 17));
        Assert.Equal("Quốc khánh", AttendanceRules.HolidayName(new DateTime(2026, 9, 2), ctx));
        Assert.Equal("Nghỉ lễ", AttendanceRules.HolidayName(new DateTime(2026, 9, 3), ctx)); // no name given
        Assert.Null(AttendanceRules.HolidayName(new DateTime(2026, 9, 4), ctx));
    }
}

public class HolidayShortTests
{
    [Theory]
    [InlineData("Tết Nguyên đán", "Tết")]
    [InlineData("Tết Dương lịch", "Tết")]
    [InlineData("Nghỉ bù Tết Nguyên đán", "Bù")]
    [InlineData("Quốc khánh", "Lễ")]
    [InlineData("Nghỉ lễ", "Lễ")]
    public void Short_label_fits_a_day_cell(string name, string label) =>
        Assert.Equal(label, AttendanceRules.HolidayShort(name));
}
