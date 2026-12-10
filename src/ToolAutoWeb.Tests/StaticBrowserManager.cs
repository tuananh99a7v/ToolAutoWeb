using Microsoft.Playwright;
using ToolAutoWeb.Automation;

namespace ToolAutoWeb.Tests;

/// <summary>Wraps an already-launched IBrowser (owned by TestSiteFixture) as an IBrowserManager.</summary>
internal sealed class StaticBrowserManager(IBrowser browser) : IBrowserManager
{
    public Task<IBrowser> GetBrowserAsync(CancellationToken ct = default) => Task.FromResult(browser);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask; // fixture owns the real lifetime
}
