using System.Security.Claims;
using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using static KDSO.ChamCong.Tests.TestIds;

namespace KDSO.ChamCong.Tests.Services;

/// <summary>Throwaway LocalDB database with an Admin (NV001), a manager (NV002) and staff A (NV003).</summary>
public sealed class CloseDbFixture : IAsyncLifetime
{
    public string Cs { get; } =
        $"Server=(localdb)\\MSSQLLocalDB;Database=KdsoTest_Close_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Cs).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewDb();
        await db.Database.MigrateAsync();
        await DefaultSeed.EnsureAsync(db, null);
        db.Employees.AddRange(
            new Employee { Id = E("NV001"), Code = "NV001", Name = "Quản trị", Email = "nv001@t.local", IsAdmin = true, Sort = 1, JoinDate = new DateTime(2025, 1, 1) },
            new Employee { Id = E("NV002"), Code = "NV002", Name = "Quản lý", Email = "nv002@t.local", Sort = 2, JoinDate = new DateTime(2025, 1, 1) },
            new Employee { Id = E("NV003"), Code = "NV003", Name = "Nhân viên A", Email = "nv003@t.local", ManagerId = E("NV002"), Sort = 3, JoinDate = new DateTime(2025, 1, 1) });
        await db.SaveWithIdsAsync("users");
    }

    public async Task DisposeAsync()
    {
        await using var db = NewDb();
        await db.Database.EnsureDeletedAsync();
    }
}

public sealed class MonthCloseTests(CloseDbFixture fx) : IClassFixture<CloseDbFixture>
{
    private const int A = 3; // NV003
    private static readonly TimeSpan Ict = TimeSpan.FromHours(7);
    private readonly FakeTimeProvider _time = new();
    private readonly ChangeNotifier _notifier = new();

