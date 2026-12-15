using System.Text.Json.Nodes;
using KDSO.ChamCong.Import;
using KDSO.ChamCong.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Tests.Import;

/// <summary>Acceptance D1, D2: importing the artifact export.</summary>
public class ImportTests
{
    private static Guid LeaveId(string id) => J.Gid("leave", id);

    [Fact]
    public async Task D1_import_twice_creates_no_duplicates()
    {
        await using var t = new ImportDb();
        var first = await t.ImportAsync(ImportDb.SampleState(), withTestData: true);
        var c1 = await t.CountsAsync();
        var second = await t.ImportAsync(ImportDb.SampleState(), withTestData: true);
        var c2 = await t.CountsAsync();

        Assert.Equal(c1, c2);
        Assert.All(second.Tables.Values, c => Assert.Equal(0, c.New));
        Assert.Equal(first.Tables.ToDictionary(x => x.Key, x => x.Value.Total), second.Tables.ToDictionary(x => x.Key, x => x.Value.Total));

        Assert.Equal(15, c1["users"]);
        Assert.Equal(9, c1["attendance"]);
        Assert.Equal(6, c1["leave_requests"]);
        Assert.Equal(10, c1["leave_types"]);
        Assert.Equal(1, c1["ot_requests"]);
        Assert.Equal(3, c1["attendance_adjustments"]);
        Assert.Equal(2, c1["time_allocations"]);
        Assert.Equal(5, c1["group_feed"]);
        Assert.Equal(4, c1["notifications"]);
        Assert.Equal(1, c1["ot_feed"]);
        Assert.Equal(2, c1["employee_history"]);
        Assert.Equal(1, c1["projects"]);
    }

    [Fact]
    public async Task Import_twice_creates_no_duplicate_users_or_projects()
    {
        await using var t = new ImportDb();
        await t.ImportAsync(ImportDb.SampleState(), withTestData: true);
        int users, projects, profiles;
        await using (var db = t.NewContext())
            (users, projects, profiles) = (await db.Employees.CountAsync(), await db.Projects.CountAsync(), await db.Database.SqlQueryRaw<int>("select count(*) as [Value] from employee_profiles").SingleAsync());
        await t.ImportAsync(ImportDb.SampleState(), withTestData: true);
        await using (var db = t.NewContext())
        {
            Assert.Equal(users, await db.Employees.CountAsync());
            Assert.Equal(projects, await db.Projects.CountAsync());
            Assert.Equal(profiles, await db.Database.SqlQueryRaw<int>("select count(*) as [Value] from employee_profiles").SingleAsync());
            Assert.Equal(users, await db.Employees.Select(e => e.MailNormalized).Where(m => m != null).Distinct().CountAsync() + await db.Employees.CountAsync(e => e.MailNormalized == null));
        }
    }

    [Fact]
    public async Task Reimport_without_email_keeps_the_email_set_in_the_web()
    {
        await using var t = new ImportDb();
        await t.ImportAsync(ImportDb.SampleState(), withTestData: false); // the sample has no emails
        await using (var db = t.NewContext())
        {
            (await db.Employees.SingleAsync(e => e.Code == "NV002")).Email = "hoa@ko-so.test";
            await db.SaveChangesAsync();
        }
        await t.ImportAsync(ImportDb.SampleState(), withTestData: false);
        await using (var db = t.NewContext())
        {
            var e = await db.Employees.SingleAsync(x => x.Code == "NV002");
            Assert.Equal(("hoa@ko-so.test", "hoa@ko-so.test"), (e.Email, e.MailNormalized));
        }
    }

    [Fact]
    public async Task Reimport_keeps_a_departure_recorded_in_the_web()
    {
        await using var t = new ImportDb();
        await t.ImportAsync(ImportDb.SampleState(), withTestData: false);
        await using (var db = t.NewContext())
        {
            var e = await db.Employees.SingleAsync(x => x.Code == "NV004");
            (e.LeftOn, e.LeftKind, e.Status) = (new DateTime(2026, 11, 30), "TN", UserStatus.Locked);
            await db.SaveChangesAsync();
        }
        await t.ImportAsync(ImportDb.SampleState(), withTestData: false);
        await using (var db = t.NewContext())
        {
            var e = await db.Employees.SingleAsync(x => x.Code == "NV004");
            Assert.Equal((new DateTime(2026, 11, 30), "TN", UserStatus.Locked), (e.LeftOn, e.LeftKind, e.Status));
        }
    }

