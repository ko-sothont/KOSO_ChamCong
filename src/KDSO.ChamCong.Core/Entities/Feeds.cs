using System;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>Table group_feed ("Group Off").</summary>
public class GroupFeed
{
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public string Kind { get; set; } = "";
    public string? Ref { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>Table notifications. ToEmp null = to Admin.</summary>
public class Notification
{
    public Guid Id { get; set; }
    public string? ToEmp { get; set; }
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public string Kind { get; set; } = "";
    public string? Ref { get; set; }
    public string Text { get; set; } = "";
    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>Table ot_feed.</summary>
public class OtFeed
{
    public Guid Id { get; set; }
    public string Ym { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public string Kind { get; set; } = "";
    public string? Ref { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>Table month_submissions.</summary>
public class MonthSubmission
{
    public string EmployeeId { get; set; } = "";
    public string Ym { get; set; } = "";
    public DateTimeOffset SubmittedAt { get; set; }
    public bool Auto { get; set; }
}

/// <summary>Table month_closes.</summary>
public class MonthClose
{
    public string Ym { get; set; } = "";
    public DateTimeOffset ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
}

/// <summary>Table month_close_rows.</summary>
public class MonthCloseRow
{
    public string Ym { get; set; } = "";
    public string EmployeeId { get; set; } = "";
    public string Snapshot { get; set; } = "{}";
    public string StaffEdits { get; set; } = "{}";
}

/// <summary>Table month_close_history.</summary>
public class MonthCloseHistory
{
    public Guid Id { get; set; }
    public string Ym { get; set; } = "";
    public string? EmployeeId { get; set; }
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public string Action { get; set; } = "";
    public string? Changes { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Table month_reopens.</summary>
public class MonthReopen
{
    public string EmployeeId { get; set; } = "";
    public string Ym { get; set; } = "";
    public DateTime UntilDate { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public DateTimeOffset? ClosedEarlyAt { get; set; }
}

/// <summary>Table data_edits (not in the ERD): audit of direct edits made in the "Dữ liệu" tab.</summary>
public class DataEdit
{
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public string? ByEmail { get; set; }
    public string TableName { get; set; } = "";
    /// <summary>Primary key of the row, e.g. "employee_id=NV003; work_date=2026-12-09".</summary>
    public string RowKey { get; set; } = "";
    /// <summary>'insert' | 'update' | 'delete'</summary>
    public string Action { get; set; } = "";
    /// <summary>JSON [[column, old, new], ...]</summary>
    public string Changes { get; set; } = "[]";
}