    private sealed class User(string? email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(email == null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    private sealed record Svc(AccessService Access, AttendanceService Att, MonthCloseService Close, OtService Ot);

    /// <summary>Services for one signed-in user (null = system), each with its own DbContext like the web app.</summary>
    private Svc As(string? email)
    {
        var clock = new VnClock(_time);
        var access = new AccessService(fx.NewDb(), new User(email), clock);
        var att = new AttendanceService(fx.NewDb(), access, _notifier);
        return new Svc(access, att, new MonthCloseService(fx.NewDb(), access, att, _notifier), new OtService(fx.NewDb(), access, att, _notifier));
    }

    private Svc Admin => As("nv001@t.local");
    private Svc Staff => As("nv003@t.local");

    private void Now(int y, int m, int d, int h = 10) => _time.SetUtcNow(new DateTimeOffset(y, m, d, h, 0, 0, Ict));

    private static TimeSpan T(string s) => TimeSpan.Parse(s);

    /// <summary>
    /// C5: closed month → A cannot edit (service refuses). Admin reopens for A until X → A edits, the cell is marked,
    /// the closed numbers follow. After X → locked again.
    /// </summary>
    [Fact]
    public async Task C5_closed_month_reopen_until_date()
    {
        // November is open for A before the submission deadline.
        Now(2026, 11, 20);
        await Staff.Att.EditAsync(A, new DateTime(2026, 11, 5), T("08:00"), T("17:30"), "quên chấm");

        // After ot_close_day (05/12) the system closes November.
        Now(2026, 12, 6);
        var closed = await As(null).Close.AutoCloseAsync();
        Assert.Contains("2026-11", closed);
        Assert.Empty(await As(null).Close.AutoCloseAsync()); // idempotent
        await using (var db = fx.NewDb())
        {
            Assert.True(await db.MonthCloses.AnyAsync(c => c.Ym == "2026-11"));
            var sub = await db.MonthSubmissions.SingleAsync(s => s.EmployeeId == A && s.Ym == "2026-11");
            Assert.True(sub.Auto);
        }
        var before = (await Admin.Close.CloseAsync("2026-11"))!.Rows[A].Row;
        Assert.Equal(1m, before.Cong);

        // Locked: A cannot edit, nor send an OT order for that month.
        var st = Staff;
        Assert.True(await st.Access.LoadAndLockedAsync(A, new DateTime(2026, 11, 6)));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            st.Att.EditAsync(A, new DateTime(2026, 11, 6), T("08:00"), T("17:30"), "bổ sung"));
        Assert.Contains("khoá", ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            st.Ot.SubmitAsync(A, new DateTime(2026, 11, 5), T("17:30"), T("19:30"), null, null, "Kịp tiến độ dự án"));

        // Staff cannot reopen; Admin reopens until 08/12 and A is notified.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            Staff.Close.ReopenAsync(A, "2026-11", new DateTime(2026, 12, 8), "tự mở"));
        await Admin.Close.ReopenAsync(A, "2026-11", new DateTime(2026, 12, 8), "Quên khai công 06/11");
        await using (var db = fx.NewDb())
            Assert.True(await db.Notifications.AnyAsync(n => n.ToEmp == A && n.Kind == "reopen"));

        // A edits: allowed, cell marked (rse), closed row follows, staff edit recorded.
        Now(2026, 12, 7);
        st = Staff;
        Assert.False(await st.Access.LoadAndLockedAsync(A, new DateTime(2026, 11, 6)));
        Assert.Equal("reopen", (await st.Access.SubStateAsync(A, "2026-11")).St);
        await st.Att.EditAsync(A, new DateTime(2026, 11, 6), T("08:00"), T("17:30"), "bổ sung");
        var grid = await Staff.Att.GetMonthAsync("2026-11", A);
        Assert.True(grid.Rows[0].Cells.Single(c => c.Day == new DateTime(2026, 11, 6)).StaffEdit);
        var view = (await Admin.Close.CloseAsync("2026-11"))!;
        Assert.Equal(2m, view.Rows[A].Row.Cong);
        Assert.Equal("1", view.Rows[A].Se["cong"].Old);
        Assert.Contains(view.History, h => h.Action == "staffedit" && h.EmployeeId == A);

        // After X: locked again.
        Now(2026, 12, 9);
        st = Staff;
        Assert.True(await st.Access.LoadAndLockedAsync(A, new DateTime(2026, 11, 6)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            st.Att.EditAsync(A, new DateTime(2026, 11, 7), T("08:00"), T("17:30"), "bổ sung"));

        // Admin acknowledges the staff edits: marks cleared, history kept.
        await Admin.Close.MarkCheckedAsync(A, "2026-11");
        view = (await Admin.Close.CloseAsync("2026-11"))!;
        Assert.Empty(view.Rows[A].Se);
        Assert.False((await Admin.Att.GetMonthAsync("2026-11", A)).Rows[0].Cells.Single(c => c.Day == new DateTime(2026, 11, 6)).StaffEdit);
        Assert.Contains(view.History, h => h.Action == "checked");
    }

    [Fact]
    public async Task Close_now_ends_reopen_early()
    {
        Now(2026, 12, 10);
        await Admin.Close.ReopenAsync(A, "2026-10", new DateTime(2026, 12, 20), "Sửa đơn");
        Assert.False(await Staff.Access.LoadAndLockedAsync(A, new DateTime(2026, 10, 1)));
        await Admin.Close.CloseReopenAsync(A, "2026-10");
        Assert.True(await Staff.Access.LoadAndLockedAsync(A, new DateTime(2026, 10, 1)));
        await using var db = fx.NewDb();
        Assert.True(await db.Notifications.AnyAsync(n => n.ToEmp == A && n.Kind == "roclose"));
    }

    [Fact]
    public async Task Admin_adjusts_closed_numbers_with_reason_and_history()
    {
        Now(2026, 9, 10);
        await Admin.Att.EditAsync(A, new DateTime(2026, 9, 1), T("08:00"), T("17:30"), "nhập");
        // Today 10/10: only July–September are looked at, so the other tests' months stay untouched.
        Now(2026, 10, 10);
        Assert.Equal(["2026-09"], await As(null).Close.AutoCloseAsync());
        var values = new Dictionary<string, decimal> { ["cong"] = 3m };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Admin.Close.AdjustAsync(A, "2026-09", values, " ", null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Staff.Close.AdjustAsync(A, "2026-09", values, "x", null));
        await Admin.Close.AdjustAsync(A, "2026-09", values, "Bổ sung công tác", "QĐ 12");
        var v = (await Admin.Close.CloseAsync("2026-09"))!;
        Assert.Equal(3m, v.Rows[A].Row.Cong);
        Assert.Equal("1", v.Rows[A].Row.Ed!["cong"].Old);
        var h = Assert.Single(v.History, x => x.Action == "adjust");
        Assert.Equal("Bổ sung công tác · Căn cứ: QĐ 12", h.Reason);
        Assert.Equal(["cong", "1", "3"], MonthCloseService.ParseCh(h.Changes).Single());
        // Payroll keeps the frozen number even though attendance did not change.
        Assert.Equal(1m, (await Admin.Att.GetMonthAsync("2026-09", A)).Rows[0].Summary.Cong);
    }

    [Theory]
    [InlineData("2026-12-20", "early")]
    [InlineData("2026-12-25", "open")]
    [InlineData("2027-01-03", "open")]
    [InlineData("2027-01-04", "auto")]
    public void SubInfo_states(string today, string st) =>
        Assert.Equal(st, MonthCloseRules.SubInfo("2026-12", DateTime.Parse(today), 3, 25, false, null).St);

    [Fact]
    public void SubInfo_sent_and_reopen()
    {
        Assert.Equal("sent", MonthCloseRules.SubInfo("2026-12", new DateTime(2026, 12, 28), 3, 25, true, null).St);
        Assert.Equal("reopen", MonthCloseRules.SubInfo("2026-12", new DateTime(2027, 1, 10), 3, 25, true, new DateTime(2027, 1, 10)).St);
        Assert.Equal("sent", MonthCloseRules.SubInfo("2026-12", new DateTime(2027, 1, 11), 3, 25, true, new DateTime(2027, 1, 10)).St);
    }

    [Fact]
    public void Close_day_and_months_to_close()
    {
        Assert.Equal(new DateTime(2027, 1, 5), MonthCloseRules.CloseDay("2026-12", 5));
        Assert.False(MonthCloseRules.IsClosed("2026-11", new DateTime(2026, 12, 5), 5));
        Assert.True(MonthCloseRules.IsClosed("2026-11", new DateTime(2026, 12, 6), 5));
        var m = MonthCloseRules.MonthsToClose(new DateTime(2026, 12, 6), 5, ym => ym == "2026-10", _ => true);
        Assert.Equal(["2026-11", "2026-09"], m);
    }
}

internal static class AccessTestExtensions
{
    public static async Task<bool> LoadAndLockedAsync(this AccessService a, int emp, DateTime day)
    {
        await a.LoadAsync();
        return await a.MonthLockedAsync(emp, day);
    }
}
