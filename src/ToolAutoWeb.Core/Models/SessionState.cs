namespace ToolAutoWeb.Core.Models;

/// <summary>
/// Immutable snapshot of a running session's status, reported from the
/// Automation layer up to the UI via IProgress&lt;SessionState&gt;.
/// </summary>
public sealed record SessionState
{
    public required string SessionId { get; init; }
    public required SessionStatus Status { get; init; }
    public required string Message { get; init; }
    public int IterationCount { get; init; }
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
    public string? LastError { get; init; }
}
