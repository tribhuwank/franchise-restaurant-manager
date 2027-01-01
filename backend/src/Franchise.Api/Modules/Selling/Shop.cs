using System.Security.Cryptography;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record ShopOutletSummary(int Id, string Name, string City, string CountryCode, string? Address, bool Open, string? OrderHours = null);
public record ShopMenuItem(int Id, string Name, string Category, decimal Price, ShopAr? Ar = null,
    /// <summary>PhotoIsSample is true for a stock photo: whoever shows it must say it is for illustration, so nobody takes it for the dish they will get.</summary>
    string? PhotoUrl = null, bool PhotoIsSample = false,
    /// <summary>Allergens and diet as head office marked them. None listed is not a promise that there are none: say so wherever these are shown.</summary>
    IReadOnlyList<string>? Allergens = null, string? Diet = null);
public record ShopZone(int Id, string Name, decimal Fee, decimal MinOrder, int Minutes,
    IReadOnlyList<double[]>? Shape = null, double? MaxKm = null, decimal FeePerKm = 0);
public record ShopOutlet(int Id, string Name, string City, string CountryCode, string? Address, bool Open, string Currency,
    string TaxMode, decimal TaxRate, string TaxName, IReadOnlyList<ShopMenuItem> Menu, IReadOnlyList<ShopZone> Zones, IReadOnlyList<string> PaymentMethods,
    /// <summary>Tip amounts offered at checkout for delivery; the rider gets all of it.</summary>
    IReadOnlyList<decimal>? TipChoices = null, double? Latitude = null, double? Longitude = null,
    /// <summary>Delivery orders are refused without a latitude and longitude.</summary>
    bool NeedsPin = false, Seller? Seller = null,
    /// <summary>When the website takes orders, local time. Empty means any time the manager has it switched on.</summary>
    string? OrderHours = null);
/// <summary>Who a customer is buying from, as the law wants it shown.</summary>
public record Seller(string Name, string? Address, string TaxLabel, string? TaxNumber, string? FoodLicence, string? Phone);
public record AboutOutlet(int Id, string Name, string City, Seller Seller);
/// <summary>The company behind the website in one country. Empty until head office fills in the Settings page.</summary>
public record AboutCompany(string CountryCode, string? Name, string? Address, string? Registration, string TaxLabel, string? TaxNumber, string? EcommerceListing,
    string? SupportPhone, string? SupportEmail, string? GrievanceName, string? GrievancePhone, string? GrievanceEmail, IReadOnlyList<AboutOutlet> Outlets);
/// <summary>What the privacy page says is removed, and when.</summary>
public record KeepRules(int SpotsDays, int MessagesDays, int ContactYears);
public record ShopAbout(IReadOnlyList<AboutCompany> Companies, KeepRules Keep, int RefundDays, IReadOnlyList<string> Off);
public record ShopQuoteRequest(List<OrderLineRequest> Lines, int? ZoneId, double? Latitude = null, double? Longitude = null);
public record ShopQuote(decimal Items, decimal DeliveryFee, decimal Subtotal, decimal Tax, decimal Total, string Currency, string? Problem,
    /// <summary>The area the customer's spot is in (picked for them when they shared a spot), and its road distance.</summary>
    int? ZoneId = null, double? Km = null);
/// <param name="Type">"Delivery" or "Pickup".</param>
public record ShopOrderRequest(string Type, List<OrderLineRequest> Lines, string Name, string Phone, string PaymentMethod,
    int? ZoneId = null, string? Address = null, string? Note = null, Guid? ClientOrderId = null, double? Latitude = null, double? Longitude = null, decimal Tip = 0);
