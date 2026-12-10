using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

public sealed class LoginFlow : ILoginFlow
{
    private readonly IContextFactory _contextFactory;
    private readonly ILogger<LoginFlow> _logger;

    public LoginFlow(IContextFactory contextFactory, ILogger<LoginFlow> logger)
    {
        _contextFactory = contextFactory;
        _logger = logger;
    }

    public async Task EnsureLoggedInAsync(IPage page, IBrowserContext context, SessionConfig config, CancellationToken ct = default)
    {
        // Playwright's own call options take a Timeout, not a CancellationToken, so a Stop
        // request wouldn't otherwise interrupt a slow GotoAsync/WaitForURLAsync/etc. until
        // Playwright's own timeout elapses (up to ~15-30s). Wrapping each await in
        // .WaitAsync(ct) makes this method itself return promptly on cancellation — the
        // still-in-flight Playwright call is abandoned and cleaned up when TaskRunner
        // closes the BrowserContext right after.
        await page.GotoAsync(config.TargetUrl, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle }).WaitAsync(ct);

        if (await IsLoggedInAsync(page, config))
        {
            _logger.LogInformation("[{SessionId}] Session đã đăng nhập (từ StorageState tái sử dụng)", config.Id);
            return;
        }

        _logger.LogInformation("[{SessionId}] Chưa đăng nhập, điền form tại {LoginUrl}", config.Id, config.LoginUrl);

        await page.GotoAsync(config.LoginUrl, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle }).WaitAsync(ct);
        await page.FillAsync(config.Selectors.UsernameSelector, config.Username).WaitAsync(ct);
        await page.FillAsync(config.Selectors.PasswordSelector, config.Password).WaitAsync(ct);
        await page.ClickAsync(config.Selectors.SubmitSelector).WaitAsync(ct);

        if (!string.IsNullOrWhiteSpace(config.Selectors.SuccessUrlPattern))
        {
            await page.WaitForURLAsync(config.Selectors.SuccessUrlPattern, new PageWaitForURLOptions { Timeout = 15_000 }).WaitAsync(ct);
        }

        await page.Locator(config.Selectors.LoggedInIndicatorSelector)
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15_000 }).WaitAsync(ct);

        await _contextFactory.PersistStorageStateAsync(context, config, ct);
        _logger.LogInformation("[{SessionId}] Đăng nhập thành công", config.Id);
    }

    private static async Task<bool> IsLoggedInAsync(IPage page, SessionConfig config)
    {
        try
        {
            return await page.Locator(config.Selectors.LoggedInIndicatorSelector).IsVisibleAsync();
        }
        catch (PlaywrightException)
        {
            return false;
        }
    }
}
