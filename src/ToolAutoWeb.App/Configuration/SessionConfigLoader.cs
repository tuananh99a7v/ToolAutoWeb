using System.Text.Json;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.App.Configuration;

public static class SessionConfigLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static List<SessionConfig> LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var dtos = JsonSerializer.Deserialize<List<SessionConfigDto>>(json, JsonOptions) ?? [];
        return dtos.Select(ToSessionConfig).ToList();
    }

    private static SessionConfig ToSessionConfig(SessionConfigDto dto) => new()
    {
        Id = dto.Id,
        DisplayName = dto.DisplayName,
        LoginUrl = dto.LoginUrl,
        TargetUrl = dto.TargetUrl,
        Username = dto.Username,
        Password = dto.Password,
        Interval = TimeSpan.FromSeconds(dto.IntervalSeconds),
        Selectors = new LoginSelectors
        {
            UsernameSelector = dto.Selectors.UsernameSelector,
            PasswordSelector = dto.Selectors.PasswordSelector,
            SubmitSelector = dto.Selectors.SubmitSelector,
            LoggedInIndicatorSelector = dto.Selectors.LoggedInIndicatorSelector,
            SuccessUrlPattern = dto.Selectors.SuccessUrlPattern,
        },
    };

    private sealed class SessionConfigDto
    {
        public required string Id { get; init; }
        public required string DisplayName { get; init; }
        public required string LoginUrl { get; init; }
        public required string TargetUrl { get; init; }
        public required string Username { get; init; }
        public required string Password { get; init; }
        public int IntervalSeconds { get; init; } = 30;
        public required LoginSelectorsDto Selectors { get; init; }
    }

    private sealed class LoginSelectorsDto
    {
        public required string UsernameSelector { get; init; }
        public required string PasswordSelector { get; init; }
        public required string SubmitSelector { get; init; }
        public required string LoggedInIndicatorSelector { get; init; }
        public string? SuccessUrlPattern { get; init; }
    }
}
