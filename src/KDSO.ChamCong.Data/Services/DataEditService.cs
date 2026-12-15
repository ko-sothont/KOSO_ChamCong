using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KDSO.ChamCong.Core.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>Switch for direct database editing ("DataEditor:AllowEdit" in appsettings).</summary>
public sealed record DataEditOptions(bool AllowEdit);

public sealed record EditColumn(string Name, string SqlType, bool Nullable, bool IsKey, bool ReadOnly, bool HasDefault, int MaxLength);

/// <summary>
/// Direct row edits for Admin in the "Dữ liệu" tab. Every insert / update / delete is written to
/// <c>data_edits</c> in the same transaction (who, when, row key, old → new). Login accounts,
/// secret columns, identity and computed columns are never editable. Values are always SQL parameters;
/// table and column names come only from the whitelist and the catalog.
/// </summary>
public sealed class DataEditService(AppDbContext db, AccessService access, ChangeNotifier notifier, DataEditOptions options)
{
    /// <summary>Tables that can be edited: the ERD tables (not login accounts, not the edit log itself).</summary>
    public static readonly string[] Editable = AppDbContext.ErdTables;

    private static readonly Regex Secret = new("hash|stamp|token|secret|salt|password", RegexOptions.IgnoreCase);
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public bool Enabled => options.AllowEdit;

    public bool CanEdit(string table) => options.AllowEdit && Editable.Contains(table);

    public async Task<IReadOnlyList<EditColumn>> ColumnsAsync(string table)
    {
        await DemandAsync(table);
        return await ReadColumnsAsync(table);
    }

    public async Task UpdateAsync(string table, IReadOnlyDictionary<string, string?> key, IReadOnlyDictionary<string, string?> values)
    {
        await DemandAsync(table);
        var cols = await ReadColumnsAsync(table);
        var keys = KeyColumns(cols);
        var set = values.Where(v => cols.Any(c => c.Name == v.Key && !c.IsKey && !c.ReadOnly)).ToList();
        if (set.Count == 0) throw new InvalidOperationException("Không có trường nào để lưu");

        await InTransactionAsync(async (conn, tx) =>
        {
            var old = await ReadRowAsync(conn, tx, table, cols, keys, key)
                ?? throw new InvalidOperationException("Dòng này không còn trong database (có thể đã bị xoá)");
            var changes = new List<string?[]>();
            foreach (var (name, text) in set)
            {
                var was = old.GetValueOrDefault(name);
                var now = Normalize(cols.First(c => c.Name == name), text);
                if (was != now) changes.Add([name, was, now]);
            }
            if (changes.Count == 0) return null;
            await using var cmd = Cmd(conn, tx);
            var assigns = changes.Select((c, i) => { Add(cmd, $"@v{i}", cols.First(x => x.Name == c[0]), c[2]); return $"[{c[0]}] = @v{i}"; });
            cmd.CommandText = $"UPDATE [{table}] SET {string.Join(", ", assigns)} WHERE {Where(cmd, cols, keys, key)}";
            if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Không tìm thấy đúng một dòng để sửa");
            return ("update", KeyText(keys, key), changes);
        }, table);
    }

    public async Task InsertAsync(string table, IReadOnlyDictionary<string, string?> values)
    {
        await DemandAsync(table);
        var cols = await ReadColumnsAsync(table);
        var keys = KeyColumns(cols);
        var row = new Dictionary<string, string?>();
        foreach (var c in cols.Where(c => !c.ReadOnly))
        {
            var text = values.GetValueOrDefault(c.Name);
            if (string.IsNullOrEmpty(text) && c.IsKey && c.SqlType == "uniqueidentifier") text = Guid.NewGuid().ToString();
            if (string.IsNullOrEmpty(text) && c.HasDefault) continue; // let the database fill it
            if (string.IsNullOrEmpty(text) && c.IsKey) throw new InvalidOperationException($"Cần nhập khoá chính {c.Name}");
            row[c.Name] = Normalize(c, text);
        }

        await InTransactionAsync(async (conn, tx) =>
        {
            await using var cmd = Cmd(conn, tx);
            var names = row.Keys.ToList();
            for (var i = 0; i < names.Count; i++) Add(cmd, $"@v{i}", cols.First(c => c.Name == names[i]), row[names[i]]);
            cmd.CommandText = $"INSERT INTO [{table}] ({string.Join(", ", names.Select(n => $"[{n}]"))}) VALUES ({string.Join(", ", names.Select((_, i) => $"@v{i}"))})";
            await cmd.ExecuteNonQueryAsync();
            var changes = row.Select(kv => new[] { kv.Key, null, kv.Value }).ToList();
            return ("insert", KeyText(keys, row), changes);
        }, table);
    }

