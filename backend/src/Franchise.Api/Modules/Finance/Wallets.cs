using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Finance;

public record TopUp(decimal Amount, string PaymentMethod);
public record WalletEntryDto(string Kind, decimal Amount, decimal BalanceAfter, string? Outlet, int? OrderNumber, string? Method, string? Note, DateTimeOffset At);
public record WalletDto(int CustomerId, string Phone, string? Name, string Currency, decimal Balance, decimal MaxBalance, bool Texted, IReadOnlyList<WalletEntryDto> Entries);
public record WalletCodeSent(bool Sent, string Phone, int ValidMinutes);
public record WalletSummary(string CountryCode, string Currency, int Wallets, decimal Balances, decimal ToppedUp, decimal Spent, decimal Cashback);

/// <summary>
/// The Nepali Grains wallet: a closed-loop balance on a loyalty member's phone number, topped up at the till and spent on bills,
/// with refunds and cashback paid into it. It can't be cashed out or sent to anyone else. Paying at the till needs a one-time code
/// texted to the member's phone; online, signing in to an account whose number was checked the same way (PhoneCheck) is enough. Balances are owed to members, so they're a
/// liability (2510) in the accounts until spent.
/// </summary>
public static class Wallets
{
    public const string Method = "Wallet";
    public const int CodeMinutes = 10;
    const int MaxTries = 5;

    /// <summary>Most a wallet may hold. Placeholders kept low, like small prepaid instruments: confirm the licence position (RBI/NRB) before launch.</summary>
    public static decimal MaxBalance(Settings s, string countryCode) => s.Num(SettingKeys.WalletMax, countryCode);
    const string ConfirmFirst = "Confirm your mobile number on your account page to use your wallet.";
    public const decimal MinTopUp = 100;

    /// <summary>Cashback paid into the wallet on wallet bills, as a percentage (Wallet:CashbackPercent, off by default).</summary>
    public static decimal CashbackPercent(HttpContext http) => http.RequestServices.GetRequiredService<Settings>().Num(SettingKeys.WalletCashback);

