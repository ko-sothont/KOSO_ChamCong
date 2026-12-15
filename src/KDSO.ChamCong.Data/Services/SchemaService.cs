using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

public sealed record ColumnInfo(
    string Name, string SqlType, string Meaning, bool Nullable, bool IsKey, string? Default,
    string? RefTable, string? RefColumn, bool Json);

public sealed record RelationInfo(string Name, string FromTable, string FromColumns, string ToTable, string ToColumns, string OnDelete);

public sealed record TableSchema(
    string Name, string Description, IReadOnlyList<ColumnInfo> Columns,
    IReadOnlyList<RelationInfo> Outgoing, IReadOnlyList<RelationInfo> Incoming,
    IReadOnlyList<string> Checks, IReadOnlyList<string> Indexes);

/// <summary>
/// Live database structure for the "Dữ liệu" tab, read from SQL Server catalog views
/// (columns, types, keys, foreign keys, check constraints, indexes). Admin only.
/// </summary>
public sealed class SchemaService(AppDbContext db, AccessService access)
{
    /// <summary>What each table stores, in Vietnamese.</summary>
    public static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
    {
        ["company_settings"] = "Cấu hình công ty (một dòng): giờ ca, nghỉ trưa, đi muộn, Thứ Bảy, OT, hạn gửi/chốt, ngày lễ, danh mục.",
        ["leave_types"] = "Danh mục loại nghỉ (Phép năm, Nghỉ ốm…): ký hiệu, có lương hay không, số ngày tối đa.",
        ["owners"] = "Email của người quản trị cao nhất (Owner).",
        ["users"] = "Người dùng (giống ERD module cũ): họ, tên, email, quyền Admin, trạng thái (1 đang dùng, 3 khoá).",
        ["employee_profiles"] = "Hồ sơ nhân viên (riêng chấm công): mã NV, chức danh, quản lý trực tiếp, hợp đồng, Quản lý chung / PM, ngày nghỉ việc.",
        ["roles"] = "Vai trò (giống ERD module cũ): có sẵn \"Quản lý dự án\".",
        ["group_users"] = "Nhóm người dùng (giống ERD module cũ). Chưa dùng trong chấm công.",
        ["employee_pauses"] = "Các đợt tạm nghỉ (thai sản…) của nhân viên, có từ ngày – đến ngày.",
        ["employee_history"] = "Lịch sử sửa hồ sơ nhân viên: ai sửa, lúc nào, trường nào cũ → mới.",
        ["projects"] = "Dự án (giống ERD module cũ): mã (identifier), tên, PM chính.",
        ["project_profiles"] = "Phần riêng chấm công của dự án: khách hàng, ngân sách giờ, trạng thái.",
        ["members"] = "Thành viên dự án (giống ERD module cũ): người nắm chính là dòng có vai trò Quản lý dự án.",
        ["tasks"] = "Công việc (thẻ Kanban): dự án, giai đoạn, hạn, ưu tiên, checklist.",
        ["task_assignees"] = "Bảng nối: người được giao từng công việc.",
        ["attendance"] = "Chấm công mỗi người mỗi ngày: giờ vào/ra, trạng thái nghỉ, cách tính OT.",
        ["attendance_adjustments"] = "Nhật ký sửa giờ công: ai sửa, giờ cũ → mới, lý do.",
        ["time_allocations"] = "Phân bổ giờ làm của một ngày cho dự án / việc nội bộ.",
        ["ot_requests"] = "Lệnh tăng ca (OT): ngày, giờ từ – đến, người duyệt, trạng thái.",
        ["leave_requests"] = "Đơn nghỉ: loại nghỉ, từ – đến ngày, số ngày, người duyệt, trạng thái.",
        ["group_feed"] = "Tin nhắn Group Off (đơn nghỉ được duyệt / thu hồi).",
        ["notifications"] = "Thông báo cá nhân (chuông): gửi cho ai, nội dung, đã đọc chưa.",
        ["ot_feed"] = "Dòng thời gian Group OT: gửi đơn, duyệt, từ chối.",
        ["month_submissions"] = "Nhân viên gửi bảng công tháng (hoặc hệ thống tự gửi).",
        ["month_closes"] = "Tháng đã chốt công: ai chốt, lúc nào.",
        ["month_close_rows"] = "Số công đã chốt (đóng băng) của từng người: căn cứ tính lương.",
        ["month_close_history"] = "Lịch sử điều chỉnh số đã chốt và nhật ký gửi / mở lại.",
        ["month_reopens"] = "Admin mở lại tháng cho một nhân viên đến hạn nào.",
        ["data_edits"] = "Nhật ký sửa trực tiếp ở tab Dữ liệu: ai sửa, lúc nào, bảng nào, dòng nào, cũ → mới. Không thuộc ERD.",
        ["AspNetUsers"] = "Tài khoản đăng nhập (email, mật khẩu đã mã hoá, mã kích hoạt). Không thuộc ERD.",
    };

