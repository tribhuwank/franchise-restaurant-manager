using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record OrderLineRequest(int MenuItemId, int Quantity);
/// <param name="ClientOrderId">Made up by the device. Sending the same id again returns the first order instead of a second one.</param>
/// <param name="PlacedAt">When the order was taken on the device, for orders sent after being offline.</param>
/// <param name="TabId">With payment method "Tab": a round for that table's open tab, paid when the bill is settled.</param>
/// <param name="DiscountId">A head office offer. <paramref name="CustomerPhone"/> credits a loyalty member, who can spend <paramref name="RedeemPoints"/>.</param>
public record CreateOrder(OrderType Type, string PaymentMethod, List<OrderLineRequest> Lines, Guid? ClientOrderId = null, DateTimeOffset? PlacedAt = null,
    int? TabId = null, int? DiscountId = null, string? CustomerPhone = null, string? CustomerName = null, int RedeemPoints = 0,
    string? Channel = null, string? ChannelOrderId = null,
    int? DeliveryZoneId = null, string? DeliveryAddress = null, string? DeliveryNote = null,
    double? DeliveryLatitude = null, double? DeliveryLongitude = null, string? GiftCardCode = null,
    /// <summary>With payment method "Wallet" at the till: the code texted to the member (<paramref name="CustomerPhone"/>).</summary>
    string? WalletCode = null,
    /// <summary>A note for the kitchen (allergy, "no onion", course pacing), shown on the kitchen screen.</summary>
    string? Note = null,
    /// <summary>With payment method "Credit": the customer's khata the bill goes on.</summary>
    int? CreditAccountId = null,
    /// <summary>With payment method "QR": the transaction number the cashier read in the outlet's own bank or wallet app.</summary>
    string? PaymentReference = null,
    /// <summary>With payment method "Room": the hotel guest's stay the bill goes on, paid at check-out.</summary>
    int? StayId = null);
public record OrderLineDto(int MenuItemId, string Name, int Quantity, decimal UnitPrice);
public record OrderDto(int Id, int OutletId, int Number, string Type, string Status, string PaymentMethod, string Currency,
    decimal Subtotal, decimal Tax, decimal Total, DateTimeOffset CreatedAt, IReadOnlyList<OrderLineDto> Lines, Guid? ClientOrderId,
    /// <summary>The latest payment attempt.</summary>
    PaymentDto? Payment, string Kind = "Normal", int? TabId = null, string? TableName = null,
    decimal Discount = 0, string? DiscountLabel = null, int? CustomerId = null, int PointsRedeemed = 0, int PointsEarned = 0,
    string? Channel = null, string? ChannelOrderId = null, decimal Commission = 0, bool TaxPaidByPlatform = false, decimal DeliveryFee = 0,
    /// <summary>Placed by the customer on the website.</summary>
    bool Online = false, string? ContactName = null, string? ContactPhone = null,
    /// <summary>The code in the customer's tracking link, for website and own-delivery orders.</summary>
    string? TrackingCode = null, string? Note = null,
    /// <summary>The hotel room the bill was charged to.</summary>
    string? RoomName = null);

public static class Orders
{
    public static OrderDto ToDto(Order o) => new(o.Id, o.OutletId, o.Number, o.Type.ToString(), o.Status.ToString(), o.PaymentMethod,
        o.Currency, o.Subtotal, o.Tax, o.Total, o.CreatedAt, o.Lines.Select(l => new OrderLineDto(l.MenuItemId, l.Name, l.Quantity, l.UnitPrice)).ToList(), o.ClientOrderId,
        o.Payments.OrderByDescending(p => p.Id).Select(PaymentService.ToDto).FirstOrDefault(), o.Kind.ToString(), o.TabId, o.TableName,
        o.Discount, o.DiscountLabel, o.CustomerId, o.PointsRedeemed, o.PointsEarned, o.Channel, o.ChannelOrderId, o.Commission, o.TaxPaidByPlatform, o.DeliveryFee,
        o.Online, o.ContactName, o.ContactPhone, o.TrackingCode, o.Note, o.RoomName);

    /// <summary>Payment method of a round sent to the kitchen from a table's tab. It is paid later, on the bill.</summary>
    public const string Tab = "Tab";

