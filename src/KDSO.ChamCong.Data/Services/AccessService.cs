using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>Source of the signed-in principal (filled by the web layer).</summary>
public interface IUserContext
{
    Task<ClaimsPrincipal> GetUserAsync();
}

/// <summary>No signed-in user: background jobs (month auto close) running as the system.</summary>
public sealed class SystemUserContext : IUserContext
{
    public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity()));
}

/// <summary>"Today" and "now" in Asia/Bangkok.</summary>
public sealed class VnClock(TimeProvider time)
{
    public static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "Asia/Bangkok", "SE Asia Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        return TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "ICT", "ICT");
    }

    public DateTimeOffset Now => TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone);
    public DateTime Today => Now.Date;
    public TimeSpan TimeOfDay => new(Now.Hour, Now.Minute, 0);
}

/// <summary>
/// Permission rules, mirroring schema.sql (me_emp, is_owner, is_admin, manages, can_view_emp, month_locked)
/// with the reference semantics for seniors and locks (spec §9a).
/// </summary>
public sealed class AccessService(AppDbContext db, IUserContext user, VnClock clock)
{
    private bool _loaded;
    private int? _me;
    private bool _owner;
    private bool _meLeft;
    private string? _email;
    private Dictionary<int, Employee> _emps = new();

    public VnClock Clock => clock;

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task LoadAsync(bool force = false)
    {
        if (_loaded && !force) return;
        await _gate.WaitAsync();
        try { await LoadCoreAsync(); } finally { _gate.Release(); }
    }

    private async Task LoadCoreAsync()
    {
        var p = await user.GetUserAsync();
        _email = p.FindFirstValue(ClaimTypes.Email) ?? p.Identity?.Name;
        Guid? uid = Guid.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : null;
        _emps = await db.Employees.AsNoTracking().Include(e => e.Pauses).ToDictionaryAsync(e => e.Id);
        int? linked = uid == null ? null : await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.UserId).FirstOrDefaultAsync();
        _owner = _email != null && await db.Owners.AnyAsync(o => o.Email == _email.ToLower());
        var today = clock.Today;
        // DECISIONS 46: a left employee still signs in, read-only (own history only, no rights, no writes).
        var mine = p.Identity?.IsAuthenticated == true
            ? _emps.Values.Where(e =>
                    linked != null && e.Id == linked || _email != null && string.Equals(e.Email, _email, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.Status == UserStatus.Locked || e.IsLeftOn(today)).FirstOrDefault()
            : null;
        _me = mine?.Id;
        _meLeft = mine != null && (mine.Status == UserStatus.Locked || mine.IsLeftOn(today));
        _loaded = true;
    }

    private void Need() { if (!_loaded) throw new InvalidOperationException("Call LoadAsync first."); }

    public IReadOnlyDictionary<int, Employee> Employees { get { Need(); return _emps; } }
    public Employee? Emp(int? id) => id != null && Employees.TryGetValue(id.Value, out var e) ? e : null;

    /// <summary>Display code (NV001) of an employee id; used in history text instead of numeric ids.</summary>
    public string CodeOf(int? id) => Emp(id)?.Code ?? "";

    public int? MeEmp() { Need(); return _me; }
    public string? Email { get { Need(); return _email; } }
    public bool IsOwner() { Need(); return _owner; }
    /// <summary>The signed-in employee has left (or is Locked): may read own history, nothing else.</summary>
    public bool MeLeft() { Need(); return _meLeft && !_owner; }
    public bool IsAdmin() => IsOwner() || !MeLeft() && Emp(MeEmp())?.IsAdmin == true;
    /// <summary>Signed in as a working employee (or owner): may write.</summary>
    public bool IsMember() => IsOwner() || MeEmp() != null && !MeLeft();

    public const string LeftReadOnly = "Tài khoản đã nghỉ việc chỉ xem được lịch sử, không thao tác được";

    /// <summary>Refuses writes for a left employee's read-only account.</summary>
    public void DemandActive() => Demand(!MeLeft(), LeftReadOnly);

