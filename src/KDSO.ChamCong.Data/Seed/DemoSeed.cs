using KDSO.ChamCong.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Seed;

/// <summary>Demo employees and activated accounts for local testing. Idempotent. Development only.</summary>
public static class DemoSeed
{
    public static readonly (string Id, string Name, string Title, string? Mgr, bool Admin, bool Pm)[] People =
    [
        ("NV001", "Quản trị Demo", "CEO", null, true, false),
        ("NV002", "Quản lý Demo", "BIM Manager", null, false, true),
        ("NV003", "Nhân viên Một", "Staff", "NV002", false, false),
        ("NV004", "Nhân viên Hai", "Staff", "NV002", false, false),
    ];

    public static string EmailOf(string id) => id.ToLowerInvariant() + "@demo.local";

    public static async Task EnsureAsync(AppDbContext db, UserManager<AppUser> users, string password)
    {
        var i = 0;
        foreach (var p in People)
        {
            i++;
            var e = await db.Employees.FindAsync(p.Id);
            if (e == null)
            {
                e = new Employee
                {
                    Id = p.Id, Name = p.Name, Email = EmailOf(p.Id), JobTitle = p.Title, ManagerId = p.Mgr,
                    IsAdmin = p.Admin, IsPm = p.Pm, Sort = i, JoinDate = new DateTime(2025, 1, 1),
                    DefaultWork = "p:DA001",
                };
                db.Employees.Add(e);
                await db.SaveChangesAsync();
            }
            if (e.AuthUserId == null)
            {
                var u = await users.FindByEmailAsync(e.Email!);
                if (u == null)
                {
                    u = new AppUser { UserName = e.Email, Email = e.Email, EmailConfirmed = true };
                    var r = await users.CreateAsync(u, password);
                    if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
                }
                e.AuthUserId = u.Id;
                await db.SaveChangesAsync();
            }

            // Demo accounts stay usable: one that lost its password (e.g. "Đặt lại mật khẩu" was pressed)
            // gets the demo password back on the next start. Only the fixed demo emails, Development only.
            var acc = await users.FindByEmailAsync(EmailOf(p.Id));
            if (acc != null && !await users.HasPasswordAsync(acc))
            {
                var r = await users.AddPasswordAsync(acc, password);
                if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
                acc.ActivationCodeHash = null;
                acc.ActivationExpires = null;
                await users.UpdateAsync(acc);
            }
        }

        if (!await db.Projects.AnyAsync(x => x.Id == "DA001"))
        {
            db.Projects.Add(new Project
            {
                Id = "DA001", Name = "Dự án mẫu", Client = "Khách hàng mẫu", Budget = 0,
                Managers = [new ProjectManager { ProjectId = "DA001", EmployeeId = "NV002" }],
            });
            await db.SaveChangesAsync();
        }
    }
}
