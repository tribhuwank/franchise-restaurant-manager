using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Franchise.Api.Modules.Finance;

/// <param name="Opening">What they already owe in the paper khata when the account is opened here.</param>
public record OpenCredit(string Name, string Phone, decimal Limit, string? Note = null, decimal Opening = 0);
public record UpdateCredit(string Name, string Phone, decimal Limit, string? Note, bool Active);
public record CreditPayment(decimal Amount, string Method, string? Reference = null, string? Note = null);
public record CreditWriteOff(decimal Amount, string Reason);
public record CreditAccountDto(int Id, string Name, string Phone, string? Note, decimal Limit, decimal Balance, decimal Available, bool Active, string Currency,
    /// <summary>When the oldest bill that isn't paid off yet was made, counting payments against the oldest bills first.</summary>
    DateTimeOffset? OldestUnpaidAt, int DaysOwing, DateTimeOffset? LastPaidAt, DateTimeOffset? RemindedAt);
public record CreditEntryDto(long Id, string Kind, decimal Amount, decimal BalanceAfter, int? OrderId, int? OrderNumber, string? Method, string? Reference, string? Note,
    DateTimeOffset At, string? Miti, string? By);
public record CreditStatement(CreditAccountDto Account, IReadOnlyList<CreditEntryDto> Entries, string Reminder, bool CanText);
public record CreditBook(string Currency, decimal Owed, int Owing, decimal Overdue, int OverdueAfterDays, decimal PaidThisMonth, IReadOnlyList<CreditAccountDto> Accounts);

/// <summary>
/// The khata (udharo): regular customers eat now and pay later. A manager opens the account with a limit; the till can then charge
/// a bill to it, and payments bring the balance down. What's owed is an asset (1050) in the accounts until it's paid or written off.
/// </summary>
public static class CreditAccounts
{
    public const string Method = "Credit";
    public const string Ledger = "1050", BadDebts = "6140";
    public const int OverdueDays = 30;
    const decimal MaxLimit = 10_000_000m;

    static readonly string[] Extra = ["Bank", "Cheque"];
    public static IReadOnlyList<string> PaymentMethods(CountryRules c) => [.. c.PaymentMethods, "QR", .. Extra];

    /// <summary>Finds the account a bill goes on and checks it can take the amount.</summary>
    public static async Task<(CreditAccount? Account, string? Error)> ForBillAsync(AppDb db, int outletId, int? accountId)
    {
        if (accountId is not int id) return (null, "Pick whose khata this goes on.");
        var a = await db.CreditAccounts.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
        return a is null ? (null, "No khata with that number at this outlet.") : a.Active ? (a, null) : (null, $"{a.Name}'s khata is closed.");
    }

    public static string? Problem(CreditAccount a, decimal amount) => a.Balance + amount <= a.Limit ? null
        : $"This takes {a.Name}'s khata to {Invoicing.Money(a.Balance + amount)}, over the limit of {Invoicing.Money(a.Limit)}. Take a payment first, or ask a manager to raise the limit.";

    static CreditEntry Add(AppDb db, CreditAccount a, CreditEntryKind kind, decimal amount, string currency, int? userId, DateTimeOffset now)
    {
        a.Balance += amount;
        var e = new CreditEntry { AccountId = a.Id, OutletId = a.OutletId, Kind = kind, Amount = amount, BalanceAfter = a.Balance, Currency = currency, At = now, UserId = userId };
        db.CreditEntries.Add(e);
        return e;
    }

    /// <summary>Puts a saved bill on the khata. The caller saves, inside the order's transaction.</summary>
    public static void Charge(AppDb db, CreditAccount a, Order order, decimal amount, int? userId, DateTimeOffset now)
    {
        var e = Add(db, a, CreditEntryKind.Bill, amount, order.Currency, userId, now);
        e.OrderId = order.Id;
        e.Note = $"Bill #{order.Number}";
    }

