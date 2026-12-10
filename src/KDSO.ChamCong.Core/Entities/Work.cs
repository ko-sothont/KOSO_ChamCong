using System;
using System.Collections.Generic;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>Table projects. pm_ids is the join table project_managers.</summary>
public class Project
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Client { get; set; }
    public decimal? Budget { get; set; }
    /// <summary>'active' | 'hold' | 'done'</summary>
    public string Status { get; set; } = "active";
    public DateTimeOffset CreatedAt { get; set; }
    public List<ProjectManager> Managers { get; set; } = new();
}

/// <summary>Join table project_managers (replaces projects.pm_ids).</summary>
public class ProjectManager
{
    public string ProjectId { get; set; } = "";
    public string EmployeeId { get; set; } = "";
}

/// <summary>Table tasks. assignees is the join table task_assignees.</summary>
public class TaskItem
{
    public string Id { get; set; } = "";
    public string? ProjectId { get; set; }
    public string Title { get; set; } = "";
    public int Stage { get; set; }
    public DateTime? Due { get; set; }
    public decimal? EstHours { get; set; }
    public string? Category { get; set; }
    public int? Priority { get; set; }
    public List<string> Tags { get; set; } = new();
    public string? Description { get; set; }
    public string Checklist { get; set; } = "[]";
    public string StageLog { get; set; } = "[]";
    public DateTime? CreatedOn { get; set; }
    /// <summary>Added (see DECISIONS.md): reference task doneAt.</summary>
    public DateTime? DoneAt { get; set; }
    public List<TaskAssignee> Assignees { get; set; } = new();
}

/// <summary>Join table task_assignees (replaces tasks.assignees).</summary>
public class TaskAssignee
{
    public string TaskId { get; set; } = "";
    public string EmployeeId { get; set; } = "";
}
