namespace ToolAutoWeb.Core.Abstractions;

/// <summary>
/// Persists Playwright StorageState (cookies + localStorage) as JSON per session id,
/// so a session doesn't need to re-run the login flow every start.
/// </summary>
public interface IStorageStateStore
{
    bool Exists(string sessionId);

    Task<string?> LoadAsync(string sessionId, CancellationToken ct = default);

    Task SaveAsync(string sessionId, string storageStateJson, CancellationToken ct = default);
}