    [Fact]
    public async Task Import_maps_pms_to_members_and_codes()
    {
        var s = ImportDb.SampleState();
        s["projects"]!.AsArray().Add(new JsonObject { ["id"] = "DA002", ["name"] = "Hai", ["status"] = "active", ["pm"] = new JsonArray("NV007", "NV002") });
        await using var t = new ImportDb();
        await t.ImportAsync(s, withTestData: false);
        await using var db = t.NewContext();
        var U = await db.CodesAsync();

        var da2 = await db.Projects.Include(p => p.Members).SingleAsync(p => p.Code == "DA002");
        Assert.Equal([U("NV002"), U("NV007")], da2.Members.Where(m => m.RoleId == AppRoles.ProjectManager).Select(m => m.UserId).Order());
        Assert.Equal(U("NV007"), da2.ManagerId); // first PM in the export
        var mp1 = await db.Projects.Include(p => p.Members).SingleAsync(p => p.Code == "MP001");
        Assert.Empty(mp1.Members);
        Assert.Null(mp1.ManagerId);
        var nv1 = await db.Employees.SingleAsync(e => e.Code == "NV001");
        Assert.Equal(("Huỳnh Trọng", "Nghĩa"), (nv1.Lastname, nv1.Firstname)); // users.lastname / firstname
        Assert.Equal(UserStatus.Active, nv1.Status);
    }

    [Fact]
    public async Task D1_reimport_updates_changed_values_in_place()
    {
        await using var t = new ImportDb();
        await t.ImportAsync(ImportDb.SampleState(), withTestData: false);
        var s = ImportDb.SampleState();
        s["recs"]!["NV006|2026-12-07"]!["out"] = "17:30";
        s["emps"]!.AsArray().First(e => e!["id"]!.GetValue<string>() == "NV002")!["name"] = "Lê Văn Hòa (mới)";
        await t.ImportAsync(s, withTestData: false);

        await using var db = t.NewContext();
        var U = await db.CodesAsync();
        var a = await db.Attendance.SingleAsync(x => x.EmployeeId == U("NV006") && x.WorkDate == new DateTime(2026, 12, 7));
        Assert.Equal(new TimeSpan(17, 30, 0), a.CheckOut);
        Assert.Equal("Lê Văn Hòa (mới)", (await db.Employees.FindAsync(U("NV002")))!.Name);
        Assert.Equal(1, await db.Attendance.CountAsync(x => x.EmployeeId == U("NV006")));
    }

    [Fact]
    public async Task D2_test_data_skipped_without_flag()
    {
        await using var t = new ImportDb();
        var r = await t.ImportAsync(ImportDb.SampleState(), withTestData: false);
        await using var db = t.NewContext();
        var U = await db.CodesAsync();

        // Ls1, Ls2, Ls3 carry "sample":1, so do the feed item Ms3.
        Assert.Equal(3, await db.LeaveRequests.CountAsync());
        Assert.False(await db.LeaveRequests.AnyAsync(l => l.Id == LeaveId("Ls1") || l.Id == LeaveId("Ls2") || l.Id == LeaveId("Ls3")));
        Assert.Equal(4, await db.GroupFeed.CountAsync());
        // Days written by those leaves are removed like the reference lApply(l,false) does.
        Assert.False(await db.Attendance.AnyAsync(a => a.EmployeeId == U("NV008")));
        Assert.False(await db.Attendance.AnyAsync(a => a.EmployeeId == U("NV009") && a.WorkDate == new DateTime(2026, 12, 10)));
        Assert.True(await db.Attendance.AnyAsync(a => a.EmployeeId == U("NV009") && a.WorkDate == new DateTime(2026, 12, 16)));
        Assert.Equal(6, await db.Attendance.CountAsync());
        Assert.Contains(r.Skipped, x => x.Key.Contains("dữ liệu thử"));
    }

    [Fact]
    public async Task D2_test_data_present_with_flag()
    {
        await using var t = new ImportDb();
        await t.ImportAsync(ImportDb.SampleState(), withTestData: true);
        await using var db = t.NewContext();
        var U = await db.CodesAsync();

        Assert.Equal(6, await db.LeaveRequests.CountAsync());
        var ls3 = await db.LeaveRequests.SingleAsync(l => l.Id == LeaveId("Ls3"));
        Assert.Equal((U("NV008"), "P", "ok", 2m), (ls3.EmployeeId, ls3.TypeCode, ls3.Status, ls3.Days));
        var day = await db.Attendance.SingleAsync(a => a.EmployeeId == U("NV008") && a.WorkDate == new DateTime(2026, 12, 14));
        Assert.Equal(("P", "full", LeaveId("Ls3")), (day.Status, day.LeavePart, day.LeaveId));
        Assert.Equal(5, await db.GroupFeed.CountAsync());
    }

