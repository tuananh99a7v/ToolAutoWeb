namespace ToolAutoWeb.Core.Concurrency;

/// <summary>
/// Cooperative pause/resume primitive (the well-known "PauseToken" pattern):
/// unlike CancellationToken, waiting here can be lifted again via Resume().
/// </summary>
public sealed class PauseTokenSource
{
    private volatile TaskCompletionSource<bool> _resumeSignal = CreateCompletedSignal();

    public bool IsPaused { get; private set; }

    public PauseToken Token => new(this);

    public void Pause()
    {
        if (IsPaused)
        {
            return;
        }

        IsPaused = true;
        _resumeSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Resume()
    {
        if (!IsPaused)
        {
            return;
        }

        IsPaused = false;
        _resumeSignal.TrySetResult(true);
    }

    internal Task WaitWhilePausedAsync(CancellationToken ct) =>
        IsPaused ? _resumeSignal.Task.WaitAsync(ct) : Task.CompletedTask;

    private static TaskCompletionSource<bool> CreateCompletedSignal()
    {
        var tcs = new TaskCompletionSource<bool>();
        tcs.SetResult(true);
        return tcs;
    }
}

public readonly struct PauseToken
{
    private readonly PauseTokenSource? _source;

    internal PauseToken(PauseTokenSource source) => _source = source;

    public bool IsPaused => _source?.IsPaused ?? false;

    public Task WaitWhilePausedAsync(CancellationToken ct = default) =>
        _source?.WaitWhilePausedAsync(ct) ?? Task.CompletedTask;
}
