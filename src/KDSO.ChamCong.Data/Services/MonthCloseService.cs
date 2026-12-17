using System.Globalization;
using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>An OT of the month still waiting for approval (reference pendOT item).</summary>
public sealed record PendingOt(DateTime Day, decimal Hours, string ApproverText, DateTimeOffset? RemindedAt, bool CanRemind);

/// <summary>"Bảng công tháng … của tôi" (reference renderSub, left card).</summary>
public sealed class MySubView
{
    public Employee Emp { get; init; } = null!;
    public SubState St { get; init; } = null!;
    public MonthSubmission? Sub { get; init; }
    public MonthReopen? Reopen { get; init; }
    public MonthSummary S { get; init; } = null!;
    public IReadOnlyList<PendingOt> Pending { get; init; } = [];
}

/// <summary>One line of "Tình trạng gửi bảng công" (reference renderSub, Admin card).</summary>
public sealed class SubRow
{
    public Employee Emp { get; init; } = null!;
    public SubState St { get; init; } = null!;
    public MonthSubmission? Sub { get; init; }
    public int PendCount { get; init; }
    public decimal PendHours { get; init; }
    public decimal Paid { get; init; }
}

public sealed class CloseRowView
{
    public int EmployeeId { get; init; }
    public CloseRow Row { get; init; } = null!;
    /// <summary>Fields changed by the employee while reopened (blue, waiting for "Đã kiểm tra").</summary>
    public Dictionary<string, StaffEditMark> Se { get; init; } = new();
}

/// <summary>A closed month (month_closes + month_close_rows + month_close_history).</summary>
public sealed class CloseView
{
    public string Ym { get; init; } = "";
    public MonthClose Close { get; init; } = null!;
    public DateTime CloseDay { get; init; }
    public Dictionary<int, CloseRowView> Rows { get; init; } = new();
    public IReadOnlyList<MonthCloseHistory> History { get; init; } = [];
}

public sealed record HistItem(DateTimeOffset At, string T, string Who, string D);

public sealed class SheetDay
{
    public DateTime Day { get; init; }
    public bool Off { get; init; }
    public string In { get; init; } = "";
    public string Out { get; init; } = "";
    public string Work { get; init; } = "";
    public string Leave { get; init; } = "";
    public string Ph { get; init; } = "";
    public string Neg { get; init; } = "";
    public string Ot { get; init; } = "";
    public string OtCls { get; init; } = "";
    public string OtState { get; init; } = "";
    public IReadOnlyList<(string Name, decimal H)> Alloc { get; init; } = [];
    /// <summary>Notes; Bad = shown in red.</summary>
    public IReadOnlyList<(string Text, bool Bad)> Notes { get; init; } = [];
}

/// <summary>Detailed monthly sheet of one employee (reference openSheet).</summary>
public sealed class SheetView
{
    public Employee Emp { get; init; } = null!;
    public string Ym { get; init; } = "";
    public SubState St { get; init; } = null!;
    public MonthSubmission? Sub { get; init; }
    public MonthClose? Close { get; init; }
    public CloseRow S { get; init; } = null!;
    public string ShiftText { get; init; } = "";
    public IReadOnlyList<SheetDay> Days { get; init; } = [];
    public IReadOnlyList<HistItem> History { get; init; } = [];
}