/// <summary>Points for the customer's map. Rider is only there while they carry this order and the position is fresh.</summary>
public record TrackMap(double? OutletLat, double? OutletLng, double? DropLat, double? DropLng, double? RiderLat, double? RiderLng, DateTimeOffset? RiderAt);
public record TrackPayment(string Method, string Status, string? CheckoutUrl, string? QrImageUrl, string? Error, string? Reference = null, DateTimeOffset? PaidAt = null);
public record TrackDelivery(string Status, string Zone, string Address, int PromisedMinutes, string? RiderName, string? RiderPhone, string? FailReason);
/// <summary>One step of the order's progress. At is empty for steps still to come.</summary>
public record TrackStep(string Label, DateTimeOffset? At);
/// <param name="EtaAt">Best guess of when the food arrives (delivery) or is ready (pickup); empty once finished.</param>
/// <param name="CanCancel">The customer can still cancel it themselves: unpaid, or cash and the kitchen hasn't started.</param>
public record Track(string Code, int OutletId, string OutletName, string OutletCity, string? OutletPhone, int Number, string Type, string Status,
    string Currency, IReadOnlyList<OrderLineDto> Lines, decimal DeliveryFee, decimal Subtotal, decimal Tax, decimal Total,
    string PaymentMethod, TrackPayment? Payment, DateTimeOffset CreatedAt, TrackDelivery? Delivery, string Name,
    IReadOnlyList<TrackStep> Steps, int Step, DateTimeOffset? EtaAt, bool Late, bool CanCancel, TrackMap? Map = null,
    /// <summary>The customer's stars, once given; CanRate when the order is finished and not rated yet.</summary>
    RatingDto? Rating = null, bool CanRate = false, decimal Tip = 0,
    /// <summary>Money coming back to the customer, and how far it has got.</summary>
    IReadOnlyList<TrackRefund>? Refunds = null, Seller? Seller = null);
/// <param name="Hours">When the website takes orders, like "11:00-21:30". In a change, leave it out to keep it and send "" for any time of day.</param>
public record SetOnline(bool Open, string? Hours = null);

/// <summary>The customer website: menu, prices, placing an order and following it. No sign-in.</summary>
public static class Shop
{
    public const string RateLimit = "shop";
    /// <summary>Unpaid or unfinished website orders one phone number can have at once, to keep out prank orders.</summary>
    public const int OpenOrdersPerPhone = 3;
    /// <summary>Starting tip choices and cap (placeholders until the franchise decides).</summary>
    public static IReadOnlyList<decimal> TipChoices(Settings s, string countryCode) => s.List(SettingKeys.TipChoices, countryCode);
    public static decimal MaxTip(Settings s, string countryCode) => s.Num(SettingKeys.TipMax, countryCode);
    const string CodeAlphabet = "23456789abcdefghjkmnpqrstuvwxyz";

    /// <summary>Wallets and UPI need no card machine, and cash is paid to the rider or at the counter. Card isn't offered online.</summary>
    public static IReadOnlyList<string> OnlineMethods(CountryRules c) => c.PaymentMethods.Where(m => m != "Card").ToList();

    public static string NewCode() => string.Create(10, 0, (span, _) => { for (var i = 0; i < span.Length; i++) span[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]; });

    public static async Task<List<ShopMenuItem>> MenuAsync(AppDb db, Outlet o)
    {
        var off = await db.MenuExclusions.Where(x => x.OutletId == o.Id).Select(x => x.MenuItemId).ToListAsync();
        var items = await db.MenuItems.Where(m => m.Active && !off.Contains(m.Id))
            .Select(m => new { Item = m, Price = m.Prices.Where(p => p.CountryCode == o.CountryCode).Select(p => (decimal?)p.Price).FirstOrDefault() })
            .OrderBy(m => m.Item.Category).ThenBy(m => m.Item.Name).ToListAsync();
        return items.Where(m => m.Price is not null).Select(m =>
        {
            var photo = DishPhotos.For(m.Item.Name, m.Item.Photo);
            return new ShopMenuItem(m.Item.Id, m.Item.Name, m.Item.Category, m.Price!.Value, ArMenu.ForShop(m.Item), photo.PhotoUrl, photo.PhotoIsSample, Allergens.Parse(m.Item.Allergens), m.Item.Diet);
        }).ToList();
    }

