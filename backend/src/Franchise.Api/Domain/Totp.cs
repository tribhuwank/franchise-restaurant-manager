using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Franchise.Api.Domain;

/// <summary>Six-digit codes from an authenticator app (RFC 6238: SHA-1, 30 seconds), as Google Authenticator, Aegis and others make them.</summary>
public static class Totp
{
    const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    public const int StepSeconds = 30;

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);

    public static string Base32(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8 | b) & 0xFFFF;
            bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[buffer >> (bits - 5) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[buffer << (5 - bits) & 31]);
        return sb.ToString();
    }

    public static string CodeAt(byte[] secret, long step)
    {
        Span<byte> msg = stackalloc byte[8], hash = stackalloc byte[20];
        BinaryPrimitives.WriteInt64BigEndian(msg, step);
        HMACSHA1.HashData(secret, msg, hash);
        var at = hash[19] & 15;
        var n = BinaryPrimitives.ReadInt32BigEndian(hash.Slice(at, 4)) & 0x7FFFFFFF;
        return (n % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    public static long StepOf(DateTimeOffset at) => at.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>
    /// The time step a code belongs to, or null if it's wrong. One step either side is allowed for clocks that are a little off;
    /// a step at or before <paramref name="lastUsed"/> is refused, so a code seen over someone's shoulder can't be used again.
    /// </summary>
    public static long? Match(byte[] secret, string? code, DateTimeOffset now, long lastUsed)
    {
        var typed = new string((code ?? "").Where(char.IsAsciiDigit).ToArray());
        if (typed.Length != 6) return null;
        var current = StepOf(now);
        for (var step = current - 1; step <= current + 1; step++)
            if (step > lastUsed && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(CodeAt(secret, step)), Encoding.ASCII.GetBytes(typed))) return step;
        return null;
    }
}
