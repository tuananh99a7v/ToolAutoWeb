using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

public sealed class SessionScheduler : ISessionScheduler
{
    private readonly ITaskRunnerFactory _runnerFactory;
    private readonly ILogger<SessionScheduler> _logger;

    private readonly ConcurrentDictionary<string, SessionConfig> _configs = new();
    private readonly ConcurrentDictionary<string, ITaskRunner> _runners = new();

    public SessionScheduler(ITaskRunnerFactory runnerFactory, ILogger<SessionScheduler> logger)
    {
        _runnerFactory = runnerFactory;
        _logger = logger;
    }

    public event Action<SessionState>? StatusChanged;

    public IReadOnlyCollection<string> SessionIds => _configs.Keys.ToList();

    public SessionConfig GetConfig(string sessionId) =>
        _configs.TryGetValue(sessionId, out var config)
            ? config
            : throw new InvalidOperationException($"Session '{sessionId}' chưa được đăng ký.");

    public void Register(SessionConfig config)
    {
        _configs[config.Id] = config;
    }

    public Task StartAsync(string sessionId)
    {
        if (!_configs.TryGetValue(sessionId, out var config))
        {
            throw new InvalidOperationException($"Session '{sessionId}' chưa được đăng ký (gọi Register trước).");
        }

        var progress = new Progress<SessionState>(state => StatusChanged?.Invoke(state));
        var runner = _runnerFactory.Create(config, progress);

        // TryAdd makes "is a runner already registered for this id" atomic — two StartAsync
        // calls racing for the same sessionId can no longer both pass and have the second
        // silently orphan the first (which ContainsKey-then-assign allowed).
        if (!_runners.TryAdd(sessionId, runner))
        {
            _logger.LogWarning("[{SessionId}] Đã đang chạy, bỏ qua StartAsync", sessionId);
            return Task.CompletedTask;
        }

        // A runner that self-terminates (e.g. Faulted after exceeding MaxRetries) must not
        // stay registered forever — that would make the session permanently unstartable
        // even though SessionViewModel.CanStart re-enables the Start button for it. Remove
        // only this exact (id, runner) pair so we never clobber a newer runner for the same id.
        _ = runner.Completion.ContinueWith(
            _ => ((ICollection<KeyValuePair<string, ITaskRunner>>)_runners)
                .Remove(new KeyValuePair<string, ITaskRunner>(sessionId, runner)),
            TaskScheduler.Default);

        return runner.StartAsync();
    }

    public void Pause(string sessionId) => GetRunner(sessionId).Pause();

    public void Resume(string sessionId) => GetRunner(sessionId).Resume();

    public async Task StopAsync(string sessionId)
    {
        if (_runners.TryRemove(sessionId, out var runner))
        {
            await runner.StopAsync();
        }
    }

    public Task StopAllAsync() => Task.WhenAll(_runners.Keys.ToList().Select(StopAsync));

    private ITaskRunner GetRunner(string sessionId) =>
        _runners.TryGetValue(sessionId, out var runner)
            ? runner
            : throw new InvalidOperationException($"Session '{sessionId}' chưa chạy.");
}