    private static readonly HashSet<string> JsonText = new(StringComparer.OrdinalIgnoreCase)
        { "snapshot", "changes", "staff_edits", "staff_edit", "checklist" };

    public async Task<IReadOnlyList<RelationInfo>> RelationsAsync()
    {
        await DemandAsync();
        return await ReadRelationsAsync(null);
    }

    public async Task<TableSchema> TableAsync(string table)
    {
        await DemandAsync();
        if (!DataBrowserService.Tables.Contains(table)) throw new InvalidOperationException("Bảng không hợp lệ");
        var rels = await ReadRelationsAsync(table);
        var outgoing = rels.Where(r => r.FromTable == table).ToList();
        var jsonProps = JsonColumns(table);

        var cols = new List<ColumnInfo>();
        await QueryAsync("""
            SELECT c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity,
                   dc.definition,
                   CASE WHEN EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                                     WHERE i.object_id = c.object_id AND i.is_primary_key = 1 AND ic.column_id = c.column_id) THEN 1 ELSE 0 END
            FROM sys.columns c
            JOIN sys.types t ON t.user_type_id = c.user_type_id
            LEFT JOIN sys.default_constraints dc ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
            WHERE c.object_id = OBJECT_ID(@t)
            ORDER BY c.column_id
            """, table, r =>
        {
            var name = r.GetString(0);
            var type = SqlType(r.GetString(1), r.GetInt16(2), r.GetByte(3), r.GetByte(4));
            var fk = outgoing.FirstOrDefault(x => x.FromColumns.Split(", ").Contains(name));
            var json = jsonProps.Contains(name) || (JsonText.Contains(name) && type.StartsWith("nvarchar"));
            cols.Add(new ColumnInfo(name, type + (r.GetBoolean(6) ? " identity" : ""), Meaning(r.GetString(1), json),
                r.GetBoolean(5), r.GetInt32(8) == 1, r.IsDBNull(7) ? null : r.GetString(7).Trim('(', ')'),
                fk?.ToTable, fk == null ? null : RefColumn(fk, name), json));
        });

        var checks = new List<string>();
        await QueryAsync("SELECT name, definition FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(@t) ORDER BY name", table,
            r => checks.Add($"{r.GetString(0)}: {r.GetString(1)}"));

        var idx = new List<string>();
        await QueryAsync("""
            SELECT i.name, i.is_unique, i.is_primary_key,
                   STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal)
            FROM sys.indexes i
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID(@t) AND i.name IS NOT NULL
            GROUP BY i.name, i.is_unique, i.is_primary_key
            ORDER BY i.is_primary_key DESC, i.name
            """, table, r => idx.Add($"{(r.GetBoolean(2) ? "Khoá chính" : r.GetBoolean(1) ? "Duy nhất" : "Chỉ mục")} ({r.GetString(3)}): {r.GetString(0)}"));

        return new TableSchema(table, Descriptions.GetValueOrDefault(table, ""), cols, outgoing,
            rels.Where(r => r.ToTable == table).ToList(), checks, idx);
    }

