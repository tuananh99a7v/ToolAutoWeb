namespace ToolAutoWeb.Core.Models;

/// <summary>
/// CSS/text selectors describing a simple username+password login form,
/// plus how to detect an already-authenticated page (for StorageState reuse).
/// </summary>
public sealed record LoginSelectors
{
    public required string UsernameSelector { get; init; }
    public required string PasswordSelector { get; init; }
    public required string SubmitSelector { get; init; }

    /// <summary>Selector that is only visible/present once logged in (e.g. "#logout-button").</summary>
    public required string LoggedInIndicatorSelector { get; init; }

    /// <summary>Optional URL glob/regex Playwright should land on after a successful submit.</summary>
    public string? SuccessUrlPattern { get; init; }
}
