using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>Everything the Công việc tab needs (reference renderBoard).</summary>
public sealed class BoardData
{
    /// <summary>Tasks the user may see (seeT), with assignees.</summary>
    public IReadOnlyList<TaskItem> Tasks { get; init; } = [];
    /// <summary>Visible projects (filter "Dự án").</summary>
    public IReadOnlyList<Project> Projects { get; init; } = [];
    /// <summary>All projects (task dialog select, card project names).</summary>
    public IReadOnlyList<Project> AllProjects { get; init; } = [];
    /// <summary>People of the filter "Mọi người" (FULL, vis or mates).</summary>
    public IReadOnlyList<Employee> People { get; init; } = [];
    /// <summary>People that can be assigned (dialog "Người thực hiện").</summary>
    public IReadOnlyList<Employee> Assignable { get; init; } = [];
    /// <summary>Reference tlogged: task → (employee, hours). Empty: time_allocations has no task column.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<(string EmpId, decimal Hours)>> Logged { get; init; } =
        new Dictionary<string, IReadOnlyList<(string, decimal)>>();
    public IReadOnlyList<string> Categories { get; init; } = [];
    public bool Full { get; init; }
}

public sealed class TaskForm
{
    public string? Id { get; set; }
    public string Title { get; set; } = "";
    public string? ProjectId { get; set; }
    public int Stage { get; set; }
    public DateTime? Due { get; set; }
    public decimal? Est { get; set; }
    public string? Category { get; set; }
    public int Priority { get; set; }
    public string Tags { get; set; } = "";
    public string? Description { get; set; }
    public List<ChecklistItem> Checklist { get; set; } = [];
    public List<string> Who { get; set; } = [];
}

