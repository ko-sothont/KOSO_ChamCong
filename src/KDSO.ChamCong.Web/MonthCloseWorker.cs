using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Web;

/// <summary>
/// Reference autoClose as a hosted service: every hour, closes the months whose ot_close_day has passed
/// (month_closes + frozen month_close_rows + automatic submissions), and locks (users.status = 3) employees whose
/// last working day has passed. Runs as the system, without a user.
/// </summary>
public sealed class MonthCloseWorker(IServiceScopeFactory scopes, ILogger<MonthCloseWorker> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var locked = await EmployeeService.LockLeftAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<VnClock>().Today);
                if (locked > 0) log.LogInformation("Locked {Count} left employee(s)", locked);
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var ctx = new KDSO.ChamCong.Core.Rules.RuleContext(await db.CompanySettings.AsNoTracking().FirstAsync(ct),
                    await db.LeaveTypes.AsNoTracking().ToListAsync(ct), scope.ServiceProvider.GetRequiredService<VnClock>().Today);
                var warned = await AttendanceService.RemindWeekNegAsync(db, ctx);
                if (warned > 0)
                {
                    log.LogInformation("H âm tuần reminder sent to {Count} employee(s)", warned);
                    scope.ServiceProvider.GetRequiredService<ChangeNotifier>().Publish(new ChangeEvent("notifications", null, null));
                }
                if (await EmployeeService.NotifyBirthdaysAsync(db, scope.ServiceProvider.GetRequiredService<VnClock>().Today) > 0)
                {
                    log.LogInformation("Birthday notice sent to Admin");
                    scope.ServiceProvider.GetRequiredService<ChangeNotifier>().Publish(new ChangeEvent("notifications", null, null));
                }
                var closed = await RunOnceAsync(scope.ServiceProvider);
                if (closed.Count > 0) log.LogInformation("Auto close: {Months}", string.Join(", ", closed));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Auto close failed");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    public static Task<IReadOnlyList<string>> RunOnceAsync(IServiceProvider sp)
    {
        var notifier = sp.GetRequiredService<ChangeNotifier>();
        var access = new AccessService(sp.GetRequiredService<AppDbContext>(), new SystemUserContext(), sp.GetRequiredService<VnClock>());
        var att = new AttendanceService(sp.GetRequiredService<AppDbContext>(), access, notifier);
        return new MonthCloseService(sp.GetRequiredService<AppDbContext>(), access, att, notifier).AutoCloseAsync();
    }
}
