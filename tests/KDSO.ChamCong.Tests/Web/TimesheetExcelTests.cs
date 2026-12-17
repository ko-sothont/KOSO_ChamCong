using ClosedXML.Excel;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using KDSO.ChamCong.Web;

namespace KDSO.ChamCong.Tests.Web;

/// <summary>Admin "Xuất Excel" on Bảng công: the same table as on screen.</summary>
public class TimesheetExcelTests
{
    private static readonly RuleContext Ctx = new(new CompanySettings(), DefaultSeed.LeaveTypes(), new DateTime(2026, 12, 17));

    private static MonthGrid Grid()
    {
        var days = AttendanceRules.MonthDays(2026, 11);
        var recs = new Dictionary<DateTime, DayInput>
        {
            [new(2026, 11, 2)] = new() { In = new(8, 0, 0), Out = new(17, 30, 0) },
            [new(2026, 11, 3)] = new() { Status = "R", LeaveFraction = 0.5m, HalfPart = "am", In = new(13, 28, 0), Out = new(17, 33, 0) },
            [new(2026, 11, 4)] = new()
            {
                In = new(8, 0, 0), Out = new(20, 0, 0), OtFrom = new(17, 30, 0), OtTo = new(20, 0, 0), OtRequestDate = new(2026, 11, 4),
                OtStatus = "ok", OtDecidedBy = "NV001",
            },
        };
        DayInput? RecOf(DateTime d) => recs.TryGetValue(d, out var r) ? r : null;
        var row = new GridRow
        {
            Emp = new Employee { Id = 3, Code = "NV003", Name = "Võ Tấn Phúc" },
            EmpState = "left",
            Cells = days.Select(d => new DayCell { Day = d, Result = AttendanceRules.CalcW(RecOf, d, Ctx), HasShift = AttendanceRules.Shift(d, Ctx) != null }).ToList(),
            Summary = AttendanceRules.Summary(RecOf, days, _ => "", Ctx),
            WeekNeg = 0,
        };
        return new MonthGrid { Ym = "2026-11", Days = days, StdDays = 21, Rows = [row], AnyNegativeType = true, WeekDays = days.Skip(29).ToList(), Ctx = Ctx };
    }

    private static Dictionary<string, IXLCell> Header(IXLWorksheet ws) =>
        ws.Row(3).CellsUsed().ToDictionary(c => c.GetString(), c => c);

    [Fact]
    public void Exports_the_month_grid_with_day_cells_and_totals()
    {
        var bytes = TimesheetExcel.Build(Grid(), null, new DateTime(2026, 11, 1));
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet(1);
        Assert.Equal("Bảng công tháng 11/2026", ws.Cell(1, 1).GetString());
        var h = Header(ws);
        foreach (var col in new[] { "Mã NV", "Nhân viên", "Công làm", "Hưởng lương", "Giờ công", "Tăng ca", "Muộn", "Phép", "Vắng", "Giờ âm ĐC", "Giờ âm", "H âm tuần", "Tổng giờ công" })
            Assert.True(h.ContainsKey(col), col);
        var r = 4;
        Assert.Equal("Võ Tấn Phúc (Nghỉ việc)", ws.Cell(r, h["Nhân viên"].Address.ColumnNumber).GetString());
        // Day 2 = 8 h, day 3 = 4 h worked with −4 ĐC, day 4 = 8 h + 2.5 OT approved.
        Assert.Equal("8", ws.Cell(r, h["2"].Address.ColumnNumber).GetString());
        Assert.Equal("4 −4", ws.Cell(r, h["3"].Address.ColumnNumber).GetString());
        Assert.Equal("8 +2,5", ws.Cell(r, h["4"].Address.ColumnNumber).GetString());
        // Totals are numbers, not text.
        Assert.Equal(24, ws.Cell(r, h["Giờ công"].Address.ColumnNumber).GetDouble());   // 8 + (4 + 4 ĐC kept, DECISIONS 49) + 8
        Assert.Equal(2.5, ws.Cell(r, h["Tăng ca"].Address.ColumnNumber).GetDouble());
        Assert.Equal(-4, ws.Cell(r, h["Giờ âm ĐC"].Address.ColumnNumber).GetDouble());
        Assert.Equal(-1.5, ws.Cell(r, h["Giờ âm"].Address.ColumnNumber).GetDouble());
        Assert.Equal(24, ws.Cell(r, h["Tổng giờ công"].Address.ColumnNumber).GetDouble());
        // Whole numbers show without a trailing ".", decimals keep it; a zero is never "-0".
        Assert.Equal("24", ws.Cell(r, h["Giờ công"].Address.ColumnNumber).GetFormattedString());
        Assert.Equal("2.5", ws.Cell(r, h["Tăng ca"].Address.ColumnNumber).GetFormattedString().Replace(',', '.'));
        Assert.Equal("", ws.Cell(r, h["Muộn"].Address.ColumnNumber).GetFormattedString());
        Assert.False(ws.Cell(r, h["H âm tuần"].Address.ColumnNumber).GetFormattedString().StartsWith('-'));
    }

    [Fact]
    public void Holiday_column_is_yellow_and_named()
    {
        var s = new CompanySettings
        {
            Holidays = [new DateTime(2026, 11, 20)],
            HolidayNames = [new NamedDay { Date = new DateTime(2026, 11, 20), Name = "Tết Nguyên đán" }],
        };
        var ctx = new RuleContext(s, DefaultSeed.LeaveTypes(), new DateTime(2026, 12, 17));
        var g = Grid();
        var grid = new MonthGrid
        {
            Ym = g.Ym, Days = g.Days, StdDays = g.StdDays, AnyNegativeType = true, WeekDays = g.WeekDays, Ctx = ctx,
            Rows = [new GridRow { Emp = g.Rows[0].Emp, Summary = g.Rows[0].Summary,
                Cells = g.Days.Select(d => new DayCell { Day = d, HasShift = AttendanceRules.Shift(d, ctx) != null }).ToList() }],
        };
        using var wb = new XLWorkbook(new MemoryStream(TimesheetExcel.Build(grid, null, new DateTime(2026, 11, 1))));
        var ws = wb.Worksheet(1);
        var col = Header(ws)["20"].Address.ColumnNumber;
        Assert.Equal("Tết", ws.Cell(4, col).GetString());
        Assert.Equal("Tết Nguyên đán", ws.Cell(2, col).GetString());
        Assert.Equal(XLColor.FromHtml("#FFF3B0"), ws.Cell(4, col).Style.Fill.BackgroundColor);
    }

    [Fact]
    public void Closed_month_exports_the_frozen_numbers()
    {
        var g = Grid();
        var frozen = new CloseRow { Cong = 9, Paid = 9.5m, Hrs = 77, OtAll = 1, Neg = 0, LateNeg = 0, OtNet = 1 };
        var bytes = TimesheetExcel.Build(g, new Dictionary<int, CloseRow> { [3] = frozen }, new DateTime(2026, 11, 1));
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet(1);
        var h = Header(ws);
        Assert.Equal(77, ws.Cell(4, h["Giờ công"].Address.ColumnNumber).GetDouble());
        Assert.Equal(78, ws.Cell(4, h["Tổng giờ công"].Address.ColumnNumber).GetDouble());
    }
}
