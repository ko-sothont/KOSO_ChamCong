using System;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>Table attendance, PK (employee_id, work_date).</summary>
public class Attendance
{
    public int EmployeeId { get; set; }
    public DateTime WorkDate { get; set; }
    public TimeSpan? CheckIn { get; set; }
    public TimeSpan? CheckOut { get; set; }
    /// <summary>DECISIONS 36: second punch pair after check-out ("Vào ca tăng ca" / "Ra ca tăng ca").</summary>
    public TimeSpan? OtIn { get; set; }
    public TimeSpan? OtOut { get; set; }
    /// <summary>DECISIONS 37: đơn đi trễ. Status 'wait' | 'ok' | 'no'; DecidedBy null = owner.</summary>
    public string? LateStatus { get; set; }
    public string? LateReason { get; set; }
    public DateTimeOffset? LateRequestedAt { get; set; }
    /// <summary>DECISIONS 40: optional chosen approver (a manager); Admins always get the request too.</summary>
    public int? LateApproverId { get; set; }
    public int? LateDecidedBy { get; set; }
    public DateTimeOffset? LateDecidedAt { get; set; }
    /// <summary>Leave type code | 'L' holiday | 'V' absent | null = working.</summary>
    public string? Status { get; set; }
    /// <summary>'full' | 'am' | 'pm' | 'half' | 'hours' (Nghỉ điều chỉnh by time range LeaveFrom–LeaveTo)</summary>
    public string? LeavePart { get; set; }
    public TimeSpan? LeaveFrom { get; set; }
    public TimeSpan? LeaveTo { get; set; }
    public Guid? LeaveId { get; set; }
    public string? Note { get; set; }
    /// <summary>JSON {at,by,from} when staff edits a reopened month.</summary>
    public string? StaffEdit { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public int? UpdatedBy { get; set; }

    public OtRequest? Ot { get; set; }
}

/// <summary>Table attendance_adjustments.</summary>
public class AttendanceAdjustment
{
    public Guid Id { get; set; }
    public int EmployeeId { get; set; }
    public DateTime WorkDate { get; set; }
    /// <summary>'edit' | 'proxy'</summary>
    public string Kind { get; set; } = "edit";
    public string? FromText { get; set; }
    public string? ToText { get; set; }
    public string Reason { get; set; } = "";
    /// <summary>null = owner.</summary>
    public int? ByEmp { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Table time_allocations.</summary>
public class TimeAllocation
{
    public Guid Id { get; set; }
    public int EmployeeId { get; set; }
    public DateTime WorkDate { get; set; }
    public int? ProjectId { get; set; }
    public string? Category { get; set; }
    public decimal Hours { get; set; }
}

/// <summary>Table ot_requests, PK (employee_id, work_date).</summary>
public class OtRequest
{
    public int EmployeeId { get; set; }
    public DateTime WorkDate { get; set; }
    public TimeSpan FromTime { get; set; }
    public TimeSpan ToTime { get; set; }
    public int? ProjectId { get; set; }
    public int? ApproverId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? RemindedAt { get; set; }
    /// <summary>'wait' | 'ok' | 'no'</summary>
    public string Status { get; set; } = "wait";
    /// <summary>'pay' | 'bank'</summary>
    public string PayMode { get; set; } = "pay";
    public int? DecidedBy { get; set; }
    public string? DecidedAs { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
}

/// <summary>Table leave_requests.</summary>
public class LeaveRequest
{
    public Guid Id { get; set; }
    public int EmployeeId { get; set; }
    public string TypeCode { get; set; } = "";
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    /// <summary>'full' | 'am' | 'pm' | 'hours' (Nghỉ điều chỉnh by time range FromTime–ToTime)</summary>
    public string Part { get; set; } = "full";
    public TimeSpan? FromTime { get; set; }
    public TimeSpan? ToTime { get; set; }
    public decimal Days { get; set; }
    public string? Reason { get; set; }
    /// <summary>'wait' | 'ok' | 'no' | 'revoked'</summary>
    public string Status { get; set; } = "wait";
    public int? ApproverId { get; set; }
    public int? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? DecidedBy { get; set; }
    public string? DecidedAs { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecidedReason { get; set; }
}
