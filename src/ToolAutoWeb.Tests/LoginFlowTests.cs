using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using ToolAutoWeb.Automation;
using ToolAutoWeb.Core.Models;
using ToolAutoWeb.Infrastructure.Storage;
using Xunit;

namespace ToolAutoWeb.Tests;

[Collection("TestSite")]
public sealed class LoginFlowTests : IDisposable
{
    private readonly TestSiteFixture _fixture;
    private readonly string _storageDir;
    private readonly ContextFactory _contextFactory;
    private readonly LoginFlow _loginFlow;

    public LoginFlowTests(TestSiteFixture fixture)
    {
        _fixture = fixture;
        _storageDir = Path.Combine(Path.GetTempPath(), "toolautoweb-tests", Guid.NewGuid().ToString("N"));

        var store = new FileStorageStateStore(Options.Create(new AutomationOptions
        {
            StorageStateDirectory = _storageDir,
        }));

        _contextFactory = new ContextFactory(
            new StaticBrowserManager(_fixture.Browser),
            store,
            NullLogger<ContextFactory>.Instance);

        _loginFlow = new LoginFlow(_contextFactory, NullLogger<LoginFlow>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_storageDir))
        {
            Directory.Delete(_storageDir, recursive: true);
        }
    }

    private SessionConfig BuildConfig(string id) => new()
    {
        Id = id,
        DisplayName = id,
        LoginUrl = $"{_fixture.Server.BaseUrl}/login.html",
        TargetUrl = $"{_fixture.Server.BaseUrl}/dashboard.html",
        Username = "demo1",
        Password = "pass1",
        Interval = TimeSpan.FromSeconds(30),
        Selectors = new LoginSelectors
        {
            UsernameSelector = "#username",
            PasswordSelector = "#password",
            SubmitSelector = "#submit",
            LoggedInIndicatorSelector = "#logout",
            SuccessUrlPattern = "**/dashboard.html",
        },
    };

    [Fact]
    public async Task FreshLogin_FillsFormAndPersistsStorageState()
    {
        var config = BuildConfig(nameof(FreshLogin_FillsFormAndPersistsStorageState));

        await using var context = await _contextFactory.GetOrCreateContextAsync(config);
        var page = await context.NewPageAsync();

        await _loginFlow.EnsureLoggedInAsync(page, context, config);

        Assert.EndsWith("/dashboard.html", page.Url);
        Assert.True(await page.Locator("#logout").IsVisibleAsync());

        var store = new FileStorageStateStore(Options.Create(new AutomationOptions { StorageStateDirectory = _storageDir }));
        Assert.True(store.Exists(config.Id));
    }

    [Fact]
    public async Task SecondRun_ReusesStorageState_NeverVisitsLoginForm()
    {
        var config = BuildConfig(nameof(SecondRun_ReusesStorageState_NeverVisitsLoginForm));

        // first run performs a real form login and saves StorageState
        await using (var context = await _contextFactory.GetOrCreateContextAsync(config))
        {
            var page = await context.NewPageAsync();
            await _loginFlow.EnsureLoggedInAsync(page, context, config);
        }

        // second run: a brand new context loaded from the saved StorageState
        await using var reusedContext = await _contextFactory.GetOrCreateContextAsync(config);
        var reusedPage = await reusedContext.NewPageAsync();

        var navigatedUrls = new List<string>();
        reusedPage.FrameNavigated += (_, frame) => navigatedUrls.Add(frame.Url);

        await _loginFlow.EnsureLoggedInAsync(reusedPage, reusedContext, config);

        Assert.DoesNotContain(navigatedUrls, url => url.Contains("login.html"));
        Assert.True(await reusedPage.Locator("#logout").IsVisibleAsync());
    }

    [Fact]
    public async Task MockedLoginRoute_Failing_ThrowsTimeoutWaitingForIndicator()
    {
        // Demonstrates Playwright route mocking: force the login POST to fail
        // without needing to change the (real) test site, then assert LoginFlow
        // surfaces that as a failure instead of silently "succeeding".
        var config = BuildConfig(nameof(MockedLoginRoute_Failing_ThrowsTimeoutWaitingForIndicator));

        await using var context = await _contextFactory.GetOrCreateContextAsync(config);
        var page = await context.NewPageAsync();

        await page.RouteAsync("**/api/login", route => route.FulfillAsync(new RouteFulfillOptions
        {
            Status = 500,
            ContentType = "text/plain",
            Body = "forced failure for test",
        }));

        await Assert.ThrowsAsync<System.TimeoutException>(() =>
            _loginFlow.EnsureLoggedInAsync(page, context, config));
    }
}
