using System.Security.Claims;
using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Growth;

public record SaveDiscount(string Name, DiscountKind Kind, decimal Value, string? CountryCode, decimal MinSpend = 0, decimal MaxAmount = 0,
    bool ManagerOnly = false, bool Active = true, DateOnly? ValidFrom = null, DateOnly? ValidTo = null);
public record DiscountDto(int Id, string Name, DiscountKind Kind, decimal Value, string? CountryCode, decimal MinSpend, decimal MaxAmount,
    bool ManagerOnly, bool Active, DateOnly? ValidFrom, DateOnly? ValidTo);
public record CustomerDto(int Id, string CountryCode, string Phone, string? Name, int Points, int Visits, DateTimeOffset? LastVisitAt,
    /// <summary>What the points are worth off a bill, in the country's currency.</summary>
    decimal PointsValue, bool CanRedeem, bool MarketingOptIn = false, decimal EarnPer = 100, decimal PointValue = 1, int MinRedeem = 100);

/// <summary>A country's loyalty scheme, from the Settings page.</summary>
public sealed record LoyaltyRules(decimal EarnPer, decimal PointValue, int MinRedeem)
{
    public int PointsFor(decimal paid) => paid <= 0 ? 0 : (int)Math.Floor(paid / EarnPer);
}
public record LoyaltyEntryDto(int Points, string Reason, int? OrderId, DateTimeOffset CreatedAt);

/// <summary>What to take off an order: a head office offer, a loyalty member to credit, and points to spend.</summary>
public record OfferRequest(int? DiscountId, string? CustomerPhone, string? CustomerName, int RedeemPoints);

/// <summary>An order's prices after offers. Discount is in menu-price terms; tax is worked out on what's left.</summary>
public sealed record Priced(decimal Discount, string? Label, Discount? Rule, Customer? Customer, int Redeemed, BillTotals Totals);

/// <summary>Head office offers and the loyalty scheme: 1 point for every EarnPer paid, each point worth PointValue off a later bill (Settings page).</summary>
public static class Loyalty
{
    public static LoyaltyRules Rules(Settings s, string countryCode) =>
        new(s.Num(SettingKeys.LoyaltyEarnPer, countryCode), s.Num(SettingKeys.LoyaltyPointValue, countryCode), s.Int(SettingKeys.LoyaltyMinRedeem, countryCode));

    /// <summary>A 10-digit mobile number without the country code, or null if it isn't one. Nepal: 97/98. India: starts 6 to 9.</summary>
    public static string? NormalizePhone(string countryCode, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = Regex.Replace(raw, @"\D", "");
        var prefix = countryCode == "NP" ? "977" : "91";
        if (digits.Length == 10 + prefix.Length && digits.StartsWith(prefix)) digits = digits[prefix.Length..];
        if (digits.Length == 11 && digits.StartsWith('0')) digits = digits[1..];
        return countryCode switch
        {
            "NP" => Regex.IsMatch(digits, "^9[78][0-9]{8}$") ? digits : null,
            "IN" => Regex.IsMatch(digits, "^[6-9][0-9]{9}$") ? digits : null,
            _ => null,
        };
    }

    public static DiscountDto ToDto(Discount d) => new(d.Id, d.Name, d.Kind, d.Value, d.CountryCode, d.MinSpend, d.MaxAmount, d.ManagerOnly, d.Active, d.ValidFrom, d.ValidTo);

    public static CustomerDto ToDto(Customer c, Settings s)
    {
        var r = Rules(s, c.CountryCode);
        return new(c.Id, c.CountryCode, c.Phone, c.Name, c.Points, c.Visits, c.LastVisitAt,
            c.Points * r.PointValue, c.Points >= r.MinRedeem, c.MarketingOptIn, r.EarnPer, r.PointValue, r.MinRedeem);
    }

    static bool UsableOn(Discount d, string countryCode, DateOnly today) =>
        d.Active && (d.CountryCode is null || d.CountryCode == countryCode)
        && (d.ValidFrom is null || d.ValidFrom <= today) && (d.ValidTo is null || d.ValidTo >= today);

