using KDSO.ChamCong.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Seed;

/// <summary>Demo employees and activated accounts for local testing. Idempotent. Development only.</summary>
public static class DemoSeed
{
    public static readonly (string Code, string Name, string Title, string? Mgr, bool Admin, bool Pm)[] People =
    [
        ("NV001", "Quản trị Demo", "CEO", null, true, false),
        ("NV002", "Quản lý Demo", "BIM Manager", null, false, true),
        ("NV003", "Nhân viên Một", "Staff", "NV002", false, false),
        ("NV004", "Nhân viên Hai", "Staff", "NV002", false, false),
        ("NV016", "PM Demo", "Project Manager", null, false, true),
    ];

    public static string EmailOf(string code) => code.ToLowerInvariant() + "@demo.local";

    public static async Task EnsureAsync(AppDbContext db, UserManager<AppUser> users, string password)
    {
        var i = 0;
        foreach (var p in People)
        {
            i++;
            var e = await db.Employees.FirstOrDefaultAsync(x => x.Code == p.Code);
            if (e == null)
            {
                var mgr = p.Mgr == null ? null : await db.Employees.Where(x => x.Code == p.Mgr).Select(x => (int?)x.Id).FirstOrDefaultAsync();
                e = new Employee
                {
                    Code = p.Code, Name = p.Name, Email = EmailOf(p.Code), JobTitle = p.Title, ManagerId = mgr,
                    IsAdmin = p.Admin, IsPm = p.Pm, Sort = Math.Max(i, (await db.Employees.MaxAsync(x => (int?)x.Sort) ?? 0) + 1), JoinDate = new DateTime(2025, 1, 1),
                    DefaultWork = "p:DA001",
                };
                db.Employees.Add(e);
                await db.SaveChangesAsync();
            }
            {
                var u = await users.FindByEmailAsync(e.Email!);
                if (u == null)
                {
                    u = new AppUser { UserName = e.Email, Email = e.Email, EmailConfirmed = true };
                    var r = await users.CreateAsync(u, password);
                    if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
                }
                if (u.UserId != e.Id) { u.UserId = e.Id; await users.UpdateAsync(u); }
            }

            // Demo accounts stay usable: one that lost its password (e.g. "Đặt lại mật khẩu" was pressed)
            // gets the demo password back on the next start. Only the fixed demo emails, Development only.
            var acc = await users.FindByEmailAsync(EmailOf(p.Code));
            if (acc != null && !await users.HasPasswordAsync(acc))
            {
                var r = await users.AddPasswordAsync(acc, password);
                if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
                acc.ActivationCodeHash = null;
                acc.ActivationExpires = null;
                await users.UpdateAsync(acc);
            }
        }

        if (!await db.Projects.AnyAsync(x => x.Code == "DA001"))
        {
            var pm = await db.Employees.Where(x => x.Code == "NV002").Select(x => x.Id).FirstAsync();
            db.Projects.Add(new Project
            {
                Code = "DA001", Name = "Dự án mẫu", Client = "Khách hàng mẫu", Budget = 0, ManagerId = pm,
                Members = [new Member { UserId = pm, RoleId = AppRoles.ProjectManager }],
            });
            await db.SaveChangesAsync();
        }
    }
}
