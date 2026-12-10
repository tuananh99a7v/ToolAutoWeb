using System.Security.Cryptography;
using System.Text;

namespace ToolAutoWeb.Infrastructure.Storage;

/// <summary>
/// AES-GCM encryption for StorageState JSON at rest. The key is read from the
/// TOOLAUTOWEB_SSKEY environment variable (base64, 32 bytes) if present,
/// otherwise a key file is generated next to the storage directory on first
/// run. This is "good enough for a local lab" — for production, use DPAPI
/// (Windows), a KMS, or a proper secrets manager instead of a key-on-disk.
/// </summary>
public sealed class StorageStateEncryptor
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public StorageStateEncryptor(string keyFilePath)
    {
        _key = ResolveKey(keyFilePath);
    }

    public byte[] Encrypt(string plaintext)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plainBytes, cipher, tag);

        // layout: nonce | tag | ciphertext
        var result = new byte[NonceSize + TagSize + cipher.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, result, NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, result, NonceSize + TagSize, cipher.Length);
        return result;
    }

    public string Decrypt(byte[] payload)
    {
        var nonce = payload[..NonceSize];
        var tag = payload[NonceSize..(NonceSize + TagSize)];
        var cipher = payload[(NonceSize + TagSize)..];
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] ResolveKey(string keyFilePath)
    {
        var envKey = Environment.GetEnvironmentVariable("TOOLAUTOWEB_SSKEY");
        if (!string.IsNullOrWhiteSpace(envKey))
        {
            return Convert.FromBase64String(envKey);
        }

        if (File.Exists(keyFilePath))
        {
            return Convert.FromBase64String(File.ReadAllText(keyFilePath));
        }

        var key = RandomNumberGenerator.GetBytes(32);
        Directory.CreateDirectory(Path.GetDirectoryName(keyFilePath)!);
        File.WriteAllText(keyFilePath, Convert.ToBase64String(key));
        return key;
    }
}
