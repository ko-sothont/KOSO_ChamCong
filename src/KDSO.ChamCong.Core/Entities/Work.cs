using System;
using System.Collections.Generic;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>
/// One project = one row of projects (shared with the old module, ERD names) + one row of project_profiles
/// (timesheet-only fields), mapped with entity splitting. PMs are members with role "Quản lý dự án".
/// </summary>
public class Project
{
    // ---- projects (old module ERD) ----
    public int Id { get; set; }
    /// <summary>Clients (project_groups) are not built: always null, no FK.</summary>
    public int? ProjectGroupId { get; set; }
    public int Active { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public string? Description { get; set; }
    /// <summary>projects.identifier: display code DA001 (the old text id).</summary>
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? EnabledModules { get; set; }
    public string? EnabledTypes { get; set; }
    public int? ParentId { get; set; }
    public int Public { get; set; }
    public string? Settings { get; set; }
    public int? StatusCode { get; set; }
    public string? StatusExplanation { get; set; }
    public int Templated { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string WorkspaceType { get; set; } = "project";
    public int WpSequenceCounter { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    /// <summary>First PM (members with role 1), or null.</summary>
    public int? ManagerId { get; set; }
    public string? ProgressMode { get; set; }
    public int? DoneRatio { get; set; }
    public DateTimeOffset? DoneRatioUpdatedAt { get; set; }
    public int RfiSequenceCounter { get; set; }

    // ---- project_profiles (timesheet only) ----
    public string? Client { get; set; }
    public decimal? Budget { get; set; }
    /// <summary>'active' | 'hold' | 'done'</summary>
    public string Status { get; set; } = "active";

    public List<Member> Members { get; set; } = new();
}

/// <summary>Table members (old module ERD).</summary>
public class Member
{
    public int Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? EntityId { get; set; }
    public string? EntityType { get; set; }
    public int ProjectId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public int UserId { get; set; }
    public int RoleId { get; set; } = AppRoles.ProjectManager;
    public int? InheritedFrom { get; set; }
}

/// <summary>Table tasks. assignees is the join table task_assignees.</summary>
public class TaskItem
{
    public string Id { get; set; } = "";
    public int? ProjectId { get; set; }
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
    public int EmployeeId { get; set; }
}
