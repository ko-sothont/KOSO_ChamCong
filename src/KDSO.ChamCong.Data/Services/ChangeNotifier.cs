namespace KDSO.ChamCong.Data.Services;

public sealed record ChangeEvent(string Table, string? EmployeeId, DateTime? Day);

/// <summary>In-memory change bus (single server). Open pages subscribe and re-render.</summary>
public sealed class ChangeNotifier
{
    public event Action<ChangeEvent>? Changed;

    public void Publish(ChangeEvent e)
    {
        foreach (var h in Changed?.GetInvocationList() ?? [])
        {
            try { ((Action<ChangeEvent>)h)(e); } catch { /* a closed circuit must not break others */ }
        }
    }
}
