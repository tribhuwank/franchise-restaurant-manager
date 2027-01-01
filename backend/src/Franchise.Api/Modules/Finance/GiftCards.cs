using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Finance;

public record SellGiftCard(decimal Amount, string PaymentMethod, string? BuyerName = null, string? RecipientName = null, string? RecipientPhone = null, string? Message = null);
public record GiftCardEntryDto(string Kind, decimal Amount, string Outlet, int? OrderNumber, string? Method, string? Note, DateTimeOffset At);
public record GiftCardDto(int Id, string Code, string CountryCode, string Currency, decimal Value, decimal Balance, string Status, string SoldAt, string SoldBy,
    string PaymentMethod, string? BuyerName, string? RecipientName, string? RecipientPhone, string? Message, DateTimeOffset CreatedAt, DateOnly? ExpiresOn,
    bool Texted, IReadOnlyList<GiftCardEntryDto> Entries, string Slip);
public record GiftCardBalance(string Code, string Currency, decimal Balance, string Status, DateOnly? ExpiresOn, bool Usable, string? Problem);
public record GiftCardSummary(string CountryCode, string Currency, int Cards, decimal Sold, decimal Outstanding, decimal Spent);
public record VoidGiftCard(string Reason);
/// <summary>A customer buying a gift card on the website, for themselves or as a present (the code is texted to <paramref name="RecipientPhone"/>).</summary>
public record BuyGiftCard(int OutletId, decimal Amount, string PaymentMethod, string BuyerName, string BuyerPhone,
    string? RecipientName = null, string? RecipientPhone = null, string? Message = null);
