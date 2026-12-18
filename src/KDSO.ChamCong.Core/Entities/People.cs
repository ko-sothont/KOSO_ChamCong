using System;
using System.Collections.Generic;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>
/// One employee = one row of users (shared with the old module, ERD names) + one row of employee_profiles
/// (timesheet-only fields), mapped with entity splitting.
/// </summary>
public class Employee
{
    // ---- users (old module ERD) ----
    public int Id { get; set; }
    /// <summary>users.admin (0/1): the only source of Admin rights.</summary>
    public bool IsAdmin { get; set; }
    public int FirstLogin { get; set; }
    public string Firstname { get; set; } = "";
    public int ForcePasswordChange { get; set; }
    public DateTimeOffset? LastLoginOn { get; set; }
    public string Lastname { get; set; } = "";
    public string? Login { get; set; }
    public string? LoginNormalized { get; set; }
    /// <summary>users.mail</summary>
    public string? Email { get; set; }
    public string? MailNormalized { get; set; }
    public string? SecurityStamp { get; set; }
    /// <summary>1 active · 3 locked (left).</summary>
    public int Status { get; set; } = UserStatus.Active;
    public string Type { get; set; } = "User";
    public string? HashedPassword { get; set; }
    public string? Salt { get; set; }
    public string? PasswordType { get; set; }
    public DateTimeOffset? PasswordSetAt { get; set; }

    // ---- employee_profiles (timesheet only) ----
    /// <summary>Display code NV001 (the old text id).</summary>
    public string Code { get; set; } = "";
    public string? Phone { get; set; }
    public DateTime? Dob { get; set; }
    public string? Dept { get; set; }
    public string? JobTitle { get; set; }
    /// <summary>employee_profiles.manager_user_id</summary>
    public int? ManagerId { get; set; }
    public bool IsGm { get; set; }
    public bool IsPm { get; set; }
    /// <summary>'p:DA001' (project code) | 'c:Dựng mô hình'</summary>
    public string? DefaultWork { get; set; }
    public DateTime? JoinDate { get; set; }
    public string? ContractType { get; set; }
    public DateTime? ContractSigned { get; set; }
    public DateTime? ContractEnd { get; set; }
    public int Sort { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>Last working day; after it users.status = 3 and sign in is refused.</summary>
    public DateTime? LeftOn { get; set; }
    public string? LeftKind { get; set; }
    public string? LeftReason { get; set; }
    /// <summary>DECISIONS 57: deleted by an Admin (hidden everywhere, cannot sign in); data kept, can be restored.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public int? DeletedBy { get; set; }

    /// <summary>Full name: lastname (family + middle) + firstname (last word). Not mapped.</summary>
    public string Name
    {
        get => (Lastname + " " + Firstname).Trim();
        set
        {
            var s = (value ?? "").Trim();
            var i = s.LastIndexOf(' ');
            Lastname = i < 0 ? "" : s.Substring(0, i).Trim();
            Firstname = i < 0 ? s : s.Substring(i + 1);
        }
    }

    /// <summary>Left on this day (the day after the last working day onwards).</summary>
    public bool IsLeftOn(DateTime day) => LeftOn != null && day.Date > LeftOn.Value.Date;

    public Employee? Manager { get; set; }
    public List<EmployeePause> Pauses { get; set; } = new();
}

public static class UserStatus
{
    public const int Active = 1;
    public const int Locked = 3;
}

/// <summary>Built-in rows of roles.</summary>
public static class AppRoles
{
    public const int ProjectManager = 1;
    public const string ProjectManagerName = "Quản lý dự án";
}

/// <summary>Table roles (old module ERD).</summary>
public class Role
{
    public int Id { get; set; }
    public int Builtin { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Name { get; set; } = "";
    public string? Permissions { get; set; }
    public int? Position { get; set; }
    public string? Type { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>Table group_users (old module ERD). Not used by the timesheet yet.</summary>
public class GroupUser
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public int UserId { get; set; }
}

/// <summary>Table employee_pauses.</summary>
public class EmployeePause
{
    public Guid Id { get; set; }
    public int EmployeeId { get; set; }
    public string Kind { get; set; } = "";
    public DateTime FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public DateTime? EndedOn { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? CreatedBy { get; set; }
}

/// <summary>Table employee_history.</summary>
public class EmployeeHistory
{
    public Guid Id { get; set; }
    public int EmployeeId { get; set; }
    public DateTimeOffset At { get; set; }
    public int? ByEmp { get; set; }
    public string Action { get; set; } = "";
    /// <summary>JSON array of [field, old, new]; people and projects as codes, never ids.</summary>
    public string Changes { get; set; } = "[]";
    public string? Reason { get; set; }
}
