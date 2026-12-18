using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed class EmployeeForm
{
    public bool IsNew { get; set; }
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public DateTime? Dob { get; set; }
    public string? Dept { get; set; }
    public string? JobTitle { get; set; }
    public int? ManagerId { get; set; }
    public DateTime? JoinDate { get; set; }
    public string? ContractType { get; set; }
    public DateTime? ContractSigned { get; set; }
    public DateTime? ContractEnd { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsGm { get; set; }
    public bool IsPm { get; set; }

    public static EmployeeForm From(Employee e) => new()
    {
        Id = e.Id, Code = e.Code, Name = e.Name, Email = e.Email, Phone = e.Phone, Dob = e.Dob, Dept = e.Dept, JobTitle = e.JobTitle,
        ManagerId = e.ManagerId, JoinDate = e.JoinDate, ContractType = e.ContractType, ContractSigned = e.ContractSigned,
        ContractEnd = e.ContractEnd, IsAdmin = e.IsAdmin, IsGm = e.IsGm, IsPm = e.IsPm,
    };
}

/// <summary>Admin: employees, history, pause and exit.</summary>
public sealed class EmployeeService(AppDbContext db, AccessService access, ChangeNotifier notifier)
{
    public static readonly Dictionary<string, string> ExitKinds = new()
    {
        ["TN"] = "Tự nghỉ việc", ["HD"] = "Hết hạn hợp đồng", ["CD"] = "Chấm dứt hợp đồng", ["TV"] = "Không đạt thử việc", ["K"] = "Lý do khác",
    };

    public async Task<IReadOnlyList<Employee>> ListAsync()
    {
        await access.LoadAsync(force: true);
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        return access.Employees.Values.OrderBy(e => e.Code, CodeOrder).ThenBy(e => e.Id).ToList();
    }

    /// <summary>DECISIONS 61: employee codes in order: letters first, then the number as a number (NV2 before NV10).</summary>
    public static readonly IComparer<string> CodeOrder = Comparer<string>.Create((a, b) =>
    {
        static (string P, long N, string Raw) Split(string s)
        {
            var i = s.Length;
            while (i > 0 && char.IsDigit(s[i - 1])) i--;
            return (s[..i], i < s.Length && long.TryParse(s[i..], out var n) ? n : -1, s);
        }
        var x = Split(a ?? ""); var y = Split(b ?? "");
        var c = string.Compare(x.P, y.P, StringComparison.OrdinalIgnoreCase);
        if (c == 0) c = x.N.CompareTo(y.N);
        return c != 0 ? c : string.CompareOrdinal(x.Raw, y.Raw);
    });

    public async Task<IReadOnlyList<EmployeeHistory>> HistoryAsync(int id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        return await db.EmployeeHistory.AsNoTracking().Where(h => h.EmployeeId == id).OrderByDescending(h => h.At).ToListAsync();
    }

    /// <summary>Next free display code NV###.</summary>
    public async Task<string> NextCodeAsync()
    {
        var ids = await db.Employees.Select(e => e.Code).ToListAsync();
        var n = ids.Select(i => i.StartsWith("NV") && int.TryParse(i[2..], out var k) ? k : 0).DefaultIfEmpty(0).Max();
        return $"NV{n + 1:000}";
    }

    public async Task SaveAsync(EmployeeForm f)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        f.Code = (f.Code ?? "").Trim().ToUpperInvariant();
        f.Email = string.IsNullOrWhiteSpace(f.Email) ? null : f.Email.Trim().ToLowerInvariant();
        if (f.Code == "" || string.IsNullOrWhiteSpace(f.Name)) throw new InvalidOperationException("Cần nhập mã và họ tên");
        if (!f.IsNew && f.ManagerId == f.Id) throw new InvalidOperationException("Không thể tự làm quản lý của chính mình");
        if (!f.IsNew && f.ManagerId != null && access.ChainUp(f.ManagerId.Value).Contains(f.Id))
            throw new InvalidOperationException("Quản lý trực tiếp tạo thành vòng lặp trong sơ đồ");
        if (f.Email != null && await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Email == f.Email && (f.IsNew || e.Id != f.Id)) is { } sameMail)
            throw new InvalidOperationException(sameMail.DeletedAt != null
                ? $"Email này thuộc nhân viên đã xoá {sameMail.Code} · {sameMail.Name}. Khôi phục người đó ở mục Đã xoá, hoặc dùng email khác"
                : "Email này đã dùng cho nhân viên khác");
        if (await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Code == f.Code && (f.IsNew || e.Id != f.Id)) is { } sameCode)
            throw new InvalidOperationException(sameCode.DeletedAt != null
                ? $"Mã nhân viên {f.Code} thuộc nhân viên đã xoá {sameCode.Name}. Khôi phục người đó ở mục Đã xoá, hoặc dùng mã khác"
                : "Mã nhân viên đã tồn tại");

        var e = f.IsNew ? null : await db.Employees.FindAsync(f.Id);
        var changes = new List<string[]>();
        if (f.IsNew)
        {
            e = new Employee { Code = f.Code, CreatedAt = DateTimeOffset.UtcNow, Sort = await db.Employees.CountAsync() + 1 };
            db.Employees.Add(e);
        }
        else if (e == null) throw new InvalidOperationException("Không tìm thấy nhân viên");
        var oldCode = e.Code;

        void Set<T>(string label, T old, T now, Action<T> apply)
        {
            if (!Equals(old, now)) { changes.Add([label, Show(old), Show(now)]); apply(now); }
        }
        Set("Mã nhân viên", e.Code, f.Code, v => e.Code = v);
        Set("Họ tên", e.Name, f.Name.Trim(), v => e.Name = v);
        Set("Email", e.Email, f.Email, v => e.Email = v);
        Set("Điện thoại", e.Phone, f.Phone, v => e.Phone = v);
        Set("Ngày sinh", e.Dob, f.Dob, v => e.Dob = v);
        Set("Phòng ban", e.Dept, f.Dept, v => e.Dept = v);
        Set("Chức danh", e.JobTitle, f.JobTitle, v => e.JobTitle = v);
        if (e.ManagerId != f.ManagerId) { changes.Add(["Quản lý trực tiếp", access.CodeOf(e.ManagerId), access.CodeOf(f.ManagerId)]); e.ManagerId = f.ManagerId; }
        Set("Ngày vào công ty", e.JoinDate, f.JoinDate, v => e.JoinDate = v);
        Set("Loại hợp đồng", e.ContractType, f.ContractType, v => e.ContractType = v);
        Set("Ngày ký", e.ContractSigned, f.ContractSigned, v => e.ContractSigned = v);
        Set("Ngày hết hạn", e.ContractEnd, f.ContractEnd, v => e.ContractEnd = v);
        Set("Admin", e.IsAdmin, f.IsAdmin, v => e.IsAdmin = v);
        Set("Quản lý chung", e.IsGm, f.IsGm, v => e.IsGm = v);
        Set("PM", e.IsPm, f.IsPm, v => e.IsPm = v);

        if (f.IsNew) await db.SaveChangesAsync(); // users.id is needed by the history row
        f.Id = e.Id;
        if (changes.Count > 0 || f.IsNew)
            db.EmployeeHistory.Add(new EmployeeHistory
            {
                Id = Guid.NewGuid(), EmployeeId = e.Id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(),
                Action = f.IsNew ? "create" : "edit", Changes = JsonSerializer.Serialize(changes),
            });
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        if (!f.IsNew && oldCode != e.Code) await RenameCodeAsync(oldCode, e.Code);
        await tx.CommitAsync();
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", e.Id, null));
    }

    /// <summary>
    /// DECISIONS 56: a few places store the employee code instead of users.id: feed / notification refs
    /// ("NV001|2026-12-01") and the "by" of close edits and staff edits (JSON). Point them at the new code.
    /// </summary>
    private async Task RenameCodeAsync(string from, string to)
    {
        var p = from + "|";
        int n = p.Length;
        await db.OtFeed.Where(x => x.Ref!.StartsWith(p)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Ref, x => to + "|" + x.Ref!.Substring(n)));
        await db.GroupFeed.Where(x => x.Ref!.StartsWith(p)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Ref, x => to + "|" + x.Ref!.Substring(n)));
        await db.Notifications.Where(x => x.Ref!.StartsWith(p)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Ref, x => to + "|" + x.Ref!.Substring(n)));
        string a = $"\"by\":\"{from}\"", b = $"\"by\":\"{to}\"";
        await db.Attendance.Where(x => x.StaffEdit!.Contains(a)).ExecuteUpdateAsync(s => s.SetProperty(x => x.StaffEdit, x => x.StaffEdit!.Replace(a, b)));
        await db.MonthCloseRows.Where(x => x.Snapshot.Contains(a) || x.StaffEdits.Contains(a)).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Snapshot, x => x.Snapshot.Replace(a, b)).SetProperty(x => x.StaffEdits, x => x.StaffEdits.Replace(a, b)));
    }

    private static string Show<T>(T v) => v switch
    {
        null => "",
        DateTime d => d.ToString("dd/MM/yyyy"),
        bool b => b ? "Có" : "Không",
        _ => v.ToString() ?? "",
    };

    public async Task ExitAsync(int id, DateTime lastDay, string kind, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var x = await db.Employees.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        x.LeftOn = lastDay.Date; x.LeftKind = kind; x.LeftReason = reason;
        x.Status = lastDay.Date < access.Clock.Today ? UserStatus.Locked : UserStatus.Active;
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Action = "exit",
            Changes = JsonSerializer.Serialize(new[] { new[] { "Nghỉ việc", "", $"{lastDay:dd/MM/yyyy} · {ExitKinds.GetValueOrDefault(kind, kind)}" } }), Reason = reason,
        });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", id, null));
    }

    /// <summary>
    /// DECISIONS 57: Admin "deletes" an employee: nothing is removed from the database. The person is hidden from
    /// every screen and cannot sign in; all their data stays and the Admin can restore them (<see cref="RestoreAsync"/>).
    /// Returns the name.
    /// </summary>
    public async Task<string> DeleteAsync(int id)
    {
        await access.LoadAsync(force: true);
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        if (access.MeEmp() == id) throw new InvalidOperationException("Không thể tự xoá chính mình");
        var x = await db.Employees.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        if (x.DeletedAt != null) throw new InvalidOperationException("Nhân viên này đã bị xoá");
        x.DeletedAt = DateTimeOffset.UtcNow; x.DeletedBy = access.MeEmp();
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Action = "delete",
            Changes = JsonSerializer.Serialize(new[] { new[] { "Xoá", "", "Đã xoá (ẩn khỏi màn hình)" } }),
        });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", id, null));
        return x.Name;
    }

    /// <summary>DECISIONS 57: undo a delete; the employee and all their data show again.</summary>
    public async Task<string> RestoreAsync(int id)
    {
        await access.LoadAsync(force: true);
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var x = await db.Employees.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        if (x.DeletedAt == null) return x.Name;
        x.DeletedAt = null; x.DeletedBy = null;
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Action = "restore",
            Changes = JsonSerializer.Serialize(new[] { new[] { "Xoá", "Đã xoá", "Khôi phục" } }),
        });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", id, null));
        return x.Name;
    }

    /// <summary>Deleted employees for the "Đã xoá" list (Admin), newest first.</summary>
    public async Task<IReadOnlyList<Employee>> DeletedAsync()
    {
        await access.LoadAsync(force: true);
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        return access.DeletedEmployees;
    }

    public async Task CancelExitAsync(int id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var x = await db.Employees.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        x.LeftOn = null; x.LeftKind = null; x.LeftReason = null; x.Status = UserStatus.Active;
        db.EmployeeHistory.Add(new EmployeeHistory { Id = Guid.NewGuid(), EmployeeId = id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Action = "return", Changes = "[]" });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
    }

    /// <summary>
    /// users.status = 3 (locked) for everyone whose last working day has passed; run daily. Returns the number locked.
    /// </summary>
    public static async Task<int> LockLeftAsync(AppDbContext db, DateTime today) =>
        await db.Employees.Where(e => e.LeftOn != null && e.LeftOn < today.Date && e.Status != UserStatus.Locked)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, UserStatus.Locked));

    /// <summary>
    /// DECISIONS 60: on the first day of a month (first hourly run of the month), one notification to Admin listing the
    /// birthdays of current employees in the month; nothing when nobody has one. Returns how many were added (0 or 1).
    /// </summary>
    public static async Task<int> NotifyBirthdaysAsync(AppDbContext db, DateTime today)
    {
        var key = $"birthday:{today:yyyy-MM}";
        if (await db.Notifications.AnyAsync(n => n.Kind == "birthday" && n.Ref == key)) return 0;
        var emps = await db.Employees.AsNoTracking()
            .Where(e => e.Dob != null && e.DeletedAt == null && e.Status != UserStatus.Locked).ToListAsync();
        var text = KDSO.ChamCong.Core.Rules.Birthdays.MonthNotice(
            emps.Where(e => !e.IsLeftOn(today)).Select(e => (e.Name, e.Dob)), today.Year, today.Month);
        if (text == null) return 0;
        FeedService.Notify(db, null, null, "birthday", text, key);
        await db.SaveChangesAsync();
        return 1;
    }

    /// <summary>Employees for the org chart (tab Tổ chức): Admin or general manager (reference FULL).</summary>
    public async Task<IReadOnlyList<Employee>> OrgAsync()
    {
        await access.LoadAsync(force: true);
        access.Demand(access.Full());
        return access.Employees.Values.OrderBy(e => e.Sort).ThenBy(e => e.Id).ToList();
    }

    /// <summary>Org drop targets: "__none" (unplaced), "__pm" (PM level), "" (general manager), or a manager code (NV001).</summary>
    public const string ToNone = "__none", ToPm = "__pm", ToGm = "";

    /// <summary>Reference underOf: everyone below an employee in the tree.</summary>
    public static HashSet<int> UnderOf(IEnumerable<Employee> emps, int id)
    {
        var list = emps.ToList();
        var s = new HashSet<int>();
        var st = new Stack<int>([id]);
        while (st.Count > 0)
        {
            var c = st.Pop();
            foreach (var k in list)
                if (k.ManagerId == c && s.Add(k.Id)) st.Push(k.Id);
        }
        return s;
    }

    /// <summary>Reference cur(): current position of an employee as a drop target.</summary>
    public static string Position(Employee e, Func<int?, Employee?> emp) => e.ManagerId != null ? emp(e.ManagerId)?.Code ?? ToNone : e.IsGm ? ToGm : e.IsPm ? ToPm : ToNone;

    /// <summary>Reference desc(): wording of a drop target.</summary>
    public static string Describe(string target, Func<string, Employee?> byCode) =>
        target == ToNone ? "gỡ khỏi sơ đồ (không có quyền duyệt)" : target == ToPm ? "cấp PM" : target == ToGm ? "Quản lý chung"
        : "báo cáo cho " + (byCode(target)?.Name ?? target);

    /// <summary>Why a drop is refused, or null when allowed (reference ok() and the drag hint).</summary>
    public static string? MoveProblem(IReadOnlyCollection<Employee> emps, int id, string target)
    {
        var e = emps.FirstOrDefault(x => x.Id == id);
        if (e == null) return "Không tìm thấy nhân viên";
        var t = emps.FirstOrDefault(x => x.Code == target);
        if (t?.Id == id) return "Không thể tự quản lý chính mình";
        if (t != null && UnderOf(emps, id).Contains(t.Id)) return "Không thể đặt cấp dưới làm quản lý";
        if (Position(e, i => emps.FirstOrDefault(x => x.Id == i)) == target) return "Đang ở vị trí này rồi";
        if (target is not (ToNone or ToPm or ToGm) && t == null) return "Không tìm thấy nhân viên";
        return null;
    }

    /// <summary>Org chart drop (Admin only): change manager / level, history written. Returns the toast text.</summary>
    public async Task<string> MoveAsync(int id, string target)
    {
        await access.LoadAsync(force: true);
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var all = access.Employees.Values.ToList();
        if (MoveProblem(all, id, target) is { } why) throw new InvalidOperationException(why);
        var e = await db.Employees.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        var old = (Mgr: e.ManagerId, Gm: e.IsGm, Pm: e.IsPm);
        e.IsGm = false; e.IsPm = false;
        if (target == ToNone) e.ManagerId = null;
        else if (target == ToPm) { e.ManagerId = null; e.IsPm = true; }
        else if (target == ToGm) { e.ManagerId = null; e.IsGm = true; }
        else e.ManagerId = all.First(x => x.Code == target).Id;
        var changes = new List<string[]>();
        if (old.Mgr != e.ManagerId) changes.Add(["Quản lý trực tiếp", access.CodeOf(old.Mgr), access.CodeOf(e.ManagerId)]);
        if (old.Gm != e.IsGm) changes.Add(["Quản lý chung", Show(old.Gm), Show(e.IsGm)]);
        if (old.Pm != e.IsPm) changes.Add(["PM", Show(old.Pm), Show(e.IsPm)]);
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = e.Id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(),
            Action = "org", Changes = JsonSerializer.Serialize(changes),
        });
        await db.SaveChangesAsync();
        var text = $"{e.Name} → {Describe(target, c => all.FirstOrDefault(x => x.Code == c))}. Quyền duyệt đã cập nhật theo sơ đồ";
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", e.Id, null));
        return text;
    }

    public async Task PauseAsync(int id, string kind, DateTime from, DateTime? to, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        db.EmployeePauses.Add(new EmployeePause
        {
            Id = Guid.NewGuid(), EmployeeId = id, Kind = kind, FromDate = from.Date, ToDate = to?.Date, Reason = reason,
            CreatedAt = DateTimeOffset.UtcNow, CreatedBy = access.MeEmp(),
        });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
    }
}
