using KDSO.ChamCong.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Services;

/// <summary>Personal notifications (bell) and helpers to write them.</summary>
public sealed class FeedService(AppDbContext db, AccessService access, ChangeNotifier notifier)
{
    /// <summary>Adds a notification to the context (caller saves). to = null means "to Admin".</summary>
    public static void Notify(AppDbContext db, string? to, string? by, string kind, string text, string? @ref = null) =>
        db.Notifications.Add(new Notification { Id = Guid.NewGuid(), ToEmp = to, ByEmp = by, Kind = kind, Text = text, Ref = @ref, At = DateTimeOffset.UtcNow });

    private IQueryable<Notification> Mine()
    {
        var me = access.MeEmp();
        var admin = access.IsAdmin();
        return db.Notifications.Where(n => (me != null && n.ToEmp == me) || (n.ToEmp == null && admin));
    }

    public async Task<IReadOnlyList<Notification>> ListAsync(int take = 50)
    {
        await access.LoadAsync();
        return await Mine().AsNoTracking().OrderByDescending(n => n.At).Take(take).ToListAsync();
    }

    public async Task<int> UnreadAsync()
    {
        await access.LoadAsync();
        return await Mine().CountAsync(n => n.ReadAt == null);
    }

    public async Task MarkAllReadAsync()
    {
        await access.LoadAsync();
        var now = DateTimeOffset.UtcNow;
        await Mine().Where(n => n.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now));
        notifier.Publish(new ChangeEvent("notifications", access.MeEmp(), null));
    }
}
