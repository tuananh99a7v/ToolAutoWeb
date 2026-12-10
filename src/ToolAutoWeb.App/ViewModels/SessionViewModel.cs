using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.App.ViewModels;

/// <summary>
/// UI-facing wrapper around one session. Only ever touches ISessionScheduler
/// (a Core abstraction) — never Playwright/Automation types directly.
/// </summary>
public partial class SessionViewModel : ViewModelBase
{
    private readonly ISessionScheduler _scheduler;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private SessionStatus _status = SessionStatus.Idle;

    [ObservableProperty]
    private string _message = "Chưa chạy";

    [ObservableProperty]
    private int _iterationCount;

    [ObservableProperty]
    private DateTimeOffset? _lastUpdateUtc;

    [ObservableProperty]
    private string? _lastError;

    public SessionViewModel(SessionConfig config, ISessionScheduler scheduler)
    {
        Id = config.Id;
        DisplayName = config.DisplayName;
        _scheduler = scheduler;
    }

    public string Id { get; }

    public string DisplayName { get; }

    public string StatusLabel => Status.ToLabel();

    /// <summary>Called by MainViewModel on the UI thread whenever the scheduler reports progress.</summary>
    public void Apply(SessionState state)
    {
        Status = state.Status;
        Message = state.Message;
        IterationCount = state.IterationCount;
        LastUpdateUtc = state.TimestampUtc;
        LastError = state.LastError;
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => _scheduler.StartAsync(Id);

    private bool CanStart() => Status.CanStart();

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause() => _scheduler.Pause(Id);

    private bool CanPause() => Status.CanPause();

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume() => _scheduler.Resume(Id);

    private bool CanResume() => Status.CanResume();

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync() => _scheduler.StopAsync(Id);

    private bool CanStop() => Status.CanStop();
}
