using System.Net;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Services;

namespace KDSO.ChamCong.Web;

/// <summary>Admin "Xuất Excel" on Bảng công: the month table as on screen (day cells + totals). A closed month
/// exports the frozen numbers (month_close_rows), like the screen.</summary>
public static partial class TimesheetExcel
{
    [GeneratedRegex("<em[^>]*>")] private static partial Regex EmOpen();
    [GeneratedRegex("<[^>]+>")] private static partial Regex Tag();

    /// <summary>Plain text of a day cell: "8", "4 −4", "8 +2,5", "8 P".</summary>
    public static string CellPlain(DayCell cell, RuleContext ctx)
    {
        if (cell.Result is { } c)
        {
            var html = CellText.Html(c, cell.Rec == null ? null : AttendanceService.ToInput(cell.Rec), ctx).Value;
            return WebUtility.HtmlDecode(Tag().Replace(EmOpen().Replace(html, " "), "")).Trim();
        }
        if (cell.Missing) return "·";
        if (cell.OffWhy == "" && AttendanceRules.HolidayName(cell.Day, ctx) is { } hn) return AttendanceRules.HolidayShort(hn); // DECISIONS 52
        return cell.OffWhy != "" && cell.HasShift ? "–" : "";
    }

    public static byte[] Build(MonthGrid grid, IReadOnlyDictionary<int, CloseRow>? closed, DateTime month)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Bảng công {month.Month:00}-{month.Year}");
        ws.Cell(1, 1).Value = $"Bảng công tháng {month.Month}/{month.Year}";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        ws.Cell(2, 1).Value = $"Công chuẩn tháng: {Fmt.Num(grid.StdDays)}" + (closed != null ? " · Đã chốt (số liệu tính lương)" : "");

        const int hr = 3;
        var col = 1;
        ws.Cell(hr, col++).Value = "Mã NV";
        ws.Cell(hr, col++).Value = "Nhân viên";
        var firstDay = col;
        foreach (var d in grid.Days)
        {
            ws.Cell(hr, col).Value = d.Day.ToString();
            var hol = AttendanceRules.HolidayName(d, grid.Ctx);
            ws.Cell(hr - 1, col).Value = hol ?? Fmt.Wd[(int)d.DayOfWeek];
            ws.Cell(hr - 1, col).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            if (hol != null) ws.Column(col).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF3B0"));
            else if (AttendanceRules.Shift(d, grid.Ctx) == null) ws.Column(col).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#EEEEEE"));
            col++;
        }
        var firstTotal = col;
        string[] totals = ["Công làm", "Hưởng lương", "Giờ công", "Tăng ca", "Muộn", "Phép", "Vắng", "Giờ âm ĐC", "Giờ âm", "H âm tuần", "Tổng giờ công"];
        foreach (var t in totals) ws.Cell(hr, col++).Value = t;
        var lastCol = col - 1;
        var head = ws.Range(hr, 1, hr, lastCol);
        head.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCE6F1"))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetWrapText(true);

        var r = hr + 1;
        foreach (var row in grid.Rows)
        {
            ws.Cell(r, 1).Value = row.Emp.Code;
            ws.Cell(r, 2).Value = row.Emp.Name + (row.EmpState == "left" ? " (Nghỉ việc)" : row.EmpState != "active" ? " (Tạm nghỉ)" : "");
            col = firstDay;
            foreach (var cell in row.Cells)
            {
                var x = ws.Cell(r, col++);
                x.Value = CellPlain(cell, grid.Ctx);
                x.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                var cls = cell.Result?.Cls;
                if (cls == "m") x.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F8D7DA"));
                else if (cell.Result is { St: not "" }) x.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFF3CD"));
                else if (cls == "h") x.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFE8CC"));
            }

            var s = row.Summary;
            var cr = closed?.GetValueOrDefault(row.Emp.Id);
            decimal[] v = cr != null
                ? [cr.Cong, cr.Paid, cr.Hrs, cr.OtAll, cr.Late, s.P, cr.V, -cr.Neg, -cr.NegAll, row.WeekNeg, cr.TotalHrs]
                : [s.Cong, s.Paid, s.Hrs, s.OtAll, s.Late, s.P, s.V, -s.Neg, -s.NegAll, row.WeekNeg, s.TotalHrs];
            col = firstTotal;
            foreach (var n0 in v)
            {
                var n = Math.Round(n0, 2);
                if (n == 0) n = 0; // no "-0"
                var x = ws.Cell(r, col++);
                x.Value = n;
                // Whole numbers without a trailing ".", decimals with up to 2 digits; 0 shows blank like the screen.
                x.Style.NumberFormat.Format = n == decimal.Truncate(n) ? "#,##0;-#,##0;\"\"" : "#,##0.##;-#,##0.##;\"\"";
            }
            if (row.EmpState == "left") ws.Range(r, 1, r, lastCol).Style.Font.SetFontColor(XLColor.Gray);
            r++;
        }

        var body = ws.Range(hr, 1, Math.Max(hr, r - 1), lastCol);
        body.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
        ws.Column(1).Width = 9;
        ws.Column(2).Width = 26;
        for (var i = firstDay; i < firstTotal; i++) ws.Column(i).Width = 6.5;
        for (var i = firstTotal; i <= lastCol; i++) ws.Column(i).Width = 11;
        ws.Row(hr).Height = 32;
        ws.SheetView.Freeze(hr, 2);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