    static Seller SellerOf(Outlet o) => new(o.LegalName ?? o.Name, o.Address, Countries.Get(o.CountryCode).TaxRegistrationLabel, o.TaxRegistration, o.FoodLicence, o.Phone);

    static string Mask(string? name) => string.IsNullOrWhiteSpace(name) ? "" : name.Trim().Split(' ')[0];

    /// <summary>Minutes a rider usually takes on the road, as a share of the area's promised time.</summary>
    /// With both ends on the map: road distance about 1.4 times the straight line, at 20 km/h in city traffic, plus 3 minutes to park and hand over.
    static int RideMinutes(DeliveryJob job, Outlet outlet) =>
        job.Latitude is double la && job.Longitude is double lo && outlet.Latitude is double ola && outlet.Longitude is double olo
            ? Math.Max(5, (int)Math.Ceiling(Geo.Km(la, lo, ola, olo) * 1.4 / 20 * 60) + 3)
            : Math.Max(10, job.PromisedMinutes / 3);
    /// <summary>Minutes the kitchen usually needs for an order it hasn't finished.</summary>
    const int KitchenMinutes = 15;
    /// <summary>A rider position older than this isn't shown: the app may have closed.</summary>
    public const int RiderFreshMinutes = 10;

    public static async Task<Track?> TrackAsync(AppDb db, string code, DateTimeOffset now)
    {
        var o = await db.Orders.Include(x => x.Lines).Include(x => x.Payments).SingleOrDefaultAsync(x => x.TrackingCode == code);
        if (o is null) return null;
        var outlet = (await db.Outlets.FindAsync(o.OutletId))!;
        var job = await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == o.Id);
        var riderPhone = job?.RiderId is int rid && job.Status is DeliveryStatus.Assigned or DeliveryStatus.OnTheWay
            ? await db.Users.Where(u => u.Id == rid).Select(u => u.Phone).SingleOrDefaultAsync() : null;
        var p = o.Payments.OrderByDescending(x => x.Id).FirstOrDefault();
        TrackMap? map = null;
        if (job is not null)
        {
            var pos = job.Status == DeliveryStatus.OnTheWay && job.RiderId is int carrier
                ? await db.RiderPositions.SingleOrDefaultAsync(x => x.UserId == carrier && x.At >= now.AddMinutes(-RiderFreshMinutes)) : null;
            map = new TrackMap(outlet.Latitude, outlet.Longitude, job.Latitude, job.Longitude, pos?.Latitude, pos?.Longitude, pos?.At);
        }
        var rating = await db.OrderRatings.FindAsync(o.Id);
        var paidAt = o.Payments.Where(x => x.Status == PaymentStatus.Paid).Select(x => x.PaidAt).FirstOrDefault();
        var received = o.Status == OrderStatus.AwaitingPayment ? (DateTimeOffset?)null : o.Online && o.PaymentMethod != "Cash" ? paidAt ?? o.ReceivedAt : o.ReceivedAt;

        // The steps the customer sees, with the time each one happened.
        List<TrackStep> steps = job is not null
            ? [new("Order received", received), new("Cooking", o.StartedAt ?? o.ReadyAt), new("Packed, waiting for the rider", o.ReadyAt ?? job.PickedUpAt),
               new("On the way", job.PickedUpAt), new("Delivered", job.Status == DeliveryStatus.Delivered ? job.FinishedAt : null)]
            : [new("Order received", received), new("Cooking", o.StartedAt ?? o.ReadyAt), new("Ready to collect", o.ReadyAt),
               new("Collected", o.Status == OrderStatus.Served ? o.UpdatedAt : null)];
        var done = steps.FindLastIndex(s => s.At is not null);
        // An order the kitchen hasn't started is still "cooking" from the customer's side once it's in.
        var step = done < 0 ? 0 : done == steps.Count - 1 ? done : Math.Max(done, 1);

