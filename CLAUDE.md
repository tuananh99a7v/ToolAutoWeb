# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

ToolAutoWeb is a multi-session desktop automation lab: an Avalonia UI (.NET 8) app that manages several
independent "login sessions" against a web app, each one a separate Playwright `BrowserContext` that
logs in, persists its cookie/localStorage state (`StorageState`), then repeats a task loop (open a URL,
wait, repeat) with pause/resume/stop controlled from the UI. It is explicitly a learning/lab project —
only point it at a web app you control (the bundled `ToolAutoWeb.TestSite`) or one that permits
automation, never at third-party services whose ToS forbids it.

## Build, test, run

```bash
dotnet build                                          # whole solution

dotnet run --project src/ToolAutoWeb.TestSite -- 5178  # local cookie-auth test site (demo1/pass1, demo2/pass2)
node src/ToolAutoWeb.App/bin/Debug/net8.0/.playwright/package/cli.js install chromium   # once, after first build
dotnet run --project src/ToolAutoWeb.App               # the Avalonia app; sessions.json points at the test site above

dotnet test src/ToolAutoWeb.Tests                      # xUnit — spins up a real Chromium + the test site
dotnet test src/ToolAutoWeb.Tests --filter FullyQualifiedName~LoginFlowTests   # single test class
```

Environment quirk seen during development on a Linux sandbox: if the working tree sits on a `noexec`-mounted
filesystem, `dotnet run`/`dotnet test` fail trying to execute the apphost or Playwright's bundled Node
driver. Workaround: `dotnet build -o <exec-permitted-dir>` then run the dll from there
(`dotnet ToolAutoWeb.dll`). Not relevant on a normal Windows/Linux dev machine.

## Architecture

Five projects under `src/`, layered so that **only `ToolAutoWeb.App/Program.cs` (the DI composition root)
ever references Playwright concrete types** — view models talk exclusively to `Core` interfaces:

- **`ToolAutoWeb.Core`** — domain models (`SessionConfig`, `SessionState`, `SessionStatus`, `LoginSelectors`,
  `TaskRunnerOptions`, `AutomationOptions`) and interfaces (`ISessionScheduler`, `ITaskRunner`,
  `ITaskRunnerFactory`, `IStorageStateStore`) plus `PauseTokenSource` (cooperative pause/resume, no
  polling). Has zero third-party dependencies by design.
- **`ToolAutoWeb.Infrastructure`** — `FileStorageStateStore` (per-session StorageState JSON, optional
  AES-GCM via `StorageStateEncryptor`), `SerilogConfigurator`, `ConfigurationFactory`.
- **`ToolAutoWeb.Automation`** — the Playwright wrapper: `BrowserManager` (one shared `Browser` process),
  `ContextFactory` (one `BrowserContext` per session, loads/saves `StorageState`), `LoginFlow` (fills the
  login form, waits for a success condition, persists state), `TaskRunner` (the per-session async loop:
  retry + exponential backoff, cancellable, pausable), `SessionScheduler` (owns all running `TaskRunner`s,
  fans out `IProgress<SessionState>` into one `StatusChanged` event).
- **`ToolAutoWeb.App`** — Avalonia MVVM (CommunityToolkit.Mvvm) + the DI composition root. `Program.cs`
  wires `ServiceCollection`, binds `appsettings.json` → `AutomationOptions`/`TaskRunnerOptions`, loads
  `sessions.json` → registers each `SessionConfig` with the scheduler. `MainViewModel` holds
  `ObservableCollection<SessionViewModel>` and marshals `ISessionScheduler.StatusChanged` to the UI thread
  via `Dispatcher.UIThread.Post`. `SessionViewModel` exposes Start/Pause/Resume/Stop as
  `[RelayCommand(CanExecute=...)]` gated on `SessionStatus`.
- **`ToolAutoWeb.TestSite`** — a minimal `HttpListener`-based cookie-auth site (in-memory users, no
  HTTPS/CSRF) used as the safe, self-controlled login target for manual runs and for `ToolAutoWeb.Tests`.
- **`ToolAutoWeb.Tests`** — xUnit, exercises `LoginFlow`/`TaskRunner` against a real headless Chromium +
  the real `TestSiteServer` (shared once per test collection via `TestSiteFixture`), including Playwright
  route-mocking (`page.RouteAsync`) to simulate a failing login or a target page going down mid-loop.