    public async Task DeleteAsync(string table, IReadOnlyDictionary<string, string?> key)
    {
        await DemandAsync(table);
        var cols = await ReadColumnsAsync(table);
        var keys = KeyColumns(cols);
        await InTransactionAsync(async (conn, tx) =>
        {
            var old = await ReadRowAsync(conn, tx, table, cols, keys, key)
                ?? throw new InvalidOperationException("Dòng này không còn trong database (có thể đã bị xoá)");
            await using var cmd = Cmd(conn, tx);
            cmd.CommandText = $"DELETE FROM [{table}] WHERE {Where(cmd, cols, keys, key)}";
            if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Không tìm thấy đúng một dòng để xoá");
            var changes = old.Select(kv => new[] { kv.Key, kv.Value, null }).ToList();
            return ("delete", KeyText(keys, key), changes);
        }, table);
    }

    // ---- internals ----

    private async Task InTransactionAsync(Func<DbConnection, DbTransaction, Task<(string Action, string Key, List<string?[]> Changes)?>> work, string table)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            var res = await work(conn, tx);
            if (res is not { } r) { await tx.RollbackAsync(); return; }
            await using var log = Cmd(conn, tx);
            log.CommandText = "INSERT INTO [data_edits] ([id], [at], [by_emp], [by_email], [table_name], [row_key], [action], [changes]) VALUES (@id, SYSDATETIMEOFFSET(), @by, @mail, @t, @k, @a, @c)";
            Param(log, "@id", Guid.NewGuid());
            Param(log, "@by", (object?)access.MeEmp() ?? DBNull.Value);
            Param(log, "@mail", (object?)access.Email ?? DBNull.Value);
            Param(log, "@t", table);
            Param(log, "@k", r.Key.Length > 400 ? r.Key[..400] : r.Key);
            Param(log, "@a", r.Action);
            Param(log, "@c", JsonSerializer.Serialize(r.Changes, Json));
            await log.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }
        catch (SqlException ex)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(Explain(ex));
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
        // Open pages reload; employees also refreshes permissions and tabs.
        notifier.Publish(new ChangeEvent(table, null, null));
        if (table is "users" or "employee_profiles" or "employee_pauses" or "owners" or "members") notifier.Publish(new ChangeEvent("employees", null, null));
    }

    private static string Explain(SqlException ex) => ex.Number switch
    {
        547 => "Không lưu được: dữ liệu vi phạm ràng buộc của database (liên kết tới bảng khác hoặc giá trị không hợp lệ). Chi tiết: " + ex.Message,
        2627 or 2601 => "Không lưu được: đã có dòng với khoá này. Chi tiết: " + ex.Message,
        515 => "Không lưu được: còn trường bắt buộc đang để trống. Chi tiết: " + ex.Message,
        8152 or 2628 => "Không lưu được: giá trị dài hơn độ dài cho phép của trường. Chi tiết: " + ex.Message,
        _ => "Không lưu được: " + ex.Message,
    };

    private async Task<Dictionary<string, string?>?> ReadRowAsync(DbConnection conn, DbTransaction tx, string table,
        IReadOnlyList<EditColumn> cols, IReadOnlyList<EditColumn> keys, IReadOnlyDictionary<string, string?> key)
    {
        await using var cmd = Cmd(conn, tx);
        var visible = cols.Where(c => !Secret.IsMatch(c.Name)).ToList();
        cmd.CommandText = $"SELECT {string.Join(", ", visible.Select(c => $"[{c.Name}]"))} FROM [{table}] WITH (UPDLOCK) WHERE {Where(cmd, cols, keys, key)}";
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        var row = new Dictionary<string, string?>();
        for (var i = 0; i < visible.Count; i++) row[visible[i].Name] = r.IsDBNull(i) ? null : Show(r.GetValue(i));
        return row;
    }

    private static string Where(DbCommand cmd, IReadOnlyList<EditColumn> cols, IReadOnlyList<EditColumn> keys, IReadOnlyDictionary<string, string?> key)
    {
        var parts = new List<string>();
        for (var i = 0; i < keys.Count; i++)
        {
            var v = key.GetValueOrDefault(keys[i].Name) ?? throw new InvalidOperationException($"Thiếu khoá {keys[i].Name}");
            Add(cmd, $"@k{i}", keys[i], v);
            parts.Add($"[{keys[i].Name}] = @k{i}");
        }
        return string.Join(" AND ", parts);
    }

    private static IReadOnlyList<EditColumn> KeyColumns(IReadOnlyList<EditColumn> cols)
    {
        var keys = cols.Where(c => c.IsKey).ToList();
        if (keys.Count == 0) throw new InvalidOperationException("Bảng không có khoá chính, không sửa được");
        return keys;
    }

    private static string KeyText(IReadOnlyList<EditColumn> keys, IReadOnlyDictionary<string, string?> row) =>
        string.Join("; ", keys.Select(k => $"{k.Name}={row.GetValueOrDefault(k.Name)}"));

    /// <summary>Parses the text the user typed into the canonical display form (same as the viewer shows).</summary>
    private static string? Normalize(EditColumn c, string? text)
    {
        if (text == null) return null;
        var t = text.Trim();
        if (t.Length == 0 && c.Nullable && c.SqlType != "nvarchar" && !c.SqlType.StartsWith("nvarchar")) return null;
        try
        {
            return Show(Parse(c, t));
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"Giá trị \"{t}\" không đúng kiểu của trường {c.Name} ({Hint(c.SqlType)})");
        }
        catch (OverflowException)
        {
            throw new InvalidOperationException($"Giá trị \"{t}\" quá lớn cho trường {c.Name}");
        }
    }

    private static object Parse(EditColumn c, string t)
    {
        var inv = CultureInfo.InvariantCulture;
        var type = c.SqlType.Split('(')[0];
        return type switch
        {
            "int" => int.Parse(t, inv),
            "smallint" => short.Parse(t, inv),
            "tinyint" => byte.Parse(t, inv),
            "bigint" => long.Parse(t, inv),
            "decimal" or "numeric" => decimal.Parse(t.Replace(',', '.'), NumberStyles.Number, inv),
            "float" => double.Parse(t.Replace(',', '.'), inv),
            "bit" => t is "1" or "true" or "True" or "có" or "Có" ? true : t is "0" or "false" or "False" or "không" or "Không" ? false : throw new FormatException(),
            "date" => DateTime.ParseExact(t, ["yyyy-MM-dd", "dd/MM/yyyy"], inv, DateTimeStyles.None).Date,
            "time" => TimeSpan.ParseExact(t, [@"hh\:mm", @"hh\:mm\:ss", @"h\:mm"], inv),
            "datetimeoffset" => new DateTimeOffset(DateTime.ParseExact(t, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm"], inv, DateTimeStyles.None), Vn),
            "datetime2" or "datetime" => DateTime.ParseExact(t, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd"], inv, DateTimeStyles.None),
            "uniqueidentifier" => Guid.Parse(t),
            _ => c.MaxLength > 0 && t.Length > c.MaxLength ? throw new InvalidOperationException($"Trường {c.Name} tối đa {c.MaxLength} ký tự") : t,
        };
    }

    private static string Hint(string sqlType) => sqlType.Split('(')[0] switch
    {
        "date" => "ngày dạng 2026-12-31",
        "time" => "giờ dạng 08:30",
        "datetimeoffset" or "datetime2" or "datetime" => "ngày giờ dạng 2026-12-31 08:30",
        "bit" => "1 hoặc 0",
        "uniqueidentifier" => "mã GUID",
        "int" or "smallint" or "tinyint" or "bigint" => "số nguyên",
        "decimal" or "numeric" or "float" => "số, dấu chấm thập phân",
        var t => t,
    };

    /// <summary>Same formatting as DataBrowserService so that viewer values round-trip.</summary>
    private static string Show(object v) => v switch
    {
        DateTime d when d.TimeOfDay == TimeSpan.Zero => d.ToString("yyyy-MM-dd"),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss"),
        DateTimeOffset o => o.ToOffset(Vn).ToString("yyyy-MM-dd HH:mm:ss"),
        TimeSpan t => t.ToString(@"hh\:mm"),
        bool b => b ? "1" : "0",
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    private static void Add(DbCommand cmd, string name, EditColumn c, string? text) =>
        Param(cmd, name, text == null ? DBNull.Value : Parse(c, text));

    private static void Param(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }

    private static DbCommand Cmd(DbConnection conn, DbTransaction tx)
    {
        var c = conn.CreateCommand();
        c.Transaction = tx;
        return c;
    }

    private async Task<IReadOnlyList<EditColumn>> ReadColumnsAsync(string table)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable,
                   CAST(CASE WHEN c.is_identity = 1 OR c.is_computed = 1 OR t.name IN ('timestamp','rowversion') THEN 1 ELSE 0 END AS bit),
                   CAST(CASE WHEN c.default_object_id <> 0 THEN 1 ELSE 0 END AS bit),
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                                           WHERE i.object_id = c.object_id AND i.is_primary_key = 1 AND ic.column_id = c.column_id) THEN 1 ELSE 0 END AS bit)
            FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(@t)
            ORDER BY c.column_id
            """;
        Param(cmd, "@t", table);
        var list = new List<EditColumn>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var name = r.GetString(0);
            var type = r.GetString(1);
            var len = r.GetInt16(2);
            var chars = type is "nvarchar" or "nchar" ? (len < 0 ? -1 : len / 2) : len;
            var sqlType = type switch
            {
                "nvarchar" or "nchar" or "varchar" or "char" => $"{type}({(chars < 0 ? "max" : chars.ToString())})",
                "decimal" or "numeric" => $"{type}({r.GetByte(3)},{r.GetByte(4)})",
                _ => type,
            };
            var secret = Secret.IsMatch(name);
            list.Add(new EditColumn(name, sqlType, r.GetBoolean(5), r.GetBoolean(8), r.GetBoolean(6) || secret, r.GetBoolean(7), chars));
        }
        return list;
    }

    private async Task DemandAsync(string table)
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
        if (!options.AllowEdit) throw new InvalidOperationException("Chức năng sửa dữ liệu đang tắt (DataEditor:AllowEdit trong appsettings)");
        if (!Editable.Contains(table)) throw new InvalidOperationException("Bảng này chỉ được xem, không được sửa");
    }
}
