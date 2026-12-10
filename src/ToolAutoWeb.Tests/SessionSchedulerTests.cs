using Microsoft.Extensions.Logging.Abstractions;
using ToolAutoWeb.Automation;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;
using Xunit;

namespace ToolAutoWeb.Tests;

/// <summary>
/// Pure unit tests for SessionScheduler's bookkeeping — no browser/network involved,
/// using a fake ITaskRunner/ITaskRunnerFactory so termination can be simulated instantly.
/// </summary>
public sealed class SessionSchedulerTests
{
    private static SessionConfig BuildConfig(string id) => new()
    {
        Id = id,
        DisplayName = id,
        LoginUrl = "http://localhost/login.html",
        TargetUrl = "http://localhost/dashboard.html",
        Username = "u",
        Password = "p",
        Selectors = new LoginSelectors
        {
            UsernameSelector = "#u",
            PasswordSelector = "#p",
            SubmitSelector = "#s",
            LoggedInIndicatorSelector = "#l",
        },
    };

    [Fact]
    public async Task SelfTerminatedRunner_IsRemoved_SoSessionCanBeStartedAgain()
    {
        var factory = new FakeTaskRunnerFactory();
        var scheduler = new SessionScheduler(factory, NullLogger<SessionScheduler>.Instance);
        var config = BuildConfig("s1");
        scheduler.Register(config);

        await scheduler.StartAsync("s1");
        Assert.Single(factory.Created);
        Assert.Equal(1, factory.Created[0].StartCount);

        // Simulate the runner reaching a terminal state on its own (e.g. Faulted after
        // exceeding MaxRetries) without StopAsync ever being called.
        factory.Created[0].SimulateSelfTermination();
        await WaitUntilAsync(() => factory.Created.Count == 1 && IsRemovedFrom(scheduler, "s1"));

        // Before the fix, this would silently no-op forever because the stale entry
        // was never cleared from SessionScheduler's internal dictionary.
        await scheduler.StartAsync("s1");
        Assert.Equal(2, factory.Created.Count);
        Assert.Equal(1, factory.Created[1].StartCount);
    }

    [Fact]
    public async Task StartAsync_WhileAlreadyRunning_DoesNotStartASecondRunner()
    {
        var factory = new FakeTaskRunnerFactory();
        var scheduler = new SessionScheduler(factory, NullLogger<SessionScheduler>.Instance);
        var config = BuildConfig("s1");
        scheduler.Register(config);

        await scheduler.StartAsync("s1");
        await scheduler.StartAsync("s1"); // should no-op: s1 is already registered as running

        Assert.Equal(1, factory.Created[0].StartCount);
        Assert.True(factory.Created.Count <= 2); // a second FakeTaskRunner object may be constructed...
        if (factory.Created.Count == 2)
        {
            Assert.Equal(0, factory.Created[1].StartCount); // ...but StartAsync must never be called on it
        }
    }

    [Fact]
    public async Task StopAsync_ReportsStoppedAndRemovesRunner()
    {
        var factory = new FakeTaskRunnerFactory();
        var scheduler = new SessionScheduler(factory, NullLogger<SessionScheduler>.Instance);
        var config = BuildConfig("s1");
        scheduler.Register(config);

        await scheduler.StartAsync("s1");
        await scheduler.StopAsync("s1");

        // A session can be started again right after an explicit Stop too.
        await scheduler.StartAsync("s1");
        Assert.Equal(2, factory.Created.Count);
    }

    [Fact]
    public Task StartAsync_OnUnregisteredSession_Throws()
    {
        var factory = new FakeTaskRunnerFactory();
        var scheduler = new SessionScheduler(factory, NullLogger<SessionScheduler>.Instance);
        return Assert.ThrowsAsync<InvalidOperationException>(() => scheduler.StartAsync("missing"));
    }

    private static bool IsRemovedFrom(SessionScheduler scheduler, string sessionId)
    {
        try
        {
            scheduler.Pause(sessionId); // throws InvalidOperationException once the runner is gone
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
    }

    private sealed class FakeTaskRunner : ITaskRunner
    {
        private readonly TaskCompletionSource _completionSource =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeTaskRunner(string sessionId) => SessionId = sessionId;

        public string SessionId { get; }

        public Task Completion => _completionSource.Task;

        public int StartCount { get; private set; }

        public Task StartAsync(CancellationToken ct = default)
        {
            StartCount++;
            return Task.CompletedTask;
        }

        public void Pause()
        {
        }

        public void Resume()
        {
        }

        public Task StopAsync()
        {
            _completionSource.TrySetResult();
            return Task.CompletedTask;
        }

        public void SimulateSelfTermination() => _completionSource.TrySetResult();
    }

    private sealed class FakeTaskRunnerFactory : ITaskRunnerFactory
    {
        public List<FakeTaskRunner> Created { get; } = new();

        public ITaskRunner Create(SessionConfig config, IProgress<SessionState> progress)
        {
            var runner = new FakeTaskRunner(config.Id);
            Created.Add(runner);
            return runner;
        }
    }
}
