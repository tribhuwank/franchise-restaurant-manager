using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Auth;

namespace Franchise.Api.Domain;

/// <summary>
/// Encrypts the few secrets the server must be able to read back (authenticator keys, the tax department's password), so a stolen
/// database copy doesn't give them away. The key is worked out from Jwt:Key: if that is replaced, two-step sign-in has to be set up
/// again and the tax password typed in again.
/// </summary>
public sealed class Secrets(JwtOptions jwt)
{
    const int Nonce = 12, Tag = 16;
    readonly byte[] key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(jwt.Key), 32, info: "franchise-secrets-v1"u8.ToArray());

    public string Protect(string plain)
    {
        var text = Encoding.UTF8.GetBytes(plain);
        var box = new byte[Nonce + Tag + text.Length];
        RandomNumberGenerator.Fill(box.AsSpan(0, Nonce));
        using var aes = new AesGcm(key, Tag);
        aes.Encrypt(box.AsSpan(0, Nonce), text, box.AsSpan(Nonce + Tag), box.AsSpan(Nonce, Tag));
        return Convert.ToBase64String(box);
    }

    /// <summary>The secret, or null when it was changed or was encrypted with another key.</summary>
    public string? Reveal(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try
        {
            var box = Convert.FromBase64String(stored);
            if (box.Length < Nonce + Tag) return null;
            var plain = new byte[box.Length - Nonce - Tag];
            using var aes = new AesGcm(key, Tag);
            aes.Decrypt(box.AsSpan(0, Nonce), box.AsSpan(Nonce + Tag), box.AsSpan(Nonce, Tag), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
    }
}