    [Fact]
    public async Task D2_sim_flag_on_any_record_is_skipped()
    {
        var s = ImportDb.SampleState();
        s["emps"]!.AsArray().Add(new JsonObject { ["id"] = "NV900", ["name"] = "Thử", ["mgr"] = "", ["sim"] = 1 });
        s["recs"]!["NV900|2026-12-07"] = new JsonObject { ["in"] = "08:00", ["out"] = "17:30" };
        s["recs"]!["NV002|2026-12-07"] = new JsonObject { ["in"] = "08:00", ["out"] = "17:30", ["sim"] = 1 };
        s["notes"]!.AsArray().Add(new JsonObject { ["id"] = "Nsim", ["to"] = "NV002", ["at"] = "2026-12-07 08:00", ["kind"] = "x", ["text"] = "t", ["sim"] = 1 });

        await using var t = new ImportDb();
        await t.ImportAsync(s, withTestData: false);
        await using (var db = t.NewContext())
        {
            var U = await db.CodesAsync();
            Assert.False(await db.Employees.AnyAsync(e => e.Code == "NV900"));
            Assert.False(await db.Attendance.AnyAsync(a => a.EmployeeId == U("NV002")));
            Assert.Equal(4, await db.Notifications.CountAsync());
        }

        await t.ImportAsync(s, withTestData: true);
        await using (var db = t.NewContext())
        {
            var U = await db.CodesAsync();
            Assert.True(await db.Employees.AnyAsync(e => e.Code == "NV900"));
            Assert.True(await db.Attendance.AnyAsync(a => a.EmployeeId == U("NV900")));
            Assert.True(await db.Attendance.AnyAsync(a => a.EmployeeId == U("NV002")));
            Assert.Equal(5, await db.Notifications.CountAsync());
        }
    }

    [Fact]
    public async Task Maps_months_tasks_pauses_exits_idempotently()
    {
        var s = ImportDb.SampleState();
        var emps = s["emps"]!.AsArray();
        var nv010 = emps.First(e => e!["id"]!.GetValue<string>() == "NV010")!;
        nv010["pause"] = JsonNode.Parse("""[{"type":"TS","from":"2026-10-01","to":"2027-03-31","why":"Sinh con","at":"2026-09-20 10:00","by":"owner"}]""");
        var nv011 = emps.First(e => e!["id"]!.GetValue<string>() == "NV011")!;
        nv011["left"] = JsonNode.Parse("""{"date":"2026-11-30","type":"TN","why":"Chuyển việc","at":"2026-11-15 09:00","by":"NV001"}""");
        s["tasks"] = JsonNode.Parse("""[{"id":"T1","title":"Dựng mô hình tầng 1","p":"MP001","stage":3,"due":"2026-12-20","est":16,"cat":"Dựng mô hình","pri":2,"tags":["kết cấu"],"desc":"","cl":[{"x":"Cột","d":true}],"who":["NV002","NV999"],"created":"2026-12-01","doneAt":"2026-12-09"}]""");
        s["projects"]![0]!["pm"] = new JsonArray("NV007");
        s["recs"]!["NV002|2026-11-02"] = JsonNode.Parse("""{"in":"08:00","out":"17:30","alloc":[{"t":"T1","c":"Dựng mô hình","h":7.5}],"rse":{"at":"2026-12-02 09:00","by":"NV002","from":"08:10–17:30"}}""");
        s["subs"] = JsonNode.Parse("""{"NV002|2026-11":{"at":"2026-11-30 17:00","cong":1}}""");
        s["close"] = JsonNode.Parse("""{"2026-11":{"at":"2026-12-06 00:05","by":"auto","rows":{"NV002":{"cong":1,"paid":1,"hrs":8,"neg":0,"otAll":0,"lv":{},"sub":"2026-11-30 17:00","subAuto":false,"se":{"cong":{"old":"0","at":"2026-12-02 09:00"}},"ed":{"hrs":{"old":"7,5","at":"2026-12-07 10:00","by":"owner","why":"Bù giờ"}}},"NV999":{"cong":0}},"hist":[{"at":"2026-12-07 10:00","by":"owner","emp":"NV002","ch":[["hrs","7,5","8"]],"why":"Bù giờ","ref":"Biên bản 12"}]}}""");
        s["reopen"] = JsonNode.Parse("""{"NV002|2026-11":{"until":"2026-12-12","at":"2026-12-01 08:00","by":"owner","why":"Sửa ngày 02/11"}}""");
        s["subLog"] = JsonNode.Parse("""[{"k":"NV002|2026-11","at":"2026-11-30 17:00","by":"NV002","act":"sent"},{"k":"NV002|2026-11","at":"2026-12-01 08:00","by":"owner","act":"reopen","until":"2026-12-12","why":"Sửa ngày 02/11","prev":"2026-11-30 17:00"}]""");

        await using var t = new ImportDb();
        await t.ImportAsync(s, withTestData: false);
        var c1 = await t.CountsAsync();
        await t.ImportAsync(s, withTestData: false);
        Assert.Equal(c1, await t.CountsAsync());

        await using var db = t.NewContext();
        var U = await db.CodesAsync();
        var p = await db.EmployeePauses.SingleAsync();
        Assert.Equal((U("NV010"), "TS", new DateTime(2026, 10, 1)), (p.EmployeeId, p.Kind, p.FromDate));
        var x = await db.Employees.SingleAsync(e => e.Code == "NV011");
        Assert.Equal((new DateTime(2026, 11, 30), "TN", "Chuyển việc", UserStatus.Locked), (x.LeftOn, x.LeftKind, x.LeftReason, x.Status));
        var task = await db.Tasks.Include(k => k.Assignees).SingleAsync();
        Assert.Equal((U("MP001"), 3, new DateTime(2026, 12, 9)), (task.ProjectId, task.Stage, task.DoneAt));
        Assert.Equal([U("NV002")], task.Assignees.Select(a => a.EmployeeId));
        Assert.Contains("Cột", task.Checklist);
        var pm = await db.Members.SingleAsync();
        Assert.Equal((U("NV007"), AppRoles.ProjectManager), (pm.UserId, pm.RoleId));
        Assert.Equal(U("NV007"), (await db.Projects.SingleAsync()).ManagerId);
        var al = await db.TimeAllocations.SingleAsync(a => a.EmployeeId == U("NV002"));
        Assert.Equal((U("MP001"), 7.5m), (al.ProjectId, al.Hours));
        Assert.NotNull((await db.Attendance.SingleAsync(a => a.EmployeeId == U("NV002"))).StaffEdit);
        Assert.True(await db.MonthSubmissions.AnyAsync(m => m.EmployeeId == U("NV002") && m.Ym == "2026-11"));
        var close = await db.MonthCloses.SingleAsync();
        Assert.Null(close.ClosedBy); // auto close: no actor
        var row = await db.MonthCloseRows.SingleAsync();
        Assert.Equal(U("NV002"), row.EmployeeId);
        Assert.DoesNotContain("\"se\"", row.Snapshot);
        Assert.Contains("\"ed\"", row.Snapshot);
        Assert.Contains("cong", row.StaffEdits);
        var h = await db.MonthCloseHistory.OrderBy(k => k.At).ToListAsync();
        Assert.Equal(["sent", "reopen", "adjust"], h.Select(k => k.Action));
        Assert.Equal("Bù giờ · Căn cứ: Biên bản 12", h[2].Reason);
        var ro = await db.MonthReopens.SingleAsync();
        Assert.Equal(new DateTime(2026, 12, 12), ro.UntilDate);
    }

