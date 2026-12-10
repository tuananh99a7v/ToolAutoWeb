using Microsoft.Playwright;

namespace ToolAutoWeb.Automation;

/// <summary>
/// Owns exactly one Playwright + Browser process for the whole app. Every
/// session gets its own BrowserContext from this single Browser instance —
/// contexts are cheap (separate cookie jar/localStorage/cache), full browser
/// processes are not, which is what makes scaling to dozens of sessions feasible.
/// </summary>
public interface IBrowserManager : IAsyncDisposable
{
    Task<IBrowser> GetBrowserAsync(CancellationToken ct = default);
}
