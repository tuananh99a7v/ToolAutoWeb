using Microsoft.Playwright;
using ToolAutoWeb.TestSite;
using Xunit;

namespace ToolAutoWeb.Tests;

/// <summary>
/// Shared across every test in the "TestSite" collection: one local HTTP server
/// + one Playwright Chromium instance, launched once since both are expensive.
/// Individual tests still get their own isolated BrowserContext.
/// </summary>
public sealed class TestSiteFixture : IAsyncLifetime
{
    private IPlaywright? _playwright;

    public TestSiteServer Server { get; private set; } = null!;

    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Server = new TestSiteServer(port: 5179, wwwroot: ResolveWwwroot());
        await Server.StartAsync();

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    public async Task DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.CloseAsync();
        }

        _playwright?.Dispose();
        await Server.DisposeAsync();
    }

    private static string ResolveWwwroot()
    {
        // ToolAutoWeb.TestSite copies its own wwwroot next to its assembly; walk up
        // from this test assembly's output dir to find that sibling project's output.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        var candidate = Path.Combine(dir.FullName, "wwwroot");
        return Directory.Exists(candidate)
            ? candidate
            : throw new DirectoryNotFoundException(
                $"Không tìm thấy wwwroot cạnh {dir.FullName}. Đảm bảo ToolAutoWeb.TestSite được build cùng.");
    }
}

[CollectionDefinition("TestSite")]
public sealed class TestSiteCollection : ICollectionFixture<TestSiteFixture>
{
}
