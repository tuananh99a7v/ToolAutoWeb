namespace ToolAutoWeb.Core.Models;

/// <summary>Retry/backoff tuning for TaskRunner's loop, shared across sessions.</summary>
public sealed class TaskRunnerOptions
{
    public int MaxRetries { get; set; } = 5;
    public TimeSpan BaseBackoff { get; set; } = TimeSpan.FromSeconds(2);
    public TimeSpan MaxBackoff { get; set; } = TimeSpan.FromMinutes(2);
}
