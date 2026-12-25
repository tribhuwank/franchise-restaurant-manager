using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <param name="App">Asked for by the Android app, which reads the text itself; otherwise by the website.</param>
public record AskPhoneCode(string CountryCode, string Phone, bool App = false);
/// <param name="Needed">False when no text can be sent right now: a password is used instead, and a new account's wallet stays closed.</param>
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

    /// <summary>
    /// Countries where a code may go out from an ordinary SIM. Not India: TRAI's rules (TCCCPR 2018) want business texts sent from a registered
    /// header, and ordinary numbers that send them can be cut off. Customers there use a password.
    /// </summary>
    static readonly string[] Allowed = ["NP"];

    static async Task<List<Outlet>> SmsPhonesAsync(AppDb db, string country) =>
        !Allowed.Contains(country) ? [] : await db.Outlets.Where(o => o.CountryCode == country && o.SmsAlerts && o.SmsGatewayUrl != null && o.SmsGatewayUrl != "").OrderBy(o => o.Id).ToListAsync();

    /// <summary>Old codes, used or not. The day is what the limits count.</summary>
    public static Task ForgetOldAsync(AppDb db, DateTimeOffset now) => db.PhoneCodes.Where(c => c.SentAt < now.AddDays(-1)).ExecuteDeleteAsync();

    static async Task<bool> DayUsedUpAsync(AppDb db, DateTimeOffset now) => await db.PhoneCodes.CountAsync(c => c.SentAt > now.AddDays(-1)) >= TextsPerDay;

    /// <summary>
    /// Whether this number signs in and up with a code. Not when no text can reach it, or it had its codes for the day: then a password does.
    /// </summary>
    public static async Task<bool> NeededAsync(AppDb db, string country, string phone, DateTimeOffset now)
    {
        if ((await SmsPhonesAsync(db, country)).Count == 0) return false;
        var sent = await db.PhoneCodes.Where(c => c.CountryCode == country && c.Phone == phone && c.SentAt > now.AddDays(-1)).OrderByDescending(c => c.Id).ToListAsync();
        return sent.FirstOrDefault() switch
        {
            { Failed: true } last when last.SentAt > now - FailureLasts => false,
            { Failed: false } last when last.ExpiresAt > now && sent.Count < TextsPerNumber => true, // a code is waiting, even if it was the day's last
            _ => sent.Count < TextsPerNumber && !await DayUsedUpAsync(db, now),
        };
    }

    /// <summary>Texts a new code, which replaces the one before. Within a minute of the last one it only says how long to wait.</summary>
    public static async Task<PhoneCodeDto> SendAsync(AppDb db, ISmsSender sms, IConfiguration cfg, string country, string phone, bool app, DateTimeOffset now)
    {
        var phones = await SmsPhonesAsync(db, country);
        PhoneCodeDto Texted(int wait) => new(true, CodeMinutes, wait);
        var cannot = new PhoneCodeDto(false, CodeMinutes, 0);
        if (phones.Count == 0) return cannot;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var row = new PhoneCode { CountryCode = country, Phone = phone, CodeHash = Hash(country, phone, code), SentAt = now, ExpiresAt = now.AddMinutes(CodeMinutes) };
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            // One at a time, so requests at the same moment can't slip past the limits together.
            await db.Database.ExecuteSqlRawAsync("select pg_advisory_xact_lock(77410001)");
            var sent = await db.PhoneCodes.Where(c => c.CountryCode == country && c.Phone == phone && c.SentAt > now.AddDays(-1)).OrderByDescending(c => c.Id).Select(c => new { c.SentAt, c.Failed }).ToListAsync();
            if (sent.FirstOrDefault() is { } last && (last.SentAt.AddSeconds(ResendSeconds) - now).TotalSeconds is > 0 and var wait)
                return last.Failed || sent.Count >= TextsPerNumber ? cannot : Texted(Math.Min(ResendSeconds, (int)Math.Ceiling(wait)));
            if (sent.Count >= TextsPerNumber || await DayUsedUpAsync(db, now)) return cannot;
            await db.PhoneCodes.Where(c => c.SentAt < now.AddDays(-2)).ExecuteDeleteAsync();
            db.PhoneCodes.Add(row);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        var text = $"{Brand.Name}: your code is {code}. It works for {CodeMinutes} minutes. Don't share it with anyone.{AutoFill(cfg, code, app)}";
        foreach (var o in phones)
            if (await Bookings.TextAsync(db, sms, o, phone, text, now, secret: code)) return Texted(ResendSeconds);
        row.Failed = true;
        await db.SaveChangesAsync();
        return cannot;
    }

    /// <summary>
    /// The last line lets the phone fill the code in without permission to read texts. Android hands a text ending in the app's own
    /// hash to that app only (SMS Retriever). Chrome on Android and Safari on iPhone fill in "@site #code" on that site only (WebOTP).
    /// </summary>
    static string AutoFill(IConfiguration cfg, string code, bool app)
    {
        if (app) return cfg["Shop:AppSmsHash"] is { Length: 11 } hash ? $"\n\n{hash}" : "";
        return Uri.TryCreate(Hosting.CurrentRestaurant.SiteUrl(cfg, ""), UriKind.Absolute, out var site) ? $"\n\n@{site.Host} #{code}" : "";
    }

    /// <summary>Whether this is the newest code for the number, without using it up. Only wrong guesses stay counted; each is counted before it's compared.</summary>
    public static async Task<bool> MatchesAsync(AppDb db, string country, string phone, string? code, DateTimeOffset now) => await FindAsync(db, country, phone, code, now) is not null;

    /// <summary>Checks the newest code for the number and uses it up.</summary>
    public static async Task<bool> UseAsync(AppDb db, string country, string phone, string? code, DateTimeOffset now) =>
        await FindAsync(db, country, phone, code, now) is int id && await db.PhoneCodes.Where(c => c.Id == id && !c.Used).ExecuteUpdateAsync(s => s.SetProperty(c => c.Used, true)) == 1;

    static async Task<int?> FindAsync(AppDb db, string country, string phone, string? code, DateTimeOffset now)
    {
        var row = await db.PhoneCodes.AsNoTracking().Where(c => c.CountryCode == country && c.Phone == phone && !c.Failed).OrderByDescending(c => c.Id).FirstOrDefaultAsync();
        if (row is null || string.IsNullOrWhiteSpace(code)) return null;
        var open = db.PhoneCodes.Where(c => c.Id == row.Id && !c.Used && c.ExpiresAt > now);
        if (await open.Where(c => c.Tries < MaxTries).ExecuteUpdateAsync(s => s.SetProperty(c => c.Tries, c => c.Tries + 1)) == 0) return null;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Hash(country, phone, code.Trim())), Encoding.UTF8.GetBytes(row.CodeHash))) return null;
        await open.ExecuteUpdateAsync(s => s.SetProperty(c => c.Tries, c => c.Tries - 1));
        return row.Id;
    }
}
