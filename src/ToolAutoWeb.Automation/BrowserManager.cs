using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

public sealed class BrowserManager : IBrowserManager
{
    private readonly AutomationOptions _options;
    private readonly ILogger<BrowserManager> _logger;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public BrowserManager(IOptions<AutomationOptions> options, ILogger<BrowserManager> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IBrowser> GetBrowserAsync(CancellationToken ct = default)
    {
        if (_browser is { IsConnected: true })
        {
            return _browser;
        }

        await _initLock.WaitAsync(ct);
        try
        {
            if (_browser is { IsConnected: true })
            {
                return _browser;
            }

            _logger.LogInformation(
                "Khởi động Chromium (Headless={Headless}, SlowMo={SlowMo}ms)",
                _options.Headless, _options.SlowMoMs);

            _playwright ??= await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = _options.Headless,
                SlowMo = _options.SlowMoMs,
            });

            return _browser;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.CloseAsync();
        }

        _playwright?.Dispose();
    }
}
