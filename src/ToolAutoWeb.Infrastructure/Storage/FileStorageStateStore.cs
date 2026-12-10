using Microsoft.Extensions.Options;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Infrastructure.Storage;

/// <summary>
/// Stores each session's Playwright StorageState as one JSON file under
/// {StorageStateDirectory}/{sessionId}.json (optionally AES-GCM encrypted).
/// </summary>
public sealed class FileStorageStateStore : IStorageStateStore
{
    private readonly string _directory;
    private readonly bool _encrypt;
    private readonly Lazy<StorageStateEncryptor> _encryptor;

    public FileStorageStateStore(IOptions<AutomationOptions> options)
    {
        var opts = options.Value;
        // Resolve relative to the app's own base directory, not the process's
        // current working directory (which varies depending on how/where it's launched).
        _directory = Path.IsPathRooted(opts.StorageStateDirectory)
            ? opts.StorageStateDirectory
            : Path.Combine(AppContext.BaseDirectory, opts.StorageStateDirectory);
        _encrypt = opts.EncryptStorageState;
        _encryptor = new Lazy<StorageStateEncryptor>(
            () => new StorageStateEncryptor(Path.Combine(_directory, ".key")));

        Directory.CreateDirectory(_directory);
    }

    public bool Exists(string sessionId) => File.Exists(GetPath(sessionId));

    public async Task<string?> LoadAsync(string sessionId, CancellationToken ct = default)
    {
        var path = GetPath(sessionId);
        if (!File.Exists(path))
        {
            return null;
        }

        if (_encrypt)
        {
            var payload = await File.ReadAllBytesAsync(path, ct);
            return _encryptor.Value.Decrypt(payload);
        }

        return await File.ReadAllTextAsync(path, ct);
    }

    public async Task SaveAsync(string sessionId, string storageStateJson, CancellationToken ct = default)
    {
        var path = GetPath(sessionId);

        if (_encrypt)
        {
            var payload = _encryptor.Value.Encrypt(storageStateJson);
            await File.WriteAllBytesAsync(path, payload, ct);
        }
        else
        {
            await File.WriteAllTextAsync(path, storageStateJson, ct);
        }
    }

    private string GetPath(string sessionId) => Path.Combine(_directory, $"{sessionId}.json");
}
