using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>Server-side enforcement of project visibility and the allocation rule (SQL Server LocalDB).</summary>
public sealed class ProjectServiceTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_proj_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    private static readonly DateTime Day = new(2026, 12, 8);

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    private sealed class User(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private (ProjectService Proj, TaskService Tasks, AccessService Access) As(string empId)
    {
        var clock = new VnClock(new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero)));
        var access = new AccessService(Db(), new User(empId.ToLowerInvariant() + "@demo.local"), clock);
        var notifier = new ChangeNotifier();
        var att = new AttendanceService(Db(), access, notifier);
        return (new ProjectService(Db(), access, att, notifier), new TaskService(Db(), access, notifier), access);
    }

    public async Task InitializeAsync()
    {
        await using var db = Db();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        var i = 0;
        foreach (var (id, mgr, admin, pm) in new[] { ("NV001", (int?)null, true, false), ("NV002", null, false, true), ("NV003", 2, false, false), ("NV004", 2, false, false) })
            db.Employees.Add(new Employee { Id = E(id), Code = id, Name = "Người " + id, Email = id.ToLowerInvariant() + "@demo.local", ManagerId = mgr, IsAdmin = admin, IsPm = pm, Sort = ++i });
        await db.SaveWithIdsAsync("users");
        db.Projects.Add(new Project { Id = E("DA001"), Code = "DA001", Name = "Một", ManagerId = E("NV002"), Members = [new Member { ProjectId = E("DA001"), UserId = E("NV002"), RoleId = AppRoles.ProjectManager }] });
        db.Projects.Add(new Project { Id = E("DA002"), Code = "DA002", Name = "Hai" });
        await db.SaveWithIdsAsync("projects");
        db.Tasks.Add(new TaskItem { Id = "T1", Title = "Việc NV003", ProjectId = E("DA002"), Assignees = [new TaskAssignee { TaskId = "T1", EmployeeId = E("NV003") }] });
        db.Tasks.Add(new TaskItem { Id = "T2", Title = "Việc NV004", ProjectId = E("DA001"), Assignees = [new TaskAssignee { TaskId = "T2", EmployeeId = E("NV004") }] });
        db.Attendance.Add(new Attendance { EmployeeId = E("NV003"), WorkDate = Day, CheckIn = new TimeSpan(8, 0, 0), CheckOut = new TimeSpan(17, 30, 0) });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Staff_sees_only_projects_and_tasks_they_take_part_in()
    {
        var (proj, tasks, _) = As("NV003");
        var page = await proj.ListAsync("2026-12");
        Assert.Equal([E("DA002")], page.Rows.Select(r => r.Id));
        var board = await tasks.BoardAsync();
        Assert.Equal(["T1"], board.Tasks.Select(t => t.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tasks.SetStageAsync("T2", 1));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => proj.CreateAsync("DA009", "X", null, 0));
    }

    [Fact]
    public async Task Pm_sees_managed_project_and_subordinates_tasks()
    {
        var (proj, tasks, _) = As("NV002");
        Assert.Equal([E("DA001")], (await proj.ListAsync("2026-12")).Rows.Select(r => r.Id));
        Assert.Equal(["T1", "T2"], (await tasks.BoardAsync()).Tasks.Select(t => t.Id).Order());
        Assert.Equal("Việc NV003 → Đang làm", await tasks.SetStageAsync("T1", 1));
    }

    [Fact]
    public async Task Admin_sees_everything()
    {
        var (proj, tasks, _) = As("NV001");
        Assert.Equal([E("DA001"), E("DA002")], (await proj.ListAsync("2026-12")).Rows.Where(r => r.Real).Select(r => r.Id));
        Assert.Equal(2, (await tasks.BoardAsync()).Tasks.Count);
    }

    [Fact]
    public async Task Admin_deletes_project_and_keeps_tasks_and_hours()
    {
        var (proj, _, _) = As("NV001");
        Assert.Equal("Đã xoá dự án DA002", await proj.DeleteAsync(E("DA002")));
        await using var db = Db();
        Assert.False(await db.Projects.AnyAsync(p => p.Code == "DA002"));
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("select count(*) as [Value] from project_profiles where project_id = {0}", E("DA002")).SingleAsync());
        Assert.Null((await db.Tasks.FindAsync("T1"))!.ProjectId);
        Assert.True(await db.Attendance.AnyAsync(a => a.EmployeeId == E("NV003")));
    }

    [Fact]
    public async Task Project_without_pm_has_no_manager()
    {
        var (proj, _, _) = As("NV001");
        await proj.SetManagerAsync(E("DA002"), E("NV003"), true);
        await proj.SetManagerAsync(E("DA002"), E("NV004"), true);
        await using (var db = Db()) Assert.Equal(E("NV003"), (await db.Projects.FindAsync(E("DA002")))!.ManagerId); // first PM
        await proj.SetManagerAsync(E("DA002"), E("NV003"), false);
        await using (var db = Db()) Assert.Equal(E("NV004"), (await db.Projects.FindAsync(E("DA002")))!.ManagerId);
        await proj.SetManagerAsync(E("DA002"), E("NV004"), false);
        await using (var db = Db())
        {
            Assert.Null((await db.Projects.FindAsync(E("DA002")))!.ManagerId);
            Assert.False(await db.Members.AnyAsync(m => m.ProjectId == E("DA002")));
        }
        // Still listed and selectable for time allocation.
        Assert.Contains((await proj.ListAsync("2026-12")).Rows, r => r.Code == "DA002");
        Assert.Contains(await proj.OptionsAsync(), p => p.Code == "DA002");
    }

    [Fact]
    public async Task Allocation_total_must_equal_worked_hours()
    {
        var (proj, _, _) = As("NV003");
        var bad = await Assert.ThrowsAsync<InvalidOperationException>(() => proj.SaveAllocationsAsync(E("NV003"), Day,
            [new AllocInput { ProjectId = E("DA002"), Hours = 5 }, new AllocInput { ProjectId = null, Hours = 2 }]));
        Assert.StartsWith("Tổng phân bổ phải bằng giờ làm", bad.Message);

        await proj.SaveAllocationsAsync(E("NV003"), Day,
            [new AllocInput { ProjectId = E("DA002"), Category = "Dựng mô hình", Hours = 5 }, new AllocInput { ProjectId = null, Hours = 3 }, new AllocInput { Hours = 0 }]);
        var rows = await proj.GetAllocationsAsync(E("NV003"), Day);
        Assert.Equal(2, rows.Count);
        Assert.Equal(8, rows.Sum(r => r.Hours));

        // The timesheet (phiếu công) names the project by its code, never by its numeric id.
        var (_, _, acc) = As("NV003");
        var att = new AttendanceService(Db(), acc, new ChangeNotifier());
        var sheet = await new MonthCloseService(Db(), acc, att, new ChangeNotifier()).SheetAsync(E("NV003"), "2026-12");
        Assert.Contains(("DA002 · Hai", 5m), sheet.Days.Single(d => d.Day == Day).Alloc);

        // Another staff member cannot allocate someone else's hours
        var (other, _, _) = As("NV004");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => other.SaveAllocationsAsync(E("NV003"), Day, []));
    }

    [Fact]
    public async Task Allocation_makes_project_visible_to_the_employee()
    {
        var (proj, _, _) = As("NV003");
        await proj.SaveAllocationsAsync(E("NV003"), Day, [new AllocInput { ProjectId = E("DA001"), Hours = 8 }]);
        var (proj2, _, access) = As("NV003");
        await access.LoadAsync();
        Assert.True(await access.SeeProjectAsync(E("DA001")));
        Assert.Contains(E("DA001"), (await proj2.ListAsync("2026-12")).Rows.Select(r => r.Id));
    }
}
