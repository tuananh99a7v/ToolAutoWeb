using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using ToolAutoWeb.Automation;
using ToolAutoWeb.Core.Models;
using ToolAutoWeb.Infrastructure.Storage;
using Xunit;

namespace ToolAutoWeb.Tests;

[Collection("TestSite")]
public sealed class TaskRunnerTests
{
    private readonly TestSiteFixture _fixture;

    public TaskRunnerTests(TestSiteFixture fixture)
    {
        _fixture = fixture;
    }

    private (IContextFactory ContextFactory, LoginFlow LoginFlow, string StorageDir) BuildDependencies()
    {
        var storageDir = Path.Combine(Path.GetTempPath(), "toolautoweb-tests", Guid.NewGuid().ToString("N"));
        var store = new FileStorageStateStore(Options.Create(new AutomationOptions { StorageStateDirectory = storageDir }));
        var contextFactory = new ContextFactory(
            new StaticBrowserManager(_fixture.Browser),
            store,
            NullLogger<ContextFactory>.Instance);
        var loginFlow = new LoginFlow(contextFactory, NullLogger<LoginFlow>.Instance);
        return (contextFactory, loginFlow, storageDir);
    }

    private SessionConfig BuildConfig(string id, TimeSpan interval) => new()
    {
        Id = id,
        DisplayName = id,
        LoginUrl = $"{_fixture.Server.BaseUrl}/login.html",
        TargetUrl = $"{_fixture.Server.BaseUrl}/dashboard.html",
        Username = "demo1",
        Password = "pass1",
        Interval = interval,
        Selectors = new LoginSelectors
        {
            UsernameSelector = "#username",
            PasswordSelector = "#password",
            SubmitSelector = "#submit",
            LoggedInIndicatorSelector = "#logout",
            SuccessUrlPattern = "**/dashboard.html",
        },
    };

    [Fact]
    public async Task PauseThenResume_StopsThenContinuesIterationCount()
    {
        var (contextFactory, loginFlow, storageDir) = BuildDependencies();
        try
        {
            var config = BuildConfig(
                nameof(PauseThenResume_StopsThenContinuesIterationCount),
                TimeSpan.FromMilliseconds(300));

            var states = new List<SessionState>();
            var progress = new Progress<SessionState>(s => { lock (states) { states.Add(s); } });

            var runner = new TaskRunner(
                config, contextFactory, loginFlow,
                new TaskRunnerOptions { MaxRetries = 3, BaseBackoff = TimeSpan.FromMilliseconds(100), MaxBackoff = TimeSpan.FromSeconds(1) },
                progress, NullLogger<TaskRunner>.Instance);

            await runner.StartAsync();

            // Real browser + real login round trip in a shared/slow sandbox can take
            // a couple of seconds on its own, so the windows below are generous on purpose.
            await Task.Delay(4_000);

            int iterationsBeforePause;
            lock (states) { iterationsBeforePause = states.Count(s => s.Status == SessionStatus.Running && s.IterationCount > 0); }
            Assert.True(iterationsBeforePause >= 1, "Kỳ vọng ít nhất 1 vòng lặp chạy trước khi pause");

            runner.Pause();

            // Pause is cooperative: an iteration already past the checkpoint can still
            // finish once before the loop actually blocks. Let that settle first.
            await Task.Delay(500);
            int iterationsAtPauseSettled;
            lock (states) { iterationsAtPauseSettled = states.Count(s => s.Status == SessionStatus.Running && s.IterationCount > 0); }

            await Task.Delay(1_500);
            int iterationsDuringPause;
            lock (states) { iterationsDuringPause = states.Count(s => s.Status == SessionStatus.Running && s.IterationCount > 0); }
            Assert.Equal(iterationsAtPauseSettled, iterationsDuringPause);

            runner.Resume();
            await Task.Delay(2_000);

            int iterationsAfterResume;
            lock (states) { iterationsAfterResume = states.Count(s => s.Status == SessionStatus.Running && s.IterationCount > 0); }
            Assert.True(iterationsAfterResume > iterationsDuringPause, "Kỳ vọng vòng lặp tiếp tục tăng sau khi resume");

            await runner.StopAsync();

            // System.Progress<T>.Report() posts to the captured SynchronizationContext
            // (ThreadPool here, since xunit test threads have none) — give the last
            // callback a moment to actually run before asserting on `states`.
            await Task.Delay(300);
            lock (states) { Assert.Contains(states, s => s.Status == SessionStatus.Stopped); }
        }
        finally
        {
            if (Directory.Exists(storageDir))
            {
                Directory.Delete(storageDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task LoopFailsAfterLogin_RetriesWithBackoffThenFaults()
    {
        var (realContextFactory, _, storageDir) = BuildDependencies();
        try
        {
            var config = BuildConfig(
                nameof(LoopFailsAfterLogin_RetriesWithBackoffThenFaults),
                TimeSpan.FromMilliseconds(100));

            // Demonstrates Playwright route mocking: let the first two requests to
            // dashboard.html through (the pre-login check + the post-login landing),
            // so the real login genuinely succeeds, then abort every request after
            // that — simulating the *target* page going down mid-loop.
            var flakyContextFactory = new FailAfterNRequestsContextFactory(
                realContextFactory, "**/dashboard.html", succeedCount: 2);
            var loginFlow = new LoginFlow(flakyContextFactory, NullLogger<LoginFlow>.Instance);

            var states = new List<SessionState>();
            var progress = new Progress<SessionState>(s => { lock (states) { states.Add(s); } });

            var runner = new TaskRunner(
                config, flakyContextFactory, loginFlow,
                new TaskRunnerOptions { MaxRetries = 2, BaseBackoff = TimeSpan.FromMilliseconds(100), MaxBackoff = TimeSpan.FromMilliseconds(400) },
                progress, NullLogger<TaskRunner>.Instance);

            await runner.StartAsync();
            await Task.Delay(8_000);

            lock (states)
            {
                Assert.Contains(states, s => s.Status == SessionStatus.LoggingIn);
                Assert.Contains(states, s => s.Status == SessionStatus.Faulted && s.Message.Contains("Vượt quá"));
            }
        }
        finally
        {
            if (Directory.Exists(storageDir))
            {
                Directory.Delete(storageDir, recursive: true);
            }
        }
    }

    /// <summary>
    /// Wraps a real IContextFactory: lets the first N requests matching urlGlob
    /// through unmodified, then aborts every one after that — a deterministic
    /// way to simulate "the target page/service goes down" for retry tests.
    /// </summary>
    private sealed class FailAfterNRequestsContextFactory(IContextFactory inner, string urlGlob, int succeedCount) : IContextFactory
    {
        private int _count;

        public async Task<IBrowserContext> GetOrCreateContextAsync(SessionConfig config, CancellationToken ct = default)
        {
            var context = await inner.GetOrCreateContextAsync(config, ct);
            await context.RouteAsync(urlGlob, async route =>
            {
                var n = Interlocked.Increment(ref _count);
                if (n <= succeedCount)
                {
                    await route.ContinueAsync();
                }
                else
                {
                    await route.AbortAsync();
                }
            });
            return context;
        }

        public Task PersistStorageStateAsync(IBrowserContext context, SessionConfig config, CancellationToken ct = default) =>
            inner.PersistStorageStateAsync(context, config, ct);
    }
}
