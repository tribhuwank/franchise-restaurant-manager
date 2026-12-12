using System.Security.Cryptography;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Payments;
using Franchise.Api.Realtime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record ShopOutletSummary(int Id, string Name, string City, string CountryCode, string? Address, bool Open);
public record ShopMenuItem(int Id, string Name, string Category, decimal Price);
public record ShopZone(int Id, string Name, decimal Fee, decimal MinOrder, int Minutes);
public record ShopOutlet(int Id, string Name, string City, string CountryCode, string? Address, bool Open, string Currency,
    string TaxMode, decimal TaxRate, string TaxName, IReadOnlyList<ShopMenuItem> Menu, IReadOnlyList<ShopZone> Zones, IReadOnlyList<string> PaymentMethods);
public record ShopQuoteRequest(List<OrderLineRequest> Lines, int? ZoneId);
public record ShopQuote(decimal Items, decimal DeliveryFee, decimal Subtotal, decimal Tax, decimal Total, string Currency, string? Problem);
/// <param name="Type">"Delivery" or "Pickup".</param>
public record ShopOrderRequest(string Type, List<OrderLineRequest> Lines, string Name, string Phone, string PaymentMethod,
    int? ZoneId = null, string? Address = null, string? Note = null, Guid? ClientOrderId = null);
public record TrackPayment(string Method, string Status, string? CheckoutUrl, string? QrImageUrl, string? Error);
public record TrackDelivery(string Status, string Zone, string Address, int PromisedMinutes, string? RiderName);
public record Track(string Code, int OutletId, string OutletName, string OutletCity, int Number, string Type, string Status,
    string Currency, IReadOnlyList<OrderLineDto> Lines, decimal DeliveryFee, decimal Subtotal, decimal Tax, decimal Total,
    string PaymentMethod, TrackPayment? Payment, DateTimeOffset CreatedAt, TrackDelivery? Delivery, string Name);
public record SetOnline(bool Open);

/// <summary>The customer website: menu, prices, placing an order and following it. No sign-in.</summary>
public static class Shop
{
    public const string RateLimit = "shop";
    /// <summary>Unpaid or unfinished website orders one phone number can have at once, to keep out prank orders.</summary>
    public const int OpenOrdersPerPhone = 3;
    const string CodeAlphabet = "23456789abcdefghjkmnpqrstuvwxyz";

    /// <summary>Wallets and UPI need no card machine, and cash is paid to the rider or at the counter. Card isn't offered online.</summary>
    public static IReadOnlyList<string> OnlineMethods(CountryRules c) => c.PaymentMethods.Where(m => m != "Card").ToList();

    public static string NewCode() => string.Create(10, 0, (span, _) => { for (var i = 0; i < span.Length; i++) span[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]; });

