using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record CateringLineIn(int MenuItemId, int Quantity);
public record RequestCatering(int OutletId, string Name, string Phone, string? Email, string? Company, DateOnly EventDate, TimeOnly? EventTime, int Guests,
    bool Delivery, string? Address, string? Notes, List<CateringLineIn> Lines);
public record CateringQuote(List<CateringLineIn> Lines, decimal DiscountPercent, decimal DeliveryFee, string? Notes, DateOnly? EventDate, TimeOnly? EventTime, int? Guests);
public record CateringPay(decimal Amount, string Method, string? Reference);
public record CateringCancel(string Reason);
public record CateringLineDto(int MenuItemId, string Name, int Quantity, decimal UnitPrice, decimal Amount);
public record CateringPaymentDto(DateTimeOffset At, decimal Amount, string Method, string? Reference);
public record CateringDto(int Id, string Code, int OutletId, string Outlet, string? OutletPhone, string Currency, string CustomerName, string Phone, string? Email,
    string? Company, DateOnly EventDate, TimeOnly? EventTime, int Guests, bool Delivery, string? Address, string? Notes, string Status, decimal DiscountPercent,
    decimal DeliveryFee, decimal Subtotal, decimal Tax, string TaxName, decimal Total, decimal DepositDue, decimal Paid, decimal Balance, string? CancelReason,
    DateTimeOffset CreatedAt, DateTimeOffset? QuotedAt, IReadOnlyList<CateringLineDto> Lines, IReadOnlyList<CateringPaymentDto> Payments, int DaysToGo);
/// <summary>What the customer sees on their quote link: no internal notes or payment references.</summary>
public record CateringPublic(string Code, string Outlet, string? OutletPhone, string Currency, string CustomerName, DateOnly EventDate, TimeOnly? EventTime, int Guests,
    bool Delivery, string? Address, string Status, decimal DiscountPercent, decimal DeliveryFee, decimal Subtotal, decimal Tax, string TaxName, decimal Total,
    decimal DepositDue, decimal Paid, IReadOnlyList<CateringLineDto> Lines);
public record PrepIngredient(int IngredientId, string Name, string Unit, decimal Quantity);
public record PrepEvent(int Id, string CustomerName, DateOnly EventDate, TimeOnly? EventTime, int Guests, bool Delivery, string Status, IReadOnlyList<CateringLineDto> Lines);
public record CateringPrep(IReadOnlyList<PrepEvent> Events, IReadOnlyList<PrepIngredient> Ingredients);
public record CateringOverview(IReadOnlyList<CateringDto> Orders, int ToQuote, int Upcoming, decimal ConfirmedValueInr, decimal DeliveredThisMonthInr);

/// <summary>
/// Catering and bulk orders: a customer asks on the website (or the outlet takes it by phone), the outlet or head office prices it
/// (bulk discount, delivery fee), the customer accepts on their quote link, a deposit confirms it, the kitchen gets a prep list,
/// and the balance is collected at delivery. Money goes through 2600 until the food is delivered, then into sales.
/// </summary>
public static class Catering
{
    // Minimum guests, days' notice and deposit come from the Settings page (catering.*).

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["catering"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];
    static bool CanManage(ClaimsPrincipal user) => user.Role() is Roles.Manager || Roles.IsHeadOffice(user.Role());