    static string Hash(int customerId, string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{customerId}:{code}")));

    /// <summary>Checks (and uses up) the code texted to the member. Wrong codes count towards a limit.</summary>
    public static bool UseCode(Customer c, string? code, DateTimeOffset now)
    {
        if (c.WalletCodeHash is null || c.WalletCodeExpiresAt < now || c.WalletCodeTries >= MaxTries || string.IsNullOrWhiteSpace(code)) return false;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Hash(c.Id, code.Trim())), Encoding.UTF8.GetBytes(c.WalletCodeHash)))
        {
            c.WalletCodeTries++;
            return false;
        }
        c.WalletCodeHash = null;
        c.WalletCodeExpiresAt = null;
        return true;
    }

    /// <summary>
    /// Finds the member paying by wallet and checks it's really them: signed in to their own account with a checked number, or the code texted
    /// to their phone at the till or table. A wrong code is counted at once, even though the order isn't saved.
    /// </summary>
    public static async Task<(Customer? Payer, string? Error)> PayerAsync(AppDb db, string countryCode, string? phone, string? code, int? accountId, DateTimeOffset now)
    {
        var p = Loyalty.NormalizePhone(countryCode, phone);
        if (p is null) return (null, "Enter the member's mobile number to pay from their wallet.");
        var c = await db.Customers.SingleOrDefaultAsync(x => x.CountryCode == countryCode && x.Phone == p);
        if (c is null) return (null, $"There's no {Brand.Name} wallet on that number.");
        if (accountId is int a && await db.CustomerAccounts.SingleOrDefaultAsync(x => x.Id == a && x.CountryCode == countryCode && x.Phone == p) is { } account)
            return account.PhoneVerifiedAt is null ? (null, ConfirmFirst) : (c, null);
        if (string.IsNullOrWhiteSpace(code)) return (null, "Enter the wallet code texted to the member's phone.");
        if (UseCode(c, code, now)) return (c, null);
        await db.SaveChangesAsync();
        return (null, c.WalletCodeTries >= MaxTries ? "Too many wrong codes. Text a new one." : "That wallet code is wrong or has run out. Check it, or text a new one.");
    }

    /// <summary>Texts a member the code that confirms a wallet payment. False when the outlet can't send texts.</summary>
    public static async Task<bool> SendCodeAsync(AppDb db, ISmsSender sms, Outlet o, Customer c, DateTimeOffset now)
    {
        if (!o.SmsAlerts || string.IsNullOrEmpty(o.SmsGatewayUrl)) return false;
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        (c.WalletCodeHash, c.WalletCodeExpiresAt, c.WalletCodeTries) = (Hash(c.Id, code), now.AddMinutes(CodeMinutes), 0);
        await db.SaveChangesAsync();
        return await Bookings.TextAsync(db, sms, o, c.Phone,
            $"{Brand.Name}: your wallet payment code is {code}. Give it to {o.Name} only if you are paying now. Valid {CodeMinutes} minutes.", now);
    }

    public static string? Problem(Customer? c, decimal amount)
    {
        if (c is null) return $"No {Brand.Name} member with that number.";
        if (c.WalletBalance <= 0) return "This wallet is empty. Top it up first.";
        if (amount > c.WalletBalance) return $"The wallet has {Invoicing.Money(c.WalletBalance)} left, less than the bill. Top it up or pay another way.";
        return null;
    }

    static WalletEntry Entry(Customer c, WalletEntryKind kind, decimal amount, int? outletId, DateTimeOffset now, int? userId = null, int? orderId = null, string? method = null, string? note = null)
    {
        c.WalletBalance += amount;
        return new WalletEntry { CustomerId = c.Id, Kind = kind, Amount = amount, BalanceAfter = c.WalletBalance, Currency = Countries.Get(c.CountryCode).Currency,
            OutletId = outletId, OrderId = orderId, Method = method, Note = note, At = now, UserId = userId };
    }

    /// <summary>Takes a bill off the wallet as part of saving the order, plus cashback if head office has switched it on.</summary>
    public static void Spend(AppDb db, Customer c, Order order, decimal amount, decimal cashbackPercent, int? userId, DateTimeOffset now, string? note = null)
    {
        db.WalletEntries.Add(Entry(c, WalletEntryKind.Spent, -amount, order.OutletId, now, userId, order.Id, note: note ?? $"Bill #{order.Number}"));
        var back = Math.Round(order.Total * cashbackPercent / 100m, 2, MidpointRounding.AwayFromZero);
        if (back > 0) db.WalletEntries.Add(Entry(c, WalletEntryKind.Cashback, back, order.OutletId, now, null, order.Id, note: $"{cashbackPercent:0.##}% back on bill #{order.Number}"));
    }

    /// <summary>A credit to say sorry for a complaint, booked as a goodwill cost.</summary>
    public static WalletEntry Goodwill(AppDb db, Customer c, decimal amount, int outletId, int? userId, string note, DateTimeOffset now)
    {
        var e = Entry(c, WalletEntryKind.Goodwill, amount, outletId, now, userId, note: note);
        db.WalletEntries.Add(e);
        return e;
    }

    /// <summary>Pays a refund into the member's wallet (for a wallet bill, or when the customer chose the wallet instead of cash).</summary>
    public static async Task RefundAsync(AppDb db, Refund refund, int customerId, DateTimeOffset now, CancellationToken ct)
    {
        var c = await db.Customers.FindAsync([customerId], ct);
        if (c is null) return;
        var e = Entry(c, WalletEntryKind.Refund, refund.Amount, refund.OutletId, now, refund.CreatedByUserId, refund.OrderId, note: refund.Reason);
        e.RefundId = refund.Id;
        db.WalletEntries.Add(e);
    }

    static async Task<WalletDto> DtoAsync(AppDb db, Settings settings, Customer c, bool texted = false)
    {
        var entries = await db.WalletEntries.Where(e => e.CustomerId == c.Id).OrderByDescending(e => e.Id).Take(50).ToListAsync();
        var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
        var ids = entries.Where(e => e.OrderId != null).Select(e => e.OrderId!.Value).ToList();
        var numbers = await db.Orders.Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number);
        return new WalletDto(c.Id, c.Phone, c.Name, Countries.Get(c.CountryCode).Currency, c.WalletBalance, MaxBalance(settings, c.CountryCode), texted,
            entries.Select(e => new WalletEntryDto(e.Kind.ToString(), e.Amount, e.BalanceAfter, e.OutletId is int o ? outlets.GetValueOrDefault(o) : null,
                e.OrderId is int oid ? numbers.GetValueOrDefault(oid) : null, e.Method, e.Note, e.At)).ToList());
    }

    static async Task<(Outlet? Outlet, Customer? Customer)> FindAsync(AppDb db, int outletId, int customerId)
    {
        var o = await db.Outlets.FindAsync(outletId);
        var c = await db.Customers.FindAsync(customerId);
        return o is null || c is null || c.CountryCode != o.CountryCode ? (null, null) : (o, c);
    }

    /// <summary>Cash members put in their wallets at this outlet's till in a stretch of time.</summary>
    public static async Task<decimal> CashAsync(AppDb db, int outletId, DateTimeOffset from, DateTimeOffset until) =>
        await db.WalletEntries.Where(e => e.OutletId == outletId && e.Method == "Cash" && e.Kind == WalletEntryKind.TopUp && e.At >= from && e.At < until)
            .SumAsync(e => (decimal?)e.Amount) ?? 0;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/wallet/{customerId:int}").WithTags("Wallet").ForOutlet(Roles.Manager, Roles.Cashier);

        g.MapGet("/", async (int outletId, int customerId, AppDb db, Settings settings) =>
            await FindAsync(db, outletId, customerId) is (not null, { } c) ? Results.Ok(await DtoAsync(db, settings, c)) : Results.NotFound());

        // Money in at the till. Staff take it first (cash, card terminal or the outlet's own wallet QR).
        g.MapPost("/top-up", async (int outletId, int customerId, TopUp req, AppDb db, ClaimsPrincipal user, HttpContext http, ISmsSender sms, TimeProvider clock, Settings settings) =>
        {
            if (await FindAsync(db, outletId, customerId) is not ({ } o, { } c)) return Results.NotFound();
            var country = Countries.Get(o.CountryCode);
            var amount = Math.Round(req.Amount, 2);
            var errors = new List<string>();
            if (amount < MinTopUp) errors.Add($"Top up at least {MinTopUp:0} {country.Currency}.");
            if (c.WalletBalance + amount > MaxBalance(settings, o.CountryCode)) errors.Add($"A wallet can hold up to {MaxBalance(settings, o.CountryCode):N0} {country.Currency}. This one can take {Invoicing.Money(Math.Max(0, MaxBalance(settings, o.CountryCode) - c.WalletBalance))} more.");
            if (!country.PaymentMethods.Contains(req.PaymentMethod ?? "")) errors.Add($"{req.PaymentMethod} is not accepted in {country.Name}.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["wallet"] = errors.ToArray() });
            var now = clock.GetUtcNow();
            db.WalletEntries.Add(Entry(c, WalletEntryKind.TopUp, amount, o.Id, now, user.UserId(), method: req.PaymentMethod));
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict("The wallet changed at the same moment. Try again."); }
            http.AuditNote($"wallet top-up {amount} {country.Currency} by {req.PaymentMethod}");
            var texted = await Bookings.TextAsync(db, sms, o, c.Phone,
                $"{Brand.Name}: {Invoicing.Money(amount)} {country.Currency} added to your wallet at {o.Name}. Balance {Invoicing.Money(c.WalletBalance)} {country.Currency}.", now);
            return Results.Ok(await DtoAsync(db, settings, c, texted));
        });

        // Texts the member a code to confirm a wallet payment. Without the outlet's SMS phone, wallet payments can't be confirmed at the till.
        g.MapPost("/code", async (int outletId, int customerId, AppDb db, ISmsSender sms, TimeProvider clock) =>
        {
            if (await FindAsync(db, outletId, customerId) is not ({ } o, { } c)) return Results.NotFound();
            if (!o.SmsAlerts || string.IsNullOrEmpty(o.SmsGatewayUrl))
                return Results.Conflict("This outlet's SMS phone isn't set up, so wallet payments can't be confirmed here. Set it up on the Deliveries tab.");
            var sent = await SendCodeAsync(db, sms, o, c, clock.GetUtcNow());
            return sent ? Results.Ok(new WalletCodeSent(true, new string('•', c.Phone.Length - 3) + c.Phone[^3..], CodeMinutes))
                : Results.Problem("The SMS phone didn't send the code. Check it's on and connected, then try again.", statusCode: 502);
        }).RequireRateLimiting(Shop.RateLimit);

        var hq = app.MapGroup("/api/wallets").WithTags("Wallet").RequireAuthorization(Access.HeadOfficePolicy);
        hq.MapGet("/", async (string? q, AppDb db) =>
        {
            var summary = await db.WalletEntries.GroupBy(e => e.Currency).Select(x => new
            {
                Currency = x.Key, Wallets = x.Select(e => e.CustomerId).Distinct().Count(),
                ToppedUp = x.Where(e => e.Kind == WalletEntryKind.TopUp).Sum(e => e.Amount),
                Spent = -x.Where(e => e.Kind == WalletEntryKind.Spent).Sum(e => e.Amount),
                Cashback = x.Where(e => e.Kind == WalletEntryKind.Cashback).Sum(e => e.Amount),
            }).ToListAsync();
            var balances = await db.Customers.Where(c => c.WalletBalance != 0).GroupBy(c => c.CountryCode).Select(x => new { x.Key, Sum = x.Sum(c => c.WalletBalance) }).ToListAsync();
            var rows = summary.Select(s =>
            {
                var cc = s.Currency == "NPR" ? "NP" : "IN";
                return new WalletSummary(cc, s.Currency, s.Wallets, balances.FirstOrDefault(b => b.Key == cc)?.Sum ?? 0, s.ToppedUp, s.Spent, s.Cashback);
            }).ToList();
            var query = db.Customers.Where(c => c.WalletBalance > 0 || db.WalletEntries.Any(e => e.CustomerId == c.Id));
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(c => c.Phone.Contains(q.Trim()) || (c.Name != null && EF.Functions.ILike(c.Name, $"%{q.Trim()}%")));
            var top = await query.OrderByDescending(c => c.WalletBalance).Take(100)
                .Select(c => new { c.Id, c.Name, c.Phone, c.CountryCode, c.WalletBalance, Last = db.WalletEntries.Where(e => e.CustomerId == c.Id).Max(e => (DateTimeOffset?)e.At) }).ToListAsync();
            return Results.Ok(new { summary = rows, wallets = top });
        });

        hq.MapGet("/{customerId:int}", async (int customerId, AppDb db, Settings settings) =>
            await db.Customers.FindAsync(customerId) is { } c ? Results.Ok(await DtoAsync(db, settings, c)) : Results.NotFound());

        // The signed-in customer's own wallet on the website.
        app.MapGet("/api/shop/account/wallet", async (HttpContext http, AppDb db, TimeProvider clock, Settings settings) =>
        {
            var account = await Customers.CurrentAsync(http, db, clock.GetUtcNow());
            if (account is null) return Results.Unauthorized();
            if (account.PhoneVerifiedAt is null) return Results.Problem(ConfirmFirst, statusCode: StatusCodes.Status403Forbidden);
            var c = await db.Customers.SingleOrDefaultAsync(x => x.CountryCode == account.CountryCode && x.Phone == account.Phone);
            if (c is null) return Results.Ok(new WalletDto(0, account.Phone, account.Name, Countries.Get(account.CountryCode).Currency, 0, MaxBalance(settings, account.CountryCode), false, []));
            return Results.Ok(await DtoAsync(db, settings, c));
        }).AllowAnonymous().WithTags("Shop");
    }
}