    /// <summary>Takes a refunded bill (or part of one) off the khata. If it was paid already, the customer is in credit.</summary>
    public static async Task RefundAsync(AppDb db, Refund refund, DateTimeOffset now, CancellationToken ct)
    {
        // One change to an account at a time, so a payment taken at the same moment can't be lost.
        var bill = await db.CreditEntries.FirstAsync(e => e.OrderId == refund.OrderId && e.Kind == CreditEntryKind.Bill, ct);
        for (var tries = 0; ; tries++)
        {
            var a = await db.CreditAccounts.SingleAsync(x => x.Id == bill.AccountId, ct);
            var e = Add(db, a, CreditEntryKind.Refund, -refund.Amount, refund.Currency, refund.CreatedByUserId, now);
            (e.OrderId, e.RefundId, e.Note) = (refund.OrderId, refund.Id, refund.Reason.Length > 200 ? refund.Reason[..200] : refund.Reason);
            try { await db.SaveChangesAsync(ct); return; }
            catch (DbUpdateConcurrencyException) when (tries < 3)
            {
                db.Entry(e).State = EntityState.Detached;
                await db.Entry(a).ReloadAsync(ct);
            }
        }
    }

    /// <summary>The date of the oldest charge that payments, taken off the oldest charges first, haven't covered.</summary>
    public static DateTimeOffset? OldestUnpaid(decimal balance, IEnumerable<(decimal Amount, DateTimeOffset At)> chargesNewestFirst)
    {
        if (balance <= 0) return null;
        DateTimeOffset? oldest = null;
        foreach (var (amount, at) in chargesNewestFirst)
        {
            oldest = at;
            balance -= amount;
            if (balance <= 0) break;
        }
        return oldest;
    }

    static async Task<List<CreditAccountDto>> DtosAsync(AppDb db, IReadOnlyList<CreditAccount> accounts, string currency, DateTimeOffset now)
    {
        var ids = accounts.Select(a => a.Id).ToList();
        var owing = accounts.Where(a => a.Balance > 0).Select(a => a.Id).ToList();
        var charges = (await db.CreditEntries.Where(e => owing.Contains(e.AccountId) && e.Amount > 0).OrderByDescending(e => e.Id)
            .Select(e => new { e.AccountId, e.Amount, e.At }).ToListAsync()).ToLookup(e => e.AccountId, e => (e.Amount, e.At));
        var paid = await db.CreditEntries.Where(e => ids.Contains(e.AccountId) && e.Kind == CreditEntryKind.Payment)
            .GroupBy(e => e.AccountId).Select(g => new { g.Key, At = g.Max(e => e.At) }).ToDictionaryAsync(x => x.Key, x => (DateTimeOffset?)x.At);
        return accounts.Select(a =>
        {
            var oldest = OldestUnpaid(a.Balance, charges[a.Id]);
            return new CreditAccountDto(a.Id, a.Name, a.Phone, a.Note, a.Limit, a.Balance, Math.Max(0, a.Limit - a.Balance), a.Active, currency, oldest,
                oldest is { } o ? (int)(now - o).TotalDays : 0, paid.GetValueOrDefault(a.Id), a.RemindedAt);
        }).ToList();
    }

    static string Reminder(Outlet o, CreditAccount a, string currency) =>
        $"Namaste {a.Name}, your khata at {o.LegalName ?? o.Name} is {Invoicing.Money(a.Balance)} {currency}. Please pay when you can. Thank you.";

    static async Task<CreditStatement> StatementAsync(AppDb db, Outlet o, CreditAccount a, DateTimeOffset now)
    {
        var c = Countries.Get(o.CountryCode);
        var entries = await db.CreditEntries.Where(e => e.AccountId == a.Id).OrderByDescending(e => e.Id).Take(500).ToListAsync();
        var orderIds = entries.Where(e => e.OrderId != null).Select(e => e.OrderId!.Value).Distinct().ToList();
        var numbers = await db.Orders.Where(x => orderIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Number);
        var userIds = entries.Where(e => e.UserId != null).Select(e => e.UserId!.Value).Distinct().ToList();
        var names = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        return new CreditStatement((await DtosAsync(db, [a], c.Currency, now))[0],
            entries.Select(e => new CreditEntryDto(e.Id, e.Kind.ToString(), e.Amount, e.BalanceAfter, e.OrderId, e.OrderId is int id && numbers.TryGetValue(id, out var n) ? n : null,
                e.Method, e.Reference, e.Note, e.At, BikramSambat.Miti(c, e.At), e.UserId is int u ? names.GetValueOrDefault(u) : null)).ToList(),
            Reminder(o, a, c.Currency), o.SmsAlerts && !string.IsNullOrEmpty(o.SmsGatewayUrl));
    }

