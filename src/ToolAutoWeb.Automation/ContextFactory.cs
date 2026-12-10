using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

public sealed class ContextFactory : IContextFactory
{
    private readonly IBrowserManager _browserManager;
    private readonly IStorageStateStore _storageStateStore;
    private readonly ILogger<ContextFactory> _logger;

    public ContextFactory(
        IBrowserManager browserManager,
        IStorageStateStore storageStateStore,
        ILogger<ContextFactory> logger)
    {
        _browserManager = browserManager;
        _storageStateStore = storageStateStore;
        _logger = logger;
    }

    public async Task<IBrowserContext> GetOrCreateContextAsync(SessionConfig config, CancellationToken ct = default)
    {
        var browser = await _browserManager.GetBrowserAsync(ct);
        var existingState = await _storageStateStore.LoadAsync(config.Id, ct);

        var options = new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 800 },
        };

        if (existingState is not null)
        {
            _logger.LogInformation("[{SessionId}] Nạp StorageState đã lưu, bỏ qua login form", config.Id);
            options.StorageState = existingState;
        }

        return await browser.NewContextAsync(options);
    }

    public async Task PersistStorageStateAsync(IBrowserContext context, SessionConfig config, CancellationToken ct = default)
    {
        var json = await context.StorageStateAsync();
        await _storageStateStore.SaveAsync(config.Id, json, ct);
        _logger.LogInformation("[{SessionId}] Đã lưu StorageState mới", config.Id);
    }
}
