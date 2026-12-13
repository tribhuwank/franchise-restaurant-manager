using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Franchise.Api.Alerts;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record SellGiftCard(decimal Amount, string PaymentMethod, string? BuyerName = null, string? RecipientName = null, string? RecipientPhone = null, string? Message = null);
public record GiftCardEntryDto(string Kind, decimal Amount, string Outlet, int? OrderNumber, string? Method, string? Note, DateTimeOffset At);
public record GiftCardDto(int Id, string Code, string CountryCode, string Currency, decimal Value, decimal Balance, string Status, string SoldAt, string SoldBy,
    string PaymentMethod, string? BuyerName, string? RecipientName, string? RecipientPhone, string? Message, DateTimeOffset CreatedAt, DateOnly? ExpiresOn,
    bool Texted, IReadOnlyList<GiftCardEntryDto> Entries, string Slip);
public record GiftCardBalance(string Code, string Currency, decimal Balance, string Status, DateOnly? ExpiresOn, bool Usable, string? Problem);
public record GiftCardSummary(string CountryCode, string Currency, int Cards, decimal Sold, decimal Outstanding, decimal Spent);
public record VoidGiftCard(string Reason);

/// <summary>
/// Nepali Grains gift cards: sold at the till for a fixed amount, then spent as a payment method on later bills in the same country.
/// The money is held as a liability until it's spent; tax is charged on the food when the card is used, not when it's sold.
/// Cards can't be cashed out. An unused card sold by mistake can be voided by a manager, giving the money back the way it was paid.
/// </summary>
public static class GiftCards
{
    public const string Method = "GiftCard";
    const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>Most a single card can hold. Placeholders: kept low so the cards stay small-value vouchers (check with your accountant).</summary>
    public static decimal MaxValue(string countryCode) => countryCode == "NP" ? 25_000 : 10_000;
    public const decimal MinValue = 100;

