using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record AskPhoneCode(string CountryCode, string Phone);
/// <param name="Needed">False when no text can be sent right now: the account is made without a code, and its wallet stays closed.</param>
/// <param name="ResendSeconds">How long until another code can be asked for.</param>
public record PhoneCodeDto(bool Needed, int ValidMinutes, int ResendSeconds);

/// <summary>
/// The code texted to a mobile number to prove a customer has that phone. It goes through any SMS phone set up at an outlet in the
/// number's country. When none works, people can still sign up: their account is unchecked, and an unchecked account never sees or
/// spends wallet money (Wallets), so a stranger gains nothing by using someone else's number.
/// </summary>
public static class PhoneCheck
{
    public const int CodeMinutes = 10, MaxTries = 5, ResendSeconds = 60, TextsPerNumber = 5;
    /// <summary>Most codes texted in 24 hours, all numbers together, so nobody can run up the SMS bill.</summary>
    public const int TextsPerDay = 100;
    /// <summary>How long a text that couldn't be sent lets its number sign up without a code.</summary>
    static readonly TimeSpan FailureLasts = TimeSpan.FromMinutes(15);

    static string Hash(string country, string phone, string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{country}:{phone}:{code}")));

    static Task<List<Outlet>> SmsPhonesAsync(AppDb db, string country) =>
        db.Outlets.Where(o => o.CountryCode == country && o.SmsAlerts && o.SmsGatewayUrl != null && o.SmsGatewayUrl != "").OrderBy(o => o.Id).ToListAsync();

    static async Task<bool> DayUsedUpAsync(AppDb db, DateTimeOffset now) => await db.PhoneCodes.CountAsync(c => c.SentAt > now.AddDays(-1)) >= TextsPerDay;

    /// <summary>Whether signing up with this number takes a code. Not when no text can reach it.</summary>
    public static async Task<bool> NeededAsync(AppDb db, string country, string phone, DateTimeOffset now) =>
        (await SmsPhonesAsync(db, country)).Count > 0
        && await db.PhoneCodes.Where(c => c.CountryCode == country && c.Phone == phone).OrderByDescending(c => c.Id).FirstOrDefaultAsync() switch
        {
            { Failed: true } last when last.SentAt > now - FailureLasts => false,
            { Failed: false } last when last.ExpiresAt > now => true, // a code is waiting, even if it was the day's last
            _ => !await DayUsedUpAsync(db, now),
        };

    /// <summary>Texts a new code, which replaces the one before. Within a minute of the last one it only says how long to wait. Error is set when this number has had too many.</summary>
    public static async Task<(PhoneCodeDto? Answer, string? Error)> SendAsync(AppDb db, ISmsSender sms, string country, string phone, DateTimeOffset now)
    {
        var phones = await SmsPhonesAsync(db, country);
        PhoneCodeDto Texted(int wait) => new(true, CodeMinutes, wait);
        var cannot = new PhoneCodeDto(false, CodeMinutes, 0);
        if (phones.Count == 0) return (cannot, null);

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var row = new PhoneCode { CountryCode = country, Phone = phone, CodeHash = Hash(country, phone, code), SentAt = now, ExpiresAt = now.AddMinutes(CodeMinutes) };
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            // One at a time, so requests at the same moment can't slip past the limits together.
            await db.Database.ExecuteSqlRawAsync("select pg_advisory_xact_lock(77410001)");
            var sent = await db.PhoneCodes.Where(c => c.CountryCode == country && c.Phone == phone && c.SentAt > now.AddDays(-1)).OrderByDescending(c => c.Id).Select(c => new { c.SentAt, c.Failed }).ToListAsync();
            if (sent.FirstOrDefault() is { } last && (last.SentAt.AddSeconds(ResendSeconds) - now).TotalSeconds is > 0 and var wait)
                return (last.Failed ? cannot : Texted(Math.Min(ResendSeconds, (int)Math.Ceiling(wait))), null);
            if (sent.Count >= TextsPerNumber) return (null, "This number has had too many codes today. Try again tomorrow. You can still order without an account.");
            if (await DayUsedUpAsync(db, now)) return (cannot, null);
            await db.PhoneCodes.Where(c => c.SentAt < now.AddDays(-2)).ExecuteDeleteAsync();
            db.PhoneCodes.Add(row);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        foreach (var o in phones)
            if (await Bookings.TextAsync(db, sms, o, phone, $"{Brand.Name}: your code is {code}. It works for {CodeMinutes} minutes. Don't share it with anyone.", now, secret: code)) return (Texted(ResendSeconds), null);
        row.Failed = true;
        await db.SaveChangesAsync();
        return (cannot, null);
    }

    /// <summary>Checks the newest code for the number and uses it up. Every guess is counted before it's compared.</summary>
    public static async Task<bool> UseAsync(AppDb db, string country, string phone, string? code, DateTimeOffset now)
    {
        var row = await db.PhoneCodes.AsNoTracking().Where(c => c.CountryCode == country && c.Phone == phone && !c.Failed).OrderByDescending(c => c.Id).FirstOrDefaultAsync();
        if (row is null || string.IsNullOrWhiteSpace(code)) return false;
        var open = db.PhoneCodes.Where(c => c.Id == row.Id && !c.Used && c.ExpiresAt > now);
        if (await open.Where(c => c.Tries < MaxTries).ExecuteUpdateAsync(s => s.SetProperty(c => c.Tries, c => c.Tries + 1)) == 0) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Hash(country, phone, code.Trim())), Encoding.UTF8.GetBytes(row.CodeHash))
            && await open.ExecuteUpdateAsync(s => s.SetProperty(c => c.Used, true)) == 1;
    }
}