        var finished = steps[^1].At is not null || o.Status == OrderStatus.Cancelled || job?.Status == DeliveryStatus.Failed || o.Status == OrderStatus.AwaitingPayment;
        DateTimeOffset? eta = null;
        var late = false;
        if (!finished)
        {
            var kitchenLeft = o.ReadyAt is not null || job?.PickedUpAt is not null ? 0 : KitchenMinutes;
            if (job is not null)
            {
                var promised = o.CreatedAt.AddMinutes(job.PromisedMinutes);
                var guess = job.PickedUpAt is { } up ? up.AddMinutes(RideMinutes(job, outlet)) : now.AddMinutes(kitchenLeft + RideMinutes(job, outlet));
                eta = guess > promised ? guess : promised;
                late = eta > promised.AddMinutes(5);
            }
            else
            {
                var promised = o.CreatedAt.AddMinutes(KitchenMinutes);
                eta = o.ReadyAt ?? (now.AddMinutes(kitchenLeft) > promised ? now.AddMinutes(kitchenLeft) : promised);
            }
        }
        var canCancel = o.Status == OrderStatus.AwaitingPayment
            || (o.Online && o.Status == OrderStatus.New && o.PaymentMethod == "Cash" && job?.Status is null or DeliveryStatus.Waiting or DeliveryStatus.Assigned);

        var refunds = RefundStatusOf.ForCustomer(o, job, await db.Refunds.Where(r => r.OrderId == o.Id).ToListAsync());

