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
