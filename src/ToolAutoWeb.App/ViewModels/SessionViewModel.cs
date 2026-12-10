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

    public string StatusLabel => Status switch
    {
        SessionStatus.Idle => "Chưa chạy",
        SessionStatus.Starting => "Đang khởi tạo",
        SessionStatus.LoggingIn => "Đang đăng nhập",
        SessionStatus.Running => "Đang chạy",
        SessionStatus.Paused => "Tạm dừng",
        SessionStatus.Stopping => "Đang dừng",
        SessionStatus.Stopped => "Đã dừng",
        SessionStatus.Faulted => "Lỗi",
        _ => Status.ToString(),
    };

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

    private bool CanStart() => Status is SessionStatus.Idle or SessionStatus.Stopped or SessionStatus.Faulted;

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause() => _scheduler.Pause(Id);

    private bool CanPause() => Status == SessionStatus.Running;

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume() => _scheduler.Resume(Id);

    private bool CanResume() => Status == SessionStatus.Paused;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync() => _scheduler.StopAsync(Id);

    private bool CanStop() => Status is SessionStatus.Running or SessionStatus.Paused
        or SessionStatus.LoggingIn or SessionStatus.Starting;
}