    const string Taken = "That number already has a khata here.";
    static IResult Bad(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["khata"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/khata").WithTags("Khata").ForOutlet(Roles.Manager, Roles.Cashier);
        var manager = app.MapGroup("/api/outlets/{outletId:int}/khata").WithTags("Khata").ForOutlet(Roles.Manager);

        g.MapGet("/", async (int outletId, string? q, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var list = await db.CreditAccounts.Where(a => a.OutletId == outletId).OrderByDescending(a => a.Balance).ThenBy(a => a.Name).ToListAsync();
            var all = await DtosAsync(db, list, c.Currency, now);
            var today = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone));
            var month = new DateTimeOffset(today.Year, today.Month, 1, 0, 0, 0, today.Offset).ToUniversalTime();
            var paid = -(await db.CreditEntries.Where(e => e.OutletId == outletId && e.Kind == CreditEntryKind.Payment && e.At >= month).SumAsync(e => (decimal?)e.Amount) ?? 0);
            var find = q?.Trim();
            var shown = string.IsNullOrEmpty(find) ? all
                : all.Where(a => a.Phone.Contains(find) || a.Name.Contains(find, StringComparison.OrdinalIgnoreCase)).ToList();
            return Results.Ok(new CreditBook(c.Currency, all.Where(a => a.Balance > 0).Sum(a => a.Balance), all.Count(a => a.Balance > 0),
                all.Where(a => a.DaysOwing > OverdueDays).Sum(a => a.Balance), OverdueDays, paid, shown));
        });

        g.MapGet("/{id:int}", async (int outletId, int id, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var a = await db.CreditAccounts.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            return o is null || a is null ? Results.NotFound() : Results.Ok(await StatementAsync(db, o, a, clock.GetUtcNow()));
        });

