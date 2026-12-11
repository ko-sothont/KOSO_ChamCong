using System.Globalization;
using KDSO.ChamCong.Core.Api;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>
/// The Revit API (/api/v1) in DTO form. Reads go through the same visibility rules as the web (ProjectScope:
/// seeP / seeT); writes call TaskService / ProjectService, so permissions and rules exist in one place only.
/// The caller always acts as themself: allocations are the caller's own hours.
/// </summary>
public sealed class RevitApiService(AppDbContext db, AccessService access, ProjectService projects, TaskService tasks)
{
    public const string DateFormat = "yyyy-MM-dd";

    public static DateTime ParseDate(string? text) =>
        DateTime.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.Date
            : throw new InvalidOperationException($"Ngày \"{text}\" không đúng dạng {DateFormat}");

    private static string? Day(DateTime? d) => d?.ToString(DateFormat, CultureInfo.InvariantCulture);

    private async Task<string> MeAsyncCore()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        return access.MeEmp() ?? throw new UnauthorizedAccessException("Mã kết nối không gắn với nhân viên nào");
    }

    public async Task<MeDto> MeAsync()
    {
        var me = await MeAsyncCore();
        var e = access.Emp(me)!;
        return new MeDto { Id = e.Id, Name = e.Name, Email = e.Email, JobTitle = e.JobTitle, IsAdmin = access.IsAdmin() };
    }

    public async Task<IReadOnlyList<ProjectDto>> ProjectsAsync()
    {
        var me = await MeAsyncCore();
        var scope = await access.ProjectScopeAsync();
        var list = await db.Projects.AsNoTracking().Include(p => p.Managers).OrderBy(p => p.Id).ToListAsync();
        list = list.Where(p => scope.SeeProject(p.Id)).ToList();
        var ids = list.Select(p => p.Id).ToList();
        var taskRows = await db.Tasks.AsNoTracking().Include(t => t.Assignees).Where(t => t.ProjectId != null && ids.Contains(t.ProjectId)).ToListAsync();
        var hours = await db.TimeAllocations.AsNoTracking().Where(a => a.ProjectId != null && ids.Contains(a.ProjectId))
            .GroupBy(a => a.ProjectId!).Select(g => new { g.Key, H = g.Sum(a => a.Hours) }).ToDictionaryAsync(x => x.Key, x => x.H);
        return list.Select(p =>
        {
            var pt = taskRows.Where(t => t.ProjectId == p.Id).ToList();
            return new ProjectDto
            {
                Id = p.Id, Name = p.Name, Client = p.Client, Status = p.Status,
                Managers = p.Managers.Select(m => m.EmployeeId).OrderBy(x => x).ToList(),
                TaskCount = pt.Count,
                TaskDone = pt.Count(t => t.Stage == TaskStages.Done),
                MyTaskCount = pt.Count(t => t.Assignees.Any(a => a.EmployeeId == me)),
                EstHours = pt.Sum(t => t.EstHours ?? 0),
                AllocatedHours = hours.TryGetValue(p.Id, out var h) ? h : 0,
            };
        }).ToList();
    }

    /// <summary>Tasks of a project the caller can see; <paramref name="mine"/> keeps only tasks assigned to the caller.</summary>
    public async Task<IReadOnlyList<TaskDto>> TasksAsync(string projectId, bool mine)
    {
        var me = await MeAsyncCore();
        var scope = await access.ProjectScopeAsync();
        if (!await db.Projects.AnyAsync(p => p.Id == projectId)) throw new KeyNotFoundException("Không tìm thấy dự án " + projectId);
        access.Demand(scope.SeeProject(projectId), "Bạn không xem được dự án này");
        var list = await db.Tasks.AsNoTracking().Include(t => t.Assignees).Where(t => t.ProjectId == projectId).OrderBy(t => t.Id).ToListAsync();
        return list.Where(scope.SeeTask).Where(t => !mine || t.Assignees.Any(a => a.EmployeeId == me))
            .OrderBy(t => t.Stage).ThenBy(t => t.Due ?? DateTime.MaxValue).ThenBy(t => t.Id)
            .Select(ToDto).ToList();
    }

    public async Task<TaskDto> SetStageAsync(string taskId, int stage)
    {
        await tasks.SetStageAsync(taskId, stage);
        return await TaskAsync(taskId);
    }

    public async Task<TaskDto> SetChecklistAsync(string taskId, int index, bool done)
    {
        await tasks.SetChecklistItemAsync(taskId, index, done);
        return await TaskAsync(taskId);
    }

    private async Task<TaskDto> TaskAsync(string taskId)
    {
        await MeAsyncCore();
        var t = await db.Tasks.AsNoTracking().Include(x => x.Assignees).FirstOrDefaultAsync(x => x.Id == taskId)
                ?? throw new KeyNotFoundException("Không tìm thấy công việc " + taskId);
        return ToDto(t);
    }

    private TaskDto ToDto(TaskItem t) => new()
    {
        Id = t.Id, ProjectId = t.ProjectId, Title = t.Title, Stage = t.Stage,
        StageName = t.Stage is >= 0 and < 4 ? TaskStages.Names[t.Stage] : "",
        Due = Day(t.Due), Overdue = t.Due != null && t.Stage != TaskStages.Done && t.Due.Value.Date < access.Clock.Today,
        EstHours = t.EstHours ?? 0, Category = t.Category, Priority = t.Priority ?? 0, Tags = t.Tags.ToList(),
        Description = t.Description,
        Assignees = t.Assignees.Select(a => a.EmployeeId).OrderBy(x => x).ToList(),
        Checklist = TaskService.ReadChecklist(t.Checklist).Select(c => new ChecklistItemDto { Text = c.X, Done = c.D }).ToList(),
        DoneAt = Day(t.DoneAt),
    };

    public async Task<DayAllocationDto> AllocationsAsync(string date)
    {
        var day = ParseDate(date);
        var me = await MeAsyncCore();
        var rows = await projects.GetAllocationsAsync(me, day);
        var worked = await projects.WorkedHoursAsync(me, day);
        return new DayAllocationDto
        {
            Date = Day(day)!,
            WorkedHours = worked,
            AllocatedHours = rows.Sum(r => r.Hours),
            Locked = !access.IsAdmin() && await access.MonthLockedAsync(me, day),
            Rows = rows.Select(r => new AllocationRowDto { ProjectId = r.ProjectId, Category = r.Category, Hours = r.Hours }).ToList(),
        };
    }

    public async Task<DayAllocationDto> SaveAllocationsAsync(string date, SaveAllocationsRequest body)
    {
        var day = ParseDate(date);
        var me = await MeAsyncCore();
        var rows = (body?.Rows ?? []).Select(r => new AllocInput { ProjectId = r.ProjectId, Category = r.Category, Hours = r.Hours }).ToList();
        // Same as the web: any existing project may receive hours (allocating makes it visible to the employee).
        await projects.SaveAllocationsAsync(me, day, rows);
        return await AllocationsAsync(date);
    }
}