    private static string RefColumn(RelationInfo fk, string col)
    {
        var from = fk.FromColumns.Split(", ");
        var to = fk.ToColumns.Split(", ");
        var i = Array.IndexOf(from, col);
        return i >= 0 && i < to.Length ? to[i] : fk.ToColumns;
    }

    private async Task<List<RelationInfo>> ReadRelationsAsync(string? table)
    {
        var list = new List<RelationInfo>();
        await QueryAsync("""
            SELECT fk.name, OBJECT_NAME(fk.parent_object_id), OBJECT_NAME(fk.referenced_object_id),
                   STRING_AGG(pc.name, ', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id),
                   STRING_AGG(rc.name, ', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id),
                   fk.delete_referential_action_desc
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
            JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
            JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
            WHERE @t IS NULL OR fk.parent_object_id = OBJECT_ID(@t) OR fk.referenced_object_id = OBJECT_ID(@t)
            GROUP BY fk.name, fk.parent_object_id, fk.referenced_object_id, fk.delete_referential_action_desc
            ORDER BY OBJECT_NAME(fk.parent_object_id), fk.name
            """, table, r => list.Add(new RelationInfo(r.GetString(0), r.GetString(1), r.GetString(3), r.GetString(2), r.GetString(4),
            r.GetString(5) switch { "CASCADE" => "xoá theo", "SET_NULL" => "đặt trống", _ => "chặn xoá" })));
        return list.Where(r => DataBrowserService.Tables.Contains(r.FromTable) && DataBrowserService.Tables.Contains(r.ToTable)).ToList();
    }

    /// <summary>Columns mapped from List&lt;T&gt; properties (stored as JSON text).</summary>
    private HashSet<string> JsonColumns(string table)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in db.Model.GetEntityTypes().Where(e => e.GetTableName() == table))
            foreach (var p in e.GetProperties())
                if (p.ClrType.IsGenericType && p.ClrType.GetGenericTypeDefinition() == typeof(List<>))
                    set.Add(p.GetColumnName());
        return set;
    }

    private static string SqlType(string t, short len, byte prec, byte scale) => t switch
    {
        "nvarchar" or "nchar" => $"{t}({(len < 0 ? "max" : (len / 2).ToString())})",
        "varchar" or "char" or "varbinary" => $"{t}({(len < 0 ? "max" : len.ToString())})",
        "decimal" or "numeric" => $"{t}({prec},{scale})",
        _ => t,
    };

    /// <summary>Plain-Vietnamese meaning of a storage type.</summary>
    private static string Meaning(string t, bool json) => json ? "Danh sách / đối tượng lưu dạng chữ JSON" : t switch
    {
        "nvarchar" or "nchar" or "varchar" or "char" => "Chữ",
        "int" or "smallint" or "bigint" or "tinyint" => "Số nguyên",
        "decimal" or "numeric" => "Số thập phân (giờ, ngày công)",
        "bit" => "Có / không (1 / 0)",
        "date" => "Ngày (không có giờ)",
        "time" => "Giờ:phút trong ngày",
        "datetimeoffset" => "Thời điểm (lưu UTC, hiển thị giờ Việt Nam)",
        "datetime2" or "datetime" => "Ngày giờ",
        "uniqueidentifier" => "Mã GUID (mã ngẫu nhiên duy nhất)",
        _ => t,
    };

    private async Task QueryAsync(string sql, string? table, Action<DbDataReader> row)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var p = cmd.CreateParameter();
        p.ParameterName = "@t";
        p.Value = (object?)table ?? DBNull.Value;
        p.DbType = DbType.String;
        cmd.Parameters.Add(p);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) row(r);
    }

    private async Task DemandAsync()
    {
        await access.LoadAsync();
        access.Demand(access.IsAdmin(), "Chỉ Admin mới thực hiện được thao tác này");
    }
}