/// <summary>
/// Month submission, close (payroll freeze), Admin adjustments of closed numbers, reopen per employee
/// (reference renderSub, subInfo, subHist, pendOT, openSheet, snapMonth, autoClose, openCadj, openReopen, syncReopen).
/// </summary>
public sealed class MonthCloseService(AppDbContext db, AccessService access, AttendanceService att, ChangeNotifier notifier)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IgnoreReadOnlyProperties = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Actions of month_close_history that belong to the submission log (reference subLog).</summary>
    public static readonly IReadOnlyDictionary<string, string> SubLogNames = new Dictionary<string, string>
    {
        ["sent"] = "Nhân viên gửi bảng công", ["resent"] = "Nhân viên gửi lại", ["reopen"] = "Admin mở cho sửa",
        ["roclose"] = "Admin đóng quyền sửa", ["request"] = "Nhân viên xin mở lại",
    };

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string Lbl(string ym) => $"{int.Parse(ym[5..7])}/{ym[..4]}";
    private static string FmtS(DateTime d) => d.ToString("dd/MM", Inv);

    // ---------- JSON of month_close_rows / attendance.staff_edit ----------

    public static CloseRow ParseRow(string? json) =>
        string.IsNullOrWhiteSpace(json) ? new CloseRow() : JsonSerializer.Deserialize<CloseRow>(json, Json) ?? new CloseRow();

    public static Dictionary<string, StaffEditMark> ParseSe(string? json) =>
        string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<Dictionary<string, StaffEditMark>>(json, Json) ?? new();

    public sealed record StaffEditInfo(string At, string By, string From)
    {
        public string Ft => DateTimeOffset.TryParse(At, Inv, DateTimeStyles.None, out var t) ? MonthCloseRules.Ft(t) : At;
    }

    public static StaffEditInfo? ParseStaffEdit(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var d = JsonDocument.Parse(json);
            string S(string k) => d.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            return new StaffEditInfo(S("at"), S("by"), S("from"));
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Reference r.rse = {at, by, from}; "from" keeps the value before the first staff edit.</summary>
    /// <param name="by">Code (NV001) of who edited; empty = owner.</param>
    public static string StaffEditJson(Attendance? prev, string? by, DateTimeOffset now, RuleContext ctx)
    {
        var was = ParseStaffEdit(prev?.StaffEdit)?.From;
        if (string.IsNullOrEmpty(was))
        {
            was = prev == null ? "trống"
                : !string.IsNullOrEmpty(prev.Status) ? ctx.LeaveTypeOf(prev.Status)?.Name ?? prev.Status!
                : prev.CheckIn != null || prev.CheckOut != null ? $"{(prev.CheckIn is { } i ? Fmt.Hm(i) : "—")}–{(prev.CheckOut is { } o ? Fmt.Hm(o) : "—")}"
                : "trống";
        }
        return JsonSerializer.Serialize(new { at = now.ToString("o", Inv), by, from = was });
    }

    private static string ChJson(IEnumerable<string[]> ch) => JsonSerializer.Serialize(ch);

    public static List<string[]> ParseCh(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith('[')) return [];
        try { return JsonSerializer.Deserialize<List<string[]>>(json) ?? []; } catch (JsonException) { return []; }
    }

    // ---------- helpers ----------

    private int? Me => access.MeEmp();
    private int? ByMe => access.MeEmp();

    /// <summary>Reference lWho.</summary>
    /// <summary>Name for a code stored in JSON (close edits, staff edits): empty / "owner" = owner, "auto" = system.</summary>
    public string WhoCode(string? code) => string.IsNullOrEmpty(code) || code == "owner" ? "Admin cao nhất" : code == "auto" ? "Hệ thống"
        : access.Employees.Values.FirstOrDefault(e => e.Code == code)?.Name ?? code;

    public string Who(int? id) => id is null ? "Admin cao nhất" : access.Emp(id)?.Name ?? "";

    private void DemandAdmin() => access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");

    private IEnumerable<Employee> InMonth(string ym)
    {
        var (y, m) = MonthCloseRules.ParseYm(ym);
        var first = new DateTime(y, m, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return access.Employees.Values
            .Where(e => !(e.LeftOn != null && e.LeftOn < first) && !(e.JoinDate != null && e.JoinDate > last))
            .OrderBy(e => e.Sort).ThenBy(e => e.Id);
    }

    private static (DateTime First, DateTime Last) Range(string ym)
    {
        var (y, m) = MonthCloseRules.ParseYm(ym);
        var f = new DateTime(y, m, 1);
        return (f, f.AddMonths(1).AddDays(-1));
    }

    /// <summary>Reference pendOT: OT of the month (calc, finished day) still waiting for approval.</summary>
    private async Task<Dictionary<int, List<PendingOt>>> PendingAsync(IReadOnlyCollection<int> ids, string ym, RuleContext ctx)
    {
        var (first, last) = Range(ym);
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= first && a.WorkDate <= last && a.Ot != null)
            .OrderBy(a => a.WorkDate).ToListAsync();
        var res = ids.ToDictionary(i => i, _ => new List<PendingOt>());
        foreach (var a in recs)
        {
            var input = AttendanceService.ToInput(a);
            var c = AttendanceRules.Calc(input, a.WorkDate, ctx);
            if (c == null || c.Ot <= 0 || c.Open || AttendanceRules.OtInfo(input, ctx).Status != "wait") continue;
            var ap = a.Ot!.ApproverId is { } x && access.Emp(x) != null ? $"Người duyệt: Người duyệt được chọn ({access.Emp(x)!.Name})" : "Người duyệt: Admin";
            res[a.EmployeeId].Add(new PendingOt(a.WorkDate, c.Ot / 60m, ap, a.Ot.RemindedAt, true));
        }
        return res;
    }

    // ---------- reads ----------

    /// <summary>Left card: my month (null when the account is not linked to an employee).</summary>
    public async Task<MySubView?> MyAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        if (Me is not { } me || access.Emp(me) is not { } e) return null;
        var ctx = await att.RuleContextAsync();
        var s = (await att.SummariesAsync(db, [me], ym, ctx))[me];
        return new MySubView
        {
            Emp = e, St = await access.SubStateAsync(me, ym), S = s,
            Sub = await db.MonthSubmissions.AsNoTracking().FirstOrDefaultAsync(x => x.EmployeeId == me && x.Ym == ym),
            Reopen = await access.ActiveReopenAsync(me, ym),
            Pending = (await PendingAsync([me], ym, ctx))[me],
        };
    }

    /// <summary>Right card (Admin): submission state of every employee.</summary>
    public async Task<IReadOnlyList<SubRow>> AllAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        DemandAdmin();
        var ctx = await att.RuleContextAsync();
        var emps = InMonth(ym).ToList();
        var ids = emps.Select(e => e.Id).ToList();
        var sums = await att.SummariesAsync(db, ids, ym, ctx);
        var pend = await PendingAsync(ids, ym, ctx);
        var subs = await db.MonthSubmissions.AsNoTracking().Where(x => x.Ym == ym).ToDictionaryAsync(x => x.EmployeeId);
        var list = new List<SubRow>();
        foreach (var e in emps)
            list.Add(new SubRow
            {
                Emp = e, St = await access.SubStateAsync(e.Id, ym), Sub = subs.GetValueOrDefault(e.Id),
                PendCount = pend[e.Id].Count, PendHours = pend[e.Id].Sum(x => x.Hours), Paid = sums[e.Id].Paid,
            });
        return list;
    }

    /// <summary>The closed month with the rows the caller may see, or null if the month is not closed.</summary>
    public async Task<CloseView?> CloseAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var cl = await db.MonthCloses.AsNoTracking().FirstOrDefaultAsync(c => c.Ym == ym);
        if (cl == null) return null;
        var s = await db.CompanySettings.AsNoTracking().FirstAsync();
        var rows = await db.MonthCloseRows.AsNoTracking().Where(r => r.Ym == ym).ToListAsync();
        var hist = access.IsAdmin() || access.Full()
            ? await db.MonthCloseHistory.AsNoTracking().Where(h => h.Ym == ym).OrderBy(h => h.At).ToListAsync()
            : [];
        return new CloseView
        {
            Ym = ym, Close = cl, CloseDay = MonthCloseRules.CloseDay(ym, s.OtCloseDay),
            Rows = rows.Where(r => access.CanViewEmp(r.EmployeeId))
                .ToDictionary(r => r.EmployeeId, r => new CloseRowView { EmployeeId = r.EmployeeId, Row = ParseRow(r.Snapshot), Se = ParseSe(r.StaffEdits) }),
            History = hist.Where(h => !SubLogNames.ContainsKey(h.Action)).ToList(),
        };
    }

    /// <summary>Reference closeDay for the page text ("Sau ngày … hệ thống chốt").</summary>
    public async Task<DateTime> CloseDayAsync(string ym)
    {
        var s = await db.CompanySettings.AsNoTracking().FirstAsync();
        return MonthCloseRules.CloseDay(ym, s.OtCloseDay);
    }

    /// <summary>Reference openSheet: the detailed monthly sheet.</summary>
    public async Task<SheetView> SheetAsync(int empId, string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.CanViewEmp(empId) || access.IsAdmin());
        var e = access.Emp(empId) ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        var ctx = await att.RuleContextAsync();
        var (y, m) = MonthCloseRules.ParseYm(ym);
        var days = AttendanceRules.MonthDays(y, m);
        var (first, last) = Range(ym);
        var live = CloseRow.From((await att.SummariesAsync(db, [empId], ym, ctx))[empId], "", false);
        var cl = await db.MonthCloses.AsNoTracking().FirstOrDefaultAsync(c => c.Ym == ym);
        var clr = cl == null ? null : await db.MonthCloseRows.AsNoTracking().FirstOrDefaultAsync(r => r.Ym == ym && r.EmployeeId == empId);
        var s = clr == null ? live : ParseRow(clr.Snapshot);
        var recs = await db.Attendance.AsNoTracking().Include(a => a.Ot)
            .Where(a => a.EmployeeId == empId && a.WorkDate >= first && a.WorkDate <= last).ToDictionaryAsync(a => a.WorkDate);
        var adjs = await db.AttendanceAdjustments.AsNoTracking()
            .Where(a => a.EmployeeId == empId && a.WorkDate >= first && a.WorkDate <= last).OrderBy(a => a.At).ToListAsync();
        var allocs = await db.TimeAllocations.AsNoTracking()
            .Where(a => a.EmployeeId == empId && a.WorkDate >= first && a.WorkDate <= last).ToListAsync();
        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => (p.Code, p.Name));
        var adjCount = adjs.GroupBy(a => a.WorkDate).ToDictionary(g => g.Key, g => g.Count());
        var inputs = recs.ToDictionary(kv => kv.Key, kv => AttendanceService.ToInput(kv.Value, adjCount.GetValueOrDefault(kv.Key)));
        DayInput? RecOf(DateTime d) => inputs.GetValueOrDefault(d);
        var today = ctx.Today;
        var list = new List<SheetDay>();
        foreach (var d in days)
        {
            recs.TryGetValue(d, out var r);
            var c = AttendanceRules.CalcW(RecOf, d, ctx);
            var sh = AttendanceRules.Shift(d, ctx);
            var hol = AttendanceRules.IsHol(d, ctx);
            var oi = c?.Ot > 0 ? AttendanceRules.OtInfo(RecOf(d), ctx).Status : "";
            var lv = !string.IsNullOrEmpty(r?.Status)
                ? (ctx.LeaveTypeOf(r!.Status)?.Name ?? (r.Status == "L" ? "Lễ" : r.Status == "V" ? "Vắng" : r.Status!))
                  + (r.LeavePart is "am" ? " (sáng)" : r.LeavePart is "pm" ? " (chiều)" : r.LeavePart is "half" ? " (½)" : "")
                : hol ? "Nghỉ lễ" : "";
            var notes = new List<(string, bool)>();
            if (c?.Late > 0) notes.Add(($"Muộn {c.Late}′", true));
            if (c?.Mk > 0) notes.Add(($"Muộn {c.LateRaw}′, đã bù trong ngày", false));
            if (c?.Wk > 0) notes.Add(($"Bù trong tuần {c.Wk}′", false));
            if (c?.Over > 0 && c.Late > 0) notes.Add(($"Muộn quá {ctx.Settings.LateMakeupMax}′ → cần đơn nghỉ ĐC", true));
            if (c?.NoOut == true) notes.Add(("Quên chấm ra", false));
            foreach (var a in adjs.Where(a => a.WorkDate == d))
                notes.Add((a.Kind == "proxy" ? "Chấm hộ: " + a.Reason
                    : $"Sửa {a.FromText}→{a.ToText}{(a.ByEmp != null ? " bởi " + Who(a.ByEmp) : "")} lúc {MonthCloseRules.Ft(a.At)}: {a.Reason}", false));
            if (c == null && d < today && sh != null && !hol) notes.Add(("Vắng", true));
            var bw = AttendanceRules.BaseW(d, ctx);
            list.Add(new SheetDay
            {
                Day = d, Off = sh == null && r?.CheckIn == null,
                In = Fmt.Hm(r?.CheckIn), Out = Fmt.Hm(r?.CheckOut),
                Work = c != null && c.Mins > 0 ? Fmt.Num(c.Mins / 60m) : "",
                Leave = lv,
                Ph = c?.Ph is > 0 ? Fmt.Num(c.Ph) : hol && bw > 0 ? Fmt.Num(bw * AttendanceRules.FullStdH(ctx)) : "",
                Neg = c?.Neg is > 0 ? "−" + Fmt.Num(c.Neg) : "",
                Ot = c?.Ot > 0 ? Fmt.Num(c.Ot / 60m) : "",
                OtCls = oi == "ok" ? "po" : oi == "wait" ? "pw" : "",
                OtState = c?.Ot > 0
                    ? (oi switch { "ok" => "Đã duyệt", "wait" => "Chờ duyệt", "no" => "Từ chối", _ => "Hết hạn" })
                      + (r?.Ot?.ProjectId is { } p ? " · " + (projects.TryGetValue(p, out var op) ? op.Code : "") : "")
                    : "",
                Alloc = allocs.Where(a => a.WorkDate == d && a.Hours != 0)
                    .Select(a => (a.ProjectId is { } p ? projects.TryGetValue(p, out var ap) ? $"{ap.Code} · {ap.Name}" : "" : a.Category ?? "Nội bộ", a.Hours)).ToList(),
                Notes = notes,
            });
        }
        var st = ctx.Settings;
        return new SheetView
        {
            Emp = e, Ym = ym, St = await access.SubStateAsync(empId, ym),
            Sub = await db.MonthSubmissions.AsNoTracking().FirstOrDefaultAsync(x => x.EmployeeId == empId && x.Ym == ym && !x.Auto),
            Close = cl, S = s, Days = list,
            ShiftText = $"Ca {Fmt.Hm(st.WorkStart)}–{Fmt.Hm(st.WorkEnd)} ({Fmt.Num(AttendanceRules.FullStdH(ctx))} giờ/ngày)",
            History = await HistoryAsync(empId, ym),
        };
    }

    /// <summary>Reference subHist: submission log + close events of one employee and month.</summary>
    private async Task<IReadOnlyList<HistItem>> HistoryAsync(int empId, string ym)
    {
        var today = access.Clock.Today;
        var settings = await db.CompanySettings.AsNoTracking().FirstAsync();
        var ict = TimeSpan.FromHours(7);
        var h = await db.MonthCloseHistory.AsNoTracking().Where(x => x.Ym == ym && (x.EmployeeId == empId || x.Action == "reclose")).ToListAsync();
        var L = new List<HistItem>();
        foreach (var x in h.Where(x => SubLogNames.ContainsKey(x.Action)))
        {
            var d = x.Action == "reopen" && x.Changes != null && JsonDocument.Parse(x.Changes).RootElement.TryGetProperty("until", out var u)
                ? $"đến hết {FmtS(DateTime.Parse(u.GetString()!, Inv))} · Lý do: {x.Reason}"
                : !string.IsNullOrEmpty(x.Reason) ? "Lý do: " + x.Reason : "";
            L.Add(new HistItem(x.At, SubLogNames[x.Action], Who(x.ByEmp), d));
        }
        var dl0 = MonthCloseRules.NextMonthDay(ym, settings.SubDay);
        if (today > dl0 && !h.Any(x => x.Action == "sent" && x.At.ToOffset(ict).Date <= dl0))
            L.Add(new HistItem(new DateTimeOffset(dl0.AddHours(23).AddMinutes(59), ict), "Hệ thống tự gửi (quá hạn, nhân viên chưa gửi)", "Hệ thống", ""));
        var ro = await db.MonthReopens.AsNoTracking().FirstOrDefaultAsync(r => r.EmployeeId == empId && r.Ym == ym);
        if (ro != null && ro.ClosedEarlyAt == null && ro.UntilDate < today)
            L.Add(new HistItem(new DateTimeOffset(ro.UntilDate.AddHours(23).AddMinutes(59), ict), "Hết hạn sửa, bảng công tự khoá", "Hệ thống", ""));
        var name = access.Emp(empId)?.Name ?? "";
        foreach (var x in h.Where(x => !SubLogNames.ContainsKey(x.Action) && x.Action != "close"))
        {
            var t = x.Action switch
            {
                "checked" => "Admin đã kiểm tra phần nhân viên sửa",
                "staffedit" => "Nhân viên sửa công, bảng tổng tự cập nhật",
                "resubmit" => "Số liệu chốt cập nhật theo bản gửi lại",
                "reclose" => "Admin chốt lại toàn bộ",
                _ => "Admin điều chỉnh số liệu chốt",
            };
            var parts = new List<string>();
            var ch = string.Join(", ", ParseCh(x.Changes).Where(c => c.Length < 4 || c[3] == name)
                .Select(c => $"{MonthCloseRules.FieldName(c[0])} {c[1]}→{c[2]}"));
            if (ch != "") parts.Add(ch);
            if (x.Action is not ("resubmit" or "staffedit"))
            {
                if (x.Action == "checked") { var w = (x.Reason ?? "").Replace("Admin đã kiểm tra phần nhân viên sửa", "").Trim(); if (w != "") parts.Add(w); }
                else if (!string.IsNullOrEmpty(x.Reason)) parts.Add("Lý do: " + x.Reason);
            }
            L.Add(new HistItem(x.At, t, Who(x.ByEmp), string.Join(" · ", parts)));
        }
        var cl = await db.MonthCloses.AsNoTracking().FirstOrDefaultAsync(c => c.Ym == ym);
        if (cl != null) L.Add(new HistItem(cl.ClosedAt, "Chốt số liệu tính lương", cl.ClosedBy == null && !await db.MonthCloseHistory.AnyAsync(h => h.Ym == ym && h.Action == "reclose") ? "Hệ thống" : Who(cl.ClosedBy), ""));
        return L.OrderBy(x => x.At).ToList();
    }

    // ---------- writes: employee ----------

    /// <summary>Reference "subgo": the employee submits the month. Only in state 'open'.</summary>
    public async Task SubmitAsync(string ym, bool checkedOk)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.DemandActive();
        var me = Me ?? throw new UnauthorizedAccessException("Tài khoản của bạn chưa liên kết với hồ sơ nhân viên nên chưa gửi được bảng công.");
        if ((await access.SubStateAsync(me, ym)).St != "open") throw new InvalidOperationException("Bảng công tháng này không ở kỳ gửi");
        if (!checkedOk) throw new InvalidOperationException("Hãy tick xác nhận đã kiểm tra bảng công");
        var ctx = await att.RuleContextAsync();
        var pend = (await PendingAsync([me], ym, ctx))[me];
        if (pend.Any(x => x.RemindedAt == null)) throw new InvalidOperationException("Hãy nhắc duyệt các lượt OT trước khi gửi");
        var s = (await att.SummariesAsync(db, [me], ym, ctx))[me];
        var now = access.Clock.Now;
        await using var tx = await db.Database.BeginTransactionAsync();
        var oldRo = await db.MonthReopens.FirstOrDefaultAsync(r => r.EmployeeId == me && r.Ym == ym);
        var wasRo = oldRo != null;
        if (oldRo != null) db.MonthReopens.Remove(oldRo);
        db.MonthCloseHistory.Add(new MonthCloseHistory { Id = Guid.NewGuid(), Ym = ym, EmployeeId = me, At = now, ByEmp = me, Action = wasRo ? "resent" : "sent" });
        var closed = await db.MonthCloses.AnyAsync(c => c.Ym == ym);
        if (closed)
        {
            var row = await db.MonthCloseRows.FirstOrDefaultAsync(r => r.Ym == ym && r.EmployeeId == me);
            var nr = CloseRow.From(s, MonthCloseRules.Stamp(now), false);
            var ch = row == null ? [] : MonthCloseRules.Diff(ParseRow(row.Snapshot), nr);
            if (row == null) db.MonthCloseRows.Add(row = new MonthCloseRow { Ym = ym, EmployeeId = me });
            row.Snapshot = JsonSerializer.Serialize(nr, Json);
            db.MonthCloseHistory.Add(new MonthCloseHistory
            {
                Id = Guid.NewGuid(), Ym = ym, EmployeeId = me, At = now, ByEmp = me, Action = "resubmit", Changes = ChJson(ch),
                Reason = "Nhân viên gửi lại bảng công sau khi được mở lại; số liệu chốt cập nhật theo bản gửi lại",
            });
        }
        var sub = await db.MonthSubmissions.FirstOrDefaultAsync(x => x.EmployeeId == me && x.Ym == ym);
        if (sub == null) db.MonthSubmissions.Add(sub = new MonthSubmission { EmployeeId = me, Ym = ym });
        sub.SubmittedAt = now;
        sub.Auto = false;
        var name = access.Emp(me)!.Name;
        FeedService.Notify(db, null, me, "sub", $"{name} đã gửi{(wasRo ? " lại" : "")} bảng công tháng {Lbl(ym)}{(closed ? " (tháng đã chốt, số liệu chốt đã cập nhật theo bản gửi lại)" : "")}.");
        if (access.Emp(me)!.ManagerId is { } mgr && mgr != me && access.Emp(mgr) is { IsAdmin: false })
            FeedService.Notify(db, mgr, me, "sub", $"{name} đã gửi bảng công tháng {Lbl(ym)}{(pend.Count > 0 ? $", còn {pend.Count} lượt OT chờ duyệt" : "")}.");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Publish(me);
    }

    /// <summary>Reference data-rem: the employee reminds the approver of a waiting OT.</summary>
    public async Task<string> RemindOtAsync(DateTime day)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.DemandActive();
        var me = Me ?? throw new UnauthorizedAccessException("Chỉ người làm OT mới nhắc được");
        var a = await db.Attendance.Include(x => x.Ot).FirstOrDefaultAsync(x => x.EmployeeId == me && x.WorkDate == day.Date);
        var o = a?.Ot ?? throw new InvalidOperationException("Không tìm thấy đơn OT");
        var ctx = await att.RuleContextAsync();
        var c = AttendanceRules.Calc(AttendanceService.ToInput(a!), day.Date, ctx);
        if (o.RemindedAt is { } r && r.ToOffset(TimeSpan.FromHours(7)).Date == ctx.Today) throw new InvalidOperationException("Đã nhắc hôm nay");
        var now = access.Clock.Now;
        o.RemindedAt = now;
        var to = o.ApproverId != null && access.Emp(o.ApproverId) != null ? o.ApproverId : null;
        var @as = to != null ? "Người duyệt được chọn" : "Admin";
        FeedService.Notify(db, to, me, "otrem",
            $"{access.Emp(me)!.Name} nhờ bạn duyệt OT ngày {FmtS(day)} · {Fmt.Num((c?.Ot ?? 0) / 60m)} giờ ({@as}). Vào mục Tăng ca & nghỉ để duyệt.",
            me + "|" + day.ToString("yyyy-MM-dd", Inv));
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("ot_requests", me, day.Date));
        notifier.Publish(new ChangeEvent("notifications", to, null));
        return $"Đã nhắc {(to != null ? access.Emp(to)!.Name : "Admin")}";
    }

    // ---------- writes: close ----------

    /// <summary>Reference snapMonth (rows for the employees of the month).</summary>
    private async Task<Dictionary<int, CloseRow>> SnapAsync(string ym, RuleContext ctx)
    {
        var ids = InMonth(ym).Select(e => e.Id).ToList();
        var sums = await att.SummariesAsync(db, ids, ym, ctx);
        var subs = await db.MonthSubmissions.AsNoTracking().Where(x => x.Ym == ym && !x.Auto).ToDictionaryAsync(x => x.EmployeeId);
        return ids.ToDictionary(id => id, id => CloseRow.From(sums[id], subs.TryGetValue(id, out var s) ? MonthCloseRules.Stamp(s.SubmittedAt) : "", !subs.ContainsKey(id)));
    }

    /// <summary>
    /// Reference autoClose, run by the hosted service (and safe to run any time): closes each of the last three
    /// months whose close day has passed, that has attendance and is not closed yet. Employees who did not submit
    /// get an automatic submission. Returns the closed months.
    /// </summary>
    public async Task<IReadOnlyList<string>> AutoCloseAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var ctx = await att.RuleContextAsync();
        var closed = (await db.MonthCloses.AsNoTracking().Select(c => c.Ym).ToListAsync()).ToHashSet();
        var withRecs = new HashSet<string>();
        var cur = new DateTime(ctx.Today.Year, ctx.Today.Month, 1);
        for (var i = 1; i <= 3; i++)
        {
            var f = cur.AddMonths(-i);
            if (await db.Attendance.AnyAsync(a => a.WorkDate >= f && a.WorkDate < f.AddMonths(1))) withRecs.Add(Fmt.Ym(f));
        }
        var add = MonthCloseRules.MonthsToClose(ctx.Today, ctx.Settings.OtCloseDay, closed.Contains, withRecs.Contains);
        if (add.Count == 0) return add;
        var now = access.Clock.Now;
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var ym in add)
        {
            var rows = await SnapAsync(ym, ctx);
            db.MonthCloses.Add(new MonthClose { Ym = ym, ClosedAt = now, ClosedBy = null });
            foreach (var (id, row) in rows)
                db.MonthCloseRows.Add(new MonthCloseRow { Ym = ym, EmployeeId = id, Snapshot = JsonSerializer.Serialize(row, Json), StaffEdits = "{}" });
            var dl = MonthCloseRules.NextMonthDay(ym, ctx.Settings.SubDay).AddDays(1);
            var subs = (await db.MonthSubmissions.Where(x => x.Ym == ym).Select(x => x.EmployeeId).ToListAsync()).ToHashSet();
            foreach (var id in rows.Keys.Where(id => !subs.Contains(id)))
                db.MonthSubmissions.Add(new MonthSubmission { EmployeeId = id, Ym = ym, Auto = true, SubmittedAt = new DateTimeOffset(dl, TimeSpan.FromHours(7)) });
        }
        FeedService.Notify(db, null, null, "close", $"Đã chốt số liệu tính lương tháng {string.Join(", ", add.Select(Lbl))}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        foreach (var ym in add) notifier.Publish(new ChangeEvent("month_closes", null, DateTime.Parse(ym + "-01", Inv)));
        notifier.Publish(new ChangeEvent("notifications", null, null));
        return add;
    }

    /// <summary>Reference "reclose": Admin re-closes the month from the current data (manual adjustments are replaced).</summary>
    public async Task RecloseAsync(string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        DemandAdmin();
        var cl = await db.MonthCloses.FirstOrDefaultAsync(c => c.Ym == ym) ?? throw new InvalidOperationException("Tháng này chưa chốt");
        var ctx = await att.RuleContextAsync();
        var nr = await SnapAsync(ym, ctx);
        var now = access.Clock.Now;
        await using var tx = await db.Database.BeginTransactionAsync();
        var old = await db.MonthCloseRows.Where(r => r.Ym == ym).ToListAsync();
        var ch = new List<string[]>();
        foreach (var (id, r) in nr)
        {
            var o = old.FirstOrDefault(x => x.EmployeeId == id);
            if (o == null) continue;
            ch.AddRange(MonthCloseRules.Diff(ParseRow(o.Snapshot), r).Select(c => new[] { c[0], c[1], c[2], access.Emp(id)?.Name ?? "" }));
        }
        db.MonthCloseRows.RemoveRange(old);
        await db.SaveChangesAsync();
        foreach (var (id, r) in nr)
            db.MonthCloseRows.Add(new MonthCloseRow { Ym = ym, EmployeeId = id, Snapshot = JsonSerializer.Serialize(r, Json), StaffEdits = "{}" });
        cl.ClosedAt = now;
        cl.ClosedBy = ByMe;
        db.MonthCloseHistory.Add(new MonthCloseHistory
        {
            Id = Guid.NewGuid(), Ym = ym, At = now, ByEmp = ByMe, Action = "reclose", Changes = ChJson(ch),
            Reason = "Chốt lại theo dữ liệu bảng công hiện tại (các điều chỉnh tay trước đó được thay bằng số liệu mới)",
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.Publish(new ChangeEvent("month_closes", null, null));
    }

    /// <summary>Reference openCadj submit: Admin adjusts closed numbers of one employee; reason required; history kept.</summary>
    public async Task AdjustAsync(int empId, string ym, IReadOnlyDictionary<string, decimal> values, string why, string? @ref)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        DemandAdmin();
        if (string.IsNullOrWhiteSpace(why)) throw new InvalidOperationException("Cần ghi lý do điều chỉnh");
        if (!await db.MonthCloses.AnyAsync(c => c.Ym == ym)) throw new InvalidOperationException("Tháng này chưa chốt");
        var ctx = await att.RuleContextAsync();
        var row = await db.MonthCloseRows.FirstOrDefaultAsync(r => r.Ym == ym && r.EmployeeId == empId);
        CloseRow s;
        if (row == null)
        {
            s = CloseRow.From((await att.SummariesAsync(db, [empId], ym, ctx))[empId], "", true);
            db.MonthCloseRows.Add(row = new MonthCloseRow { Ym = ym, EmployeeId = empId, StaffEdits = "{}" });
        }
        else s = ParseRow(row.Snapshot);
        var now = access.Clock.Now;
        var at = MonthCloseRules.Stamp(now);
        var ch = new List<string[]>();
        foreach (var f in MonthCloseRules.Fields)
        {
            if (!values.TryGetValue(f.Key, out var nv)) continue;
            var cur = s.Get(f.Key);
            if (nv == cur) continue;
            ch.Add([f.Key, Fmt.Num(cur), Fmt.Num(nv)]);
            s.Set(f.Key, nv);
            (s.Ed ??= new())[f.Key] = new CloseEdit { Old = Fmt.Num(cur), At = at, By = access.CodeOf(ByMe), Why = why.Trim() };
        }
        if (ch.Count == 0) throw new InvalidOperationException("Không có số liệu nào thay đổi");
        row.Snapshot = JsonSerializer.Serialize(s, Json);
        db.MonthCloseHistory.Add(new MonthCloseHistory
        {
            Id = Guid.NewGuid(), Ym = ym, EmployeeId = empId, At = now, ByEmp = ByMe, Action = "adjust", Changes = ChJson(ch),
            Reason = why.Trim() + (string.IsNullOrWhiteSpace(@ref) ? "" : " · Căn cứ: " + @ref.Trim()),
        });
        await db.SaveChangesAsync();
        notifier.Publish(new ChangeEvent("month_closes", empId, null));
    }

    /// <summary>Reference rof submit: only the Admin reopens one employee's month until a date; the employee is notified.</summary>
    public async Task ReopenAsync(int empId, string ym, DateTime until, string why)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        DemandAdmin();
        if (string.IsNullOrWhiteSpace(why)) throw new InvalidOperationException("Cần ghi lý do mở lại");
        if (until.Date < access.Clock.Today) throw new InvalidOperationException("Chọn hạn sửa từ hôm nay trở đi");
        if (access.Emp(empId) == null) throw new InvalidOperationException("Không tìm thấy nhân viên");
        var now = access.Clock.Now;
        var by = ByMe;
        var prev = await db.MonthSubmissions.AsNoTracking().FirstOrDefaultAsync(x => x.EmployeeId == empId && x.Ym == ym && !x.Auto);
        var ro = await db.MonthReopens.FirstOrDefaultAsync(r => r.EmployeeId == empId && r.Ym == ym);
        if (ro == null) db.MonthReopens.Add(ro = new MonthReopen { EmployeeId = empId, Ym = ym });
        ro.UntilDate = until.Date; ro.Reason = why.Trim(); ro.At = now; ro.ByEmp = by; ro.ClosedEarlyAt = null;
        db.MonthCloseHistory.Add(new MonthCloseHistory
        {
            Id = Guid.NewGuid(), Ym = ym, EmployeeId = empId, At = now, ByEmp = by, Action = "reopen", Reason = why.Trim(),
            Changes = JsonSerializer.Serialize(new { until = until.ToString("yyyy-MM-dd", Inv), prev = prev != null ? MonthCloseRules.Stamp(prev.SubmittedAt) : "auto" }),
        });
        FeedService.Notify(db, empId, Me, "reopen",
            $"Bảng công tháng {Lbl(ym)} của bạn đã được mở lại để chỉnh sửa đến hết {FmtS(until)}. Lý do: {why.Trim()}. Bạn sửa trực tiếp các ngày công; bảng tổng tự cập nhật, không cần gửi lại. Hết hạn bảng công tự khoá.");
        await db.SaveChangesAsync();
        Publish(empId);
    }

    /// <summary>Reference data-roclose ("Đóng ngay"): the Admin ends a running reopen early.</summary>
    public async Task CloseReopenAsync(int empId, string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        DemandAdmin();
        var ro = await db.MonthReopens.FirstOrDefaultAsync(r => r.EmployeeId == empId && r.Ym == ym && r.ClosedEarlyAt == null)
                 ?? throw new InvalidOperationException("Bảng công này không đang mở cho sửa");
        var now = access.Clock.Now;
        ro.ClosedEarlyAt = now;
        db.MonthCloseHistory.Add(new MonthCloseHistory { Id = Guid.NewGuid(), Ym = ym, EmployeeId = empId, At = now, ByEmp = ByMe, Action = "roclose" });
        FeedService.Notify(db, empId, Me, "roclose", $"Admin đã đóng quyền sửa bảng công tháng {Lbl(ym)} của bạn.");
        await db.SaveChangesAsync();
        Publish(empId);
    }

    /// <summary>Reference data-sechk ("Đã kiểm tra"): the Admin acknowledges the staff edits (blue marks cleared).</summary>
    public async Task MarkCheckedAsync(int empId, string ym)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        DemandAdmin();
        var row = await db.MonthCloseRows.FirstOrDefaultAsync(r => r.Ym == ym && r.EmployeeId == empId);
        var se = ParseSe(row?.StaffEdits);
        if (row == null || se.Count == 0) throw new InvalidOperationException("Không có phần sửa nào chờ kiểm tra");
        var s = ParseRow(row.Snapshot);
        var ch = se.Select(kv => new[] { kv.Key, kv.Value.Old, Fmt.Num(s.Get(kv.Key)) }).ToList();
        var (first, last) = Range(ym);
        var recs = await db.Attendance.Where(a => a.EmployeeId == empId && a.WorkDate >= first && a.WorkDate <= last && a.StaffEdit != null)
            .OrderBy(a => a.WorkDate).ToListAsync();
        foreach (var a in recs) a.StaffEdit = null;
        row.StaffEdits = "{}";
        db.MonthCloseHistory.Add(new MonthCloseHistory
        {
            Id = Guid.NewGuid(), Ym = ym, EmployeeId = empId, At = access.Clock.Now, ByEmp = ByMe, Action = "checked", Changes = ChJson(ch),
            Reason = "Admin đã kiểm tra phần nhân viên sửa" + (recs.Count > 0 ? " (ngày " + string.Join(", ", recs.Select(a => FmtS(a.WorkDate))) + ")" : ""),
        });
        await db.SaveChangesAsync();
        Publish(empId);
    }

    /// <summary>
    /// Reference syncReopen for one employee and month: while the Admin's reopen is running and the month is closed,
    /// the closed row follows the live numbers; changed fields are marked as staff edits and logged.
    /// Call after saving a change of the employee's attendance, inside the caller's transaction.
    /// </summary>
    public static async Task SyncReopenAsync(AppDbContext db, AccessService access, AttendanceService att, int empId, DateTime day)
    {
        var ym = Fmt.Ym(day);
        var today = access.Clock.Today;
        var ro = await db.MonthReopens.AsNoTracking().FirstOrDefaultAsync(r => r.EmployeeId == empId && r.Ym == ym);
        if (ro == null || ro.ClosedEarlyAt != null || today > ro.UntilDate) return;
        if (!await db.MonthCloses.AnyAsync(c => c.Ym == ym) || access.Emp(empId) == null) return;
        var ctx = await att.RuleContextAsync();
        var s = (await att.SummariesAsync(db, [empId], ym, ctx))[empId];
        var row = await db.MonthCloseRows.FirstOrDefaultAsync(r => r.Ym == ym && r.EmployeeId == empId);
        var o = row == null ? null : ParseRow(row.Snapshot);
        var nr = CloseRow.From(s, o?.Sub ?? "", o?.SubAuto ?? false);
        nr.Ed = o?.Ed;
        var ch = MonthCloseRules.Diff(o, nr);
        if (o != null && ch.Count == 0) return;
        var se = ParseSe(row?.StaffEdits);
        var now = access.Clock.Now;
        foreach (var c in ch) se.TryAdd(c[0], new StaffEditMark { Old = c[1], At = MonthCloseRules.Stamp(now) });
        if (row == null) db.MonthCloseRows.Add(row = new MonthCloseRow { Ym = ym, EmployeeId = empId });
        row.Snapshot = JsonSerializer.Serialize(nr, Json);
        row.StaffEdits = JsonSerializer.Serialize(se, Json);
        var me = access.MeEmp();
        db.MonthCloseHistory.Add(new MonthCloseHistory
        {
            Id = Guid.NewGuid(), Ym = ym, EmployeeId = empId, At = now, ByEmp = me, Action = "staffedit", Changes = ChJson(ch),
            Reason = me == empId ? "Nhân viên sửa công trong thời gian được mở; số liệu chốt tự cập nhật" : "Cập nhật số liệu chốt theo công đã sửa trong thời gian mở",
        });
        await db.SaveChangesAsync();
    }

    private void Publish(int empId)
    {
        notifier.Publish(new ChangeEvent("month_closes", empId, null));
        notifier.Publish(new ChangeEvent("notifications", empId, null));
    }
}