    /// <summary>The signed-in working employee, for self-service writes.</summary>
    public int ActingEmp()
    {
        DemandActive();
        return MeEmp() ?? throw new UnauthorizedAccessException("Bạn chưa được liên kết với nhân viên nào");
    }

    /// <summary>
    /// Left on <paramref name="day"/> (default today). users.status = 3 (locked, possibly by the old module) counts as left
    /// from today on, so screens agree with the sign-in check; past days keep their history.
    /// </summary>
    public bool IsLeft(int id, DateTime? day = null)
    {
        var e = Emp(id);
        var d = (day ?? clock.Today).Date;
        return e == null || e.IsLeftOn(d) || (e.Status == UserStatus.Locked && d >= clock.Today);
    }

    public EmployeePause? PauseOn(int id, DateTime day) =>
        Emp(id)?.Pauses.FirstOrDefault(p => day >= p.FromDate && ((p.EndedOn ?? p.ToDate) is not { } end || day < end));

    /// <summary>Reference isGM: general manager flag and no manager.</summary>
    public bool IsGm(int id) { var e = Emp(id); return e != null && e.ManagerId == null && e.IsGm; }
    public bool IsPm(int id) { var e = Emp(id); return e != null && e.ManagerId == null && e.IsPm; }

    /// <summary>Reference seniors(): general managers who have not left.</summary>
    public IReadOnlyList<int> Seniors() =>
        Employees.Values.Where(e => e.ManagerId == null && e.IsGm && !IsLeft(e.Id)).OrderBy(e => e.Sort).Select(e => e.Id).ToList();

    public bool IsSenior() => !MeLeft() && MeEmp() is { } me && Seniors().Contains(me);

    /// <summary>Reference FULL(): admin or senior sees everything.</summary>
    public bool Full() => IsAdmin() || IsSenior();

    /// <summary>Managers above an employee, nearest first (reference chainUp).</summary>
    public IReadOnlyList<int> ChainUp(int id)
    {
        var list = new List<int>();
        var m = Emp(id)?.ManagerId;
        var guard = 0;
        while (m != null && Emp(m) != null && guard++ < 30 && m != id)
        {
            list.Add(m.Value);
            m = Emp(m)!.ManagerId;
        }
        return list;
    }

    public bool Manages(int target) => !MeLeft() && MeEmp() is { } me && (ChainUp(target).Contains(me) || IsSenior());
    public bool ManagesAnyone() => !MeLeft() && MeEmp() is { } me && Employees.Values.Any(e => ChainUp(e.Id).Contains(me));

    /// <summary>Reference vis(). A left employee sees only themself.</summary>
    public bool CanViewEmp(int target) => Full() || MeEmp() is { } me && (target == me || !MeLeft() && ChainUp(target).Contains(me));

    public IReadOnlyList<Employee> VisibleEmployees() =>
        Employees.Values.Where(e => CanViewEmp(e.Id)).OrderBy(e => e.Sort).ThenBy(e => e.Id).ToList();

    public void Demand(bool ok, string message = "Bạn không có quyền thực hiện thao tác này")
    {
        if (!ok) throw new UnauthorizedAccessException(message);
    }

    /// <summary>Reference canLead(): Admin or senior (edits project managers).</summary>
    public bool CanLead() => Full();

