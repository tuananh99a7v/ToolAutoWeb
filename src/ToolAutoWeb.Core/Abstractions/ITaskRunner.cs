namespace ToolAutoWeb.Core.Abstractions;

/// <summary>
/// Drives one session's full lifecycle: context creation, login, then a repeating
/// task loop. Deliberately Playwright-agnostic so the App layer never needs to
/// reference the automation engine directly.
/// </summary>
public interface ITaskRunner
{
    string SessionId { get; }

    /// <summary>
    /// Completes when the runner's background loop ends for any reason — an explicit
    /// Stop, or self-termination (e.g. exceeding MaxRetries). Callers (the scheduler)
    /// use this to know when it's safe to let the session be started again.
    /// </summary>
    Task Completion { get; }

    Task StartAsync(CancellationToken ct = default);

    void Pause();

    void Resume();

    Task StopAsync();
}
