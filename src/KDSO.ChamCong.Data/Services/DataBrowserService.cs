using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed record TableInfo(string Name, long Rows);

public sealed record TablePage(string Name, IReadOnlyList<string> Columns, IReadOnlyList<string?[]> Rows, long Total, int HiddenColumns);

/// <summary>
/// Read-only database viewer for Admin (tab "Dữ liệu"). Only whitelisted tables; secret columns
/// (password hashes, stamps, tokens, activation codes) are never returned.
/// </summary>
public sealed class DataBrowserService(AppDbContext db, AccessService access)
{
    public const int PageSize = 100;

    /// <summary>The ERD tables plus the login accounts table.</summary>
    public static readonly string[] Tables = [.. AppDbContext.ErdTables, "data_edits", "AspNetUsers"];

    private static readonly Regex Secret = new("hash|stamp|token|secret|salt|password", RegexOptions.IgnoreCase);

    public async Task<IReadOnlyList<TableInfo>> TablesAsync()
    {
        await DemandAsync();
        var list = new List<TableInfo>();
        foreach (var t in Tables)
            list.Add(new TableInfo(t, await ScalarAsync($"SELECT COUNT_BIG(*) FROM [{t}]")));
        return list;
    }

    public async Task<TablePage> PageAsync(string table, int page)
    {
        await DemandAsync();
        if (!Tables.Contains(table)) throw new InvalidOperationException("Bảng không hợp lệ");
        var total = await ScalarAsync($"SELECT COUNT_BIG(*) FROM [{table}]");
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        // Table name comes from the whitelist above; paging values are integers.
        cmd.CommandText = $"SELECT * FROM [{table}] ORDER BY {(table == "data_edits" ? "[at] DESC" : "1")} OFFSET {Math.Max(page, 0) * PageSize} ROWS FETCH NEXT {PageSize} ROWS ONLY";
        await using var r = await cmd.ExecuteReaderAsync();
        var keep = Enumerable.Range(0, r.FieldCount).Where(i => !Secret.IsMatch(r.GetName(i))).ToArray();
        var cols = keep.Select(r.GetName).ToList();
        var rows = new List<string?[]>();
        while (await r.ReadAsync())
            rows.Add(keep.Select(i => r.IsDBNull(i) ? null : Show(r.GetValue(i))).ToArray());
        return new TablePage(table, cols, rows, total, r.FieldCount - keep.Length);
    }

    private static string Show(object v) => v switch
    {
        DateTime d when d.TimeOfDay == TimeSpan.Zero => d.ToString("yyyy-MM-dd"),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss"),
        DateTimeOffset o => o.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss"),
        TimeSpan t => t.ToString(@"hh\:mm"),
        bool b => b ? "1" : "0",
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    private async Task<long> ScalarAsync(string sql)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    private async Task DemandAsync()
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
    }
}
