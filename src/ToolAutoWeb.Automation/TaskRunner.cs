using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Concurrency;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

/// <summary>
/// Runs one session's lifecycle: acquire context -> login -> repeat
/// "open TargetUrl, wait Interval" until stopped, with exponential backoff
/// retry on failures and cooperative pause/resume.
/// </summary>
public sealed class TaskRunner : ITaskRunner
{
    private readonly SessionConfig _config;
    private readonly IContextFactory _contextFactory;
    private readonly ILoginFlow _loginFlow;
    private readonly TaskRunnerOptions _options;
    private readonly IProgress<SessionState> _progress;
    private readonly ILogger<TaskRunner> _logger;

    private readonly PauseTokenSource _pauseTokenSource = new();
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private int _iteration;

    public TaskRunner(
        SessionConfig config,
        IContextFactory contextFactory,
        ILoginFlow loginFlow,
        TaskRunnerOptions options,
        IProgress<SessionState> progress,
        ILogger<TaskRunner> logger)
    {
        _config = config;
        _contextFactory = contextFactory;
        _loginFlow = loginFlow;
        _options = options;
        _progress = progress;
        _logger = logger;
    }

    public string SessionId => _config.Id;

    public Task Completion => _loopTask ?? Task.CompletedTask;

    public Task StartAsync(CancellationToken ct = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loopTask = RunAsync(_cts.Token);
        return Task.CompletedTask;
    }

    public void Pause()
    {
        _pauseTokenSource.Pause();
        Report(SessionStatus.Paused, "Đã tạm dừng.");
    }

    public void Resume()
    {
        _pauseTokenSource.Resume();
        Report(SessionStatus.Running, "Đã tiếp tục.");
    }

    public async Task StopAsync()
    {
        if (_cts is null)
        {
            return;
        }

        Report(SessionStatus.Stopping, "Đang dừng...");
        _cts.Cancel();
        _pauseTokenSource.Resume(); // giải phóng nếu đang pause, để vòng lặp thấy cancellation ngay

        try
        {
            if (_loopTask is not null)
            {
                await _loopTask;
            }
        }
        catch (OperationCanceledException)
        {
            // expected
        }

        Report(SessionStatus.Stopped, "Đã dừng.");
    }

    private async Task RunAsync(CancellationToken ct)
    {
        IBrowserContext? context = null;
        try
        {
            Report(SessionStatus.Starting, "Đang khởi tạo browser context...");
            context = await _contextFactory.GetOrCreateContextAsync(_config, ct);
            var page = await context.NewPageAsync();

            Report(SessionStatus.LoggingIn, "Đang đăng nhập...");
            await _loginFlow.EnsureLoggedInAsync(page, context, _config, ct);

            await LoopAsync(page, ct);
        }
        catch (OperationCanceledException)
        {
            // stop requested — StopAsync() reports the final Stopped state.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[{SessionId}] Lỗi không khôi phục được", _config.Id);
            Report(SessionStatus.Faulted, $"Lỗi: {ex.Message}", error: ex.Message);
        }
        finally
        {
            if (context is not null)
            {
                try
                {
                    await context.CloseAsync();
                }
                catch (Exception ex)
                {
                    // Closing a context that's already tearing down (e.g. browser process
                    // gone) must never escape here — it would skip StopAsync's final
                    // "Stopped" report and surface as an unhandled exception to the caller.
                    _logger.LogWarning(ex, "[{SessionId}] Lỗi khi đóng BrowserContext (bỏ qua)", _config.Id);
                }
            }
        }
    }

    private async Task LoopAsync(IPage page, CancellationToken ct)
    {
        var backoff = _options.BaseBackoff;
        var retryCount = 0;

        while (!ct.IsCancellationRequested)
        {
            await _pauseTokenSource.Token.WaitWhilePausedAsync(ct);
            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                Report(SessionStatus.Running, $"Vòng lặp #{_iteration + 1}: mở {_config.TargetUrl}");
                await page.GotoAsync(_config.TargetUrl, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });

                _iteration++;
                retryCount = 0;
                backoff = _options.BaseBackoff;

                Report(SessionStatus.Running, $"Hoàn thành vòng #{_iteration}, chờ {_config.Interval.TotalSeconds:0}s");
                await Task.Delay(_config.Interval, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                retryCount++;
                _logger.LogWarning(ex, "[{SessionId}] Lỗi vòng lặp, lần thử {Retry}/{Max}", _config.Id, retryCount, _options.MaxRetries);

                if (retryCount >= _options.MaxRetries)
                {
                    Report(SessionStatus.Faulted, $"Vượt quá {_options.MaxRetries} lần thử lại, dừng session.", error: ex.Message);
                    return;
                }

                Report(SessionStatus.Faulted, $"Lỗi: {ex.Message}, thử lại sau {backoff.TotalSeconds:0}s", error: ex.Message);
                await Task.Delay(backoff, ct);
                backoff = TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 2, _options.MaxBackoff.TotalMilliseconds));
            }
        }
    }

    private void Report(SessionStatus status, string message, string? error = null)
    {
        _progress.Report(new SessionState
        {
            SessionId = _config.Id,
            Status = status,
            Message = message,
            IterationCount = _iteration,
            LastError = error,
        });
    }
}