    [Fact]
    public async Task Maps_roles_settings_and_ot()
    {
        var s = ImportDb.SampleState();
        s["cfg"]!["admins"] = new JsonArray("NV007");
        s["cfg"]!["mgrs"] = new JsonArray("NV012");
        await using var t = new ImportDb();
        await t.ImportAsync(s, withTestData: false);
        await using var db = t.NewContext();
        var U = await db.CodesAsync();

        var e = await db.Employees.ToDictionaryAsync(x => x.Code);
        Assert.True(e["NV007"].IsAdmin);
        Assert.False(e["NV001"].IsAdmin);
        Assert.True(e["NV012"].IsGm);   // cfg.mgrs
        Assert.True(e["NV005"].IsGm);   // emp.gm
        Assert.True(e["NV009"].IsPm);
        Assert.Equal(e["NV007"].Id, e["NV002"].ManagerId);
        Assert.Null(e["NV001"].ManagerId);
        Assert.Equal(1, e["NV001"].Sort);

        var cfg = await db.CompanySettings.SingleAsync();
        Assert.Equal(new TimeSpan(12, 30, 0), cfg.LunchStart);
        Assert.Equal(1, cfg.OtReqDays);
        Assert.Equal(2, cfg.OtApprDays);
        Assert.Equal([new DateTime(2027, 1, 1)], cfg.Holidays);

        var r = await db.LeaveTypes.FindAsync("R");
        Assert.True(r!.Negative);
        Assert.Equal("ĐC", r.Symbol);
        Assert.True((await db.LeaveTypes.FindAsync("VS"))!.Bhxh);

        var ot = await db.OtRequests.SingleAsync();
        Assert.Equal((U("NV013"), "wait", (int?)U("NV005")), (ot.EmployeeId, ot.Status, ot.ApproverId));
        Assert.Equal(new TimeSpan(17, 30, 0), ot.FromTime);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 22, 50, 0, TimeSpan.FromHours(7)), ot.RequestedAt);

        var proxy = await db.AttendanceAdjustments.SingleAsync(a => a.EmployeeId == U("NV009"));
        Assert.Equal(("proxy", (int?)null), (proxy.Kind, proxy.ByEmp));
        var hist = await db.EmployeeHistory.SingleAsync(h => h.EmployeeId == U("NV015"));
        Assert.Equal("create", hist.Action);
        Assert.Contains("Bộ phận", hist.Changes);
    }
}
