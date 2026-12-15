using KDSO.ChamCong.Data;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Tests;

/// <summary>
/// Tests seed people and projects with fixed ids taken from their codes (NV003 → users.id 3, DA001 → projects.id 1),
/// so assertions stay readable. Inserting an explicit value into an identity column needs IDENTITY_INSERT.
/// </summary>
internal static class TestIds
{
    public static int E(string code) => int.Parse(code.Substring(2));

    /// <summary>Code → id for every user (NV…) and project (DA…, MP…) in the database, e.g. after an import.</summary>
    public static async Task<Func<string, int>> CodesAsync(this AppDbContext db)
    {
        var map = await db.Employees.ToDictionaryAsync(e => e.Code, e => e.Id);
        foreach (var p in await db.Projects.Select(p => new { p.Code, p.Id }).ToListAsync()) map[p.Code] = p.Id;
        return code => map.TryGetValue(code, out var id) ? id : throw new KeyNotFoundException(code);
    }

    /// <summary>SaveChanges with IDENTITY_INSERT on for <paramref name="table"/> (one table at a time).</summary>
    public static async Task SaveWithIdsAsync(this AppDbContext db, string table)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT [{table}] ON");
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT [{table}] OFF");
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
