using System;
using System.Collections.Generic;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>Table company_settings (single row, id = 1).</summary>
public class CompanySettings
{
    public int Id { get; set; } = 1;
    public TimeSpan WorkStart { get; set; } = new(8, 0, 0);
    public TimeSpan WorkEnd { get; set; } = new(17, 30, 0);
    public TimeSpan LunchStart { get; set; } = new(12, 0, 0);
    public TimeSpan LunchEnd { get; set; } = new(13, 30, 0);
    public int GraceMin { get; set; } = 5;
    public int LateMakeupMax { get; set; } = 30;
    /// <summary>'nghi' | 'sang' | 'ca'</summary>
    public string SaturdayMode { get; set; } = "nghi";
    public TimeSpan NightStart { get; set; } = new(22, 0, 0);
    public TimeSpan NightEnd { get; set; } = new(6, 0, 0);
    public int OtMin { get; set; } = 30;
    public int OtCapMonth { get; set; } = 40;
    public List<int> OtRatesDay { get; set; } = new() { 150, 200, 300 };
    public List<int> OtRatesNight { get; set; } = new() { 210, 270, 390 };
    public decimal AnnualLeaveDays { get; set; } = 12;
    public int OtReqDay { get; set; } = 3;
    public int OtCloseDay { get; set; } = 5;
    public List<string> Categories { get; set; } = new();
    public List<string> JobTitles { get; set; } = new();
    public List<DateTime> Holidays { get; set; } = new();
    /// <summary>DECISIONS 52: names of the holidays (column holiday_names, JSON). A date in Holidays without a name shows "Nghỉ lễ".</summary>
    public List<NamedDay> HolidayNames { get; set; } = new();
    // Added (see DECISIONS.md): fields of the reference cfg missing in schema.sql
    public int SubDay { get; set; } = 3;
    public int SubFrom { get; set; } = 25;
    public int OtReqDays { get; set; } = 3;
    public int OtApprDays { get; set; } = 5;
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Table leave_types.</summary>
public class LeaveType
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Symbol { get; set; } = "";
    public bool Paid { get; set; }
    public bool Negative { get; set; }
    public decimal? MaxDays { get; set; }
    public bool NeedNote { get; set; }
    public bool Bhxh { get; set; }
    public string? Hint { get; set; }
    public bool Active { get; set; } = true;
    public int Sort { get; set; }
}

/// <summary>Table owners.</summary>
public class Owner
{
    public string Email { get; set; } = "";
}

/// <summary>A dated name, e.g. a public holiday (stored in company_settings.holiday_names).</summary>
public class NamedDay
{
    public DateTime Date { get; set; }
    public string Name { get; set; } = "";
}
