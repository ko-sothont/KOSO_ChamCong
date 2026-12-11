using System.Security.Cryptography;
using System.Text;
using KDSO.ChamCong.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed record TokenInfo(Guid Id, string Name, string Prefix, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);

/// <summary>Who a valid connection code belongs to.</summary>
public sealed record TokenOwner(string EmployeeId, string? Email, Guid? AuthUserId);

/// <summary>
/// "Mã kết nối Revit" (spec §8.7). The employee creates codes for their own add-ins; the code is returned once and only
/// its SHA-256 is stored. Revoked codes and codes of employees who have left are refused.
/// </summary>
public sealed class ApiTokenService(AppDbContext db, AccessService access, VnClock clock)
{
    public const string CodePrefix = "kdso_";
    public const int MaxActivePerEmployee = 10;

    public static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private static string NewCode() =>
        CodePrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task<IReadOnlyList<TokenInfo>> MineAsync()
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        if (me == null) return [];
        return await db.ApiTokens.AsNoTracking().Where(t => t.EmployeeId == me)
            .OrderBy(t => t.RevokedAt != null).ThenByDescending(t => t.CreatedAt)
            .Select(t => new TokenInfo(t.Id, t.Name, t.Prefix, t.CreatedAt, t.LastUsedAt, t.RevokedAt)).ToListAsync();
    }

    /// <summary>Creates a code for the signed-in employee and returns it (shown once).</summary>
    public async Task<string> CreateAsync(string name)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var me = access.MeEmp();
        access.Demand(me != null, "Chỉ nhân viên mới tạo được mã kết nối");
        name = (name ?? "").Trim();
        if (name == "") throw new InvalidOperationException("Cần đặt tên cho mã (ví dụ: Revit máy văn phòng)");
        if (name.Length > 100) name = name[..100];
        if (await db.ApiTokens.CountAsync(t => t.EmployeeId == me && t.RevokedAt == null) >= MaxActivePerEmployee)
            throw new InvalidOperationException($"Mỗi người tối đa {MaxActivePerEmployee} mã đang dùng. Hãy thu hồi mã cũ trước.");
        var code = NewCode();
        db.ApiTokens.Add(new ApiToken
        {
            Id = Guid.NewGuid(), EmployeeId = me!, Name = name, Prefix = code[..(CodePrefix.Length + 6)],
            TokenHash = Hash(code), CreatedAt = clock.Now,
        });
        await db.SaveChangesAsync();
        return code;
    }

    /// <summary>The owner revokes their code; Admin may revoke anyone's.</summary>
    public async Task RevokeAsync(Guid id)
    {
        await access.LoadAsync();
        db.ChangeTracker.Clear();
        var t = await db.ApiTokens.FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Không tìm thấy mã");
        access.Demand(t.EmployeeId == access.MeEmp() || access.IsAdmin());
        if (t.RevokedAt != null) return;
        t.RevokedAt = clock.Now;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Checks a code sent by an add-in. Null when unknown, revoked, or the employee has left / has no account email.
    /// Updates the last-used time at most once a minute.
    /// </summary>
    public async Task<TokenOwner?> ValidateAsync(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || !code.StartsWith(CodePrefix, StringComparison.Ordinal) || code.Length > 200) return null;
        var hash = Hash(code.Trim());
        var t = await db.ApiTokens.FirstOrDefaultAsync(x => x.TokenHash == hash);
        if (t == null || t.RevokedAt != null) return null;
        var e = await db.Employees.AsNoTracking().Include(x => x.Exit).FirstOrDefaultAsync(x => x.Id == t.EmployeeId);
        if (e == null || e.Email == null || e.Exit != null && e.Exit.LastDay < clock.Today) return null;
        var now = clock.Now;
        if (t.LastUsedAt == null || now - t.LastUsedAt > TimeSpan.FromMinutes(1))
        {
            t.LastUsedAt = now;
            await db.SaveChangesAsync();
        }
        return new TokenOwner(e.Id, e.Email, e.AuthUserId);
    }
}
