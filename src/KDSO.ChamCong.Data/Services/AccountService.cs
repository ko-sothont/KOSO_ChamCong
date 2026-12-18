using System.Security.Cryptography;
using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public enum LoginCheck { Ok, NotActivated, Left, Unknown, Disabled }

/// <summary>State of an employee's login account (tab Tài khoản).</summary>
public enum AccountState { Active, Pending, Expired, NoCode, Disabled, TempLocked, Left, NoEmail }

public sealed record AccountRow(
    int EmpId, string Name, string? Email, string? JobTitle, AccountState State,
    DateTimeOffset? CodeExpires, DateTimeOffset? LastLogin, DateTimeOffset? LockedUntil, int FailedCount,
    bool IsOwner, bool IsAdmin, bool Paused, bool Left = false);

/// <summary>Account activation with Admin-issued 6-digit codes (7 days), reset, and login pre-checks.</summary>
public sealed class AccountService(AppDbContext db, UserManager<AppUser> users, AccessService access, TimeProvider time)
{
    public static readonly TimeSpan CodeLife = TimeSpan.FromDays(7);

    /// <summary>Lockout end used when Admin locks an account (temporary lockouts after wrong passwords are minutes).</summary>
    public static readonly DateTimeOffset DisabledUntil = new(9999, 12, 31, 0, 0, 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static bool IsDisabled(AppUser u) => u.LockoutEnd >= DisabledUntil.AddYears(-1);

    public static string StateText(AccountState s) => s switch
    {
        AccountState.Active => "Đang dùng",
        AccountState.Pending => "Chờ kích hoạt",
        AccountState.Expired => "Mã hết hạn",
        AccountState.NoCode => "Chưa cấp mã",
        AccountState.Disabled => "Đã khoá",
        AccountState.TempLocked => "Tạm khoá do nhập sai",
        AccountState.Left => "Đã nghỉ việc",
        _ => "Chưa có email",
    };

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
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email);
        if (e != null && u.UserId != e.Id)
        {
            // The employee changed email: the account of the old email no longer belongs to them (AspNetUsers.user_id is unique).
            foreach (var old in await db.Users.Where(x => x.UserId == e.Id && x.Id != u.Id).ToListAsync()) old.UserId = null;
            await db.SaveChangesAsync();
            u.UserId = e.Id;
        }
        await users.UpdateAsync(u);
        return code;
    }

    /// <summary>Admin issues an activation code for an employee (shown once).</summary>
    public async Task<string> IssueActivationCodeAsync(int employeeId)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var e = await db.Employees.AsNoTracking().FirstAsync(x => x.Id == employeeId);
        if (string.IsNullOrEmpty(e.Email)) throw new InvalidOperationException("Nhân viên chưa có email");
        if (e.IsLeftOn(access.Clock.Today)) throw new InvalidOperationException("Nhân viên đã nghỉ việc");
        var before = await StateOfAsync(e.Email);
        var code = await IssueForEmailAsync(e.Email);
        await LogAsync(employeeId, before, "Cấp mã kích hoạt mới");
        return code;
    }

    /// <summary>Admin resets the password: account goes back to "not activated" with a new code.</summary>
    public async Task<string> ResetAsync(int employeeId)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var e = await db.Employees.AsNoTracking().FirstAsync(x => x.Id == employeeId);
        if (string.IsNullOrEmpty(e.Email)) throw new InvalidOperationException("Nhân viên chưa có email");
        var before = await StateOfAsync(e.Email);
        var u = await users.FindByEmailAsync(e.Email);
        if (u != null && await users.HasPasswordAsync(u)) await users.RemovePasswordAsync(u);
        if (u != null) await users.UpdateSecurityStampAsync(u);
        var code = await IssueForEmailAsync(e.Email);
        await LogAsync(employeeId, before, "Đặt lại mật khẩu, chờ kích hoạt");
        return code;
    }

    /// <summary>
    /// DECISIONS 54: Admin sets the password of an employee directly; the account is active at once (no activation
    /// code). Replaces an existing password and signs the person out everywhere. Returns an error text or null.
    /// </summary>
    public async Task<string?> SetPasswordAsync(int employeeId, string password, string confirm)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        if (password != confirm) return "Mật khẩu nhập lại không khớp";
        var e = await db.Employees.AsNoTracking().FirstAsync(x => x.Id == employeeId);
        if (string.IsNullOrEmpty(e.Email)) return "Nhân viên chưa có email";
        if (e.IsLeftOn(access.Clock.Today)) return "Nhân viên đã nghỉ việc";
        var email = e.Email.Trim().ToLowerInvariant();
        var before = await StateOfAsync(email);
        var u = await users.FindByEmailAsync(email);
        if (u == null)
        {
            u = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            var c = await users.CreateAsync(u);
            if (!c.Succeeded) return string.Join(" ", c.Errors.Select(x => x.Description));
        }
        if (await PolicyProblemAsync(u, password) is { } bad) return bad;
        if (await users.HasPasswordAsync(u)) await users.RemovePasswordAsync(u);
        var r = await users.AddPasswordAsync(u, password);
        if (!r.Succeeded) return string.Join(" ", r.Errors.Select(x => x.Description));
        if (u.UserId != e.Id)
        {
            foreach (var old in await db.Users.Where(x => x.UserId == e.Id && x.Id != u.Id).ToListAsync()) old.UserId = null;
            await db.SaveChangesAsync();
            u.UserId = e.Id;
        }
        u.ActivationCodeHash = null;
        u.ActivationExpires = null;
        u.LockoutEnd = IsDisabled(u) ? u.LockoutEnd : null;
        u.AccessFailedCount = 0;
        await users.UpdateAsync(u);
        await users.UpdateSecurityStampAsync(u);
        await LogAsync(employeeId, before, "Admin đặt mật khẩu");
        return null;
    }

    /// <summary>Feed tables whose rows written by the person are about the person (deleted with them).</summary>
    private static readonly HashSet<Type> ActivityTables = [typeof(GroupFeed), typeof(OtFeed), typeof(Notification)];

    /// <summary>
    /// DECISIONS 55: Admin deletes an employee forever, in one transaction: every row about the person (attendance,
    /// OT, leave, history, feeds, notifications, month rows, project memberships…) and the login account. Links from
    /// other people's records (manager, approver, "done by") are cleared, those records stay. Returns the name.
    /// DECISIONS 59: only for an employee already deleted (hidden, DECISIONS 57), from the "Đã xoá" list.
    /// </summary>
    public async Task<string> DeleteForeverAsync(int employeeId)
    {
        await access.LoadAsync(force: true);
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        if (access.MeEmp() == employeeId) throw new InvalidOperationException("Không thể tự xoá chính mình");
        db.ChangeTracker.Clear();
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == employeeId)
            ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        if (e.DeletedAt == null)
            throw new InvalidOperationException("Chỉ xoá vĩnh viễn được nhân viên trong mục Đã xoá. Bấm Xoá nhân viên… trước");
        var email = string.IsNullOrWhiteSpace(e.Email) ? null : e.Email.Trim();
        var mailNorm = email?.ToUpperInvariant();

        var deletes = new List<(Type Type, string Sql)>();
        var clears = new List<string>();
        foreach (var et in db.Model.GetEntityTypes())
            foreach (var fk in et.GetForeignKeys())
            {
                if (fk.PrincipalEntityType.ClrType != typeof(Employee) || fk.Properties.Count != 1) continue;
                var p = fk.Properties[0];
                var table = et.GetTableMappings()
                    .Select(m => m.Table).FirstOrDefault(t => t.FindColumn(p) != null);
                if (table == null) continue;
                var col = table.FindColumn(p)!.Name;
                var name = table.Schema == null ? $"[{table.Name}]" : $"[{table.Schema}].[{table.Name}]";
                var own = p.Name is "EmployeeId" or "UserId" or "ToEmp" || ActivityTables.Contains(et.ClrType);
                if (et.ClrType == typeof(AppUser)) continue; // the account is removed below
                if (own && et.ClrType != typeof(Employee)) deletes.Add((et.ClrType, $"DELETE FROM {name} WHERE [{col}] = {{0}}"));
                else if (p.IsNullable) clears.Add($"UPDATE {name} SET [{col}] = NULL WHERE [{col}] = {{0}}");
            }
        // Attendance rows point at leave requests: remove them first.
        deletes = deletes.OrderBy(d => d.Type == typeof(Attendance) ? 0 : 1).ToList();

        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var sql in clears) await db.Database.ExecuteSqlRawAsync(sql, employeeId);
        await db.Attendance.Where(a => a.LateApproverId == employeeId).ExecuteUpdateAsync(s => s.SetProperty(a => a.LateApproverId, (int?)null));
        await db.Attendance.Where(a => a.LateDecidedBy == employeeId).ExecuteUpdateAsync(s => s.SetProperty(a => a.LateDecidedBy, (int?)null));
        foreach (var d in deletes) await db.Database.ExecuteSqlRawAsync(d.Sql, employeeId);
        await db.Users.Where(u => u.UserId == employeeId || (mailNorm != null && u.NormalizedEmail == mailNorm)).ExecuteDeleteAsync();
        if (email != null) await db.Owners.Where(o => o.Email == email).ExecuteDeleteAsync();
        db.Employees.Remove(await db.Employees.FirstAsync(x => x.Id == employeeId));
        db.DataEdits.Add(new DataEdit
        {
            Id = Guid.NewGuid(), At = time.GetUtcNow(), ByEmp = access.MeEmp(), TableName = "users", Action = "delete",
            RowKey = $"user_id={employeeId}; code={e.Code}",
            Changes = JsonSerializer.Serialize(new[] { new[] { "Họ tên", e.Name, "" }, new[] { "Email", email ?? "", "" } }),
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        db.ChangeTracker.Clear();
        await access.LoadAsync(force: true);
        return e.Name;
    }

    /// <summary>DECISIONS 58: why a password would be refused (confirmation, password policy), or null when it is fine.</summary>
    public async Task<string?> PasswordProblemAsync(string password, string confirm)
    {
        if (password != confirm) return "Mật khẩu nhập lại không khớp";
        return await PolicyProblemAsync(new AppUser { UserName = "check@local", Email = "check@local" }, password);
    }

    private async Task<string?> PolicyProblemAsync(AppUser u, string password)
    {
        foreach (var v in users.PasswordValidators)
        {
            var ok = await v.ValidateAsync(users, u, password);
            if (!ok.Succeeded) return string.Join(" ", ok.Errors.Select(x => x.Description));
        }
        return null;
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
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email && x.DeletedAt == null);
        if (e == null && !isOwner) return LoginCheck.Unknown;
        if (e != null && (e.Status == UserStatus.Locked || e.IsLeftOn(today)) && !isOwner) return LoginCheck.Left;
        var u = await users.FindByEmailAsync(email);
        if (u != null && IsDisabled(u) && !isOwner) return LoginCheck.Disabled;
        if (u == null || !(await users.HasPasswordAsync(u) || (await users.GetLoginsAsync(u)).Count > 0)) return LoginCheck.NotActivated;
        return LoginCheck.Ok;
    }

    /// <summary>
    /// DECISIONS 53: sign in with an external provider (Google). The provider's verified email must belong to an employee
    /// (or an owner); left / locked / disabled accounts are refused like the password sign in. No activation code needed:
    /// the account is created if missing and the provider login is linked to it.
    /// </summary>
    public async Task<(LoginCheck Check, AppUser? User)> ExternalSignInAsync(string email, string provider, string key)
    {
        email = email.Trim().ToLowerInvariant();
        var check = await CheckAsync(email);
        if (check is LoginCheck.Unknown or LoginCheck.Left or LoginCheck.Disabled) return (check, null);
        var u = await users.FindByLoginAsync(provider, key);
        if (u != null && !string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)) u = null; // Google email changed
        u ??= await users.FindByEmailAsync(email);
        if (u == null)
        {
            u = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            var r = await users.CreateAsync(u);
            if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
        }
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email);
        if (e != null && u.UserId != e.Id)
        {
            foreach (var old in await db.Users.Where(x => x.UserId == e.Id && x.Id != u.Id).ToListAsync()) old.UserId = null;
            await db.SaveChangesAsync();
            u.UserId = e.Id;
            await users.UpdateAsync(u);
        }
        if (await users.FindByLoginAsync(provider, key) == null)
        {
            var r = await users.AddLoginAsync(u, new UserLoginInfo(provider, key, provider));
            if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(x => x.Description)));
        }
        return (LoginCheck.Ok, u);
    }

    public async Task<string?> ActivateAsync(string email, string code, string password, string confirm)
    {
        if (password != confirm) return "Mật khẩu nhập lại không khớp";
        var check = await CheckAsync(email);
        if (check == LoginCheck.Unknown) return "Email này chưa được Admin thêm vào danh sách nhân viên";
        if (check == LoginCheck.Left) return "Tài khoản đã nghỉ việc, không thể đăng nhập.";
        if (check == LoginCheck.Disabled) return "Tài khoản đã bị Admin khoá. Liên hệ Admin.";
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

    /// <summary>Remembers the last successful sign in (shown in tab Tài khoản).</summary>
    public async Task RecordLoginAsync(string email)
    {
        var u = await users.FindByEmailAsync(email.Trim().ToLowerInvariant());
        if (u == null) return;
        u.LastLoginAt = time.GetUtcNow();
        await users.UpdateAsync(u);
    }

    /// <summary>Every employee with the state of their login account. Admin only.</summary>
    public async Task<IReadOnlyList<AccountRow>> AccountsAsync()
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var now = time.GetUtcNow();
        var today = access.Clock.Today;
        var accounts = await db.Users.AsNoTracking().ToListAsync();
        var byEmail = accounts.Where(u => u.Email != null).GroupBy(u => u.Email!.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
        var owners = (await db.Owners.AsNoTracking().Select(o => o.Email).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var linked = (await db.UserLogins.AsNoTracking().Select(l => l.UserId).ToListAsync()).ToHashSet(); // DECISIONS 53
        return access.Employees.Values.OrderBy(e => e.Sort).ThenBy(e => e.Id).Select(e =>
        {
            var u = e.Email == null ? null : byEmail.GetValueOrDefault(e.Email.ToLowerInvariant());
            var left = access.IsLeft(e.Id, today);
            var state = string.IsNullOrEmpty(e.Email) ? AccountState.NoEmail
                : left ? AccountState.Left
                : u == null ? AccountState.NoCode
                : IsDisabled(u) ? AccountState.Disabled
                : u.LockoutEnd > now ? AccountState.TempLocked
                : u.PasswordHash != null || linked.Contains(u.Id) ? AccountState.Active
                : u.ActivationCodeHash == null ? AccountState.NoCode
                : u.ActivationExpires < now ? AccountState.Expired
                : AccountState.Pending;
            return new AccountRow(e.Id, e.Name, e.Email, e.JobTitle, state,
                u?.PasswordHash == null ? u?.ActivationExpires : null, u?.LastLoginAt,
                u?.LockoutEnd > now ? u.LockoutEnd : null, u?.AccessFailedCount ?? 0,
                e.Email != null && owners.Contains(e.Email), e.IsAdmin, access.PauseOn(e.Id, today) != null, left);
        }).ToList();
    }

    /// <summary>Admin locks the account: sign in refused and open sessions end on their next request.</summary>
    public async Task LockAsync(int employeeId)
    {
        var (e, u) = await TargetAsync(employeeId);
        if (u == null) throw new InvalidOperationException("Nhân viên chưa có tài khoản để khoá");
        if (e.Id == access.MeEmp()) throw new InvalidOperationException("Không tự khoá tài khoản của mình được");
        if (await db.Owners.AnyAsync(o => o.Email == e.Email!.ToLower()) && !access.IsOwner())
            throw new UnauthorizedAccessException("Chỉ Admin cao nhất mới khoá được tài khoản Admin cao nhất");
        if (IsDisabled(u)) return;
        var before = await StateOfAsync(e.Email!);
        await users.SetLockoutEnabledAsync(u, true);
        await users.SetLockoutEndDateAsync(u, DisabledUntil);
        await users.UpdateSecurityStampAsync(u);
        await LogAsync(e.Id, before, StateText(AccountState.Disabled));
    }

    /// <summary>Admin unlocks: clears both Admin locks and temporary lockouts after wrong passwords.</summary>
    public async Task UnlockAsync(int employeeId)
    {
        var (e, u) = await TargetAsync(employeeId);
        if (u == null) return;
        var before = await StateOfAsync(e.Email!);
        await users.SetLockoutEndDateAsync(u, null);
        await users.ResetAccessFailedCountAsync(u);
        await LogAsync(e.Id, before, (await StateOfAsync(e.Email!)));
    }

    private async Task<(Employee E, AppUser? U)> TargetAsync(int employeeId)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == employeeId)
                ?? throw new InvalidOperationException("Không tìm thấy nhân viên");
        if (string.IsNullOrEmpty(e.Email)) throw new InvalidOperationException("Nhân viên chưa có email");
        return (e, await users.FindByEmailAsync(e.Email));
    }

    private async Task<string> StateOfAsync(string email)
    {
        var u = await users.FindByEmailAsync(email.Trim().ToLowerInvariant());
        var now = time.GetUtcNow();
        return StateText(u == null ? AccountState.NoCode
            : IsDisabled(u) ? AccountState.Disabled
            : u.LockoutEnd > now ? AccountState.TempLocked
            : u.PasswordHash != null || (await users.GetLoginsAsync(u)).Count > 0 ? AccountState.Active
            : u.ActivationCodeHash == null ? AccountState.NoCode
            : u.ActivationExpires < now ? AccountState.Expired
            : AccountState.Pending);
    }

    private async Task LogAsync(int employeeId, string before, string after)
    {
        db.EmployeeHistory.Add(new EmployeeHistory
        {
            Id = Guid.NewGuid(), EmployeeId = employeeId, At = time.GetUtcNow(), ByEmp = access.MeEmp(), Action = "account",
            Changes = JsonSerializer.Serialize(new[] { new[] { "Tài khoản", before, after } }, Json),
        });
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyDictionary<int, string>> AccountStatesAsync() =>
        (await AccountsAsync()).ToDictionary(r => r.EmpId, r => StateText(r.State));
}