    public static DateOnly Today(CountryRules c, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime);

    /// <summary>The amount an offer takes off a menu total, or why it can't be used.</summary>
    public static (decimal Amount, string? Error) Apply(Discount d, decimal menuSum)
    {
        if (menuSum < d.MinSpend) return (0, $"{d.Name} needs a bill of at least {Invoicing.Money(d.MinSpend)}.");
        var off = d.Kind == DiscountKind.Percent ? Math.Round(menuSum * d.Value / 100, 2, MidpointRounding.AwayFromZero) : d.Value;
        if (d.Kind == DiscountKind.Percent && d.MaxAmount > 0) off = Math.Min(off, d.MaxAmount);
        return (Math.Min(off, menuSum), null);
    }

    /// <summary>
    /// Works out an order's discount and totals. A new member is added to the context (not saved). Nothing is spent until
    /// <see cref="CommitAsync"/>, so a refused order changes nothing.
    /// </summary>
    public static async Task<(Priced? Priced, string? Error)> PriceAsync(AppDb db, Settings settings, ClaimsPrincipal user, Outlet outlet, CountryRules country,
        decimal menuSum, OfferRequest offer, DateTimeOffset now)
    {
        decimal off = 0;
        var labels = new List<string>();
        Discount? rule = null;
        if (offer.DiscountId is int id)
        {
            rule = await db.Discounts.FindAsync(id);
            if (rule is null || !UsableOn(rule, outlet.CountryCode, Today(country, now))) return (null, "That offer isn't available today.");
            if (rule.ManagerOnly && !user.CanUseOutlet(outlet.Id, Roles.Manager)) return (null, $"Only a manager can give {rule.Name}.");
            var (amount, error) = Apply(rule, menuSum);
            if (error is not null) return (null, error);
            off += amount;
            labels.Add(rule.Name);
        }

        Customer? customer = null;
        if (!string.IsNullOrWhiteSpace(offer.CustomerPhone))
        {
            var phone = NormalizePhone(outlet.CountryCode, offer.CustomerPhone);
            if (phone is null) return (null, $"{offer.CustomerPhone} isn't a {country.Name} mobile number.");
            customer = await db.Customers.SingleOrDefaultAsync(c => c.CountryCode == outlet.CountryCode && c.Phone == phone);
            var name = string.IsNullOrWhiteSpace(offer.CustomerName) ? null : offer.CustomerName.Trim()[..Math.Min(80, offer.CustomerName.Trim().Length)];
            if (customer is null)
            {
                customer = new Customer { CountryCode = outlet.CountryCode, Phone = phone, Name = name, CreatedAt = now };
                db.Customers.Add(customer);
            }
            else if (customer.Name is null && name is not null) customer.Name = name;
        }

        var redeem = offer.RedeemPoints;
        if (redeem < 0) return (null, "Points to use can't be negative.");
        if (redeem > 0)
        {
            if (customer is null) return (null, "Add the member's mobile number to use points.");
            var rules = Rules(settings, outlet.CountryCode);
            if (redeem < rules.MinRedeem) return (null, $"Use at least {rules.MinRedeem} points at a time.");
            if (redeem > customer.Points) return (null, $"This member has only {customer.Points} points.");
            var most = (int)Math.Floor((menuSum - off) / rules.PointValue);
            if (redeem > most) return (null, $"Only {most} points can be used on this bill.");
            off += redeem * rules.PointValue;
            labels.Add($"{redeem} points");
        }
        return (new Priced(off, labels.Count == 0 ? null : string.Join(" + ", labels), rule, customer, redeem,
            Billing.Calculate(country, menuSum - off)), null);
    }

    /// <summary>Puts the offer on the order and spends the points. Call before the order is saved.</summary>
    public static void Stamp(Order order, Priced p)
    {
        order.Discount = p.Discount;
        order.DiscountLabel = p.Label;
        order.DiscountId = p.Rule?.Id;
        order.CustomerId = p.Customer?.Id is > 0 ? p.Customer.Id : null;
        order.PointsRedeemed = p.Redeemed;
        if (p.Customer is not null) p.Customer.Points -= p.Redeemed;
    }