public record GiftCardBought(string Code, string Outlet, string CountryCode, decimal Amount, string Currency, string Status, TrackPayment? Payment,
    string? CardCode, string? RecipientName, string? RecipientPhone, string? Message, bool Texted);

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
    public static decimal MaxValue(Settings s, string countryCode) => s.Num(SettingKeys.GiftMax, countryCode);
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

    static GiftCard New(Settings settings, Outlet o, decimal amount, string method, string soldBy, string? buyer, string? recipient, string? phone, string? message,
        DateTimeOffset now, int? userId)
    {
        var c = Countries.Get(o.CountryCode);
        var months = settings.Int(SettingKeys.GiftExpiry);
        var card = new GiftCard
        {
            Code = NewCode(), CountryCode = o.CountryCode, Currency = c.Currency, Value = amount, Balance = amount, Status = GiftCardStatus.Active,
            SoldAtOutletId = o.Id, SoldBy = soldBy, PaymentMethod = method,
            BuyerName = Clean(buyer, 80), RecipientName = Clean(recipient, 80), RecipientPhone = phone, Message = Clean(message, 200),
            CreatedAt = now, ExpiresOn = months is > 0 ? Loyalty.Today(c, now).AddMonths(months) : null,
        };
        card.Entries.Add(new GiftCardEntry { Kind = GiftCardEntryKind.Issued, Amount = amount, OutletId = o.Id, Method = method, At = now, UserId = userId });
        return card;
    }

    /// <summary>A free card given to say sorry for a complaint, booked as a goodwill cost rather than money taken.</summary>
    public static GiftCard Goodwill(Settings settings, Outlet o, decimal amount, string? name, string? phone, string by, int? userId, DateTimeOffset now) =>
        New(settings, o, amount, Complaints.GoodwillMethod, by, null, name, phone, "Sorry for the trouble. We hope to see you again soon.", now, userId);

    internal static Task<bool> TextRecipientAsync(AppDb db, ISmsSender sms, IConfiguration cfg, Outlet o, GiftCard card, DateTimeOffset now)
    {
        var c = Countries.Get(o.CountryCode);
        var from = card.BuyerName is null ? "" : $" from {card.BuyerName}";
        var note = card.Message is null ? "" : $" \"{card.Message}\"";
        return Bookings.TextAsync(db, sms, o, card.RecipientPhone!,
            $"{Brand.Name}: you've got a {Invoicing.Money(card.Value)} {c.Currency} gift card{from}.{note} Code {card.Code}. Show it at any {Brand.Name} in {c.Name}. Balance: {Link(cfg, $"/gift/{card.Code}")}", now);
    }

    /// <summary>Issues the card for a website purchase once its payment is in, and texts the code. Safe to call twice.</summary>
    public static async Task IssuePurchaseAsync(AppDb db, ISmsSender sms, IConfiguration cfg, Settings settings, Order order, string method, DateTimeOffset now, CancellationToken ct = default)
    {
        var buy = await db.GiftCardPurchases.SingleOrDefaultAsync(b => b.OrderId == order.Id, ct);
        var o = await db.Outlets.FindAsync([order.OutletId], ct);
        if (buy is null || o is null || buy.GiftCardId is not null) { await db.SaveChangesAsync(ct); return; }
        var card = New(settings, o, buy.Amount, method, "Website", buy.BuyerName, buy.RecipientName, buy.RecipientPhone, buy.Message, now, null);
        card.Entries[0].OrderId = order.Id;
        card.Entries[0].Note = $"Bought online by {buy.BuyerName}";
        db.GiftCards.Add(card);
        await db.SaveChangesAsync(ct);
        buy.GiftCardId = card.Id;
        await db.SaveChangesAsync(ct);
        var c = Countries.Get(o.CountryCode);
        var toThem = buy.RecipientPhone is not null && await TextRecipientAsync(db, sms, cfg, o, card, now);
        var forWhom = buy.RecipientName is null ? "" : $" for {buy.RecipientName}";
        var toBuyer = await Bookings.TextAsync(db, sms, o, buy.BuyerPhone,
            $"{Brand.Name}: thank you! Your {Invoicing.Money(card.Value)} {c.Currency} gift card{forWhom} is ready. Code {card.Code}.{(toThem ? " We've texted it to them too." : "")} {Link(cfg, $"/gift/{card.Code}")}", now);
        buy.Texted = toThem || toBuyer;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Cash taken for cards sold at this outlet's till in a stretch of time, less cash given back for cards cancelled.</summary>
    public static async Task<decimal> CashAsync(AppDb db, int outletId, DateTimeOffset from, DateTimeOffset until) =>
        await db.GiftCardEntries.Where(e => e.OutletId == outletId && e.Method == "Cash" && (e.Kind == GiftCardEntryKind.Issued || e.Kind == GiftCardEntryKind.Voided)
            && e.At >= from && e.At < until).SumAsync(e => (decimal?)e.Amount) ?? 0;

    public static void Map(IEndpointRouteBuilder app)
    {
        var outlet = app.MapGroup("/api/outlets/{outletId:int}/gift-cards").WithTags("Gift cards").ForOutlet(Roles.Manager, Roles.Cashier);

        // Sell a card: staff take the money first (cash, card terminal or the outlet's wallet QR), then issue it.
        outlet.MapPost("/", async (int outletId, SellGiftCard req, AppDb db, ClaimsPrincipal user, HttpContext http, ISmsSender sms, IConfiguration cfg, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var errors = new List<string>();
            var amount = Math.Round(req.Amount, 2);
            if (amount < MinValue || amount > MaxValue(settings, o.CountryCode)) errors.Add($"A gift card can be {MinValue:0} to {MaxValue(settings, o.CountryCode):N0} {c.Currency}.");
            if (!c.PaymentMethods.Contains(req.PaymentMethod ?? "")) errors.Add($"{req.PaymentMethod} is not accepted in {c.Name}.");
            string? phone = null;
            if (!string.IsNullOrWhiteSpace(req.RecipientPhone) && (phone = Loyalty.NormalizePhone(o.CountryCode, req.RecipientPhone)) is null)
                errors.Add($"{req.RecipientPhone} isn't a {c.Name} mobile number.");
            if (req.Message?.Trim().Length > 200) errors.Add("Keep the message under 200 characters.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["giftCard"] = errors.ToArray() });

            var now = clock.GetUtcNow();
            var card = New(settings, o, amount, req.PaymentMethod!, user.FindFirstValue(Claims.DisplayName) ?? "Staff", req.BuyerName, req.RecipientName, phone, req.Message, now, user.UserId());
            db.GiftCards.Add(card);
            await db.SaveChangesAsync();
            http.AuditNote($"{card.Code[..4]}… {amount} {c.Currency} by {req.PaymentMethod}");
            var texted = phone is not null && await TextRecipientAsync(db, sms, cfg, o, card, now);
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

        // Buying a card on the website: paid with the country's online methods, or the signed-in member's Nepali Grains wallet.
        app.MapPost("/api/shop/gift-cards/buy", async (BuyGiftCard req, AppDb db, PaymentService payments, HttpContext http, ISmsSender sms, IConfiguration cfg, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(req.OutletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var account = await Customers.CurrentAsync(http, db, now);
            var errors = new List<string>();
            var amount = Math.Round(req.Amount, 0);
            if (amount != req.Amount || amount < MinValue || amount > MaxValue(settings, o.CountryCode)) errors.Add($"Choose {MinValue:0} to {MaxValue(settings, o.CountryCode):N0} {c.Currency}, in whole rupees.");
            var buyer = Clean(req.BuyerName, 80);
            if (buyer is null || buyer.Length < 2) errors.Add("Enter your name.");
            var buyerPhone = Loyalty.NormalizePhone(o.CountryCode, req.BuyerPhone);
            if (buyerPhone is null) errors.Add($"Enter your {c.Name} mobile number. We text the code to it.");
            string? phone = null;
            if (!string.IsNullOrWhiteSpace(req.RecipientPhone) && (phone = Loyalty.NormalizePhone(o.CountryCode, req.RecipientPhone)) is null)
                errors.Add($"{req.RecipientPhone} isn't a {c.Name} mobile number.");
            if (req.Message?.Trim().Length > 200) errors.Add("Keep the message under 200 characters.");
            var wallet = req.PaymentMethod == Wallets.Method;
            if (wallet && (account is null || account.CountryCode != o.CountryCode || account.Phone != buyerPhone))
                errors.Add($"Sign in to your account, with your own number, to pay from your {Brand.Name} wallet.");
            else if (!wallet && (!Shop.OnlineMethods(c).Contains(req.PaymentMethod ?? "") || req.PaymentMethod == "Cash"))
                errors.Add($"Pay with {string.Join(", ", Shop.OnlineMethods(c).Where(m => m != "Cash"))}.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["giftCard"] = errors.ToArray() });

            Customer? payer = null;
            if (wallet)
            {
                var (who, walletError) = await Wallets.PayerAsync(db, o.CountryCode, buyerPhone, null, account!.Id, now);
                if ((walletError ?? Wallets.Problem(who, amount)) is { } problem) return Results.ValidationProblem(new Dictionary<string, string[]> { ["wallet"] = [problem] });
                payer = who;
            }

            await using var tx = await db.Database.BeginTransactionAsync();
            var order = new Order
            {
                Kind = OrderKind.GiftCardSale, OutletId = o.Id, Number = await Orders.NextNumberAsync(db, o.Id), Type = OrderType.Takeaway, PaymentMethod = req.PaymentMethod!,
                Status = wallet ? OrderStatus.Served : OrderStatus.AwaitingPayment, Currency = c.Currency, Subtotal = amount, Tax = 0, Total = amount,
                CreatedAt = now, ReceivedAt = now, UpdatedAt = now, Online = true, TrackingCode = Shop.NewCode(), ContactName = buyer, ContactPhone = buyerPhone,
                AccountId = account?.CountryCode == o.CountryCode ? account.Id : null,
            };
            if (wallet) order.Payments.Add(new Payment { OutletId = o.Id, Method = Wallets.Method, Amount = amount, Currency = c.Currency, Status = PaymentStatus.Paid, CreatedAt = now, PaidAt = now });
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            db.GiftCardPurchases.Add(new GiftCardPurchase { OrderId = order.Id, OutletId = o.Id, Amount = amount, Currency = c.Currency, BuyerName = buyer!, BuyerPhone = buyerPhone!,
                RecipientName = Clean(req.RecipientName, 80), RecipientPhone = phone, Message = Clean(req.Message, 200), CreatedAt = now });
            if (payer is not null) Wallets.Spend(db, payer, order, amount, 0, null, now, "Gift card bought online");
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(); return Results.Conflict("Your wallet changed at the same moment. Please try again."); }
            await tx.CommitAsync();

            if (wallet) await IssuePurchaseAsync(db, sms, cfg, settings, order, Wallets.Method, now);
            else await payments.StartAsync(order, o, req.PaymentMethod!);
            return Results.Created($"/api/shop/gift-cards/bought/{order.TrackingCode}", await BoughtAsync(db, order.TrackingCode!));
        }).AllowAnonymous().WithTags("Shop").RequireRateLimiting(Shop.RateLimit);

        // The buyer's page after paying: the card's code once the money is in. The link itself is the secret.
        app.MapGet("/api/shop/gift-cards/bought/{code}", async (string code, AppDb db) =>
            await BoughtAsync(db, code) is { } b ? Results.Ok(b) : Results.NotFound()).AllowAnonymous().WithTags("Shop").RequireRateLimiting(Shop.RateLimit);

        app.MapPost("/api/shop/gift-cards/bought/{code}/check", async (string code, AppDb db, PaymentService payments) =>
        {
            var order = await db.Orders.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.TrackingCode == code && x.Kind == OrderKind.GiftCardSale);
            if (order is null) return Results.NotFound();
            foreach (var p in await db.Payments.Where(p => p.OrderId == order.Id && p.Status == PaymentStatus.Pending).ToListAsync()) await payments.CheckAsync(p);
            return Results.Ok(await BoughtAsync(db, code));
        }).AllowAnonymous().WithTags("Shop").RequireRateLimiting(Shop.RateLimit);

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

    static async Task<GiftCardBought?> BoughtAsync(AppDb db, string code)
    {
        var order = await db.Orders.IgnoreQueryFilters().Include(x => x.Payments).SingleOrDefaultAsync(x => x.TrackingCode == code && x.Kind == OrderKind.GiftCardSale);
        if (order is null) return null;
        var buy = await db.GiftCardPurchases.SingleAsync(b => b.OrderId == order.Id);
        var o = (await db.Outlets.FindAsync(order.OutletId))!;
        var card = buy.GiftCardId is int id ? await db.GiftCards.FindAsync(id) : null;
        var p = order.Payments.OrderByDescending(x => x.Id).FirstOrDefault();
        var status = card is not null ? "Paid" : p?.Status == PaymentStatus.Failed ? "Failed" : "AwaitingPayment";
        return new GiftCardBought(code, o.Name, o.CountryCode, buy.Amount, buy.Currency, status,
            p is null ? null : new TrackPayment(p.Method, p.Status.ToString(), p.CheckoutUrl, p.QrImageUrl, p.LastError),
            card?.Code, buy.RecipientName, Mask(buy.RecipientPhone), buy.Message, buy.Texted);
    }

    static string Link(IConfiguration cfg, string path) => $"{Hosting.CurrentRestaurant.SiteUrl(cfg)}{path}";
}
