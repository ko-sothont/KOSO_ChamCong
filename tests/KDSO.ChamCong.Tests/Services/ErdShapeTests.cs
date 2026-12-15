using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>users / projects tables have the old module's ERD shape (docs/erd/ERD-website.html).</summary>
public sealed class ErdShapeTests : IAsyncLifetime
{
    private readonly string _cs = $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_erd_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_cs).Options);

    public async Task InitializeAsync() { await using var db = Db(); await db.Database.MigrateAsync(); }
    public async Task DisposeAsync() { await using var db = Db(); await db.Database.EnsureDeletedAsync(); }

    private static readonly Dictionary<string, string[]> Shared = new()
    {
        ["users"] = ["id", "admin", "first_login", "firstname", "force_password_change", "last_login_on", "lastname", "login",
            "login_normalized", "mail", "mail_normalized", "security_stamp", "status", "type", "hashed_password", "salt",
            "password_type", "password_set_at"],
        ["group_users"] = ["id", "group_id", "user_id"],
        ["roles"] = ["id", "builtin", "created_at", "name", "permissions", "position", "type", "updated_at"],
        ["projects"] = ["id", "project_group_id", "active", "created_at", "description", "identifier", "name", "enabled_modules",
            "enabled_types", "parent_id", "public", "settings", "status_code", "status_explanation", "templated", "updated_at",
            "workspace_type", "wp_sequence_counter", "start_date", "end_date", "manager_id", "progress_mode", "done_ratio",
            "done_ratio_updated_at", "rfi_sequence_counter"],
        ["members"] = ["id", "created_at", "entity_id", "entity_type", "project_id", "updated_at", "user_id", "role_id", "inherited_from"],
    };

    private async Task<List<string>> Strings(string sql)
    {
        await using var db = Db();
        return await db.Database.SqlQueryRaw<string>(sql).ToListAsync();
    }

    [Fact]
    public async Task Shared_tables_match_the_old_module_erd()
    {
        foreach (var (table, cols) in Shared)
        {
            var actual = await Strings($"select COLUMN_NAME as [Value] from INFORMATION_SCHEMA.COLUMNS where TABLE_NAME = '{table}'");
            Assert.Equal(cols.OrderBy(c => c), actual.OrderBy(c => c));
            var idType = await Strings($"select DATA_TYPE as [Value] from INFORMATION_SCHEMA.COLUMNS where TABLE_NAME = '{table}' and COLUMN_NAME = 'id'");
            Assert.Equal("int", Assert.Single(idType));
            var identity = await Strings($"select cast(COLUMNPROPERTY(OBJECT_ID('{table}'), 'id', 'IsIdentity') as nvarchar) as [Value]");
            Assert.Equal("1", Assert.Single(identity));
        }
        foreach (var (table, col) in new[] { ("users", "login_normalized"), ("users", "mail_normalized"), ("projects", "identifier"), ("roles", "name") })
        {
            var unique = await Strings($@"select i.name as [Value] from sys.indexes i
                join sys.index_columns ic on ic.object_id = i.object_id and ic.index_id = i.index_id
                join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id
                where i.object_id = OBJECT_ID('{table}') and i.is_unique = 1 and c.name = '{col}'");
            Assert.NotEmpty(unique);
        }
        var gone = await Strings("select TABLE_NAME as [Value] from INFORMATION_SCHEMA.TABLES where TABLE_NAME in ('employees','employee_exits','project_managers','project_groups')");
        Assert.Empty(gone);
        var fk = await Strings("select DATA_TYPE as [Value] from INFORMATION_SCHEMA.COLUMNS where TABLE_NAME = 'attendance' and COLUMN_NAME = 'user_id'");
        Assert.Equal("int", Assert.Single(fk));
    }

    [Fact]
    public async Task Foreign_keys_point_to_users_and_projects_not_profile_tables()
    {
        // Old-module users without a profile row must still be usable as members / actors.
        var targets = await Strings("select distinct object_name(f.referenced_object_id) as [Value] from sys.foreign_keys f where object_name(f.parent_object_id) not in ('employee_profiles','project_profiles')");
        Assert.DoesNotContain("employee_profiles", targets);
        Assert.DoesNotContain("project_profiles", targets);
        Assert.Contains("users", targets);
        Assert.Contains("projects", targets);
        var mgr = await Strings("select object_name(f.referenced_object_id) as [Value] from sys.foreign_keys f join sys.foreign_key_columns c on c.constraint_object_id = f.object_id where col_name(c.parent_object_id, c.parent_column_id) = 'manager_user_id'");
        Assert.Equal(["users"], mgr);
        var ck = await Strings("select name as [Value] from sys.check_constraints where object_name(parent_object_id) = 'project_profiles'");
        Assert.Contains("ck_project_profiles_status", ck);
    }

    [Fact]
    public async Task Project_manager_role_is_seeded()
    {
        await using var db = Db();
        var r = await db.MemberRoles.SingleAsync(x => x.Id == AppRoles.ProjectManager);
        Assert.Equal("Quản lý dự án", r.Name);
        Assert.Equal(1, r.Builtin);
    }

    [Fact]
    public void Name_split_and_join()
    {
        var e = new Employee { Name = "Nguyễn Văn An" };
        Assert.Equal("Nguyễn Văn", e.Lastname);
        Assert.Equal("An", e.Firstname);
        Assert.Equal("Nguyễn Văn An", e.Name);
        e.Name = "An";
        Assert.Equal("", e.Lastname);
        Assert.Equal("An", e.Name);
    }
}