### Key design decisions worth knowing before changing this code

- **Avalonia over WPF**: the original ask was WPF, but WPF only runs on Windows; Avalonia (same
  XAML/MVVM model) was substituted so the app builds and runs on Linux/macOS too.
- **Playwright over WebView2/Selenium/PuppeteerSharp**: Avalonia's official embeddable WebView
  (`Avalonia.Controls.WebView`) requires a paid Avalonia Accelerate license, so there's no live embedded
  browser view in this app — pages are driven headlessly and previewed via screenshot instead. Playwright
  was chosen over Selenium/PuppeteerSharp specifically for `BrowserContext` (cheap, isolated
  cookie/localStorage per session off one shared `Browser`) and the native `StorageState` API, which map
  directly onto "many independent sessions that don't need to re-login every run."
- **`SessionConfig.TargetUrl` is reused for two things**: it's both the page `LoginFlow` checks for an
  "already logged in" indicator *and* the page `TaskRunner`'s loop repeatedly opens. This is a known
  simplification (see below) — if a session ever needs a different auth-check page than its task page,
  this conflation needs splitting first.

## Code-reviewed issues (found, verified, and fixed)

A full code review (8 finder angles + independent verification per finding) surfaced 9 real,
reproducible issues, all since fixed and covered by tests (including a new `SessionSchedulerTests.cs`
that didn't exist before — `SessionScheduler` had zero direct test coverage until then). Kept here as a
map of non-obvious behavior to be aware of when touching this code again:

1. **`SessionScheduler.StartAsync`** — a session whose `TaskRunner` self-terminated (`Faulted`) used to
   never be removed from `_runners`, so it could never be restarted from the UI. **Fixed**: `ITaskRunner`
   now exposes a `Completion` task; `StartAsync` uses an atomic `TryAdd` (was check-then-write) and
   attaches a continuation on `Completion` that removes the exact `(id, runner)` pair when the loop ends
   for any reason, not just an explicit `Stop`.
2. **`BrowserManager` / `Program.cs`** — the Chromium process was leaked on normal app exit because the DI
   `ServiceProvider` was never disposed. **Fixed**: `Program.Main`'s `finally` now calls
   `_serviceProvider.DisposeAsync()`, which cascades into `BrowserManager.DisposeAsync()`.
3. **`LoginFlow.EnsureLoggedInAsync`** — the `CancellationToken` parameter wasn't threaded into any
   Playwright call, so `Stop` during an in-flight login had to wait out Playwright's own timeout (up to
   ~15-30s). **Fixed**: every Playwright await in this method is wrapped in `.WaitAsync(ct)`, so the method
   itself returns promptly on cancellation (the abandoned in-flight call gets cleaned up when `TaskRunner`
   closes the `BrowserContext` right after).
4. **`TaskRunner.LoopAsync`** — off-by-one: `retryCount > MaxRetries` tolerated one extra failure beyond
   what was configured. **Fixed**: changed to `retryCount >= MaxRetries`.
5. **`TaskRunner.RunAsync`'s `finally` block** — an exception from `context.CloseAsync()` could escape
   `StopAsync` and skip the final `Stopped` report. **Fixed**: wrapped in its own try/catch, logged and
   swallowed.
6. **`FileStorageStateStore.SaveAsync`** — wrote the StorageState file in place, so a crash mid-write could
   corrupt it. **Fixed**: writes to a `.tmp` file then `File.Move(..., overwrite: true)` (atomic rename).
7. **`ConfigurationFactory`** — was written (wires `.AddCommandLine(args)`) but never called from
   `Program.cs`, so command-line config overrides were silently inert. **Fixed**: `Program.Main` now calls
   `ConfigurationFactory.Build(...)`; e.g. `--TaskRunner:MaxRetries=1` now actually takes effect.
8. **`MainViewModel.StartAllAsync`** — called `StartCommand.ExecuteAsync(null)` directly, bypassing
   `CanExecute`. **Fixed**: filters with `.Where(s => s.StartCommand.CanExecute(null))` first.
9. **`SessionViewModel`** — `SessionStatus` branching was duplicated across 5 members with no shared
   source of truth. **Fixed**: centralized into `SessionStatus` extension methods
   (`Core/Models/SessionStatusExtensions.cs`: `CanStart`/`CanPause`/`CanResume`/`CanStop`/`ToLabel`) that
   both `SessionViewModel` and any future consumer delegate to.
