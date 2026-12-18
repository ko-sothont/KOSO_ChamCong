using System.Security.Claims;
using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using KDSO.ChamCong.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>Throwaway LocalDB database with a small company: Admin, Việt (general manager), B (PM) with A and C.</summary>
public sealed class OrgDbFixture : IAsyncLifetime
{
    /// <summary>Fixed users.id per code (inserted with IDENTITY_INSERT).</summary>
    public static readonly Dictionary<string, int> I = new() { ["NV001"] = 1, ["VIET"] = 2, ["NVB"] = 3, ["NVA"] = 4, ["NVC"] = 5 };

    public string Cs { get; } =
        $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_Org_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Cs).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewDb();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        var i = 0;
        Employee E(string id, string name, string? mgr, bool admin = false, bool gm = false, bool pm = false) => new()
        {
            Id = I[id], Code = id, Name = name, Email = id.ToLowerInvariant() + "@test.local", ManagerId = mgr == null ? null : I[mgr], IsAdmin = admin, IsGm = gm, IsPm = pm,
            Sort = ++i, JoinDate = new DateTime(2025, 1, 1),
        };
        db.Employees.AddRange(
            E("NV001", "Quản trị", null, admin: true),
            E("VIET", "Trần Việt", null, gm: true),
            E("NVB", "Lê Văn B", null, pm: true),
            E("NVA", "Nguyễn Văn A", "NVB"),
            E("NVC", "Phạm Thị C", "NVB"));
        await db.SaveWithIdsAsync("users");
        db.Attendance.Add(new Attendance { EmployeeId = I["NVA"], WorkDate = new DateTime(2026, 12, 1), CheckIn = new(8, 0, 0), CheckOut = new(17, 30, 0) });
        db.Attendance.Add(new Attendance { EmployeeId = I["NVC"], WorkDate = new DateTime(2026, 12, 1), CheckIn = new(8, 0, 0), CheckOut = new(17, 30, 0) });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = NewDb();
        await db.Database.EnsureDeletedAsync();
    }
}

public sealed class OrgSettingsTests(OrgDbFixture fx) : IClassFixture<OrgDbFixture>
{
    private static Dictionary<string, int> I => OrgDbFixture.I;

