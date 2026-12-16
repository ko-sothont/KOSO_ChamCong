using System.Text.Json.Nodes;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Services;
using KDSO.ChamCong.Web;

namespace KDSO.ChamCong.Tests.Import;

/// <summary>
/// B6 / spec §8.8: after importing sample-state.json, Bảng công 12/2026 (today 2026-12-10) shows the same cells and
/// totals as the reference app. Expected values come from tests/fixtures/parity-2026-12.json, produced by running the
/// reference functions with Node (tests/fixtures/reference-parity.mjs).
/// </summary>
public class ParityTests
{
    // 2026-12-10 10:00 in Asia/Bangkok.
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);

    private static string Cell(DayCell c, RuleContext ctx)
    {
        if (c.Result != null) return CellText.Html(c.Result, c.Rec == null ? null : AttendanceService.ToInput(c.Rec), ctx).Value;
        if (c.Missing) return "·";
        return c.OffWhy != "" && c.HasShift ? "<span class=\"offd\">–</span>" : "";
    }

    private static string Cls(DayCell c) => c.Result != null ? "c-" + c.Result.Cls : c.Missing ? "c-miss" : "";

    [Fact]
    public async Task B6_bang_cong_2026_12_matches_reference()
    {
        var expected = JsonNode.Parse(File.ReadAllText(ImportDb.Fixture("parity-2026-12.json")))!;
        await using var t = new ImportDb();
        await t.ImportAsync(ImportDb.SampleState(), withTestData: true);
        var (att, db) = await t.AsOwnerAsync(Now);
        await using var _ = db;

        var grid = await att.GetMonthAsync("2026-12");
        var diffs = new List<string>();
        // Intended differences from the reference, each with its DECISIONS row.
        var changed = new Dictionary<string, string>
        {
            // DECISIONS 39: forgotten check-out (08:53 in, no out) counts nothing until fixed; reference gave 8,5 h, 1 công.
            ["NV009 2026-12-09 ô"] = "?",
            ["NV009 2026-12-09 màu"] = "c-h",
            ["NV009 Công làm"] = "0",
            ["NV009 Hưởng lương"] = "2",
            ["NV009 Giờ công"] = "17",
            ["NV009 Muộn"] = "0",
        };
        void Eq(string what, object? exp, object? act)
        {
            if (changed.TryGetValue(what, out var now)) exp = now;
            if (!Equals(exp?.ToString(), act?.ToString())) diffs.Add($"{what}: reference «{exp}» ≠ app «{act}»");
        }

        Eq("công chuẩn", expected["std"]!.GetValue<string>(), Fmt.Num(grid.StdDays));
        var rows = expected["rows"]!.AsArray();
        Eq("số dòng", string.Join(",", rows.Select(r => r!["id"]!.GetValue<string>())), string.Join(",", grid.Rows.Select(r => r.Emp.Code)));

        foreach (var er in rows)
        {
            var id = er!["id"]!.GetValue<string>();
            var row = grid.Rows.FirstOrDefault(r => r.Emp.Code == id);
            if (row == null) { diffs.Add($"{id}: không có trong bảng công"); continue; }
            Eq($"{id} trạng thái", er["state"]!.GetValue<string>(), row.EmpState);
            var cells = er["cells"]!.AsObject();
            foreach (var c in row.Cells)
            {
                var ds = c.Day.ToString("yyyy-MM-dd");
                var ec = cells[ds];
                Eq($"{id} {ds} ô", ec?["txt"]?.GetValue<string>() ?? "", Cell(c, grid.Ctx));
                Eq($"{id} {ds} màu", ec?["cls"]?.GetValue<string>() ?? "", Cls(c));
            }

            var es = er["summary"]!;
            var s = row.Summary;
            Eq($"{id} Công làm", es["cong"], Fmt.Num(s.Cong));
            Eq($"{id} Hưởng lương", es["paid"], Fmt.Num(s.Paid));
            Eq($"{id} Giờ công", es["hrs"], Fmt.Num(s.Hrs));
            Eq($"{id} Tăng ca", es["otAll"], Fmt.Num(s.OtAll));
            Eq($"{id} OT chờ", es["otWait"], s.OtWait != 0 ? Fmt.Num(s.OtWait) : "");
            Eq($"{id} Muộn", es["late"], s.Late);
            Eq($"{id} Phép", es["p"], s.P.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            Eq($"{id} Vắng", es["v"], s.V.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            Eq($"{id} Giờ âm", es["neg"], s.Neg != 0 ? "−" + Fmt.Num(s.Neg) : "");
            Eq($"{id} Giờ nghỉ HL", es["ph"], Fmt.Num(s.Ph));
            Eq($"{id} Lần sửa", es["adj"], s.Adj);
            Eq($"{id} OT từ chối/hết hạn", es["otNo"], Fmt.Num(s.OtNo));
            Eq($"{id} OT quy đổi", es["conv"], Fmt.Num(s.Conv));
            Eq($"{id} OT được tính", es["otNet"], Fmt.Num(s.OtNet));
            var lv = es["lv"]!.AsObject().Select(kv => $"{kv.Key}={kv.Value}").OrderBy(x => x);
            Eq($"{id} nghỉ theo loại", string.Join(";", lv),
                string.Join(";", s.Lv.Select(kv => $"{kv.Key}={Fmt.Num(kv.Value)}").OrderBy(x => x)));
        }

        Assert.True(diffs.Count == 0, "Khác trang mẫu:\n" + string.Join("\n", diffs));
    }
}
