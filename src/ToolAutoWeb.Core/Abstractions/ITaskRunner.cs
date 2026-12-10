namespace ToolAutoWeb.Core.Abstractions;

/// <summary>
/// Drives one session's full lifecycle: context creation, login, then a repeating
/// task loop. Deliberately Playwright-agnostic so the App layer never needs to
/// reference the automation engine directly.
/// </summary>
public interface ITaskRunner
{
    string SessionId { get; }

    Task StartAsync(CancellationToken ct = default);

    void Pause();

    void Resume();

    Task StopAsync();
}
