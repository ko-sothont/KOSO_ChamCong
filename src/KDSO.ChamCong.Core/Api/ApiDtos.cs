using System.Collections.Generic;

namespace KDSO.ChamCong.Core.Api;

// Shared contract of the Revit API (/api/v1). netstandard2.0, no dependencies:
// Revit 2024 (.NET Framework 4.8) and Revit 2025+ (.NET 8) add-ins reference this file's assembly.
// JSON uses camelCase property names. Dates are strings "yyyy-MM-dd" (Asia/Bangkok calendar day).

/// <summary>Relative paths of the API. Append to the server base address, e.g. "http://chamcong/".</summary>
public static class ApiRoutes
{
    public const string Prefix = "api/v1/";
    public const string Me = Prefix + "me";
    public const string Projects = Prefix + "projects";
    public static string ProjectTasks(string projectId, bool mine = true) =>
        Prefix + "projects/" + System.Uri.EscapeDataString(projectId) + "/tasks?mine=" + (mine ? "true" : "false");
    public static string TaskStage(string taskId) => Prefix + "tasks/" + System.Uri.EscapeDataString(taskId) + "/stage";
    public static string TaskChecklist(string taskId, int index) =>
        Prefix + "tasks/" + System.Uri.EscapeDataString(taskId) + "/checklist/" + index;
    /// <summary>date: "yyyy-MM-dd".</summary>
    public static string Allocations(string date) => Prefix + "allocations/" + date;

    /// <summary>Header value: "Bearer " + connection code.</summary>
    public const string Scheme = "Bearer";
}

/// <summary>Task stages, same order as the Kanban columns.</summary>
public static class TaskStages
{
    public const int Todo = 0, Doing = 1, Review = 2, Done = 3;
    public static readonly string[] Names = { "Cần làm", "Đang làm", "Chờ kiểm tra", "Hoàn thành" };
}

public sealed class ApiError
{
    public string Error { get; set; } = "";
}

public sealed class MeDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? JobTitle { get; set; }
    public bool IsAdmin { get; set; }
}

/// <summary>A project the user can see, with progress read from tasks and allocated hours.</summary>
public sealed class ProjectDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Client { get; set; }
    /// <summary>"active" | "hold" | "done"</summary>
    public string Status { get; set; } = "active";
    public List<string> Managers { get; set; } = new List<string>();
    public int TaskCount { get; set; }
    public int TaskDone { get; set; }
    /// <summary>Tasks of the project assigned to the caller.</summary>
    public int MyTaskCount { get; set; }
    /// <summary>Sum of estimated hours of the project's tasks.</summary>
    public decimal EstHours { get; set; }
    /// <summary>All hours ever allocated to the project (time_allocations).</summary>
    public decimal AllocatedHours { get; set; }
}

public sealed class ChecklistItemDto
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed class TaskDto
{
    public string Id { get; set; } = "";
    public string? ProjectId { get; set; }
    public string Title { get; set; } = "";
    /// <summary>0..3, see <see cref="TaskStages"/>.</summary>
    public int Stage { get; set; }
    public string StageName { get; set; } = "";
    /// <summary>"yyyy-MM-dd" or null.</summary>
    public string? Due { get; set; }
    public bool Overdue { get; set; }
    public decimal EstHours { get; set; }
    public string? Category { get; set; }
    /// <summary>0 thường, 1 cao, 2 gấp.</summary>
    public int Priority { get; set; }
    public List<string> Tags { get; set; } = new List<string>();
    public string? Description { get; set; }
    public List<string> Assignees { get; set; } = new List<string>();
    public List<ChecklistItemDto> Checklist { get; set; } = new List<ChecklistItemDto>();
    /// <summary>"yyyy-MM-dd" when the task reached Hoàn thành.</summary>
    public string? DoneAt { get; set; }
}

public sealed class SetStageRequest
{
    public int Stage { get; set; }
}

public sealed class SetChecklistRequest
{
    public bool Done { get; set; }
}

public sealed class AllocationRowDto
{
    /// <summary>null or "" = việc nội bộ, không thuộc dự án.</summary>
    public string? ProjectId { get; set; }
    public string? Category { get; set; }
    public decimal Hours { get; set; }
}

/// <summary>The caller's hours of one day and how they are split over projects.</summary>
public sealed class DayAllocationDto
{
    public string Date { get; set; } = "";
    /// <summary>Hours to allocate (rule "tổng phân bổ = giờ làm"). 0 when the day has no attendance.</summary>
    public decimal WorkedHours { get; set; }
    public decimal AllocatedHours { get; set; }
    /// <summary>The month is locked for the caller: saving will be refused.</summary>
    public bool Locked { get; set; }
    public List<AllocationRowDto> Rows { get; set; } = new List<AllocationRowDto>();
}

public sealed class SaveAllocationsRequest
{
    public List<AllocationRowDto> Rows { get; set; } = new List<AllocationRowDto>();
}
