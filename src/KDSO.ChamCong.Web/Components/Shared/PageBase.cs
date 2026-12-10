using KDSO.ChamCong.Data.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace KDSO.ChamCong.Web.Components.Shared;

/// <summary>
/// Base for tab pages: loads permissions, reloads on data changes from other windows (ChangeNotifier),
/// and shows errors / toasts.
/// </summary>
public abstract class PageBase : ComponentBase, IDisposable
{
    [Inject] protected AccessService Access { get; set; } = null!;
    [Inject] protected ChangeNotifier Notifier { get; set; } = null!;
    [Inject] protected IJSRuntime JS { get; set; } = null!;
    [CascadingParameter] public Toaster? Toaster { get; set; }

    protected bool Loaded { get; private set; }
    protected string? Error { get; set; }

    /// <summary>Tables whose changes should reload this page.</summary>
    protected virtual string[] WatchTables => ["attendance", "ot_requests", "leave_requests"];

    protected override async Task OnInitializedAsync()
    {
        await Gate.WaitAsync();
        try { await Access.LoadAsync(); await ReloadAsync(); }
        finally { Gate.Release(); }
        Loaded = true;
        Notifier.Changed += OnChanged;
    }

    protected abstract Task ReloadAsync();

    /// <summary>One database operation at a time per page (services share a DbContext per circuit).</summary>
    protected SemaphoreSlim Gate { get; } = new(1, 1);
    private bool _dirty;

    private void OnChanged(ChangeEvent e)
    {
        if (!WatchTables.Contains(e.Table)) return;
        _ = InvokeAsync(async () =>
        {
            if (!await Gate.WaitAsync(0)) { _dirty = true; return; } // a running action reloads afterwards
            try { await ReloadAsync(); StateHasChanged(); }
            catch { /* ignore background refresh errors */ }
            finally { Gate.Release(); }
        });
    }

    /// <summary>Runs an action; shows its message as a toast, or the error.</summary>
    protected async Task<bool> Run(Func<Task> action, string? ok = null)
    {
        Error = null;
        await Gate.WaitAsync();
        try
        {
            await action();
            if (ok != null) Toaster?.Show(ok);
            _dirty = false;
            await ReloadAsync();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            Error = ex.Message;
            Toaster?.Show(ex.Message);
            return false;
        }
        finally
        {
            if (_dirty) { _dirty = false; try { await ReloadAsync(); } catch { } }
            Gate.Release();
        }
    }

    /// <summary>Runs a read-only load under the gate (month navigation, filters).</summary>
    protected async Task Guard(Func<Task> load)
    {
        await Gate.WaitAsync();
        try { await load(); }
        finally { Gate.Release(); }
    }

    protected ValueTask ShowDialog(string id) => JS.InvokeVoidAsync("kd.show", id);
    protected ValueTask CloseDialog(string id) => JS.InvokeVoidAsync("kd.close", id);

    public virtual void Dispose()
    {
        Notifier.Changed -= OnChanged;
        GC.SuppressFinalize(this);
    }
}