        return new Track(code, outlet.Id, outlet.Name, outlet.City, outlet.Phone, o.Number, o.Type == OrderType.Delivery ? "Delivery" : "Pickup", o.Status.ToString(),
            o.Currency, o.Lines.Select(l => new OrderLineDto(l.MenuItemId, l.Name, l.Quantity, l.UnitPrice)).ToList(), o.DeliveryFee, o.Subtotal, o.Tax, o.Total,
            o.PaymentMethod, p is null ? null : new TrackPayment(p.Method, p.Status.ToString(), p.CheckoutUrl, p.QrImageUrl, p.LastError, p.Status == PaymentStatus.Paid ? p.TransactionId : null, p.PaidAt), o.CreatedAt,
            job is null ? null : new TrackDelivery(job.Status.ToString(), job.ZoneName, job.Address, job.PromisedMinutes, Mask(job.RiderName), riderPhone, job.FailReason),
            Mask(o.ContactName ?? job?.CustomerName), steps, step, eta, late, canCancel, map,
            rating is null ? null : new RatingDto(rating.Food, rating.Rider, rating.Comment), rating is null && steps[^1].At is not null && Parts.Has(Part.Regulars), o.Tip, refunds, SellerOf(outlet));
    }

    static IResult Problem(string key, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [key] = [message] });

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/shop").WithTags("Shop").AllowAnonymous();

        g.MapGet("/outlets", async (AppDb db, TimeProvider clock) =>
            (await db.Outlets.OrderBy(o => o.CountryCode).ThenBy(o => o.City).ThenBy(o => o.Name).ToListAsync())
            .Select(o => new ShopOutletSummary(o.Id, o.Name, o.City, o.CountryCode, o.Address, OrderHours.OpenNow(o, clock.GetUtcNow()) && Parts.Has(Part.Online), o.OrderHours)));

        g.MapGet("/outlets/{outletId:int}", async (int outletId, AppDb db, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var zones = (await db.DeliveryZones.Where(z => z.OutletId == outletId && z.Active).OrderBy(z => z.SortOrder).ThenBy(z => z.Fee).ToListAsync())
                .Select(z => new ShopZone(z.Id, z.Name, z.Fee, z.MinOrder, z.Minutes, Areas.Points(z), z.MaxKm, z.FeePerKm)).ToList();
            return Results.Ok(new ShopOutlet(o.Id, o.Name, o.City, o.CountryCode, o.Address, OrderHours.OpenNow(o, clock.GetUtcNow()) && Parts.Has(Part.Online), c.Currency, c.TaxMode.ToString(), c.TaxRate, c.TaxName,
                await MenuAsync(db, o), zones, OnlineMethods(c), TipChoices(settings, o.CountryCode), o.Latitude, o.Longitude, settings.Int(SettingKeys.NeedsPin) > 0, SellerOf(o), o.OrderHours));
        });

        // Who runs the website, whom to complain to and how long personal data is kept: the /about, /terms and /privacy pages.
        g.MapGet("/about", async (AppDb db, Settings s) =>
        {
            var outlets = await db.Outlets.OrderBy(o => o.City).ThenBy(o => o.Name).ToListAsync();
            string? T(string key, string country) => s.Text(key, country) is { Length: > 0 } v ? v : null;
            return Results.Ok(new ShopAbout(Countries.All.Values.Where(c => outlets.Any(o => o.CountryCode == c.Code)).OrderByDescending(c => c.Code).Select(c => new AboutCompany(c.Code,
                T(SettingKeys.CompanyName, c.Code), T(SettingKeys.CompanyAddress, c.Code), T(SettingKeys.CompanyRegistration, c.Code), c.TaxRegistrationLabel, T(SettingKeys.CompanyTaxId, c.Code),
                c.Code == "NP" ? T(SettingKeys.EcommerceListing, c.Code) : null, T(SettingKeys.SupportPhone, c.Code), T(SettingKeys.SupportEmail, c.Code),
                T(SettingKeys.GrievanceName, c.Code), T(SettingKeys.GrievancePhone, c.Code), T(SettingKeys.GrievanceEmail, c.Code),
                outlets.Where(o => o.CountryCode == c.Code).Select(o => new AboutOutlet(o.Id, o.Name, o.City, SellerOf(o))).ToList())).ToList(),
                new KeepRules(s.Int(SettingKeys.KeepSpotsDays), s.Int(SettingKeys.KeepMessagesDays), s.Int(SettingKeys.KeepContactYears)), RefundReminders.Days, Parts.Off));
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
            var geo = Geo.Valid(req.Latitude, req.Longitude);
            DeliveryZone? zone = req.ZoneId is int zid ? await db.DeliveryZones.SingleOrDefaultAsync(z => z.Id == zid && z.OutletId == outletId && z.Active) : null;
            if (req.ZoneId is not null && zone is null) return Problem("zone", "We don't deliver to that area from here.");
            string? problem = null;
            if (geo && (zone is null || (Areas.Mapped(zone) && !Areas.Covers(zone, o, req.Latitude!.Value, req.Longitude!.Value))))
            {
                // The customer shared a spot: the area is the one it's in.
                zone = Areas.Find(await db.DeliveryZones.Where(z => z.OutletId == outletId).ToListAsync(), o, req.Latitude!.Value, req.Longitude!.Value);
                if (zone is null) problem = "We don't deliver to that spot yet. Choose pickup, or call the restaurant.";
            }
            var fee = zone is null ? 0 : Areas.Fee(zone, o, req.Latitude, req.Longitude);
            var t = Billing.Calculate(c, items + fee);
            problem ??= zone is not null && items < zone.MinOrder ? $"Delivery to {zone.Name} needs an order of at least {zone.MinOrder:0.##} {c.Currency}." : null;
            return Results.Ok(new ShopQuote(items, fee, t.Subtotal, t.Tax, t.Total, c.Currency, problem, zone?.Id, Areas.RoadKm(o, req.Latitude, req.Longitude)));
        });

        g.In(Part.Online).MapPost("/outlets/{outletId:int}/orders", async (int outletId, ShopOrderRequest req, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock,
            PaymentService payments, HttpContext http, Settings settings) =>
        {
            var account = await Customers.CurrentAsync(http, db, clock.GetUtcNow());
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
            // The Nepali Grains wallet is for members signed in to their own account, with the same number on the order.
            if (req.PaymentMethod == Wallets.Method)
            {
                if (account is null || account.CountryCode != o.CountryCode) return Problem("payment", $"Sign in to your account to pay from your {Brand.Name} wallet.");
                if (account.Phone != phone) return Problem("payment", "Use your account's own mobile number to pay from your wallet.");
            }
            else if (!OnlineMethods(c).Contains(req.PaymentMethod)) return Problem("payment", $"{req.PaymentMethod} can't be used for online orders here.");
            if (req.Lines is not { Count: > 0 and <= 50 } || req.Lines.Any(l => l.Quantity is < 1 or > 50)) return Problem("lines", "Check the items in your basket.");
            if (!delivery && (req.ZoneId is not null || !string.IsNullOrWhiteSpace(req.Address))) return Problem("type", "A pickup order has no delivery address.");
            if (delivery && settings.Int(SettingKeys.NeedsPin) > 0 && !Geo.Valid(req.Latitude, req.Longitude))
                return Problem("location", "Mark where we should deliver on the map, or share your location.");
            if (req.Tip < 0 || req.Tip > MaxTip(settings, o.CountryCode) || req.Tip != Math.Round(req.Tip, 0)) return Problem("tip", $"A tip can be up to {c.Currency} {MaxTip(settings, o.CountryCode):0}, in whole rupees.");
            if (!delivery && req.Tip > 0) return Problem("tip", "Tips are for the rider, so only for delivery.");

            // A retry of an order already placed returns it, before the open-orders limit counts it.
            if (req.ClientOrderId is Guid cid && await db.Orders.SingleOrDefaultAsync(x => x.OutletId == outletId && x.ClientOrderId == cid && x.Online) is { } seen)
                return Results.Ok(await TrackAsync(db, seen.TrackingCode!, clock.GetUtcNow()));
            if (!OrderHours.OpenNow(o, clock.GetUtcNow())) return Problem("outlet", $"{o.Name} is closed now. It takes online orders from {o.OrderHours!.Replace("-", " to ")}.");
            var since = clock.GetUtcNow().AddHours(-12);
            var open = await db.Orders.CountAsync(x => x.Online && x.ContactPhone == phone && x.CreatedAt >= since
                && (x.Status == OrderStatus.AwaitingPayment || x.Status == OrderStatus.New || x.Status == OrderStatus.Preparing || x.Status == OrderStatus.Ready));
            if (open >= OpenOrdersPerPhone) return Problem("phone", "This number already has several orders on the way. Please wait for them, or call the restaurant.");

            var code = NewCode();
            var result = await Orders.PlaceAsync(outletId, new CreateOrder(delivery ? OrderType.Delivery : OrderType.Takeaway, req.PaymentMethod, req.Lines,
                ClientOrderId: req.ClientOrderId, CustomerPhone: phone, CustomerName: name,
                DeliveryZoneId: delivery ? req.ZoneId : null, DeliveryAddress: delivery ? req.Address : null, DeliveryNote: delivery ? req.Note : null,
                DeliveryLatitude: delivery ? req.Latitude : null, DeliveryLongitude: delivery ? req.Longitude : null),
                db, hub, clock, payments, http, new Orders.OnlineOrder(name, phone, code, account?.CountryCode == o.CountryCode ? account.Id : null, req.Tip));
            return result switch
            {
                Created<OrderDto> => Results.Created($"/api/shop/track/{code}", await TrackAsync(db, code, clock.GetUtcNow())),
                _ => result,
            };
        }).RequireRateLimiting(RateLimit);

        g.MapGet("/track/{code}", async (string code, AppDb db, TimeProvider clock) =>
            code.Length is > 0 and <= 16 && await TrackAsync(db, code, clock.GetUtcNow()) is { } t ? Results.Ok(t) : Results.NotFound());

        // The tracking page asks this while a wallet or UPI payment is open, in case the customer paid without coming back.
        g.MapPost("/track/{code}/check", async (string code, AppDb db, PaymentService svc, TimeProvider clock) =>
        {
            if (code.Length is 0 or > 16) return Results.NotFound();
            var o = await db.Orders.Include(x => x.Payments).SingleOrDefaultAsync(x => x.TrackingCode == code);
            if (o is null) return Results.NotFound();
            if (o.Payments.OrderByDescending(x => x.Id).FirstOrDefault() is { Status: PaymentStatus.Pending } p) await svc.CheckAsync(p);
            return Results.Ok(await TrackAsync(db, code, clock.GetUtcNow()));
        }).RequireRateLimiting(RateLimit);

        // The customer changes their mind: allowed before any money is taken, or for cash before the kitchen starts.
        g.MapPost("/track/{code}/cancel", async (string code, AppDb db, PaymentService svc, TimeProvider clock) =>
        {
            if (code.Length is 0 or > 16) return Results.NotFound();
            var t = await TrackAsync(db, code, clock.GetUtcNow());
            if (t is null) return Results.NotFound();
            if (!t.CanCancel) return Results.Conflict("The kitchen has started on this order. Please call the restaurant to change it.");
            var o = await db.Orders.Include(x => x.Lines).Include(x => x.Payments).SingleAsync(x => x.TrackingCode == code);
            if (o.Status == OrderStatus.AwaitingPayment)
            {
                foreach (var p in o.Payments.Where(p => p.Status == PaymentStatus.Pending).ToList()) await svc.CheckAsync(p);
                if (o.Payments.Any(p => p.Status == PaymentStatus.Paid))
                    return Results.Conflict("Your payment just went through, so the order went to the kitchen. Please call the restaurant to cancel it.");
            }
            // Cash on delivery was never collected, so nothing is owed back.
            foreach (var p in o.Payments.Where(p => p.Method == "Cash" && p.Status == PaymentStatus.Paid)) p.Status = PaymentStatus.Cancelled;
            if (await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == o.Id) is { } job)
            {
                job.Status = DeliveryStatus.Failed;
                job.FailReason = "Cancelled by the customer";
                job.CashToCollect = 0;
                job.FinishedAt = clock.GetUtcNow();
            }
            await svc.CancelAsync(o);
            return Results.Ok(await TrackAsync(db, code, clock.GetUtcNow()));
        }).RequireRateLimiting(RateLimit);

        // A manager pauses website orders when the kitchen is overloaded.
        var staff = app.In(Part.Online).MapGroup("/api/outlets/{outletId:int}/online-ordering").WithTags("Shop");
        staff.MapGet("/", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(new SetOnline(o.OnlineOrdering, o.OrderHours)) : Results.NotFound())
            .ForOutlet(Roles.Manager, Roles.Cashier);
        staff.MapPut("/", async (int outletId, SetOnline req, AppDb db, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (req.Hours is not null)
            {
                var hours = string.IsNullOrWhiteSpace(req.Hours) ? null : OrderHours.Clean(req.Hours);
                if (hours is null && !string.IsNullOrWhiteSpace(req.Hours)) return Problem("hours", "Write the hours like 11:00-21:30.");
                if (hours != o.OrderHours) http.AuditNote($"online order hours {hours ?? "any time"}");
                o.OrderHours = hours;
            }
            o.OnlineOrdering = req.Open;
            await db.SaveChangesAsync();
            http.AuditNote(req.Open ? "online orders open" : "online orders paused");
            return Results.Ok(new SetOnline(o.OnlineOrdering, o.OrderHours));
        }).ForOutlet(Roles.Manager);
    }
}
