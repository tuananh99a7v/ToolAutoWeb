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

## Known unresolved issues (code-reviewed and verified, not yet fixed)

A full code review (8 finder angles + independent verification per finding) surfaced the following; they're
real, reproducible, and ranked here by severity. Check these before relying on the affected behavior or
before extending the code they touch:

1. **`SessionScheduler.StartAsync` (Automation/SessionScheduler.cs)** — a session whose `TaskRunner`
   self-terminates (`Faulted`) is never removed from `_runners`, so it can never be restarted from the UI
   (Start silently no-ops). The `ContainsKey`-then-write is also non-atomic, so two near-simultaneous
   `StartAsync` calls for the same id can orphan one `TaskRunner` (still running, unreachable by Stop).
2. **`BrowserManager` / `Program.cs`** — the DI `ServiceProvider` (and its singleton `IBrowserManager`) is
   never disposed on app shutdown, so the Chromium process is leaked as an orphan on every normal exit.
3. **`LoginFlow.EnsureLoggedInAsync`** — accepts a `CancellationToken` but never threads it into any
   Playwright call, so `Stop` during an in-flight login can't interrupt it and hangs for Playwright's own
   timeout (up to ~15-30s) instead of responding immediately.
4. **`TaskRunner.LoopAsync`** — off-by-one: `retryCount > MaxRetries` tolerates `MaxRetries + 1` failures
   before giving up, one more than configured.
5. **`TaskRunner.RunAsync`'s `finally` block** — `context.CloseAsync()` isn't wrapped in its own
   try/catch; if it throws, the exception escapes `StopAsync` and skips the final `Stopped` report.
6. **`FileStorageStateStore.SaveAsync`** — writes the StorageState file directly (no temp-file + atomic
   rename), so a crash mid-write corrupts it permanently until manually deleted.
7. **`ConfigurationFactory`** — written (wires `.AddCommandLine(args)`) but never called; `Program.cs`
   builds its own `IConfiguration` inline without it, so command-line config overrides are silently inert.
8. **`MainViewModel.StartAllAsync`** — calls `StartCommand.ExecuteAsync(null)` directly, bypassing
   `CanExecute` (CommunityToolkit.Mvvm's `AsyncRelayCommand.ExecuteAsync` doesn't check it), so "Start all"
   gives no feedback when a session (e.g. one stuck per #1) doesn't actually restart.
9. **`SessionViewModel`** — `SessionStatus` branching is duplicated across 5 independent members
   (`StatusLabel`, `CanStart`, `CanPause`, `CanResume`, `CanStop`) with no shared source of truth; adding a
   new `SessionStatus` value compiles fine but silently needs all 5 updated by hand.
