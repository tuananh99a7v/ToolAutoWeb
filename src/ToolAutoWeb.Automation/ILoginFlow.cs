using Microsoft.Playwright;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

/// <summary>
/// Ensures a page is authenticated: reuses the context's StorageState if it
/// already looks logged in, otherwise drives the login form and persists
/// the resulting StorageState for next time.
/// </summary>
public interface ILoginFlow
{
    Task EnsureLoggedInAsync(IPage page, IBrowserContext context, SessionConfig config, CancellationToken ct = default);
}
