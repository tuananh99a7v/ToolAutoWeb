namespace ToolAutoWeb.Core.Models;

/// <summary>
/// Static, per-account configuration for one automated session. One instance
/// of this maps 1:1 to one Playwright BrowserContext + one StorageState file.
/// </summary>
public sealed record SessionConfig
{
    /// <summary>Stable unique id, also used as the StorageState file name.</summary>
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    public required string LoginUrl { get; init; }

    /// <summary>URL the repeating task loop opens on each iteration.</summary>
    public required string TargetUrl { get; init; }

    public required string Username { get; init; }

    public required string Password { get; init; }

    public required LoginSelectors Selectors { get; init; }

    /// <summary>How long to wait between loop iterations.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);
}
