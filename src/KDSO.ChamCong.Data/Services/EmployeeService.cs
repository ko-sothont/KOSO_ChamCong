using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed class EmployeeForm
{
    public bool IsNew { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public DateTime? Dob { get; set; }
    public string? Dept { get; set; }
    public string? JobTitle { get; set; }
    public string? ManagerId { get; set; }
    public DateTime? JoinDate { get; set; }
    public string? ContractType { get; set; }
    public DateTime? ContractSigned { get; set; }
    public DateTime? ContractEnd { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsGm { get; set; }
    public bool IsPm { get; set; }

    public static EmployeeForm From(Employee e) => new()
    {
        Id = e.Id, Name = e.Name, Email = e.Email, Phone = e.Phone, Dob = e.Dob, Dept = e.Dept, JobTitle = e.JobTitle,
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
        return access.Employees.Values.OrderBy(e => e.Sort).ThenBy(e => e.Id).ToList();
    }

    public async Task<IReadOnlyList<EmployeeHistory>> HistoryAsync(string id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin());
        return await db.EmployeeHistory.AsNoTracking().Where(h => h.EmployeeId == id).OrderByDescending(h => h.At).ToListAsync();
    }

    public async Task<string> NextIdAsync()
    {
        var ids = await db.Employees.Select(e => e.Id).ToListAsync();
        var n = ids.Select(i => i.StartsWith("NV") && int.TryParse(i[2..], out var k) ? k : 0).DefaultIfEmpty(0).Max();
        return $"NV{n + 1:000}";
    }

    public async Task SaveAsync(EmployeeForm f)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        f.Id = f.Id.Trim().ToUpperInvariant();
        f.Email = string.IsNullOrWhiteSpace(f.Email) ? null : f.Email.Trim().ToLowerInvariant();
        if (f.Id == "" || string.IsNullOrWhiteSpace(f.Name)) throw new InvalidOperationException("Cần nhập mã và họ tên");
        if (f.ManagerId == f.Id) throw new InvalidOperationException("Không thể tự làm quản lý của chính mình");
        if (f.ManagerId != null && access.ChainUp(f.ManagerId).Contains(f.Id))
            throw new InvalidOperationException("Quản lý trực tiếp tạo thành vòng lặp trong sơ đồ");
        if (f.Email != null && await db.Employees.AnyAsync(e => e.Email == f.Email && e.Id != f.Id))
            throw new InvalidOperationException("Email này đã dùng cho nhân viên khác");

        var e = await db.Employees.FindAsync(f.Id);
        var changes = new List<string[]>();
        if (f.IsNew)
        {
            if (e != null) throw new InvalidOperationException("Mã nhân viên đã tồn tại");
            e = new Employee { Id = f.Id, CreatedAt = DateTimeOffset.UtcNow, Sort = await db.Employees.CountAsync() + 1 };
            db.Employees.Add(e);
        }
        else if (e == null) throw new InvalidOperationException("Không tìm thấy nhân viên");

        void Set<T>(string label, T old, T now, Action<T> apply)
        {
            if (!Equals(old, now)) { changes.Add([label, Show(old), Show(now)]); apply(now); }
        }
        Set("Họ tên", e.Name, f.Name.Trim(), v => e.Name = v);
        Set("Email", e.Email, f.Email, v => e.Email = v);
        Set("Điện thoại", e.Phone, f.Phone, v => e.Phone = v);
        Set("Ngày sinh", e.Dob, f.Dob, v => e.Dob = v);
        Set("Phòng ban", e.Dept, f.Dept, v => e.Dept = v);
        Set("Chức danh", e.JobTitle, f.JobTitle, v => e.JobTitle = v);
        Set("Quản lý trực tiếp", e.ManagerId, string.IsNullOrEmpty(f.ManagerId) ? null : f.ManagerId, v => e.ManagerId = v);
        Set("Ngày vào công ty", e.JoinDate, f.JoinDate, v => e.JoinDate = v);
        Set("Loại hợp đồng", e.ContractType, f.ContractType, v => e.ContractType = v);
        Set("Ngày ký", e.ContractSigned, f.ContractSigned, v => e.ContractSigned = v);
        Set("Ngày hết hạn", e.ContractEnd, f.ContractEnd, v => e.ContractEnd = v);
        Set("Admin", e.IsAdmin, f.IsAdmin, v => e.IsAdmin = v);
        Set("Quản lý chung", e.IsGm, f.IsGm, v => e.IsGm = v);
        Set("PM", e.IsPm, f.IsPm, v => e.IsPm = v);

        if (changes.Count > 0 || f.IsNew)
            db.EmployeeHistory.Add(new EmployeeHistory
            {
                Id = Guid.NewGuid(), EmployeeId = e.Id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(),
                Action = f.IsNew ? "create" : "edit", Changes = JsonSerializer.Serialize(changes),
            });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", e.Id, null));
    }

    private static string Show<T>(T v) => v switch
    {
        null => "",
        DateTime d => d.ToString("dd/MM/yyyy"),
        bool b => b ? "Có" : "Không",
        _ => v.ToString() ?? "",
    };

    public async Task ExitAsync(string id, DateTime lastDay, string kind, string? reason)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var x = await db.EmployeeExits.FindAsync(id);
        if (x == null) { x = new EmployeeExit { EmployeeId = id, CreatedAt = DateTimeOffset.UtcNow }; db.EmployeeExits.Add(x); }
        x.LastDay = lastDay.Date; x.Kind = kind; x.Reason = reason; x.CreatedBy = access.MeEmp();
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Action = "exit",
            Changes = JsonSerializer.Serialize(new[] { new[] { "Nghỉ việc", "", $"{lastDay:dd/MM/yyyy} · {ExitKinds.GetValueOrDefault(kind, kind)}" } }), Reason = reason,
        });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", id, null));
    }

    public async Task CancelExitAsync(string id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var x = await db.EmployeeExits.FindAsync(id);
        if (x != null) db.EmployeeExits.Remove(x);
        db.EmployeeHistory.Add(new EmployeeHistory { Id = Guid.NewGuid(), EmployeeId = id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(), Action = "return", Changes = "[]" });
        await db.SaveChangesAsync();
        await access.LoadAsync(force: true);
    }

    /// <summary>Employees for the org chart (tab Tổ chức): Admin or general manager (reference FULL).</summary>
    public async Task<IReadOnlyList<Employee>> OrgAsync()
    {
        await access.LoadAsync(force: true);
        access.Demand(access.Full());
        return access.Employees.Values.OrderBy(e => e.Sort).ThenBy(e => e.Id).ToList();
    }

    /// <summary>Org drop targets: "__none" (unplaced), "__pm" (PM level), "" (general manager), or a manager id.</summary>
    public const string ToNone = "__none", ToPm = "__pm", ToGm = "";

    /// <summary>Reference underOf: everyone below an employee in the tree.</summary>
    public static HashSet<string> UnderOf(IEnumerable<Employee> emps, string id)
    {
        var list = emps.ToList();
        var s = new HashSet<string>();
        var st = new Stack<string>([id]);
        while (st.Count > 0)
        {
            var c = st.Pop();
            foreach (var k in list)
                if (k.ManagerId == c && s.Add(k.Id)) st.Push(k.Id);
        }
        return s;
    }

    /// <summary>Reference cur(): current position of an employee as a drop target.</summary>
    public static string Position(Employee e) => e.ManagerId ?? (e.IsGm ? ToGm : e.IsPm ? ToPm : ToNone);

    /// <summary>Reference desc(): wording of a drop target.</summary>
    public static string Describe(string target, Func<string, Employee?> emp) =>
        target == ToNone ? "gỡ khỏi sơ đồ (không có quyền duyệt)" : target == ToPm ? "cấp PM" : target == ToGm ? "Quản lý chung"
        : "báo cáo cho " + (emp(target)?.Name ?? target);

    /// <summary>Why a drop is refused, or null when allowed (reference ok() and the drag hint).</summary>
    public static string? MoveProblem(IReadOnlyCollection<Employee> emps, string id, string target)
    {
        var e = emps.FirstOrDefault(x => x.Id == id);
        if (e == null) return "Không tìm thấy nhân viên";
        if (target == id) return "Không thể tự quản lý chính mình";
        if (UnderOf(emps, id).Contains(target)) return "Không thể đặt cấp dưới làm quản lý";
        if (Position(e) == target) return "Đang ở vị trí này rồi";
        if (target is not (ToNone or ToPm or ToGm) && emps.All(x => x.Id != target)) return "Không tìm thấy nhân viên";
        return null;
    }

    /// <summary>Org chart drop (Admin only): change manager / level, history written. Returns the toast text.</summary>
    public async Task<string> MoveAsync(string id, string target)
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
        else e.ManagerId = target;
        var changes = new List<string[]>();
        if (old.Mgr != e.ManagerId) changes.Add(["Quản lý trực tiếp", Show(old.Mgr), Show(e.ManagerId)]);
        if (old.Gm != e.IsGm) changes.Add(["Quản lý chung", Show(old.Gm), Show(e.IsGm)]);
        if (old.Pm != e.IsPm) changes.Add(["PM", Show(old.Pm), Show(e.IsPm)]);
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = e.Id, At = DateTimeOffset.UtcNow, ByEmp = access.MeEmp(),
            Action = "org", Changes = JsonSerializer.Serialize(changes),
        });
        await db.SaveChangesAsync();
        var text = $"{e.Name} → {Describe(target, access.Emp)}. Quyền duyệt đã cập nhật theo sơ đồ";
        await access.LoadAsync(force: true);
        notifier.Publish(new ChangeEvent("employees", e.Id, null));
        return text;
    }

    public async Task PauseAsync(string id, string kind, DateTime from, DateTime? to, string? reason)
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