    /// <summary>Locks the outlet's order numbers until the transaction ends and returns the next one.</summary>
    public static async Task<int> NextNumberAsync(AppDb db, int outletId)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({outletId})");
        return (await db.Orders.IgnoreQueryFilters().Where(o => o.OutletId == outletId).MaxAsync(o => (int?)o.Number) ?? 1000) + 1;
    }

    /// <summary>How long after serving a dish a wrong tap can still be taken back.</summary>
    static readonly TimeSpan BackWithin = TimeSpan.FromMinutes(15);

    /// <summary>How far back a device may date an order it took offline.</summary>
    public static readonly TimeSpan MaxOfflineAge = TimeSpan.FromHours(72);

    static Task<Order?> Existing(AppDb db, int outletId, Guid clientOrderId) =>
        db.Orders.Include(o => o.Lines).Include(o => o.Payments).SingleOrDefaultAsync(o => o.OutletId == outletId && o.ClientOrderId == clientOrderId);

    static readonly Dictionary<OrderStatus, OrderStatus> Next = new()
    {
        [OrderStatus.New] = OrderStatus.Preparing,
        [OrderStatus.Preparing] = OrderStatus.Ready,
        [OrderStatus.Ready] = OrderStatus.Served,
    };

    /// <summary>A customer ordering on the website: their name and phone, and the code for their tracking link.</summary>
    public record OnlineOrder(string Name, string Phone, string TrackingCode, int? AccountId = null, decimal Tip = 0);

    /// <summary>Saves a new order: checks it, prices it, takes stock and starts any wallet payment. Used by the till and the website.</summary>
    public static async Task<IResult> PlaceAsync(int outletId, CreateOrder req, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock,
        PaymentService payments, HttpContext http, OnlineOrder? online = null)
    {
        var outlet = await db.Outlets.FindAsync(outletId);
        if (outlet is null) return Results.NotFound();

        // A retry of an order already saved (for example a phone that lost signal before the answer arrived).
        if (req.ClientOrderId is Guid cid && await Existing(db, outletId, cid) is { } seen) return Results.Ok(ToDto(seen));

        var country = Countries.Get(outlet.CountryCode);
        var errors = new List<string>();
        if (req.Lines is not { Count: > 0 }) errors.Add("An order needs at least one item.");
        var round = req.PaymentMethod == Tab;
        TableTab? tab = null;
        string? tableName = null;
        if (round)
        {
            tab = req.TabId is int tid ? await db.Tabs.SingleOrDefaultAsync(t => t.Id == tid && t.OutletId == outletId) : null;
            if (tab is null) errors.Add("Pick the table this round is for.");
            else if (tab.Status != TabStatus.Open) return Results.Conflict("This table's bill is already closed. Open the table again.");
            else tableName = (await db.Tables.FindAsync(tab.TableId))!.Name;
        }
        DeliveryChannel? channel = null;
        if (!string.IsNullOrWhiteSpace(req.Channel))
        {
            // A delivery app order: the app has already taken the money, so it goes straight to the kitchen.
            channel = await db.Channels.SingleOrDefaultAsync(c => c.Code == req.Channel && c.Active && c.CountryCode == outlet.CountryCode);
            if (channel is null) errors.Add($"{req.Channel} isn't a delivery app this outlet takes orders from.");
            else if (req.PaymentMethod != channel.Code) errors.Add($"An order from {channel.Name} is paid through {channel.Name}.");
            if (string.IsNullOrWhiteSpace(req.ChannelOrderId) || req.ChannelOrderId.Trim().Length > 40) errors.Add("Enter the delivery app's order number.");
            if (req.DiscountId is not null || req.RedeemPoints != 0) errors.Add("Offers and points can't be used on delivery app orders.");
            if (errors.Count == 0 && await db.Orders.AnyAsync(o => o.OutletId == outletId && o.Channel == channel!.Code && o.ChannelOrderId == req.ChannelOrderId!.Trim()))
                return Results.Conflict($"{channel!.Name} order {req.ChannelOrderId!.Trim()} is already in.");
        }
        if (!string.IsNullOrWhiteSpace(req.Channel)) { if (req.TabId is not null) errors.Add("A table is billed from its tab."); }
        else if (round && (req.DiscountId is not null || !string.IsNullOrWhiteSpace(req.CustomerPhone) || req.RedeemPoints != 0))
            errors.Add("Offers and loyalty go on the table's bill, not on a round.");
        else if (req.TabId is not null && !round) errors.Add("A table is billed from its tab, not with a new order.");
        else if (!round && req.PaymentMethod != GiftCards.Method && req.PaymentMethod != Wallets.Method && !(online is null && req.PaymentMethod is CreditAccounts.Method or OwnQr.Method or Stays.Method) && !country.PaymentMethods.Contains(req.PaymentMethod)) errors.Add($"{req.PaymentMethod} is not accepted in {country.Name}.");
        if (req.PaymentMethod is GiftCards.Method or Wallets.Method && !Parts.Has(Part.Regulars)) errors.Add(Parts.Missing(Part.Regulars));
        // Paying with a Nepali Grains gift card: the card must cover the whole bill.
        var gift = req.PaymentMethod == GiftCards.Method;
        GiftCard? card = null;
        if (gift)
        {
            if (GiftCards.Normalize(req.GiftCardCode) is not { } gc) errors.Add("Enter the gift card code.");
            else card = await db.GiftCards.SingleOrDefaultAsync(g => g.Code == gc);
            if (card is null && GiftCards.Normalize(req.GiftCardCode) is not null) errors.Add("No gift card with that code.");
            if (req.ClientOrderId is not null && req.PlacedAt is { } at && at < clock.GetUtcNow().AddMinutes(-5)) errors.Add("Gift cards can only be taken while the till is online.");
        }
        // Paying from the member's Nepali Grains wallet: it must cover the whole bill, and it has to be them.
        var wallet = req.PaymentMethod == Wallets.Method;
        Customer? payer = null;
        if (wallet)
        {
            if (req.ClientOrderId is not null && req.PlacedAt is { } at && at < clock.GetUtcNow().AddMinutes(-5)) errors.Add("Wallets can only be used while the till is online.");
            else if (errors.Count == 0)
            {
                var (who, walletError) = await Wallets.PayerAsync(db, outlet.CountryCode, req.CustomerPhone, req.WalletCode, online?.AccountId, clock.GetUtcNow());
                if (walletError is not null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["wallet"] = [walletError] });
                payer = who;
            }
        }
        // On the customer's khata, to be paid later. Only staff can do this, and only up to the limit a manager gave.
        var credit = req.PaymentMethod == CreditAccounts.Method && online is null;
        CreditAccount? khata = null;
        if (credit)
        {
            if (req.ClientOrderId is not null && req.PlacedAt is { } at && at < clock.GetUtcNow().AddMinutes(-5)) errors.Add("A khata can only be used while the till is online.");
            else
            {
                (khata, var khataError) = await CreditAccounts.ForBillAsync(db, outletId, req.CreditAccountId);
                if (khataError is not null) errors.Add(khataError);
            }
        }
        // On a hotel guest's room, paid when they check out.
        var toRoom = req.PaymentMethod == Stays.Method && online is null;
        if (toRoom && req.PlacedAt is { } roomAt && roomAt < clock.GetUtcNow().AddMinutes(-5)) errors.Add("A bill can only go to a room while the till is online.");
        if (toRoom && req.DeliveryZoneId is not null) errors.Add("A delivery can't be charged to a room.");
        // Paid on the outlet's own QR, checked by the cashier.
        var ownQr = req.PaymentMethod == OwnQr.Method && online is null;
        if (ownQr && await OwnQr.ProblemAsync(db, outlet, req.PaymentReference) is { } qrProblem) errors.Add(qrProblem);
        if (req.Lines?.Any(l => l.Quantity < 1) == true) errors.Add("Quantities must be at least 1.");
        // Our own delivery: the rider needs an area, an address and a phone number.
        var own = !round && string.IsNullOrWhiteSpace(req.Channel) && req.Type == OrderType.Delivery;
        DeliveryZone? zone = null;
        string? deliveryPhone = null;
        if (own && !Parts.Has(Part.Online)) errors.Add(Parts.Missing(Part.Online));
        else if (own)
        {
            var geo = Geo.Valid(req.DeliveryLatitude, req.DeliveryLongitude);
            if (req.DeliveryZoneId is int zid)
            {
                zone = await db.DeliveryZones.SingleOrDefaultAsync(z => z.Id == zid && z.OutletId == outletId && z.Active);
                // An area drawn on the map must contain the customer's spot, when they shared one.
                if (zone is not null && geo && Areas.Mapped(zone) && !Areas.Covers(zone, outlet, req.DeliveryLatitude!.Value, req.DeliveryLongitude!.Value))
                    errors.Add($"That spot is outside {zone.Name}. Pick the area it's in.");
            }
            else if (geo)
            {
                zone = Areas.Find(await db.DeliveryZones.Where(z => z.OutletId == outletId).ToListAsync(), outlet, req.DeliveryLatitude!.Value, req.DeliveryLongitude!.Value);
                if (zone is null) errors.Add("We don't deliver to that spot yet. Choose pickup, or call the restaurant.");
            }
            if (zone is null && (req.DeliveryZoneId is not null || !geo)) errors.Add("Pick the delivery area.");
            if (string.IsNullOrWhiteSpace(req.DeliveryAddress) || req.DeliveryAddress.Trim().Length is < 5 or > 200) errors.Add("Enter the delivery address.");
            if (req.DeliveryNote?.Trim().Length > 200) errors.Add("Keep the directions under 200 characters.");
            deliveryPhone = Loyalty.NormalizePhone(outlet.CountryCode, req.CustomerPhone);
            if (deliveryPhone is null) errors.Add("Enter the customer's mobile number so the rider can call.");
        }
        else if (req.DeliveryZoneId is not null || !string.IsNullOrWhiteSpace(req.DeliveryAddress))
            errors.Add("A delivery address is only for our own delivery orders.");
        if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["order"] = errors.ToArray() });

        var ids = req.Lines!.Select(l => l.MenuItemId).Distinct().ToList();
        var off = await db.MenuExclusions.Where(x => x.OutletId == outletId && ids.Contains(x.MenuItemId)).Select(x => x.MenuItemId).ToListAsync();
        var items = await db.MenuItems.Include(m => m.Prices).Include(m => m.Recipe)
            .Where(m => ids.Contains(m.Id) && m.Active).ToDictionaryAsync(m => m.Id);
        var unavailable = ids.Where(id => !items.ContainsKey(id) || off.Contains(id)
            || items[id].Prices.All(p => p.CountryCode != outlet.CountryCode)).ToList();
        if (unavailable.Count > 0)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = [$"Not sold at this outlet: {string.Join(", ", unavailable)}."] });

        var now = clock.GetUtcNow();
        // Trust the device's time only within limits: not in the future and not older than MaxOfflineAge.
        var placedAt = req.PlacedAt is { } p && p <= now.AddMinutes(5) && p >= now - MaxOfflineAge ? (p > now ? now : p) : now;
        var lines = req.Lines!.GroupBy(l => l.MenuItemId).Select(grp =>
        {
            var m = items[grp.Key];
            return new OrderLine { MenuItemId = m.Id, Name = m.Name, Quantity = grp.Sum(l => l.Quantity),
                UnitPrice = m.Prices.Single(p => p.CountryCode == outlet.CountryCode).Price };
        }).ToList();
        var (priced, offerError) = await Loyalty.PriceAsync(db, payments.Settings, http.User, outlet, country, lines.Sum(l => l.UnitPrice * l.Quantity),
            new OfferRequest(req.DiscountId, req.CustomerPhone, req.CustomerName, req.RedeemPoints), now);
        if (priced is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["offer"] = [offerError!] });
        var totals = priced.Totals;
        decimal deliveryFee = 0;
        if (zone is not null)
        {
            var basis = country.TaxMode == TaxMode.Inclusive ? totals.Total : totals.Subtotal;
            if (basis < zone.MinOrder)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["order"] = [$"Delivery to {zone.Name} needs an order of at least {zone.MinOrder:0.##} {country.Currency}."] });
            // The delivery charge is taxed like the food it brings.
            deliveryFee = Areas.Fee(zone, outlet, req.DeliveryLatitude, req.DeliveryLongitude);
            if (deliveryFee > 0) totals = Billing.Calculate(country, basis + deliveryFee);
        }
        if (gift && GiftCards.Problem(card, outlet.CountryCode, totals.Total, Loyalty.Today(country, now)) is { } giftProblem)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["giftCard"] = [giftProblem] });
        if (wallet && Wallets.Problem(payer, totals.Total + (zone is null ? 0 : online?.Tip ?? 0)) is { } walletProblem)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["wallet"] = [walletProblem] });
        if (khata is not null && CreditAccounts.Problem(khata, totals.Total) is { } khataProblem)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["khata"] = [khataProblem] });
        if (totals.Total == 0 && !round && !gift && !wallet && !PaymentService.IsImmediate(req.PaymentMethod))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["offer"] = ["Nothing is left to pay. Use Cash."] });

        await using var tx = await db.Database.BeginTransactionAsync();
        // The guest's bill is held first, before the order number, the same order check-out takes them in.
        Stay? stay = null;
        string? roomName = null;
        if (toRoom)
        {
            (stay, roomName, var roomError) = await Stays.ForBillAsync(db, outletId, req.StayId);
            if (roomError is not null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["room"] = [roomError] });
        }
        // One order at a time per outlet, so order numbers never clash when a phone sends a backlog.
        var number = await NextNumberAsync(db, outletId);
        var immediate = round || channel is not null || gift || wallet || credit || ownQr || toRoom || PaymentService.IsImmediate(req.PaymentMethod);
        var order = new Order
        {
            // A table round goes straight to the kitchen; it is paid on the bill.
            Kind = round ? OrderKind.TabRound : OrderKind.Normal, TabId = tab?.Id, TableName = tableName ?? (roomName is null ? null : $"Room {roomName}"),
            StayId = stay?.Id, RoomName = roomName,
            // Wallet and UPI orders wait for the payment before the kitchen sees them.
            OutletId = outletId, Number = number, Type = round ? OrderType.DineIn : channel is not null ? OrderType.Delivery : req.Type,
            PaymentMethod = req.PaymentMethod,
            Channel = channel?.Code, ChannelOrderId = req.ChannelOrderId?.Trim(), TaxPaidByPlatform = channel?.CollectsTax == true,
            Commission = channel is null ? 0 : Math.Round(totals.Subtotal * channel.CommissionRate, 2, MidpointRounding.AwayFromZero),
            Status = immediate ? OrderStatus.New : OrderStatus.AwaitingPayment,
            Currency = country.Currency, Subtotal = totals.Subtotal, Tax = totals.Tax, Total = totals.Total, DeliveryFee = deliveryFee,
            CreatedAt = placedAt.ToUniversalTime(), ReceivedAt = now, UpdatedAt = now, ClientOrderId = req.ClientOrderId, Lines = lines,
            TrackingCode = online?.TrackingCode ?? (zone is not null ? Shop.NewCode() : null), Online = online is not null,
            ContactName = online?.Name, ContactPhone = online?.Phone, AccountId = online?.AccountId, Tip = zone is null ? 0 : online?.Tip ?? 0,
            Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(req.Note.Trim().Length, 200)],
        };
        if (!round && immediate)
            order.Payments.Add(new Payment { OutletId = outletId, Method = req.PaymentMethod, Amount = totals.Total + order.Tip, Currency = country.Currency,
                Status = PaymentStatus.Paid, CreatedAt = now, PaidAt = now, TransactionId = ownQr ? OwnQr.CleanReference(req.PaymentReference) : null });
        Loyalty.Stamp(order, priced);
        db.Orders.Add(order);
        if (zone is not null)
            db.DeliveryJobs.Add(new DeliveryJob
            {
                OutletId = outletId, Order = order, ZoneId = zone.Id, ZoneName = zone.Name, Phone = deliveryPhone!,
                CustomerName = string.IsNullOrWhiteSpace(req.CustomerName) ? null : req.CustomerName.Trim()[..Math.Min(req.CustomerName.Trim().Length, 80)],
                Address = req.DeliveryAddress!.Trim(), Note = string.IsNullOrWhiteSpace(req.DeliveryNote) ? null : req.DeliveryNote.Trim(),
                Latitude = Geo.Valid(req.DeliveryLatitude, req.DeliveryLongitude) ? req.DeliveryLatitude : null,
                Longitude = Geo.Valid(req.DeliveryLatitude, req.DeliveryLongitude) ? req.DeliveryLongitude : null,
                CashToCollect = req.PaymentMethod == "Cash" ? totals.Total + order.Tip : 0, Tip = order.Tip, PromisedMinutes = zone.Minutes, CreatedAt = placedAt.ToUniversalTime(),
            });

        // Take each item's recipe out of the outlet's stock. Stock never goes below zero.
        var use = lines.SelectMany(l => items[l.MenuItemId].Recipe.Select(r => (r.IngredientId, Qty: r.Quantity * l.Quantity)))
            .GroupBy(x => x.IngredientId).ToDictionary(x => x.Key, x => x.Sum(y => y.Qty));
        var stock = await db.StockLevels.Where(s => s.OutletId == outletId && use.Keys.Contains(s.IngredientId)).ToListAsync();
        foreach (var s in stock) s.Quantity = Math.Max(0, s.Quantity - use[s.IngredientId]);

        try
        {
            await db.SaveChangesAsync();
            if (card is not null)
            {
                GiftCards.Spend(db, card, order, order.Total, http.User.UserId(), now);
                await db.SaveChangesAsync();
            }
            if (payer is not null)
            {
                Wallets.Spend(db, payer, order, order.Total + order.Tip, Wallets.CashbackPercent(http), http.User.UserIdOrNull(), now);
                await db.SaveChangesAsync();
            }
            if (khata is not null)
            {
                CreditAccounts.Charge(db, khata, order, order.Total, http.User.UserId(), now);
                await db.SaveChangesAsync();
            }
            if (stay is not null)
            {
                Stays.Charge(db, stay, order, http.User.UserId(), now);
                await db.SaveChangesAsync();
            }
            await Loyalty.CommitAsync(db, payments.Settings, order, priced, now);
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException) when (khata is not null)
        {
            await tx.RollbackAsync();
            return Results.Conflict("This khata was used at the same moment somewhere else. Check its balance and try again.");
        }
        catch (DbUpdateConcurrencyException) when (payer is not null)
        {
            await tx.RollbackAsync();
            return Results.Conflict("The wallet was used at the same moment somewhere else. Check its balance and try again.");
        }
        catch (DbUpdateConcurrencyException) when (card is not null)
        {
            // Another till spent from the same card at the same moment.
            await tx.RollbackAsync();
            return Results.Conflict("The gift card was used at the same moment somewhere else. Check its balance and try again.");
        }
        catch (DbUpdateException) when (req.ClientOrderId is Guid again)
        {
            // Two copies of the same offline order arrived at once; the other one won.
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            return await Existing(db, outletId, again) is { } first ? Results.Ok(ToDto(first)) : Results.Conflict("Order could not be saved. Try again.");
        }

        http.AuditNote($"#{order.Number} {order.Total} {order.Currency} by {order.PaymentMethod}{(order.ChannelOrderId is null ? "" : $" ({order.ChannelOrderId})")}");
        if (order.Discount > 0) http.AuditNote($"discount {order.Discount} ({order.DiscountLabel})");
        if (order.Status == OrderStatus.AwaitingPayment)
            await payments.StartAsync(order, outlet, req.PaymentMethod); // EF adds it to order.Payments
        else
            await hub.Clients.Group(KitchenHub.Group(outletId)).SendAsync("orderChanged", ToDto(order));
        if (zone is not null && order.Status != OrderStatus.AwaitingPayment) await Dispatcher.AssignAsync(db, outletId, now);
        return Results.Created($"/api/outlets/{outletId}/orders/{order.Id}", ToDto(order));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/orders").WithTags("Orders").ForOutlet([.. Roles.OutletRoles, Roles.TableManager]);

        g.MapGet("/", async (int outletId, bool? open, bool? awaitingPayment, AppDb db, ClaimsPrincipal user) =>
        {
            var q = db.Orders.Include(o => o.Lines).Include(o => o.Payments).Where(o => o.OutletId == outletId);
            // A table manager sees what the tables ordered, not the counter's orders or anyone's bill.
            if (user.Role() == Roles.TableManager) q = q.Where(o => o.Kind == OrderKind.TabRound);
            if (awaitingPayment == true) q = q.Where(o => o.Status == OrderStatus.AwaitingPayment);
            // The kitchen sees counter orders and table rounds, never the bill at the end of a tab.
            if (open == true) q = q.Where(o => o.Kind != OrderKind.TabBill
                && (o.Status == OrderStatus.New || o.Status == OrderStatus.Preparing || o.Status == OrderStatus.Ready));
            return (await q.OrderByDescending(o => o.CreatedAt).Take(200).ToListAsync()).Select(ToDto);
        });

        g.MapPost("/", (int outletId, CreateOrder req, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock, PaymentService payments, HttpContext http) =>
            // A table manager sends rounds to the kitchen for their tables. Anything that takes a payment is the till's.
            http.User.Role() == Roles.TableManager && (req.PaymentMethod != Tab || !string.IsNullOrWhiteSpace(req.Channel))
                ? Task.FromResult(Results.Forbid()) : PlaceAsync(outletId, req, db, hub, clock, payments, http)).ForOutlet(Roles.TableRoles);

        // "from" is the status the screen showed: if the order has already moved on, a second tap or a second screen changes nothing.
        g.MapPost("/{orderId:int}/advance", async (int outletId, int orderId, OrderStatus? from, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock, ClaimsPrincipal user) =>
        {
            var order = await db.Orders.Include(o => o.Lines).Include(o => o.Payments).SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);
            if (order is null) return Results.NotFound();
            // Cooking is the kitchen's to mark; a table manager only marks a table's food as served.
            if (user.Role() == Roles.TableManager && (order.Kind != OrderKind.TabRound || order.Status is OrderStatus.New or OrderStatus.Preparing)) return Results.Forbid();
            if (from is not null && from != order.Status) return Results.Ok(ToDto(order));
            if (!Next.TryGetValue(order.Status, out var next)) return Results.Conflict($"Order is already {order.Status}.");
            order.Status = next;
            order.UpdatedAt = clock.GetUtcNow();
            if (next == OrderStatus.Preparing) order.StartedAt = order.UpdatedAt;
            if (next == OrderStatus.Ready) order.ReadyAt = order.UpdatedAt;
            await db.SaveChangesAsync();
            var dto = ToDto(order);
            await hub.Clients.Group(KitchenHub.Group(outletId)).SendAsync("orderChanged", dto);
            return Results.Ok(dto);
        });

        // A wrong tap: the ticket goes back one step. What was served stays served once it has been a while, or has left with a rider.
        g.MapPost("/{orderId:int}/back", async (int outletId, int orderId, OrderStatus from, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock, HttpContext http) =>
        {
            var order = await db.Orders.Include(o => o.Lines).Include(o => o.Payments).SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);
            if (order is null) return Results.NotFound();
            if (from != order.Status) return Results.Ok(ToDto(order));
            var now = clock.GetUtcNow();
            if (order.Kind is not (OrderKind.Normal or OrderKind.TabRound) || order.Status is not (OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.Served))
                return Results.Conflict($"An order that is {order.Status} can't go back a step.");
            if (order.Status == OrderStatus.Served)
            {
                if (now - order.UpdatedAt > BackWithin) return Results.Conflict("This was served a while ago, so it can't go back to the kitchen.");
                if (await db.DeliveryJobs.AnyAsync(j => j.OrderId == order.Id && (j.Status == DeliveryStatus.OnTheWay || j.Status == DeliveryStatus.Delivered || j.Status == DeliveryStatus.Failed)))
                    return Results.Conflict("This has already left with the rider.");
                if (order.TabId is int tab && await db.Tabs.AnyAsync(t => t.Id == tab && t.Status != TabStatus.Open)) return Results.Conflict("This table has already paid and left.");
            }
            order.Status = order.Status switch { OrderStatus.Served => OrderStatus.Ready, OrderStatus.Ready => OrderStatus.Preparing, _ => OrderStatus.New };
            if (order.Status == OrderStatus.New) order.StartedAt = null;
            if (order.Status == OrderStatus.Preparing) order.ReadyAt = null;
            order.UpdatedAt = now;
            await db.SaveChangesAsync();
            http.AuditNote($"#{order.Number} back from {from} to {order.Status}");
            var dto = ToDto(order);
            await hub.Clients.Group(KitchenHub.Group(outletId)).SendAsync("orderChanged", dto);
            return Results.Ok(dto);
        }).ForOutlet(Roles.OutletRoles);
    }
}
