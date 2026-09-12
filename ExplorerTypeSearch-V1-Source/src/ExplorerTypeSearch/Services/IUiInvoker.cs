using System.Windows.Threading;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// UI-thread hop for the stale render guard. Production hops to the WPF
/// dispatcher (the guard must observe popup/session state on the UI thread);
/// tests substitute an inline or capturing invoker. The capturing variant is
/// what makes the second guard ("render-guard") deterministically testable:
/// it holds the render callback while the test advances session state, then
/// releases it into the new state — no timing assumptions.
/// </summary>
public interface IUiInvoker
{
    Task<bool> InvokeAsync(Func<bool> render);

    /// <summary>
    /// Fire-and-forget UI-thread post BELOW render priority (Background):
    /// already-queued renders paint first. For trailing work that must not
    /// delay pixels (the Explorer selection mirror) — never for rendering.
    /// </summary>
    void Post(Action work);
}

/// <summary>Production invoker: runs the guard on the WPF dispatcher.</summary>
public sealed class DispatcherUiInvoker : IUiInvoker
{
    private readonly Dispatcher _dispatcher;

    public DispatcherUiInvoker(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public Task<bool> InvokeAsync(Func<bool> render) => _dispatcher.InvokeAsync(render).Task;

    public void Post(Action work) =>
        _dispatcher.BeginInvoke(DispatcherPriority.Background, work);
}