    private sealed class User(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private sealed record Ctx(AccessService Access, EmployeeService Emps, SettingsService Settings, AttendanceService Att);

    private Ctx As(string empId)
    {
        var clock = new VnClock(new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero)));
        var access = new AccessService(fx.NewDb(), new User(empId.ToLowerInvariant() + "@test.local"), clock);
        var notifier = new ChangeNotifier();
        return new Ctx(access, new EmployeeService(fx.NewDb(), access, notifier), new SettingsService(fx.NewDb(), access, notifier),
            new AttendanceService(fx.NewDb(), access, notifier));
    }

    private static readonly int[] AllIds = [.. OrgDbFixture.I.Values];

    [Fact]
    public async Task C3_general_manager_sees_everyone_and_full_tabs()
    {
        var v = As("VIET");
        await v.Access.LoadAsync();
        Assert.True(v.Access.IsSenior());
        Assert.True(v.Access.Full());
        Assert.False(v.Access.IsAdmin());
        Assert.Equal(AllIds.Order(), v.Access.VisibleEmployees().Select(e => e.Id).Order());
        Assert.All(AllIds, id => Assert.True(v.Access.CanViewEmp(id)));

        var tabs = Tabs.Visible(v.Access).Select(t => t.Slug).ToList();
        Assert.Equal(["tong-quan", "hom-nay", "cong-viec", "bang-cong", "nghi-phep", "tang-ca", "du-an", "to-chuc"], tabs);

        var grid = await v.Att.GetMonthAsync("2026-12");
        Assert.Equal(AllIds.Order(), grid.Rows.Select(r => r.Emp.Id).Order());
        Assert.Equal(5, (await v.Emps.OrgAsync()).Count);
    }

    [Fact]
    public async Task Staff_sees_only_self_and_no_org_tab()
    {
        var a = As("NVA");
        await a.Access.LoadAsync();
        Assert.False(a.Access.Full());
        Assert.Equal([I["NVA"]], a.Access.VisibleEmployees().Select(e => e.Id));
        Assert.DoesNotContain("to-chuc", Tabs.Visible(a.Access).Select(t => t.Slug));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => a.Emps.OrgAsync());
    }

    [Theory]
    [InlineData("VIET")]
    [InlineData("NVB")]
    [InlineData("NVA")]
    public async Task Settings_and_org_changes_are_refused_for_non_admins(string who)
    {
        var x = As(who);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => x.Settings.GetAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => x.Settings.SaveAsync(new SettingsForm { Grace = 99 }));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => x.Settings.AddLeaveTypeAsync("Nghỉ thử", null, true, false, null, false));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => x.Settings.DeleteLeaveTypeAsync("X"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => x.Settings.ExportJsonAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => x.Emps.MoveAsync(I["NVC"], EmployeeService.ToNone));
        await using var db = fx.NewDb();
        Assert.NotEqual(99, (await db.CompanySettings.FirstAsync()).GraceMin);
        Assert.Equal(I["NVB"], (await db.Employees.FindAsync(I["NVC"]))!.ManagerId);
    }

    [Fact]
    public async Task Admin_saves_settings_with_reference_clamping()
    {
        var adm = As("NV001");
        var f = SettingsForm.From(await adm.Settings.GetAsync());
        f.Grace = -3; f.OtReqDay = 10; f.OtCloseDay = 4; f.Sat = "sang";
        f.Holidays = "30/04/2027\n2027-05-01, rác; 1/9/2027\n30/04/2027";
        f.JobTitles = "  \n";
        await adm.Settings.SaveAsync(f);
        await using var db = fx.NewDb();
        var s = await db.CompanySettings.FirstAsync();
        Assert.Equal(0, s.GraceMin);
        Assert.Equal(10, s.OtReqDay);
        Assert.Equal(10, s.OtCloseDay); // close day never before request day
        Assert.Equal("sang", s.SaturdayMode);
        Assert.Equal([new DateTime(2027, 4, 30), new DateTime(2027, 5, 1), new DateTime(2027, 9, 1)], s.Holidays);
        Assert.Equal(DefaultSeed.DefaultJobTitles, s.JobTitles); // empty list keeps the old one
    }

    [Fact]
    public async Task Admin_leave_type_catalog_rules()
    {
        var adm = As("NV001");
        Assert.Equal("Đã thêm loại nghỉ Nghỉ cưới con", await adm.Settings.AddLeaveTypeAsync("Nghỉ cưới con", null, true, false, 1, false));
        var t = (await adm.Settings.LeaveTypesAsync()).Single(x => x.Name == "Nghỉ cưới con");
        Assert.Equal("T1", t.Code);
        Assert.Equal("CC", t.Symbol);
        await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Settings.AddLeaveTypeAsync("nghỉ cưới con", null, true, false, null, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Settings.AddLeaveTypeAsync("Khác nữa", "P", true, false, null, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Settings.DeleteLeaveTypeAsync("P"));
        Assert.Equal("Đã xoá loại nghỉ Nghỉ cưới con", await adm.Settings.DeleteLeaveTypeAsync("T1"));
    }

    [Fact]
    public async Task Admin_moves_in_org_chart_with_history_and_no_cycles()
    {
        var adm = As("NV001");
        await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Emps.MoveAsync(I["NVB"], "NVA")); // A is under B
        await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Emps.MoveAsync(I["NVA"], "NVA"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Emps.MoveAsync(I["NVA"], "NVB")); // already there
        try
        {
            var msg = await adm.Emps.MoveAsync(I["NVC"], "NVA");
            Assert.Equal("Phạm Thị C → báo cáo cho Nguyễn Văn A. Quyền duyệt đã cập nhật theo sơ đồ", msg);
            await using var db = fx.NewDb();
            Assert.Equal(I["NVA"], (await db.Employees.FindAsync(I["NVC"]))!.ManagerId);
            var h = await db.EmployeeHistory.Where(x => x.EmployeeId == I["NVC"] && x.Action == "org").OrderByDescending(x => x.At).FirstAsync();
            Assert.Equal(["Quản lý trực tiếp", "NVB", "NVA"], JsonSerializer.Deserialize<string[][]>(h.Changes)![0]);
        }
        finally { await adm.Emps.MoveAsync(I["NVC"], "NVB"); }
    }

    [Fact]
    public async Task Admin_moves_to_pm_level_and_general_manager_band()
    {
        var adm = As("NV001");
        try
        {
            Assert.Equal("Phạm Thị C → cấp PM. Quyền duyệt đã cập nhật theo sơ đồ", await adm.Emps.MoveAsync(I["NVC"], EmployeeService.ToPm));
            await using (var db = fx.NewDb())
            {
                var c = (await db.Employees.FindAsync(I["NVC"]))!;
                Assert.Null(c.ManagerId); Assert.True(c.IsPm); Assert.False(c.IsGm);
            }
            await adm.Emps.MoveAsync(I["NVC"], EmployeeService.ToGm);
            await adm.Access.LoadAsync(force: true);
            Assert.Contains(I["NVC"], adm.Access.Seniors());
        }
        finally { await adm.Emps.MoveAsync(I["NVC"], "NVB"); }
    }

    // DECISIONS 60: one Admin notification per month listing the birthdays, none when nobody has one.
    [Fact]
    public async Task Birthday_notice_goes_to_admin_once_a_month_only_when_someone_has_one()
    {
        await using (var db = fx.NewDb())
        {
            (await db.Employees.FindAsync(I["NVA"]))!.Dob = new DateTime(1995, 1, 9);
            (await db.Employees.FindAsync(I["NVB"]))!.Dob = new DateTime(1990, 1, 2);
            var c = (await db.Employees.FindAsync(I["NVC"]))!; c.Dob = new DateTime(1993, 1, 15); c.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        try
        {
            await using var db = fx.NewDb();
            Assert.Equal(0, await EmployeeService.NotifyBirthdaysAsync(db, new DateTime(2027, 2, 1))); // nobody in February
            Assert.Equal(1, await EmployeeService.NotifyBirthdaysAsync(db, new DateTime(2027, 1, 1)));
            Assert.Equal(0, await EmployeeService.NotifyBirthdaysAsync(db, new DateTime(2027, 1, 1))); // once
            var n = await db.Notifications.SingleAsync(x => x.Kind == "birthday");
            Assert.Null(n.ToEmp); // to Admin only
            Assert.Equal("birthday:2027-01", n.Ref);
            Assert.Equal("Tháng 1/2027 có 2 nhân viên sinh nhật: Lê Văn B (02/01), Nguyễn Văn A (09/01).", n.Text); // deleted C left out
        }
        finally
        {
            await using var db = fx.NewDb();
            foreach (var k in new[] { "NVA", "NVB", "NVC" }) { var e = (await db.Employees.FindAsync(I[k]))!; e.Dob = null; e.DeletedAt = null; }
            await db.Notifications.Where(x => x.Kind == "birthday").ExecuteDeleteAsync();
            await db.SaveChangesAsync();
        }
    }

    // DECISIONS 57: "delete" only hides the employee; data stays and the Admin can restore.
    [Fact]
    public async Task Deleting_hides_the_employee_keeps_data_and_restore_brings_them_back()
    {
        var adm = As("NV001");
        var id = I["NVC"];
        try
        {
            Assert.Equal("Phạm Thị C", await adm.Emps.DeleteAsync(id));
            await using (var db = fx.NewDb())
            {
                var row = await db.Employees.FindAsync(id);
                Assert.NotNull(row!.DeletedAt);
                Assert.Equal(I["NV001"], row.DeletedBy);
                Assert.True(await db.Attendance.AnyAsync(a => a.EmployeeId == id)); // nothing removed
            }
            var after = As("NV001");
            Assert.DoesNotContain(await after.Emps.ListAsync(), e => e.Id == id);
            Assert.Null(after.Access.Emp(id));
            Assert.Contains(await after.Emps.DeletedAsync(), e => e.Id == id);
            var c = As("NVC"); await c.Access.LoadAsync();
            Assert.Null(c.Access.MeEmp()); // signed-in session loses access
            var f = EmployeeForm.From(new Employee { Code = "NVC", Name = "Người mới" }); f.IsNew = true;
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV001").Emps.SaveAsync(f));
            Assert.Contains("đã xoá", ex.Message);

            Assert.Equal("Phạm Thị C", await As("NV001").Emps.RestoreAsync(id));
            var back = As("NV001");
            Assert.Contains(await back.Emps.ListAsync(), e => e.Id == id);
            Assert.Empty(await back.Emps.DeletedAsync());
            await using var db2 = fx.NewDb();
            Assert.Equal(["delete", "restore"], await db2.EmployeeHistory.Where(h => h.EmployeeId == id && (h.Action == "delete" || h.Action == "restore"))
                .OrderBy(h => h.At).Select(h => h.Action).ToListAsync());
        }
        finally { await As("NV001").Emps.RestoreAsync(id); }
    }

    [Fact]
    public async Task Delete_needs_admin_and_cannot_delete_yourself()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => As("VIET").Emps.DeleteAsync(I["NVA"]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => As("NV001").Emps.DeleteAsync(I["NV001"]));
        await using var db = fx.NewDb();
        Assert.Null((await db.Employees.FindAsync(I["NVA"]))!.DeletedAt);
    }

    // DECISIONS 56: Admin may change an employee code; codes stored in feeds and JSON follow.
    [Fact]
    public async Task Changing_the_code_updates_stored_references()
    {
        var day = new DateTime(2026, 12, 1);
        await using (var db = fx.NewDb())
        {
            db.OtFeed.Add(new OtFeed { Id = Guid.NewGuid(), Ym = "2026-12", At = DateTimeOffset.UtcNow, Kind = "req", Ref = "NVA|2026-12-01", Text = "x" });
            db.Notifications.Add(new Notification { Id = Guid.NewGuid(), ToEmp = I["NVB"], At = DateTimeOffset.UtcNow, Kind = "ot", Ref = "NVA|2026-12-01", Text = "x" });
            db.Notifications.Add(new Notification { Id = Guid.NewGuid(), ToEmp = I["NVB"], At = DateTimeOffset.UtcNow, Kind = "ot", Ref = "NVAX|2026-12-01", Text = "x" });
            (await db.Attendance.FindAsync(I["NVC"], day))!.StaffEdit = "{\"at\":\"2026-12-02\",\"by\":\"NVA\",\"from\":\"\"}";
            await db.SaveChangesAsync();
        }
        var adm = As("NV001");
        await using var db2 = fx.NewDb();
        var f = EmployeeForm.From(await db2.Employees.AsNoTracking().SingleAsync(e => e.Code == "NVA"));
        try
        {
            f.Code = "nv099";
            await adm.Emps.SaveAsync(f);
            await using var db = fx.NewDb();
            Assert.Equal("NV099", (await db.Employees.FindAsync(I["NVA"]))!.Code);
            Assert.True(await db.OtFeed.AnyAsync(x => x.Ref == "NV099|2026-12-01"));
            Assert.True(await db.Notifications.AnyAsync(x => x.Ref == "NV099|2026-12-01"));
            Assert.True(await db.Notifications.AnyAsync(x => x.Ref == "NVAX|2026-12-01")); // other codes untouched
            Assert.Contains("\"by\":\"NV099\"", (await db.Attendance.FindAsync(I["NVC"], day))!.StaffEdit);
            var h = await db.EmployeeHistory.Where(x => x.EmployeeId == I["NVA"]).OrderByDescending(x => x.At).FirstAsync();
            Assert.Contains(JsonSerializer.Deserialize<string[][]>(h.Changes)!, c => c[0] == "Mã nhân viên" && c[1] == "NVA" && c[2] == "NV099");
            f.Code = "NVB";
            await Assert.ThrowsAsync<InvalidOperationException>(() => adm.Emps.SaveAsync(f)); // duplicate
        }
        finally { f.Code = "NVA"; await As("NV001").Emps.SaveAsync(f); }
    }

    [Fact]
    public async Task Manager_change_history_stores_codes()
    {
        var adm = As("NV001");
        await using var db = fx.NewDb();
        var f = EmployeeForm.From((await db.Employees.AsNoTracking().SingleAsync(e => e.Code == "NVC")));
        try
        {
            f.ManagerId = I["NVA"];
            await adm.Emps.SaveAsync(f);
            var h = await db.EmployeeHistory.Where(x => x.EmployeeId == I["NVC"] && x.Action == "edit").OrderByDescending(x => x.At).FirstAsync();
            var ch = JsonSerializer.Deserialize<string[][]>(h.Changes)!;
            Assert.Contains(ch, c => c[0] == "Quản lý trực tiếp" && c[1] == "NVB" && c[2] == "NVA");
            Assert.DoesNotContain(ch.SelectMany(c => c.Skip(1)), v => int.TryParse(v, out _));
        }
        finally { f.ManagerId = I["NVB"]; await As("NV001").Emps.SaveAsync(f); }
    }

    [Fact]
    public async Task Admin_exports_every_table_without_identity_data()
    {
        var json = await As("NV001").Settings.ExportJsonAsync();
        using var doc = JsonDocument.Parse(json);
        var tables = doc.RootElement.GetProperty("tables");
        foreach (var t in AppDbContext.ErdTables) Assert.True(tables.TryGetProperty(t, out _), t);
        Assert.Equal(5, tables.GetProperty("users").GetArrayLength());
        Assert.Equal("NVA", tables.GetProperty("employee_profiles").EnumerateArray().Single(r => r.GetProperty("user_id").GetInt32() == I["NVA"]).GetProperty("code").GetString());
        Assert.DoesNotContain("hashed_password", json);
        Assert.DoesNotContain("security_stamp", json);
        Assert.Equal("08:00", tables.GetProperty("attendance")[0].GetProperty("check_in").GetString());
        Assert.DoesNotContain("PasswordHash", json);
    }
}
