using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Core.Abstractions;

/// <summary>
/// Owns the set of running ITaskRunner instances (one per session) and fans out
/// their status reports through a single event the UI layer subscribes to.
/// </summary>
public interface ISessionScheduler
{
    event Action<SessionState>? StatusChanged;

    IReadOnlyCollection<string> SessionIds { get; }

    SessionConfig GetConfig(string sessionId);

    void Register(SessionConfig config);

    Task StartAsync(string sessionId);

    void Pause(string sessionId);

    void Resume(string sessionId);

    Task StopAsync(string sessionId);

    Task StopAllAsync();
}