        async Task<string?> CheckAsync(AppDb db, Outlet o, int? self, string? name, string? phone, decimal limit)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80) return "Enter a name of up to 80 characters.";
            if (Loyalty.NormalizePhone(o.CountryCode, phone) is not { } p) return "Enter a valid mobile number.";
            if (limit is < 0 or > MaxLimit) return "Enter a credit limit from 0 to 1 crore.";
            return await db.CreditAccounts.AnyAsync(a => a.OutletId == o.Id && a.Phone == p && a.Id != self) ? Taken : null;
        }

        manager.MapPost("/", async (int outletId, OpenCredit req, AppDb db, ClaimsPrincipal user, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (await CheckAsync(db, o, null, req.Name, req.Phone, req.Limit) is { } error) return Bad(error);
            var opening = Math.Round(req.Opening, 2);
            if (opening is < 0 or > MaxLimit) return Bad("Enter what they already owe, or 0.");
            var now = clock.GetUtcNow();
            await using var tx = await db.Database.BeginTransactionAsync();
            var a = new CreditAccount { OutletId = outletId, Name = req.Name.Trim(), Phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone)!, Limit = Math.Round(req.Limit, 2),
                Note = Clean(req.Note, 200), CreatedAt = now };
            db.CreditAccounts.Add(a);
            // Another device can open one for the same number after the check above.
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return Bad(Taken); }
            if (opening > 0)
            {
                Add(db, a, CreditEntryKind.Opening, opening, Countries.Get(o.CountryCode).Currency, user.UserId(), now).Note = "Owed before this khata was opened";
                await db.SaveChangesAsync();
            }
            await tx.CommitAsync();
            http.AuditNote($"khata {a.Id}, limit {a.Limit}{(opening > 0 ? $", already owed {opening}" : "")}");
            return Results.Created($"/api/outlets/{outletId}/khata/{a.Id}", await StatementAsync(db, o, a, now));
        });

        manager.MapPut("/{id:int}", async (int outletId, int id, UpdateCredit req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var a = await db.CreditAccounts.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || a is null) return Results.NotFound();
            if (await CheckAsync(db, o, id, req.Name, req.Phone, req.Limit) is { } error) return Bad(error);
            http.AuditNote($"khata {id}, limit {a.Limit} to {Math.Round(req.Limit, 2)}{(a.Active == req.Active ? "" : req.Active ? ", opened again" : ", closed")}");
            (a.Name, a.Phone, a.Limit, a.Note, a.Active) = (req.Name.Trim(), Loyalty.NormalizePhone(o.CountryCode, req.Phone)!, Math.Round(req.Limit, 2), Clean(req.Note, 200), req.Active);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict("This khata changed at the same moment. Try again."); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return Bad(Taken); }
            return Results.Ok(await StatementAsync(db, o, a, clock.GetUtcNow()));
        });

        // Money in. Staff take it first, then write it down here.
        g.MapPost("/{id:int}/payments", async (int outletId, int id, CreditPayment req, AppDb db, ClaimsPrincipal user, HttpContext http, ISmsSender sms, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var a = await db.CreditAccounts.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || a is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var amount = Math.Round(req.Amount, 2);
            if (amount <= 0) return Bad("Enter an amount above zero.");
            if (amount > a.Balance) return Bad($"They owe {Invoicing.Money(Math.Max(0, a.Balance))}. Enter that much or less.");
            if (!PaymentMethods(c).Contains(req.Method)) return Bad("Choose how it was paid.");
            if (req.Reference?.Trim().Length > 40) return Bad("Keep the reference under 40 characters.");
            var now = clock.GetUtcNow();
            var e = Add(db, a, CreditEntryKind.Payment, -amount, c.Currency, user.UserId(), now);
            (e.Method, e.Reference, e.Note) = (req.Method, Clean(req.Reference, 40), Clean(req.Note, 200));
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict("This khata changed at the same moment. Check the balance and try again."); }
            http.AuditNote($"khata {id}, {amount} {c.Currency} by {req.Method}");
            await Bookings.TextAsync(db, sms, o, a.Phone,
                $"{o.LegalName ?? o.Name}: received {Invoicing.Money(amount)} {c.Currency}. Your khata is now {Invoicing.Money(a.Balance)} {c.Currency}. Thank you.", now);
            return Results.Ok(await StatementAsync(db, o, a, now));
        });

        // Money that won't be coming: a manager writes it off as a cost.
        manager.MapPost("/{id:int}/write-off", async (int outletId, int id, CreditWriteOff req, AppDb db, ClaimsPrincipal user, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var a = await db.CreditAccounts.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || a is null) return Results.NotFound();
            var amount = Math.Round(req.Amount, 2);
            if (amount <= 0 || amount > a.Balance) return Bad($"Enter up to {Invoicing.Money(Math.Max(0, a.Balance))}.");
            if (Clean(req.Reason, 200) is not { } reason) return Bad("Give a reason.");
            var now = clock.GetUtcNow();
            Add(db, a, CreditEntryKind.WrittenOff, -amount, Countries.Get(o.CountryCode).Currency, user.UserId(), now).Note = reason;
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict("This khata changed at the same moment. Check the balance and try again."); }
            http.AuditNote($"khata {id}, {amount} written off: {reason}");
            return Results.Ok(await StatementAsync(db, o, a, now));
        });

        // Texts a polite reminder from the outlet's own phone. At most one a day, so nobody is pestered.
        g.MapPost("/{id:int}/remind", async (int outletId, int id, AppDb db, ISmsSender sms, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var a = await db.CreditAccounts.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || a is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            if (a.Balance <= 0) return Results.Conflict("Nothing is owed on this khata.");
            if (a.RemindedAt is { } last && now - last < TimeSpan.FromHours(20)) return Results.Conflict("They were reminded less than a day ago.");
            if (!o.SmsAlerts || string.IsNullOrEmpty(o.SmsGatewayUrl)) return Results.Conflict("This outlet's SMS phone isn't set up. Send the reminder on WhatsApp instead.");
            if (!await Bookings.TextAsync(db, sms, o, a.Phone, Reminder(o, a, Countries.Get(o.CountryCode).Currency), now))
                return Results.Problem("The SMS phone didn't send it. Check it's on and connected, then try again.", statusCode: 502);
            a.RemindedAt = now;
            await db.SaveChangesAsync();
            return Results.Ok(await StatementAsync(db, o, a, now));
        });
    }
}
