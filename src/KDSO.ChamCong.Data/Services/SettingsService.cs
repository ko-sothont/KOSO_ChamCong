using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>Fields of the reference settings form (#setf).</summary>
public sealed class SettingsForm
{
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public TimeOnly LunchStart { get; set; }
    public TimeOnly LunchEnd { get; set; }
    public int Grace { get; set; }
    public int LateMax { get; set; }
    /// <summary>'full' | 'sang' | 'nghi' (reference values).</summary>
    public string Sat { get; set; } = "nghi";
    public int OtMin { get; set; }
    public int OtCap { get; set; }
    public decimal AnnualLeave { get; set; }
    public int OtReqDay { get; set; }
    public int OtCloseDay { get; set; }
    public int SubDay { get; set; }
    public string Holidays { get; set; } = "";
    public string JobTitles { get; set; } = "";
    public string Categories { get; set; } = "";

    public static SettingsForm From(CompanySettings s) => new()
    {
        Start = TimeOnly.FromTimeSpan(s.WorkStart), End = TimeOnly.FromTimeSpan(s.WorkEnd),
        LunchStart = TimeOnly.FromTimeSpan(s.LunchStart), LunchEnd = TimeOnly.FromTimeSpan(s.LunchEnd),
        Grace = s.GraceMin, LateMax = s.LateMakeupMax, Sat = s.SaturdayMode is "sang" or "nghi" ? s.SaturdayMode : "full",
        OtMin = s.OtMin, OtCap = s.OtCapMonth, AnnualLeave = s.AnnualLeaveDays / 1.000000000000000000000000000000000m,OtReqDay = s.OtReqDay, OtCloseDay = s.OtCloseDay,
        SubDay = s.SubDay,
        Holidays = string.Join("\n", s.Holidays.Select(d => (d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + " " +
            (s.HolidayNames.FirstOrDefault(n => n.Date.Date == d.Date)?.Name ?? "")).TrimEnd())),
        JobTitles = string.Join("\n", s.JobTitles),
        Categories = string.Join("\n", s.Categories),
    };
}

/// <summary>One editable row of the leave type catalog (reference renderLT).</summary>
public sealed class LeaveTypeForm
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Symbol { get; set; } = "";
    public bool Paid { get; set; }
    public bool Negative { get; set; }
    public decimal? MaxDays { get; set; }
    public bool NeedNote { get; set; }
    public bool Active { get; set; } = true;

    public static LeaveTypeForm From(LeaveType t) => new()
    {
        Code = t.Code, Name = t.Name, Symbol = string.IsNullOrEmpty(t.Symbol) ? t.Code : t.Symbol, Paid = t.Paid,
        Negative = t.Negative, MaxDays = t.MaxDays, NeedNote = t.NeedNote, Active = t.Active,
    };
}

/// <summary>Company settings, holidays, leave type catalog and full JSON export. Admin only (tab Cài đặt).</summary>
public sealed class SettingsService(AppDbContext db, AccessService access, ChangeNotifier notifier)
{
    public const string AdminOnly = "Chỉ Admin mới thực hiện được thao tác này";

    /// <summary>Reference LTFIX: types whose paid / negative flags are fixed and that cannot be deleted.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fixed = new Dictionary<string, string>
    {
        ["P"] = "Trừ quỹ phép năm", ["CT"] = "Tính như đi làm",
    };