    /// <summary>After the order is saved: links a new member and records points spent, then earns points if it's paid.</summary>
    public static async Task CommitAsync(AppDb db, Settings settings, Order order, Priced p, DateTimeOffset now, CancellationToken ct = default)
    {
        if (p.Customer is null) return;
        order.CustomerId = p.Customer.Id;
        if (p.Redeemed > 0)
            db.LoyaltyEntries.Add(new LoyaltyEntry { CustomerId = p.Customer.Id, OrderId = order.Id, Points = -p.Redeemed, Reason = "Used on a bill", CreatedAt = now });
        await db.SaveChangesAsync(ct);
        if (order.Status is OrderStatus.New or OrderStatus.Served) await EarnAsync(db, settings, order, now, ct);
    }

    /// <summary>Gives points for a paid order, once.</summary>
    public static async Task EarnAsync(AppDb db, Settings settings, Order order, DateTimeOffset now, CancellationToken ct = default)
    {
        if (order.CustomerId is not int cid || order.PointsEarned > 0 || order.Kind == OrderKind.TabRound) return;
        var customer = await db.Customers.FindAsync([cid], ct);
        if (customer is null) return;
        var pts = Rules(settings, customer.CountryCode).PointsFor(order.Total);
        customer.Visits++;
        customer.LastVisitAt = now;
        if (pts > 0)
        {
            customer.Points += pts;
            order.PointsEarned = pts;
            db.LoyaltyEntries.Add(new LoyaltyEntry { CustomerId = cid, OrderId = order.Id, Points = pts, Reason = $"Bill #{order.Number}", CreatedAt = now });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Money going back: takes back the points it earned, in proportion. When nothing is left paid (a full refund or a cancelled
    /// order), every earned point comes back and any points spent on it are returned to the member.
    /// </summary>
    public static async Task ReverseAsync(AppDb db, Order order, decimal refunded, decimal paid, bool all, DateTimeOffset now, CancellationToken ct = default)
    {
        if (order.CustomerId is not int cid) return;
        var customer = await db.Customers.FindAsync([cid], ct);
        if (customer is null) return;
        var taken = -(await db.LoyaltyEntries.Where(e => e.OrderId == order.Id && e.Reason == "Refund").SumAsync(e => (int?)e.Points, ct) ?? 0);
        var back = all ? order.PointsEarned - taken
            : Math.Min(order.PointsEarned - taken, paid <= 0 ? 0 : (int)Math.Round(order.PointsEarned * refunded / paid, MidpointRounding.AwayFromZero));
        if (back > 0)
        {
            var less = Math.Min(back, customer.Points); // points already spent elsewhere can't be taken back
            customer.Points -= less;
            db.LoyaltyEntries.Add(new LoyaltyEntry { CustomerId = cid, OrderId = order.Id, Points = -less, Reason = "Refund", CreatedAt = now });
        }
        if (all && order.PointsRedeemed > 0
            && !await db.LoyaltyEntries.AnyAsync(e => e.OrderId == order.Id && e.Reason == "Points returned", ct))
        {
            customer.Points += order.PointsRedeemed;
            db.LoyaltyEntries.Add(new LoyaltyEntry { CustomerId = cid, OrderId = order.Id, Points = order.PointsRedeemed, Reason = "Points returned", CreatedAt = now });
        }
        await db.SaveChangesAsync(ct);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api").WithTags("Offers and loyalty").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/discounts", async (AppDb db) => (await db.Discounts.OrderBy(d => d.Name).ToListAsync()).Select(ToDto));

        hq.MapPost("/discounts", async (SaveDiscount req, AppDb db) =>
        {
            if (Invalid(req) is { } bad) return bad;
            var d = new Discount { Name = req.Name.Trim() };
            Copy(req, d);
            db.Discounts.Add(d);
            await db.SaveChangesAsync();
            return Results.Created($"/api/discounts/{d.Id}", ToDto(d));
        });

        hq.MapPut("/discounts/{id:int}", async (int id, SaveDiscount req, AppDb db) =>
        {
            if (Invalid(req) is { } bad) return bad;
            var d = await db.Discounts.FindAsync(id);
            if (d is null) return Results.NotFound();
            Copy(req, d);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(d));
        });

        hq.MapGet("/customers", async (string? country, string? q, AppDb db, Settings settings) =>
        {
            var query = db.Customers.AsQueryable();
            if (!string.IsNullOrWhiteSpace(country)) query = query.Where(c => c.CountryCode == country);
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(c => c.Phone.Contains(q) || (c.Name != null && EF.Functions.ILike(c.Name, $"%{q}%")));
            return (await query.OrderByDescending(c => c.Points).ThenBy(c => c.Id).Take(200).ToListAsync()).Select(c => ToDto(c, settings));
        });

        var outlet = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Offers and loyalty").ForOutlet(Roles.Manager, Roles.Cashier);

        // Offers the till can use today. Manager-only ones are listed for cashiers too, marked, so they can call a manager.
        outlet.MapGet("/discounts", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Today(Countries.Get(o.CountryCode), clock.GetUtcNow());
            var all = await db.Discounts.Where(d => d.Active).OrderBy(d => d.Name).ToListAsync();
            return Results.Ok(all.Where(d => UsableOn(d, o.CountryCode, today)).Select(ToDto));
        });

        outlet.MapGet("/customers/lookup", async (int outletId, string phone, AppDb db, Settings settings) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var p = NormalizePhone(o.CountryCode, phone);
            if (p is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["phone"] = [$"{phone} isn't a {Countries.Get(o.CountryCode).Name} mobile number."] });
            var c = await db.Customers.SingleOrDefaultAsync(x => x.CountryCode == o.CountryCode && x.Phone == p);
            return c is null ? Results.NotFound() : Results.Ok(ToDto(c, settings));
        });

        outlet.MapGet("/customers/{customerId:int}/history", async (int outletId, int customerId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var c = await db.Customers.FindAsync(customerId);
            if (o is null || c is null || c.CountryCode != o.CountryCode) return Results.NotFound();
            var entries = await db.LoyaltyEntries.Where(e => e.CustomerId == customerId).OrderByDescending(e => e.Id).Take(50).ToListAsync();
            return Results.Ok(entries.Select(e => new LoyaltyEntryDto(e.Points, e.Reason, e.OrderId, e.CreatedAt)));
        });
    }

    static void Copy(SaveDiscount req, Discount d)
    {
        d.Name = req.Name.Trim();
        d.Kind = req.Kind;
        d.Value = req.Value;
        d.CountryCode = string.IsNullOrWhiteSpace(req.CountryCode) ? null : req.CountryCode;
        d.MinSpend = req.MinSpend;
        d.MaxAmount = req.MaxAmount;
        d.ManagerOnly = req.ManagerOnly;
        d.Active = req.Active;
        d.ValidFrom = req.ValidFrom;
        d.ValidTo = req.ValidTo;
    }

    static IResult? Invalid(SaveDiscount req)
    {
        var e = new List<string>();
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 60) e.Add("Give the offer a name of up to 60 characters.");
        if (req.Kind == DiscountKind.Percent && req.Value is <= 0 or > 100) e.Add("A percent off must be between 1 and 100.");
        if (req.Kind == DiscountKind.Amount && req.Value <= 0) e.Add("An amount off must be above zero.");
        if (req.Kind == DiscountKind.Amount && string.IsNullOrWhiteSpace(req.CountryCode)) e.Add("An amount off needs a country, since rupees differ.");
        if (!string.IsNullOrWhiteSpace(req.CountryCode) && !Countries.All.ContainsKey(req.CountryCode)) e.Add($"Unknown country {req.CountryCode}.");
        if (req.MinSpend < 0 || req.MaxAmount < 0) e.Add("Minimum bill and cap can't be negative.");
        if (req.ValidFrom is { } f && req.ValidTo is { } t && t < f) e.Add("The end date is before the start date.");
        return e.Count > 0 ? Results.ValidationProblem(new Dictionary<string, string[]> { ["discount"] = e.ToArray() }) : null;
    }
}
