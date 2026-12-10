namespace ToolAutoWeb.Core.Models;

/// <summary>
/// Single source of truth for "what can I do from this status" — used by the UI layer's
/// CanExecute predicates so adding a new SessionStatus only means updating this file.
/// </summary>
public static class SessionStatusExtensions
{
    public static bool CanStart(this SessionStatus status) =>
        status is SessionStatus.Idle or SessionStatus.Stopped or SessionStatus.Faulted;

    public static bool CanPause(this SessionStatus status) =>
        status is SessionStatus.Running;

    public static bool CanResume(this SessionStatus status) =>
        status is SessionStatus.Paused;

    public static bool CanStop(this SessionStatus status) =>
        status is SessionStatus.Running or SessionStatus.Paused or SessionStatus.LoggingIn or SessionStatus.Starting;

    public static string ToLabel(this SessionStatus status) => status switch
    {
        SessionStatus.Idle => "Chưa chạy",
        SessionStatus.Starting => "Đang khởi tạo",
        SessionStatus.LoggingIn => "Đang đăng nhập",
        SessionStatus.Running => "Đang chạy",
        SessionStatus.Paused => "Tạm dừng",
        SessionStatus.Stopping => "Đang dừng",
        SessionStatus.Stopped => "Đã dừng",
        SessionStatus.Faulted => "Lỗi",
        _ => status.ToString(),
    };
}