    static async Task<List<ShopMenuItem>> MenuAsync(AppDb db, Outlet o)
    {
        var off = await db.MenuExclusions.Where(x => x.OutletId == o.Id).Select(x => x.MenuItemId).ToListAsync();
        var items = await db.MenuItems.Where(m => m.Active && !off.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.Category, Price = m.Prices.Where(p => p.CountryCode == o.CountryCode).Select(p => (decimal?)p.Price).FirstOrDefault() })
            .OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync();
        return items.Where(m => m.Price is not null).Select(m => new ShopMenuItem(m.Id, m.Name, m.Category, m.Price!.Value)).ToList();
    }

    static string Mask(string? name) => string.IsNullOrWhiteSpace(name) ? "" : name.Trim().Split(' ')[0];

    public static async Task<Track?> TrackAsync(AppDb db, string code)
    {
        var o = await db.Orders.Include(x => x.Lines).Include(x => x.Payments).SingleOrDefaultAsync(x => x.TrackingCode == code);
        if (o is null) return null;
        var outlet = (await db.Outlets.FindAsync(o.OutletId))!;
        var job = await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == o.Id);
        var p = o.Payments.OrderByDescending(x => x.Id).FirstOrDefault();
        return new Track(code, outlet.Id, outlet.Name, outlet.City, o.Number, o.Type == OrderType.Delivery ? "Delivery" : "Pickup", o.Status.ToString(),
            o.Currency, o.Lines.Select(l => new OrderLineDto(l.MenuItemId, l.Name, l.Quantity, l.UnitPrice)).ToList(), o.DeliveryFee, o.Subtotal, o.Tax, o.Total,
            o.PaymentMethod, p is null ? null : new TrackPayment(p.Method, p.Status.ToString(), p.CheckoutUrl, p.QrImageUrl, p.LastError), o.CreatedAt,
            job is null ? null : new TrackDelivery(job.Status.ToString(), job.ZoneName, job.Address, job.PromisedMinutes, Mask(job.RiderName)),
            Mask(o.ContactName));
    }

    static IResult Problem(string key, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [key] = [message] });

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/shop").WithTags("Shop").AllowAnonymous();

        g.MapGet("/outlets", async (AppDb db) =>
            (await db.Outlets.OrderBy(o => o.CountryCode).ThenBy(o => o.City).ThenBy(o => o.Name).ToListAsync())
            .Select(o => new ShopOutletSummary(o.Id, o.Name, o.City, o.CountryCode, o.Address, o.OnlineOrdering)));

        g.MapGet("/outlets/{outletId:int}", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var zones = await db.DeliveryZones.Where(z => z.OutletId == outletId && z.Active).OrderBy(z => z.SortOrder).ThenBy(z => z.Fee)
                .Select(z => new ShopZone(z.Id, z.Name, z.Fee, z.MinOrder, z.Minutes)).ToListAsync();
            return Results.Ok(new ShopOutlet(o.Id, o.Name, o.City, o.CountryCode, o.Address, o.OnlineOrdering, c.Currency, c.TaxMode.ToString(), c.TaxRate, c.TaxName,
                await MenuAsync(db, o), zones, OnlineMethods(c)));
        });

        // The bill before ordering, worked out the same way the till does.
        g.MapPost("/outlets/{outletId:int}/quote", async (int outletId, ShopQuoteRequest req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var menu = (await MenuAsync(db, o)).ToDictionary(m => m.Id);
            var lines = req.Lines ?? [];
            if (lines.Any(l => l.Quantity < 1 || !menu.ContainsKey(l.MenuItemId))) return Problem("lines", "Something in your basket isn't available now.");
            var items = lines.Sum(l => menu[l.MenuItemId].Price * l.Quantity);
            DeliveryZone? zone = req.ZoneId is int zid ? await db.DeliveryZones.SingleOrDefaultAsync(z => z.Id == zid && z.OutletId == outletId && z.Active) : null;
            if (req.ZoneId is not null && zone is null) return Problem("zone", "We don't deliver to that area from here.");
            var fee = zone?.Fee ?? 0;
            var t = Billing.Calculate(c, items + fee);
            var problem = zone is not null && items < zone.MinOrder ? $"Delivery to {zone.Name} needs an order of at least {zone.MinOrder:0.##} {c.Currency}." : null;
            return Results.Ok(new ShopQuote(items, fee, t.Subtotal, t.Tax, t.Total, c.Currency, problem));
        });

        g.MapPost("/outlets/{outletId:int}/orders", async (int outletId, ShopOrderRequest req, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock,
            PaymentService payments, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (!o.OnlineOrdering) return Problem("outlet", $"{o.Name} isn't taking online orders right now. Please try again later or call the restaurant.");
            var c = Countries.Get(o.CountryCode);
            var delivery = req.Type == "Delivery";
            if (!delivery && req.Type != "Pickup") return Problem("type", "Choose delivery or pickup.");
            var name = req.Name?.Trim() ?? "";
            if (name.Length is < 2 or > 80) return Problem("name", "Enter your name.");
            var phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone);
            if (phone is null) return Problem("phone", $"Enter a {c.Name} mobile number.");
            if (!OnlineMethods(c).Contains(req.PaymentMethod)) return Problem("payment", $"{req.PaymentMethod} can't be used for online orders here.");
            if (req.Lines is not { Count: > 0 and <= 50 } || req.Lines.Any(l => l.Quantity is < 1 or > 50)) return Problem("lines", "Check the items in your basket.");
            if (!delivery && (req.ZoneId is not null || !string.IsNullOrWhiteSpace(req.Address))) return Problem("type", "A pickup order has no delivery address.");

            // A retry of an order already placed returns it, before the open-orders limit counts it.
            if (req.ClientOrderId is Guid cid && await db.Orders.SingleOrDefaultAsync(x => x.OutletId == outletId && x.ClientOrderId == cid && x.TrackingCode != null) is { } seen)
                return Results.Ok(await TrackAsync(db, seen.TrackingCode!));
            var since = clock.GetUtcNow().AddHours(-12);
            var open = await db.Orders.CountAsync(x => x.ContactPhone == phone && x.TrackingCode != null && x.CreatedAt >= since
                && (x.Status == OrderStatus.AwaitingPayment || x.Status == OrderStatus.New || x.Status == OrderStatus.Preparing || x.Status == OrderStatus.Ready));
            if (open >= OpenOrdersPerPhone) return Problem("phone", "This number already has several orders on the way. Please wait for them, or call the restaurant.");

            var code = NewCode();
            var result = await Orders.PlaceAsync(outletId, new CreateOrder(delivery ? OrderType.Delivery : OrderType.Takeaway, req.PaymentMethod, req.Lines,
                ClientOrderId: req.ClientOrderId, CustomerPhone: phone, CustomerName: name,
                DeliveryZoneId: delivery ? req.ZoneId : null, DeliveryAddress: delivery ? req.Address : null, DeliveryNote: delivery ? req.Note : null),
                db, hub, clock, payments, http, new Orders.OnlineOrder(name, phone, code));
            return result switch
            {
                Created<OrderDto> => Results.Created($"/api/shop/track/{code}", await TrackAsync(db, code)),
                _ => result,
            };
        }).RequireRateLimiting(RateLimit);

        g.MapGet("/track/{code}", async (string code, AppDb db) =>
            code.Length is > 0 and <= 16 && await TrackAsync(db, code) is { } t ? Results.Ok(t) : Results.NotFound());

        // The tracking page asks this while a wallet or UPI payment is open, in case the customer paid without coming back.
        g.MapPost("/track/{code}/check", async (string code, AppDb db, PaymentService svc) =>
        {
            if (code.Length is 0 or > 16) return Results.NotFound();
            var o = await db.Orders.Include(x => x.Payments).SingleOrDefaultAsync(x => x.TrackingCode == code);
            if (o is null) return Results.NotFound();
            if (o.Payments.OrderByDescending(x => x.Id).FirstOrDefault() is { Status: PaymentStatus.Pending } p) await svc.CheckAsync(p);
            return Results.Ok(await TrackAsync(db, code));
        }).RequireRateLimiting(RateLimit);

        // A manager pauses website orders when the kitchen is overloaded.
        var staff = app.MapGroup("/api/outlets/{outletId:int}/online-ordering").WithTags("Shop");
        staff.MapGet("/", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(new SetOnline(o.OnlineOrdering)) : Results.NotFound())
            .ForOutlet(Roles.Manager, Roles.Cashier);
        staff.MapPut("/", async (int outletId, SetOnline req, AppDb db, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            o.OnlineOrdering = req.Open;
            await db.SaveChangesAsync();
            http.AuditNote(req.Open ? "online orders open" : "online orders paused");
            return Results.Ok(new SetOnline(o.OnlineOrdering));
        }).ForOutlet(Roles.Manager);
    }
}
