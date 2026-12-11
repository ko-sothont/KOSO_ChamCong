using System;

namespace KDSO.ChamCong.Core.Entities;

/// <summary>
/// Table api_tokens (not in the ERD, spec §8.7): "Mã kết nối Revit" of an employee.
/// Only the SHA-256 of the code is stored; the code itself is shown once.
/// </summary>
public class ApiToken
{
    public Guid Id { get; set; }
    public string EmployeeId { get; set; } = "";
    /// <summary>Label chosen by the employee, e.g. "Revit máy văn phòng".</summary>
    public string Name { get; set; } = "";
    /// <summary>First characters of the code, to recognise it in the list.</summary>
    public string Prefix { get; set; } = "";
    /// <summary>Hex SHA-256 of the full code.</summary>
    public string TokenHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