    public static string NewCode()
    {
        Span<char> c = stackalloc char[14];
        for (var i = 0; i < c.Length; i++) c[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        var s = "NG" + new string(c);
        return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..]}";
    }

    /// <summary>The card code however it was typed (spaces, lower case, no dashes), or null if it can't be one.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (s.Length != 16 || !s.StartsWith("NG") || s.Any(ch => !Alphabet.Contains(ch) && ch != 'N' && ch != 'G')) return null;
        return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..]}";
    }

    /// <summary>Why a card can't pay an amount at an outlet in this country, or null if it can.</summary>
    public static string? Problem(GiftCard? card, string countryCode, decimal amount, DateOnly today)
    {
        if (card is null) return "No gift card with that code.";
        if (card.Status == GiftCardStatus.Void) return "This gift card was cancelled.";
        if (card.CountryCode != countryCode) return $"This gift card is for {Countries.Get(card.CountryCode).Name} outlets.";
        if (card.ExpiresOn is { } e && e < today) return $"This gift card expired on {e:d MMM yyyy}.";
        if (card.Balance <= 0) return "This gift card has been used up.";
        if (amount > card.Balance) return $"The card has {Invoicing.Money(card.Balance)} {card.Currency} left, less than the bill. Take the rest another way first, or use another card.";
        return null;
    }

    static string Mask(string? phone) => phone is { Length: > 4 } p ? new string('•', p.Length - 4) + p[^4..] : phone ?? "";

    static string Slip(GiftCard g, string outlet) => string.Join('\n', new[]
    {
        Brand.Name.ToUpperInvariant(), "GIFT CARD", "",
        $"Value: {Invoicing.Money(g.Value)} {g.Currency}",
        g.RecipientName is null ? null : $"For: {g.RecipientName}",
        g.Message is null ? null : $"\"{g.Message}\"",
        "", $"Code: {g.Code}",
        $"Sold at {outlet}, {g.CreatedAt:d MMM yyyy}",
        g.ExpiresOn is { } e ? $"Use by {e:d MMM yyyy}" : "No expiry date",
        $"Spend at any {Brand.Name} in {Countries.Get(g.CountryCode).Name}.",
        "Not exchangeable for cash.",
    }.Where(l => l is not null));

    static async Task<GiftCardDto> DtoAsync(AppDb db, GiftCard g, bool texted = false)
    {
        var entries = await db.GiftCardEntries.Where(e => e.GiftCardId == g.Id).OrderBy(e => e.Id).ToListAsync();
        var outletIds = entries.Select(e => e.OutletId).Append(g.SoldAtOutletId).Distinct().ToList();
        var outlets = await db.Outlets.Where(o => outletIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name);
        var orderIds = entries.Where(e => e.OrderId != null).Select(e => e.OrderId!.Value).ToList();
        var numbers = await db.Orders.Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number);
        var soldAt = outlets.GetValueOrDefault(g.SoldAtOutletId, "");
        return new GiftCardDto(g.Id, g.Code, g.CountryCode, g.Currency, g.Value, g.Balance, g.Status.ToString(), soldAt, g.SoldBy, g.PaymentMethod,
            g.BuyerName, g.RecipientName, Mask(g.RecipientPhone), g.Message, g.CreatedAt, g.ExpiresOn, texted,
            entries.Select(e => new GiftCardEntryDto(e.Kind.ToString(), e.Amount, outlets.GetValueOrDefault(e.OutletId, ""),
                e.OrderId is int oid ? numbers.GetValueOrDefault(oid) : null, e.Method, e.Note, e.At)).ToList(), Slip(g, soldAt));
    }

    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];

    /// <summary>Takes a bill's amount off a card as part of saving the order. The caller saves; a clash on the card's version means another till got there first.</summary>
    public static void Spend(AppDb db, GiftCard card, Order order, decimal amount, int? userId, DateTimeOffset now)
    {
        card.Balance -= amount;
        db.GiftCardEntries.Add(new GiftCardEntry { GiftCardId = card.Id, Kind = GiftCardEntryKind.Spent, Amount = -amount, OutletId = order.OutletId, OrderId = order.Id,
            Note = $"Bill #{order.Number}", At = now, UserId = userId });
    }

    /// <summary>Puts a refund on a gift-card bill back on the card it was paid with.</summary>
    public static async Task RefundAsync(AppDb db, Refund refund, DateTimeOffset now, CancellationToken ct)
    {
        var spent = await db.GiftCardEntries.FirstOrDefaultAsync(e => e.OrderId == refund.OrderId && e.Kind == GiftCardEntryKind.Spent, ct);
        if (spent is null) return;
        var card = await db.GiftCards.FindAsync([spent.GiftCardId], ct);
        if (card is null) return;
        card.Balance += refund.Amount;
        db.GiftCardEntries.Add(new GiftCardEntry { GiftCardId = card.Id, Kind = GiftCardEntryKind.Refunded, Amount = refund.Amount, OutletId = refund.OutletId,
            OrderId = refund.OrderId, RefundId = refund.Id, Note = refund.Reason, At = now, UserId = refund.CreatedByUserId });
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var outlet = app.MapGroup("/api/outlets/{outletId:int}/gift-cards").WithTags("Gift cards").ForOutlet(Roles.Manager, Roles.Cashier);

        // Sell a card: staff take the money first (cash, card terminal or the outlet's wallet QR), then issue it.
        outlet.MapPost("/", async (int outletId, SellGiftCard req, AppDb db, ClaimsPrincipal user, HttpContext http, ISmsSender sms, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var errors = new List<string>();
            var amount = Math.Round(req.Amount, 2);
            if (amount < MinValue || amount > MaxValue(o.CountryCode)) errors.Add($"A gift card can be {MinValue:0} to {MaxValue(o.CountryCode):N0} {c.Currency}.");
            if (!c.PaymentMethods.Contains(req.PaymentMethod ?? "")) errors.Add($"{req.PaymentMethod} is not accepted in {c.Name}.");
            string? phone = null;
            if (!string.IsNullOrWhiteSpace(req.RecipientPhone) && (phone = Loyalty.NormalizePhone(o.CountryCode, req.RecipientPhone)) is null)
                errors.Add($"{req.RecipientPhone} isn't a {c.Name} mobile number.");
            if (req.Message?.Trim().Length > 200) errors.Add("Keep the message under 200 characters.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["giftCard"] = errors.ToArray() });

            var now = clock.GetUtcNow();
            var months = cfg.GetValue<int?>("GiftCards:ExpiryMonths");
            var card = new GiftCard
            {
                Code = NewCode(), CountryCode = o.CountryCode, Currency = c.Currency, Value = amount, Balance = amount, Status = GiftCardStatus.Active,
                SoldAtOutletId = o.Id, SoldBy = user.FindFirstValue(Claims.DisplayName) ?? "Staff", PaymentMethod = req.PaymentMethod!,
                BuyerName = Clean(req.BuyerName, 80), RecipientName = Clean(req.RecipientName, 80), RecipientPhone = phone, Message = Clean(req.Message, 200),
                CreatedAt = now, ExpiresOn = months is > 0 ? Loyalty.Today(c, now).AddMonths(months.Value) : null,
            };
            card.Entries.Add(new GiftCardEntry { Kind = GiftCardEntryKind.Issued, Amount = amount, OutletId = o.Id, Method = req.PaymentMethod, At = now, UserId = user.UserId() });
            db.GiftCards.Add(card);
            await db.SaveChangesAsync();
            http.AuditNote($"{card.Code[..4]}… {amount} {c.Currency} by {req.PaymentMethod}");

            var texted = false;
            if (phone is not null)
            {
                var from = card.BuyerName is null ? "" : $" from {card.BuyerName}";
                var note = card.Message is null ? "" : $" \"{card.Message}\"";
                texted = await Bookings.TextAsync(db, sms, o, phone,
                    $"{Brand.Name}: you've got a {Invoicing.Money(amount)} {c.Currency} gift card{from}.{note} Code {card.Code}. Show it at any {Brand.Name} in {c.Name}. Balance: {Link(cfg, $"/gift/{card.Code}")}", now);
            }
            return Results.Created($"/api/outlets/{outletId}/gift-cards/{card.Code}", await DtoAsync(db, card, texted));
        });

        // Check a card before taking it as payment.
        outlet.MapGet("/{code}", async (int outletId, string code, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (Normalize(code) is not { } c) return Results.NotFound();
            var card = await db.GiftCards.SingleOrDefaultAsync(g => g.Code == c);
            if (card is null || card.CountryCode != o.CountryCode) return Results.NotFound();
            return Results.Ok(await DtoAsync(db, card));
        });

        // Cancel an unused card sold by mistake; the money goes back the way it was paid.
        outlet.MapPost("/{code}/void", async (int outletId, string code, VoidGiftCard req, AppDb db, ClaimsPrincipal user, HttpContext http, TimeProvider clock) =>
        {
            if (!user.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
            if (Normalize(code) is not { } c) return Results.NotFound();
            var card = await db.GiftCards.SingleOrDefaultAsync(g => g.Code == c);
            if (card is null || card.SoldAtOutletId != outletId) return Results.NotFound();
            if (card.Status == GiftCardStatus.Void) return Results.Conflict("Already cancelled.");
            if (card.Balance != card.Value) return Results.Conflict("This card has been used, so it can't be cancelled.");
            if (string.IsNullOrWhiteSpace(req.Reason)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Say why it's being cancelled."] });
            db.GiftCardEntries.Add(new GiftCardEntry { GiftCardId = card.Id, Kind = GiftCardEntryKind.Voided, Amount = -card.Balance, OutletId = outletId, Method = card.PaymentMethod,
                Note = Clean(req.Reason, 200), At = clock.GetUtcNow(), UserId = user.UserId() });
            card.Balance = 0;
            card.Status = GiftCardStatus.Void;
            await db.SaveChangesAsync();
            http.AuditNote($"{card.Code[..4]}… {card.Value} {card.Currency}");
            return Results.Ok(await DtoAsync(db, card));
        });

        var hq = app.MapGroup("/api/gift-cards").WithTags("Gift cards").RequireAuthorization(Access.HeadOfficePolicy);
        hq.MapGet("/", async (string? q, string? country, AppDb db) =>
        {
            var query = db.GiftCards.AsQueryable();
            if (!string.IsNullOrWhiteSpace(country)) query = query.Where(g => g.CountryCode == country);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var t = q.Trim().ToUpperInvariant().Replace(" ", "");
                query = query.Where(g => g.Code.Replace("-", "").Contains(t.Replace("-", "")) || (g.RecipientName != null && EF.Functions.ILike(g.RecipientName, $"%{q.Trim()}%"))
                    || (g.BuyerName != null && EF.Functions.ILike(g.BuyerName, $"%{q.Trim()}%")));
            }
            var cards = await query.OrderByDescending(g => g.Id).Take(200).ToListAsync();
            var list = new List<GiftCardDto>();
            foreach (var g in cards) list.Add(await DtoAsync(db, g));
            var summary = await db.GiftCards.GroupBy(g => new { g.CountryCode, g.Currency })
                .Select(x => new GiftCardSummary(x.Key.CountryCode, x.Key.Currency, x.Count(), x.Where(g => g.Status == GiftCardStatus.Active).Sum(g => g.Value),
                    x.Sum(g => g.Balance), x.Where(g => g.Status == GiftCardStatus.Active).Sum(g => g.Value - g.Balance))).ToListAsync();
            return Results.Ok(new { summary, cards = list });
        });

        // The customer's balance page. Only the code is needed; no personal details are shown.
        app.MapGet("/api/shop/gift-cards/{code}", async (string code, AppDb db, TimeProvider clock) =>
        {
            if (Normalize(code) is not { } c) return Results.NotFound();
            var card = await db.GiftCards.SingleOrDefaultAsync(g => g.Code == c);
            if (card is null) return Results.NotFound();
            var problem = Problem(card, card.CountryCode, 0, Loyalty.Today(Countries.Get(card.CountryCode), clock.GetUtcNow()));
            return Results.Ok(new GiftCardBalance(card.Code, card.Currency, card.Balance, card.Status.ToString(), card.ExpiresOn, problem is null, problem));
        }).AllowAnonymous().WithTags("Shop").RequireRateLimiting(Shop.RateLimit);
    }

    static string Link(IConfiguration cfg, string path) => $"{(cfg["Shop:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/')}{path}";
}
