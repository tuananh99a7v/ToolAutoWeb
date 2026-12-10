using Microsoft.Playwright;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

/// <summary>Creates/reuses one isolated BrowserContext per SessionConfig.</summary>
public interface IContextFactory
{
    Task<IBrowserContext> GetOrCreateContextAsync(SessionConfig config, CancellationToken ct = default);

    Task PersistStorageStateAsync(IBrowserContext context, SessionConfig config, CancellationToken ct = default);
}
