using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public enum LoginCheck { Ok, NotActivated, Left, Unknown }

/// <summary>Account activation with Admin-issued 6-digit codes (7 days), reset, and login pre-checks.</summary>
public sealed class AccountService(AppDbContext db, UserManager<AppUser> users, AccessService access, TimeProvider time)
{
    public static readonly TimeSpan CodeLife = TimeSpan.FromDays(7);

    private static string Hash(Guid userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId + ":" + code.Trim())));

    /// <summary>Creates (or reuses) the account for the email and stores a new code. Returns the code.</summary>
    private async Task<string> IssueForEmailAsync(string email)
    {
        email = email.Trim().ToLowerInvariant();
        var u = await users.FindByEmailAsync(email);
        if (u == null)
        {
            u = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            var r = await users.CreateAsync(u);
            if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
        }
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000");
        u.ActivationCodeHash = Hash(u.Id, code);
        u.ActivationExpires = time.GetUtcNow().Add(CodeLife);
        await users.UpdateAsync(u);
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Email == email);
        if (e != null && e.AuthUserId != u.Id) { e.AuthUserId = u.Id; await db.SaveChangesAsync(); }
        return code;
    }

    /// <summary>Admin issues an activation code for an employee (shown once).</summary>
    public async Task<string> IssueActivationCodeAsync(string employeeId)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var e = await db.Employees.AsNoTracking().Include(x => x.Exit).FirstAsync(x => x.Id == employeeId);
        if (string.IsNullOrEmpty(e.Email)) throw new InvalidOperationException("Nhân viên chưa có email");
        if (e.Exit != null && e.Exit.LastDay < access.Clock.Today) throw new InvalidOperationException("Nhân viên đã nghỉ việc");
        return await IssueForEmailAsync(e.Email);
    }

    /// <summary>Admin resets the password: account goes back to "not activated" with a new code.</summary>
    public async Task<string> ResetAsync(string employeeId)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var e = await db.Employees.AsNoTracking().FirstAsync(x => x.Id == employeeId);
        if (string.IsNullOrEmpty(e.Email)) throw new InvalidOperationException("Nhân viên chưa có email");
        var u = await users.FindByEmailAsync(e.Email);
        if (u != null && await users.HasPasswordAsync(u)) await users.RemovePasswordAsync(u);
        if (u != null) await users.UpdateSecurityStampAsync(u);
        return await IssueForEmailAsync(e.Email);
    }

    /// <summary>Owner bootstrap: code for an owner email that has no password yet (logged by the host at startup).</summary>
    public async Task<string?> IssueOwnerCodeIfNeededAsync(string ownerEmail)
    {
        var u = await users.FindByEmailAsync(ownerEmail.Trim().ToLowerInvariant());
        if (u != null && await users.HasPasswordAsync(u)) return null;
        return await IssueForEmailAsync(ownerEmail);
    }

    public async Task<LoginCheck> CheckAsync(string email)
    {
        email = email.Trim().ToLowerInvariant();
        var today = TimeZoneInfo.ConvertTime(time.GetUtcNow(), VnClock.Zone).Date;
        var isOwner = await db.Owners.AnyAsync(o => o.Email == email);
        var e = await db.Employees.AsNoTracking().Include(x => x.Exit).FirstOrDefaultAsync(x => x.Email == email);
        if (e == null && !isOwner) return LoginCheck.Unknown;
        if (e?.Exit != null && e.Exit.LastDay < today && !isOwner) return LoginCheck.Left;
        var u = await users.FindByEmailAsync(email);
        if (u == null || !await users.HasPasswordAsync(u)) return LoginCheck.NotActivated;
        return LoginCheck.Ok;
    }

    public async Task<string?> ActivateAsync(string email, string code, string password, string confirm)
    {
        if (password != confirm) return "Mật khẩu nhập lại không khớp";
        var check = await CheckAsync(email);
        if (check == LoginCheck.Unknown) return "Email này chưa được Admin thêm vào danh sách nhân viên";
        if (check == LoginCheck.Left) return "Tài khoản đã nghỉ việc, không thể đăng nhập.";
        if (check == LoginCheck.Ok) return "Tài khoản đã kích hoạt. Hãy đăng nhập.";
        var u = await users.FindByEmailAsync(email.Trim().ToLowerInvariant());
        if (u?.ActivationCodeHash == null || u.ActivationCodeHash != Hash(u.Id, code)) return "Mã kích hoạt không đúng";
        if (u.ActivationExpires < time.GetUtcNow()) return "Mã kích hoạt đã hết hạn. Hãy xin Admin cấp mã mới.";
        var r = await users.AddPasswordAsync(u, password);
        if (!r.Succeeded) return string.Join(" ", r.Errors.Select(x => x.Description));
        u.ActivationCodeHash = null;
        u.ActivationExpires = null;
        await users.UpdateAsync(u);
        return null;
    }

    public async Task<IReadOnlyDictionary<string, string>> AccountStatesAsync()
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin());
        var res = new Dictionary<string, string>();
        var list = await db.Users.AsNoTracking().Select(u => new { u.Email, Has = u.PasswordHash != null, u.ActivationExpires }).ToListAsync();
        foreach (var e in access.Employees.Values)
        {
            var u = list.FirstOrDefault(x => x.Email == e.Email);
            res[e.Id] = u == null ? "Chưa cấp mã" : u.Has ? "Đã kích hoạt" : u.ActivationExpires < time.GetUtcNow() ? "Mã hết hạn" : "Chờ kích hoạt";
        }
        return res;
    }
}
