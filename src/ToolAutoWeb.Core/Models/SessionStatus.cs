namespace ToolAutoWeb.Core.Models;

public enum SessionStatus
{
    Idle,
    Starting,
    LoggingIn,
    Running,
    Paused,
    Stopping,
    Stopped,
    Faulted,
}