/// <summary>Tasks (tab Công việc): Kanban, list, task dialog, checklist.</summary>
public sealed class TaskService(AppDbContext db, AccessService access, ChangeNotifier notifier)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static List<ChecklistItem> ReadChecklist(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<ChecklistItem>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    public static string WriteChecklist(IEnumerable<ChecklistItem> items) =>
        JsonSerializer.Serialize(items.Where(c => !string.IsNullOrWhiteSpace(c.X)).Select(c => new ChecklistItem { X = c.X.Trim(), D = c.D }), Json);

    public async Task<BoardData> BoardAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var scope = await access.ProjectScopeAsync();
        var all = await db.Tasks.AsNoTracking().Include(t => t.Assignees).OrderBy(t => t.Id).ToListAsync();
        var projects = await db.Projects.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
        var emps = access.Employees.Values.OrderBy(e => e.Sort).ThenBy(e => e.Id).ToList();
        var settings = await db.CompanySettings.AsNoTracking().FirstAsync();
        return new BoardData
        {
            Tasks = all.Where(scope.SeeTask).ToList(),
            Projects = projects.Where(p => scope.SeeProject(p.Id)).ToList(),
            AllProjects = projects,
            People = emps.Where(e => scope.Full || access.CanViewEmp(e.Id) || scope.Mates.Contains(e.Id)).ToList(),
            Assignable = emps.Where(e => !access.IsLeft(e.Id)).ToList(),
            Categories = settings.Categories,
            Full = scope.Full,
        };
    }

    private async Task<TaskItem> LoadEditableAsync(string id)
    {
        var t = await db.Tasks.Include(x => x.Assignees).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InvalidOperationException("Không tìm thấy công việc");
        access.Demand((await access.ProjectScopeAsync()).SeeTask(t), "Bạn không sửa được việc này");
        return t;
    }

    private async Task<string> NextIdAsync()
    {
        var ids = await db.Tasks.Select(t => t.Id).Where(i => i.StartsWith("T")).ToListAsync();
        var max = ids.Select(i => int.TryParse(i.AsSpan(1), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return "T" + (max + 1);
    }

    private async Task CheckRefsAsync(string? projectId, IEnumerable<string> who)
    {
        if (!string.IsNullOrEmpty(projectId) && !await db.Projects.AnyAsync(p => p.Id == projectId))
            throw new InvalidOperationException("Không tìm thấy dự án");
        if (who.Any(w => access.Emp(w) == null)) throw new InvalidOperationException("Không tìm thấy nhân viên");
    }

    /// <summary>Creates or updates a task from the dialog. Returns the toast text.</summary>
    public async Task<string> SaveAsync(TaskForm f)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsMember());
        var title = (f.Title ?? "").Trim();
        if (title == "") throw new InvalidOperationException("Cần ghi tên công việc");
        if (f.Stage is < 0 or > 3) throw new InvalidOperationException("Trạng thái không hợp lệ");
        var who = f.Who.Distinct().ToList();
        var pid = string.IsNullOrEmpty(f.ProjectId) ? null : f.ProjectId;
        await CheckRefsAsync(pid, who);
        var today = access.Clock.Today;
        TaskItem t;
        string msg;
        if (f.Id != null)
        {
            t = await LoadEditableAsync(f.Id);
            msg = "Đã lưu việc";
        }
        else
        {
            t = new TaskItem { Id = await NextIdAsync(), CreatedOn = today, Stage = 0 };
            db.Tasks.Add(t);
            msg = "Đã tạo việc " + title;
        }
        t.Title = title;
        t.ProjectId = pid;
        t.Due = f.Due?.Date;
        t.EstHours = Math.Max(0, f.Est ?? 0);
        t.Category = string.IsNullOrWhiteSpace(f.Category) ? null : f.Category;
        t.Priority = Math.Clamp(f.Priority, 0, 2);
        t.Tags = f.Tags.Split(',').Select(s => s.Trim()).Where(s => s != "").Distinct().ToList();
        t.Description = string.IsNullOrWhiteSpace(f.Description) ? null : f.Description.Trim();
        t.Checklist = WriteChecklist(f.Checklist);
        if (f.Id == null || t.Stage != f.Stage) TaskRules.SetStage(t, f.Stage, today);
        t.Assignees.RemoveAll(a => !who.Contains(a.EmployeeId));
        foreach (var w in who.Where(w => t.Assignees.All(a => a.EmployeeId != w)))
            t.Assignees.Add(new TaskAssignee { TaskId = t.Id, EmployeeId = w });
        await db.SaveChangesAsync();
        Publish();
        return msg;
    }

    /// <summary>Reference qadd: quick add into a column, with the board's project / person filter.</summary>
    public async Task QuickAddAsync(string title, int stage, string? projectId, string? who)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        access.Demand(access.IsMember());
        title = (title ?? "").Trim();
        if (title == "") throw new InvalidOperationException("Cần ghi tên công việc");
        if (stage is < 0 or > 3) throw new InvalidOperationException("Trạng thái không hợp lệ");
        var settings = await db.CompanySettings.AsNoTracking().FirstAsync();
        var pid = string.IsNullOrEmpty(projectId)
            ? await db.Projects.Where(p => p.Status != "done").OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).Select(p => p.Id).FirstOrDefaultAsync()
            : projectId;
        var people = string.IsNullOrEmpty(who) || who == "-" ? [] : new List<string> { who };
        await CheckRefsAsync(pid, people);
        var t = new TaskItem
        {
            Id = await NextIdAsync(), Title = title, ProjectId = pid, Priority = 0, EstHours = 0,
            Category = settings.Categories.FirstOrDefault(), CreatedOn = access.Clock.Today,
        };
        TaskRules.SetStage(t, stage, access.Clock.Today);
        foreach (var w in people) t.Assignees.Add(new TaskAssignee { TaskId = t.Id, EmployeeId = w });
        db.Tasks.Add(t);
        await db.SaveChangesAsync();
        Publish();
    }

    /// <summary>Reference setStage (drag and drop, list select, keyboard). Returns the toast text.</summary>
    public async Task<string?> SetStageAsync(string id, int stage)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        if (stage is < 0 or > 3) throw new InvalidOperationException("Trạng thái không hợp lệ");
        var t = await LoadEditableAsync(id);
        if (t.Stage == stage) return null;
        TaskRules.SetStage(t, stage, access.Clock.Today);
        await db.SaveChangesAsync();
        Publish();
        return $"{t.Title} → {TaskRules.Stages[stage]}";
    }

    /// <summary>Ticks or unticks one checklist line (index from 0). Same permission as editing the task (seeT).</summary>
    public async Task SetChecklistItemAsync(string id, int index, bool done)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var t = await LoadEditableAsync(id);
        var items = ReadChecklist(t.Checklist);
        if (index < 0 || index >= items.Count) throw new InvalidOperationException($"Việc {t.Id} không có dòng checklist số {index + 1}");
        if (items[index].D == done) return;
        items[index].D = done;
        t.Checklist = WriteChecklist(items);
        await db.SaveChangesAsync();
        Publish();
    }

    public async Task DeleteAsync(string id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var t = await LoadEditableAsync(id);
        db.Tasks.Remove(t);
        await db.SaveChangesAsync();
        Publish();
    }

    private void Publish() => notifier.Publish(new ChangeEvent("tasks", null, null));
}
