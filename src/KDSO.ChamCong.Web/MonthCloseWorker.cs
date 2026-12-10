using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Services;

namespace KDSO.ChamCong.Web;

/// <summary>
/// Reference autoClose as a hosted service: every hour, closes the months whose ot_close_day has passed
/// (month_closes + frozen month_close_rows + automatic submissions). Runs as the system, without a user.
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