    private async Task NeedAdminAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), AdminOnly);
    }

    public async Task<CompanySettings> GetAsync()
    {
        await NeedAdminAsync();
        return await db.CompanySettings.AsNoTracking().FirstAsync();
    }

    public async Task<IReadOnlyList<LeaveType>> LeaveTypesAsync()
    {
        await NeedAdminAsync();
        return await db.LeaveTypes.AsNoTracking().OrderBy(t => t.Sort).ThenBy(t => t.Code).ToListAsync();
    }

    /// <summary>Codes in use by leave requests or attendance rows (cannot be deleted).</summary>
    public async Task<IReadOnlySet<string>> UsedCodesAsync()
    {
        await NeedAdminAsync();
        var a = await db.LeaveRequests.Select(l => l.TypeCode).Distinct().ToListAsync();
        var b = await db.Attendance.Where(r => r.Status != null).Select(r => r.Status!).Distinct().ToListAsync();
        return a.Concat(b).ToHashSet();
    }

    private static readonly Regex Dmy = new(@"^(\d{1,2})[/.-](\d{1,2})[/.-](\d{4})(?:\s+(.*))?$");
    private static readonly Regex Iso = new(@"^(\d{4})-(\d{2})-(\d{2})(?:\s+(.*))?$");

    /// <summary>Reference holiday parsing: one per line (or , ;), dd/mm/yyyy or yyyy-mm-dd; invalid lines dropped.</summary>
    public static List<DateTime> ParseHolidays(string text) => ParseHolidayLines(text).Select(h => h.Date).ToList();

    /// <summary>DECISIONS 52: as <see cref="ParseHolidays"/>, a line may carry the holiday name after the date
    /// ("30/04/2027 Ngày Giải phóng miền Nam"). Sorted, one entry per date (the first name wins).</summary>
    public static List<NamedDay> ParseHolidayLines(string text)
    {
        var list = new SortedDictionary<DateTime, string>();
        foreach (var raw in Regex.Split(text ?? "", "[\n,;]+"))
        {
            var s = raw.Trim();
            var m = Dmy.Match(s);
            int y, mo, d;
            if (m.Success) { d = int.Parse(m.Groups[1].Value); mo = int.Parse(m.Groups[2].Value); y = int.Parse(m.Groups[3].Value); }
            else if ((m = Iso.Match(s)).Success) { y = int.Parse(m.Groups[1].Value); mo = int.Parse(m.Groups[2].Value); d = int.Parse(m.Groups[3].Value); }
            else continue;
            if (mo is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo)) continue;
            list.TryAdd(new DateTime(y, mo, d), m.Groups[4].Value.Trim());
        }
        return list.Select(kv => new NamedDay { Date = kv.Key, Name = kv.Value }).ToList();
    }

    /// <summary>DECISIONS 52: settings text with the public holidays of <paramref name="year"/> merged in
    /// (dates already listed keep their line).</summary>
    public static string MergeStateHolidays(string text, int year)
    {
        var have = ParseHolidayLines(text);
        var add = VnHolidays.For(year).Where(h => have.All(x => x.Date != h.Date));
        return string.Join("\n", have.Concat(add).OrderBy(h => h.Date)
            .Select(h => (h.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + " " + h.Name).TrimEnd()));
    }

    private static List<string> Lines(string text) =>
        (text ?? "").Split('\n').Select(s => s.Trim()).Where(s => s != "").Distinct().ToList();

    /// <summary>Reference #setf change handler.</summary>
    public async Task SaveAsync(SettingsForm f)
    {
        await NeedAdminAsync();
        var s = await db.CompanySettings.FirstAsync();
        s.WorkStart = f.Start.ToTimeSpan();
        s.WorkEnd = f.End.ToTimeSpan();
        s.LunchStart = f.LunchStart.ToTimeSpan();
        s.LunchEnd = f.LunchEnd.ToTimeSpan();
        if (f.Sat is "full" or "sang" or "nghi") s.SaturdayMode = f.Sat;
        s.GraceMin = Math.Max(0, f.Grace);
        s.LateMakeupMax = Math.Max(0, f.LateMax);
        s.OtMin = Math.Max(0, f.OtMin);
        s.OtCapMonth = Math.Max(0, f.OtCap);
        s.AnnualLeaveDays = Math.Max(0, f.AnnualLeave);
        var req = Math.Max(0, f.OtReqDay);
        var close = Math.Max(0, f.OtCloseDay);
        s.OtReqDay = Math.Min(28, req == 0 ? 3 : req);
        s.OtCloseDay = Math.Min(28, Math.Max(s.OtReqDay, close == 0 ? 5 : close));
        s.SubDay = Math.Min(28, f.SubDay <= 0 ? 3 : f.SubDay);
        var hol = ParseHolidayLines(f.Holidays);
        s.Holidays = hol.Select(h => h.Date).ToList();
        s.HolidayNames = hol.Where(h => h.Name != "").ToList();
        var roles = Lines(f.JobTitles);
        if (roles.Count > 0) s.JobTitles = roles;
        var cats = Lines(f.Categories);
        if (cats.Count > 0) s.Categories = cats;
        s.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("company_settings", null, null));
    }

    /// <summary>Reference ltf change handler: one row of the catalog.</summary>
    public async Task<string> SaveLeaveTypeAsync(LeaveTypeForm f)
    {
        await NeedAdminAsync();
        var t = await db.LeaveTypes.FindAsync(f.Code) ?? throw new InvalidOperationException("Không tìm thấy loại nghỉ");
        var name = (f.Name ?? "").Trim();
        var sym = (f.Symbol ?? "").Trim();
        if (name != "") t.Name = name.Length > 40 ? name[..40] : name;
        if (sym != "" && sym != (string.IsNullOrEmpty(t.Symbol) ? t.Code : t.Symbol))
        {
            if (sym.Length > 3) sym = sym[..3];
            var others = await db.LeaveTypes.Where(x => x.Code != t.Code).ToListAsync();
            if (others.Any(x => (string.IsNullOrEmpty(x.Symbol) ? x.Code : x.Symbol) == sym))
                throw new InvalidOperationException("Ký hiệu này đã dùng");
            t.Symbol = sym;
        }
        if (!Fixed.ContainsKey(t.Code)) { t.Paid = f.Paid; t.Negative = f.Negative; }
        t.MaxDays = f.MaxDays is > 0 ? f.MaxDays : null;
        t.NeedNote = f.NeedNote;
        if (t.Code != "P") t.Active = f.Active;
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("leave_types", null, null));
        return $"Đã cập nhật loại nghỉ {t.Name}";
    }

    /// <summary>Reference #ltadd submit.</summary>
    public async Task<string> AddLeaveTypeAsync(string name, string? symbol, bool paid, bool negative, decimal? maxDays, bool needNote)
    {
        await NeedAdminAsync();
        var n = (name ?? "").Trim();
        if (n == "") throw new InvalidOperationException("Nhập tên loại nghỉ");
        if (n.Length > 40) n = n[..40];
        var all = await db.LeaveTypes.ToListAsync();
        if (all.Any(t => string.Equals(t.Name, n, StringComparison.CurrentCultureIgnoreCase)))
            throw new InvalidOperationException("Loại nghỉ này đã có");
        var i = 1;
        while (all.Any(t => t.Code == "T" + i)) i++;
        var code = "T" + i;
        var sym = (symbol ?? "").Trim();
        if (sym == "")
        {
            sym = string.Concat(n.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !string.Equals(w, "nghỉ", StringComparison.CurrentCultureIgnoreCase)).Select(w => w[0]));
            sym = sym.Length > 2 ? sym[..2] : sym;
            sym = sym.ToUpper(CultureInfo.GetCultureInfo("vi-VN"));
            if (sym == "") sym = code;
        }
        if (sym.Length > 3) sym = sym[..3];
        if (all.Any(t => (string.IsNullOrEmpty(t.Symbol) ? t.Code : t.Symbol) == sym))
            throw new InvalidOperationException($"Ký hiệu {sym} đã dùng, nhập ký hiệu khác");
        db.LeaveTypes.Add(new LeaveType
        {
            Code = code, Name = n, Symbol = sym, Paid = paid, Negative = negative, NeedNote = needNote, Active = true,
            MaxDays = maxDays is > 0 ? maxDays : null, Sort = all.Count == 0 ? 1 : all.Max(t => t.Sort) + 1,
        });
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("leave_types", null, null));
        return "Đã thêm loại nghỉ " + n;
    }

    /// <summary>Reference data-ltdel: only types that are not fixed and never used.</summary>
    public async Task<string> DeleteLeaveTypeAsync(string code)
    {
        await NeedAdminAsync();
        if (Fixed.ContainsKey(code)) throw new InvalidOperationException("Không xoá được loại nghỉ này");
        if (await db.LeaveRequests.AnyAsync(l => l.TypeCode == code) || await db.Attendance.AnyAsync(a => a.Status == code))
            throw new InvalidOperationException("Loại nghỉ đã có đơn hoặc ngày công, chỉ bỏ chọn \"Đang dùng\"");
        var t = await db.LeaveTypes.FindAsync(code) ?? throw new InvalidOperationException("Không tìm thấy loại nghỉ");
        db.LeaveTypes.Remove(t);
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("leave_types", null, null));
        return "Đã xoá loại nghỉ " + t.Name;
    }

    /// <summary>
    /// "Xuất toàn bộ dữ liệu (JSON)": every ERD table, columns by their SQL names. Identity tables
    /// (password hashes) are not exported.
    /// </summary>
    /// <summary>Password material of users (shared with the old module) never leaves the database.</summary>
    private static bool NotExported(string column) => column is "hashed_password" or "salt" or "security_stamp";

    public async Task<string> ExportJsonAsync()
    {
        await NeedAdminAsync();
        var tables = new Dictionary<string, List<Dictionary<string, object?>>>();
        async Task Add<T>(IQueryable<T> q) where T : class
        {
            var et = db.Model.FindEntityType(typeof(T))!;
            var rows = await q.AsNoTracking().ToListAsync();
            // One entry per table: users + employee_profiles and projects + project_profiles are split entities.
            foreach (var tm in et.GetTableMappings())
            {
                var cols = tm.ColumnMappings.Where(c => c.Property.PropertyInfo != null && !NotExported(c.Column.Name)).ToList();
                tables[tm.Table.Name] = rows.Select(r => cols.ToDictionary(
                    c => c.Column.Name,
                    c => Plain(c.Property.PropertyInfo!.GetValue(r)))).ToList();
            }
        }
        await Add(db.CompanySettings);
        await Add(db.LeaveTypes);
        await Add(db.Owners);
        await Add(db.Employees);
        await Add(db.EmployeePauses);
        await Add(db.EmployeeHistory);
        await Add(db.Projects);
        await Add(db.Members);
        await Add(db.MemberRoles);
        await Add(db.GroupUsers);
        await Add(db.Tasks);
        await Add(db.TaskAssignees);
        await Add(db.Attendance);
        await Add(db.AttendanceAdjustments);
        await Add(db.TimeAllocations);
        await Add(db.OtRequests);
        await Add(db.LeaveRequests);
        await Add(db.GroupFeed);
        await Add(db.Notifications);
        await Add(db.OtFeed);
        await Add(db.MonthSubmissions);
        await Add(db.MonthCloses);
        await Add(db.MonthCloseRows);
        await Add(db.MonthCloseHistory);
        await Add(db.MonthReopens);
        var doc = new Dictionary<string, object>
        {
            ["format"] = "kdso-chamcong-sql/1",
            ["exported_at"] = DateTimeOffset.UtcNow,
            ["exported_by"] = access.Email ?? "",
            ["tables"] = tables,
        };
        return JsonSerializer.Serialize(doc, new JsonSerializerOptions
        {
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    private static object? Plain(object? v) => v switch
    {
        DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeSpan t => $"{(int)t.TotalHours:00}:{t.Minutes:00}",
        List<DateTime> l => l.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList(),
        _ => v,
    };
}