    /// <summary>
    /// Project / task visibility for the signed-in user (reference myProj, seeP, seeT, mates), read from
    /// projects, tasks, time allocations and OT requests.
    /// </summary>
    public async Task<ProjectScope> ProjectScopeAsync()
    {
        Need();
        await _gate.WaitAsync();
        try
        {
            var me = MeEmp();
            var projects = (await db.Members.AsNoTracking().Where(m => m.RoleId == AppRoles.ProjectManager).ToListAsync())
                .GroupBy(x => x.ProjectId).Select(g => (g.Key, (IEnumerable<int>)g.Select(x => x.UserId).ToList())).ToList();
            var tasks = (await db.Tasks.AsNoTracking().Select(t => new { t.ProjectId, Who = t.Assignees.Select(a => a.EmployeeId).ToList() }).ToListAsync())
                .Select(t => (t.ProjectId, (IEnumerable<int>)t.Who)).ToList();
            var allocs = (await db.TimeAllocations.AsNoTracking().Where(a => a.ProjectId != null)
                    .Select(a => new { a.EmployeeId, a.ProjectId }).Distinct().ToListAsync())
                .Select(a => (a.EmployeeId, a.ProjectId)).ToList();
            var refs = allocs.ToList();
            if (me != null)
                refs.AddRange((await db.OtRequests.AsNoTracking().Where(o => o.EmployeeId == me && o.ProjectId != null)
                    .Select(o => o.ProjectId).Distinct().ToListAsync()).Select(p => (me.Value, p)));
            var mine = ProjectScope.MyProjectsOf(me, projects, tasks, refs);
            return new ProjectScope(Full(), me, mine, CanViewEmp, ProjectScope.MatesOf(mine, projects, tasks, allocs));
        }
        finally { _gate.Release(); }
    }

    /// <summary>Reference myProj(): projects the signed-in user takes part in.</summary>
    public async Task<IReadOnlySet<int>> MyProjectsAsync() => (HashSet<int>)(await ProjectScopeAsync()).MyProjects;

    /// <summary>Reference seeP.</summary>
    public async Task<bool> SeeProjectAsync(int? projectId) => (await ProjectScopeAsync()).SeeProject(projectId);

    /// <summary>Reference seeT.</summary>
    public async Task<bool> SeeTaskAsync(TaskItem t) => (await ProjectScopeAsync()).SeeTask(t);

    /// <summary>
    /// Reference locked(): the employee's month is locked once submitted ('sent') or after sub_day of the next
    /// month ('auto'), and (schema month_locked) once the month is closed; unless the Admin reopened it for this
    /// employee and the reopen is still running (today &lt;= until_date, not closed early with "Đóng ngay").
    /// </summary>
    public async Task<bool> MonthLockedAsync(int empId, DateTime day)
    {
        await _gate.WaitAsync();
        try
        {
            var ym = day.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            var st = await SubStateCoreAsync(empId, ym);
            if (st.St == "reopen") return false;
            return st.Locked || await db.MonthCloses.AsNoTracking().AnyAsync(c => c.Ym == ym);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Reference subInfo for one employee and month.</summary>
    public async Task<SubState> SubStateAsync(int empId, string ym)
    {
        await _gate.WaitAsync();
        try { return await SubStateCoreAsync(empId, ym); } finally { _gate.Release(); }
    }

    /// <summary>The running reopen of an employee's month (not expired, not closed early), or null.</summary>
    public async Task<MonthReopen?> ActiveReopenAsync(int empId, string ym)
    {
        await _gate.WaitAsync();
        try { return await ActiveReopenCoreAsync(empId, ym); } finally { _gate.Release(); }
    }

    private async Task<MonthReopen?> ActiveReopenCoreAsync(int empId, string ym)
    {
        var today = clock.Today;
        var ro = await db.MonthReopens.AsNoTracking().FirstOrDefaultAsync(r => r.EmployeeId == empId && r.Ym == ym);
        return ro != null && ro.ClosedEarlyAt == null && today <= ro.UntilDate ? ro : null;
    }

    private async Task<SubState> SubStateCoreAsync(int empId, string ym)
    {
        var ro = await ActiveReopenCoreAsync(empId, ym);
        var sub = await db.MonthSubmissions.AsNoTracking().FirstOrDefaultAsync(s => s.EmployeeId == empId && s.Ym == ym);
        var settings = await db.CompanySettings.AsNoTracking().FirstAsync();
        // An automatic submission (written at close) counts as "Hệ thống tự gửi", not as sent by the employee.
        return MonthCloseRules.SubInfo(ym, clock.Today, settings.SubDay, settings.SubFrom, sub is { Auto: false }, ro?.UntilDate);
    }
}
