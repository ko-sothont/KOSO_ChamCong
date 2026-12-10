using System;
using System.Collections.Generic;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>Table employees.</summary>
public class Employee
{
    public string Id { get; set; } = "";
    public Guid? AuthUserId { get; set; }
    public string? Email { get; set; }
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public DateTime? Dob { get; set; }
    public string? Dept { get; set; }
    public string? JobTitle { get; set; }
    public string? ManagerId { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsGm { get; set; }
    public bool IsPm { get; set; }
    /// <summary>'p:MP001' | 'c:Dựng mô hình'</summary>
    public string? DefaultWork { get; set; }
    public DateTime? JoinDate { get; set; }
    public string? ContractType { get; set; }
    public DateTime? ContractSigned { get; set; }
    public DateTime? ContractEnd { get; set; }
    public int Sort { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Employee? Manager { get; set; }
    public EmployeeExit? Exit { get; set; }
    public List<EmployeePause> Pauses { get; set; } = new();
}

/// <summary>Table employee_pauses.</summary>
public class EmployeePause
{
    public Guid Id { get; set; }
    public string EmployeeId { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTime FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public DateTime? EndedOn { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

/// <summary>Table employee_exits.</summary>
public class EmployeeExit
{
    public string EmployeeId { get; set; } = "";
    public DateTime LastDay { get; set; }
    public string Kind { get; set; } = "";
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

/// <summary>Table employee_history.</summary>
public class EmployeeHistory
{
    public Guid Id { get; set; }
    public string EmployeeId { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string? ByEmp { get; set; }
    public string Action { get; set; } = "";
    /// <summary>JSON array of [field, old, new].</summary>
    public string Changes { get; set; } = "[]";
    public string? Reason { get; set; }
}