    static DateOnly Today(Outlet o, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone)).DateTime);

    /// <summary>Prices the lines at today's menu prices for the outlet and works out discount, tax, total and deposit.</summary>
    static async Task<string?> PriceAsync(AppDb db, Settings settings, Outlet o, CateringOrder c, List<CateringLineIn> lines)
    {
        if (lines is null || lines.Count == 0 || lines.Any(l => l.Quantity <= 0 || l.Quantity > 5000)) return "Add dishes with a quantity.";
        var menu = (await Shop.MenuAsync(db, o)).ToDictionary(m => m.Id);
        if (lines.Any(l => !menu.ContainsKey(l.MenuItemId))) return "A dish isn't on this outlet's menu.";
        if (c.DiscountPercent is < 0 or > 50) return "The discount must be between 0 and 50%.";
        if (c.DeliveryFee < 0) return "The delivery fee can't be negative.";
        c.Lines.Clear();
        foreach (var g in lines.GroupBy(l => l.MenuItemId))
            c.Lines.Add(new CateringLine { MenuItemId = g.Key, Name = menu[g.Key].Name, Quantity = g.Sum(x => x.Quantity), UnitPrice = menu[g.Key].Price });
        var food = c.Lines.Sum(l => l.UnitPrice * l.Quantity);
        var priced = Math.Round(food * (1 - c.DiscountPercent / 100m), 2, MidpointRounding.AwayFromZero) + (c.Delivery ? c.DeliveryFee : 0);
        var t = Billing.Calculate(Countries.Get(o.CountryCode), priced);
        c.Subtotal = t.Subtotal; c.Tax = t.Tax; c.Total = t.Total;
        c.DepositDue = Math.Round(c.Total * settings.Num(SettingKeys.CateringDeposit) / 100m, 0, MidpointRounding.AwayFromZero);
        return null;
    }

    static CateringDto Dto(CateringOrder c, Outlet o, DateOnly today) => new(c.Id, c.Code, c.OutletId, o.Name, o.Phone, c.Currency, c.CustomerName, c.Phone, c.Email,
        c.Company, c.EventDate, c.EventTime, c.Guests, c.Delivery, c.Address, c.Notes, c.Status.ToString(), c.DiscountPercent, c.DeliveryFee, c.Subtotal, c.Tax,
        Countries.Get(o.CountryCode).TaxName, c.Total, c.DepositDue, c.Paid, Math.Max(0, c.Total - c.Paid), c.CancelReason, c.CreatedAt, c.QuotedAt,
        Lines(c), c.Payments.OrderBy(p => p.At).Select(p => new CateringPaymentDto(p.At, p.Amount, p.Method, p.Reference)).ToList(), c.EventDate.DayNumber - today.DayNumber);

    static List<CateringLineDto> Lines(CateringOrder c) =>
        c.Lines.OrderBy(l => l.Name).Select(l => new CateringLineDto(l.MenuItemId, l.Name, l.Quantity, l.UnitPrice, l.UnitPrice * l.Quantity)).ToList();

    static CateringPublic Public(CateringOrder c, Outlet o) => new(c.Code, o.Name, o.Phone, c.Currency, c.CustomerName.Split(' ')[0], c.EventDate, c.EventTime, c.Guests,
        c.Delivery, c.Address, c.Status.ToString(), c.DiscountPercent, c.DeliveryFee, c.Subtotal, c.Tax, Countries.Get(o.CountryCode).TaxName, c.Total, c.DepositDue, c.Paid, Lines(c));

    static async Task<CateringOrder?> LoadAsync(AppDb db, int outletId, int id) =>
        await db.CateringOrders.Include(x => x.Lines).Include(x => x.Payments).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);

    public static void Map(IEndpointRouteBuilder app)
    {
        // Website: ask for a quote.
        app.MapPost("/api/shop/catering", async (RequestCatering req, AppDb db, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(req.OutletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var today = Today(o, now);
            var name = Clean(req.Name, 80);
            if (name is null) return Problem("Your name is needed.");
            var phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone ?? "");
            if (phone is null) return Problem("That phone number doesn't look right.");
            var leadDays = settings.Int(SettingKeys.CateringLeadDays);
            if (req.EventDate < today.AddDays(leadDays)) return Problem($"Please ask at least {leadDays} days before the event.");
            if (req.EventDate > today.AddDays(365)) return Problem("Events can be booked up to a year ahead.");
            var minGuests = settings.Int(SettingKeys.CateringMinGuests);
            if (req.Guests < minGuests || req.Guests > 5000) return Problem($"Catering is for {minGuests} guests or more.");
            if (req.Delivery && Clean(req.Address, 300) is null) return Problem("Add the delivery address.");
            var c = new CateringOrder
            {
                Code = Shop.NewCode(), OutletId = o.Id, Currency = Countries.Get(o.CountryCode).Currency, CustomerName = name, Phone = phone, Email = Clean(req.Email, 120),
                Company = Clean(req.Company, 120), EventDate = req.EventDate, EventTime = req.EventTime, Guests = req.Guests, Delivery = req.Delivery,
                Address = req.Delivery ? Clean(req.Address, 300) : null, Notes = Clean(req.Notes, 1000), Status = CateringStatus.Requested, CreatedAt = now,
            };
            if (await PriceAsync(db, settings, o, c, req.Lines) is { } p) return Problem(p);
            db.CateringOrders.Add(c);
            await db.SaveChangesAsync();
            return Results.Created($"/api/shop/catering/{c.Code}", new { c.Code });
        }).RequireRateLimiting(Shop.RateLimit).WithTags("Catering");

        app.MapGet("/api/shop/catering/{code}", async (string code, AppDb db) =>
        {
            var c = await db.CateringOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Code == code);
            return c is null ? Results.NotFound() : Results.Ok(Public(c, (await db.Outlets.FindAsync(c.OutletId))!));
        }).RequireRateLimiting(Shop.RateLimit).WithTags("Catering");

        app.MapPost("/api/shop/catering/{code}/accept", async (string code, AppDb db, TimeProvider clock) =>
        {
            var c = await db.CateringOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Code == code);
            if (c is null) return Results.NotFound();
            if (c.Status != CateringStatus.Quoted) return Results.Conflict(new { message = c.Status == CateringStatus.Requested ? "The outlet hasn't sent the price yet." : "This quote can't be accepted now." });
            c.Status = CateringStatus.Accepted;
            c.AcceptedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.Ok(Public(c, (await db.Outlets.FindAsync(c.OutletId))!));
        }).RequireRateLimiting(Shop.RateLimit).WithTags("Catering");

        var g = app.MapGroup("/api/outlets/{outletId:int}/catering").WithTags("Catering").ForOutlet(Roles.Manager, Roles.Cook, Roles.Cashier);

        g.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Today(o, clock.GetUtcNow());
            var list = await db.CateringOrders.Include(x => x.Lines).Include(x => x.Payments)
                .Where(x => x.OutletId == outletId && (x.EventDate >= today.AddDays(-30) || (x.Status != CateringStatus.Closed && x.Status != CateringStatus.Cancelled)))
                .OrderBy(x => x.EventDate).ToListAsync();
            return Results.Ok(list.Select(c => Dto(c, o, today)));
        });

        g.MapGet("/prep", async (int outletId, int? days, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Today(o, clock.GetUtcNow());
            var until = today.AddDays(Math.Clamp(days ?? 7, 1, 31));
            var events = await db.CateringOrders.Include(x => x.Lines)
                .Where(x => x.OutletId == outletId && x.Status == CateringStatus.Confirmed && x.EventDate >= today && x.EventDate <= until).OrderBy(x => x.EventDate).ToListAsync();
            var qty = events.SelectMany(e => e.Lines).GroupBy(l => l.MenuItemId).ToDictionary(x => x.Key, x => x.Sum(l => l.Quantity));
            var ids = qty.Keys.ToList();
            var recipe = await db.Set<RecipeLine>().Include(r => r.Ingredient).Where(r => ids.Contains(r.MenuItemId)).ToListAsync();
            var ingredients = recipe.GroupBy(r => r.IngredientId)
                .Select(x => new PrepIngredient(x.Key, x.First().Ingredient!.Name, x.First().Ingredient!.Unit, Math.Round(x.Sum(r => r.Quantity * qty[r.MenuItemId]), 3)))
                .OrderBy(x => x.Name).ToList();
            return Results.Ok(new CateringPrep(events.Select(e => new PrepEvent(e.Id, e.CustomerName, e.EventDate, e.EventTime, e.Guests, e.Delivery, e.Status.ToString(), Lines(e))).ToList(),
                ingredients));
        });

        g.MapPost("/", async (int outletId, RequestCatering req, AppDb db, ClaimsPrincipal user, Settings settings, TimeProvider clock) =>
        {
            // Taken by phone: staff fill in the same details; no lead-time rule, since staff can judge it.
            if (!CanManage(user)) return Results.Forbid();
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var name = Clean(req.Name, 80);
            var phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone ?? "");
            if (name is null || phone is null) return Problem("Name and a valid mobile number are needed.");
            if (req.EventDate < Today(o, clock.GetUtcNow())) return Problem("The event date has passed.");
            if (req.Guests <= 0) return Problem("How many guests?");
            var c = new CateringOrder
            {
                Code = Shop.NewCode(), OutletId = o.Id, Currency = Countries.Get(o.CountryCode).Currency, CustomerName = name, Phone = phone, Email = Clean(req.Email, 120),
                Company = Clean(req.Company, 120), EventDate = req.EventDate, EventTime = req.EventTime, Guests = req.Guests, Delivery = req.Delivery,
                Address = req.Delivery ? Clean(req.Address, 300) : null, Notes = Clean(req.Notes, 1000), Status = CateringStatus.Requested, CreatedAt = clock.GetUtcNow(),
            };
            if (await PriceAsync(db, settings, o, c, req.Lines) is { } p) return Problem(p);
            db.CateringOrders.Add(c);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(c, o, Today(o, clock.GetUtcNow())));
        });

        g.MapPut("/{id:int}/quote", async (int outletId, int id, CateringQuote req, AppDb db, ClaimsPrincipal user, Settings settings, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var c = await LoadAsync(db, outletId, id);
            if (c is null) return Results.NotFound();
            if (c.Status is not (CateringStatus.Requested or CateringStatus.Quoted or CateringStatus.Accepted)) return Problem("Only orders not yet confirmed can be re-priced.");
            var o = (await db.Outlets.FindAsync(outletId))!;
            c.DiscountPercent = req.DiscountPercent;
            c.DeliveryFee = req.DeliveryFee;
            if (req.EventDate is DateOnly d) c.EventDate = d;
            if (req.EventTime is TimeOnly t) c.EventTime = t;
            if (req.Guests is int n and > 0) c.Guests = n;
            if (req.Notes is not null) c.Notes = Clean(req.Notes, 1000);
            if (await PriceAsync(db, settings, o, c, req.Lines) is { } p) return Problem(p);
            var now = clock.GetUtcNow();
            c.Status = CateringStatus.Quoted; // a changed price must be accepted again
            c.QuotedAt = now;
            c.AcceptedAt = null;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(c, o, Today(o, now)));
        });

        g.MapPost("/{id:int}/payments", async (int outletId, int id, CateringPay req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var c = await LoadAsync(db, outletId, id);
            if (c is null) return Results.NotFound();
            var o = (await db.Outlets.FindAsync(outletId))!;
            var country = Countries.Get(o.CountryCode);
            if (c.Status is CateringStatus.Requested or CateringStatus.Cancelled or CateringStatus.Closed) return Problem("Send the price first; payments are taken on quoted or confirmed orders.");
            if (req.Amount <= 0) return Problem("Enter the amount received.");
            if (req.Amount > c.Total - c.Paid) return Problem($"That is more than the {c.Total - c.Paid:N2} still owed.");
            if (!country.PaymentMethods.Contains(req.Method) && req.Method != "Bank") return Problem("Choose how it was paid.");
            var now = clock.GetUtcNow();
            c.Payments.Add(new CateringPayment { At = now, Amount = req.Amount, Method = req.Method, Reference = Clean(req.Reference, 80), UserId = user.UserId() });
            c.Paid += req.Amount;
            if (c.Status is CateringStatus.Quoted or CateringStatus.Accepted && c.Paid >= c.DepositDue) { c.Status = CateringStatus.Confirmed; c.ConfirmedAt = now; }
            if (c.Status == CateringStatus.Delivered && c.Paid >= c.Total) c.Status = CateringStatus.Closed;
            await db.SaveChangesAsync();
            await Accounting.PostAsync(db, clock);
            return Results.Ok(Dto(c, o, Today(o, now)));
        });

        g.MapPost("/{id:int}/delivered", async (int outletId, int id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var c = await LoadAsync(db, outletId, id);
            if (c is null) return Results.NotFound();
            if (c.Status != CateringStatus.Confirmed) return Problem("Only confirmed orders can be marked delivered.");
            var now = clock.GetUtcNow();
            c.DeliveredAt = now;
            c.Status = c.Paid >= c.Total ? CateringStatus.Closed : CateringStatus.Delivered;
            await db.SaveChangesAsync();
            await Accounting.PostAsync(db, clock);
            var o = (await db.Outlets.FindAsync(outletId))!;
            return Results.Ok(Dto(c, o, Today(o, now)));
        });

        g.MapPost("/{id:int}/cancel", async (int outletId, int id, CateringCancel req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var c = await LoadAsync(db, outletId, id);
            if (c is null) return Results.NotFound();
            if (c.Status is CateringStatus.Delivered or CateringStatus.Closed or CateringStatus.Cancelled) return Problem("This order can't be cancelled now.");
            var reason = Clean(req.Reason, 200);
            if (reason is null) return Problem("Say why it is cancelled.");
            c.Status = CateringStatus.Cancelled;
            c.CancelReason = reason;
            await db.SaveChangesAsync();
            var o = (await db.Outlets.FindAsync(outletId))!;
            return Results.Ok(Dto(c, o, Today(o, clock.GetUtcNow())));
        });

        app.MapGet("/api/catering", async (AppDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id);
            var from = now.AddDays(-45);
            var list = await db.CateringOrders.Include(x => x.Lines).Include(x => x.Payments)
                .Where(x => x.CreatedAt >= from || (x.Status != CateringStatus.Closed && x.Status != CateringStatus.Cancelled)).OrderBy(x => x.EventDate).ToListAsync();
            var dtos = list.Select(c => Dto(c, outlets[c.OutletId], Today(outlets[c.OutletId], now))).ToList();
            decimal Inr(CateringOrder c) => Billing.ToInr(Countries.Get(outlets[c.OutletId].CountryCode), c.Total);
            bool ThisMonth(CateringOrder c)
            {
                if (c.DeliveredAt is not DateTimeOffset d) return false;
                var tz = TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(outlets[c.OutletId].CountryCode).TimeZone);
                var a = TimeZoneInfo.ConvertTime(d, tz); var b = TimeZoneInfo.ConvertTime(now, tz);
                return a.Year == b.Year && a.Month == b.Month;
            }
            return Results.Ok(new CateringOverview(dtos, list.Count(c => c.Status == CateringStatus.Requested), list.Count(c => c.Status == CateringStatus.Confirmed),
                list.Where(c => c.Status == CateringStatus.Confirmed).Sum(Inr), list.Where(ThisMonth).Sum(Inr)));
        }).RequireAuthorization(Access.HeadOfficePolicy).WithTags("Catering");
    }
}
