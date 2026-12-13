using System.Security.Cryptography;

namespace Franchise.Api.Auth;

public static class Passwords
{
    public const int MinLength = 8;
    public const int MaxLength = 128;
    public static readonly TimeSpan ResetCodeLife = TimeSpan.FromMinutes(30);
    public const int ResetCodeTries = 5;
    /// <summary>Wrong passwords in a row before an account is locked, and for how long.</summary>
    public const int MaxFailedLogins = 10;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);
    /// <summary>A hash to check against when the name is unknown, so a wrong name takes as long as a wrong password.</summary>
    public static readonly string DummyHash = new Microsoft.AspNetCore.Identity.PasswordHasher<object>().HashPassword(new object(), "not-a-real-password-" + Guid.NewGuid());

    /// <summary>Counts a wrong password; returns true when that locks the account.</summary>
    public static bool Failed(ref int failed, ref DateTimeOffset? lockedUntil, DateTimeOffset now)
    {
        if (++failed < MaxFailedLogins) return false;
        failed = 0;
        lockedUntil = now + LockFor;
        return true;
    }

    // The worst offenders; length and the username check do the rest.
    static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password123", "12345678", "123456789", "1234567890", "qwerty123", "qwertyuiop", "11111111",
        "00000000", "abcd1234", "iloveyou", "welcome1", "admin123", "letmein1", "changeme", "changeme123", "changeme123!", "nepal123", "india123",
    };

    /// <summary>Why a new password won't do, or null when it is fine.</summary>
    public static string? Problem(string? password, string username)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength) return $"Password must be at least {MinLength} characters.";
        if (password.Length > MaxLength) return $"Password must be at most {MaxLength} characters.";
        if (Common.Contains(password)) return "That password is too easy to guess.";
        if (username.Length >= 3 && password.Contains(username, StringComparison.OrdinalIgnoreCase)) return "Password can't contain the username.";
        return null;
    }

    /// <summary>An 8-digit one-time code, easy to read out over the phone.</summary>
    public static string NewResetCode() => RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");
}
