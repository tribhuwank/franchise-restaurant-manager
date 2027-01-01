using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Franchise.Api.Modules.MenuSupply;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record SaveTable(string Name, int Seats, string? Area, int SortOrder = 0, bool Active = true);
/// <param name="CustomerId">A known guest (a loyalty member in the outlet's country), or just <paramref name="GuestName"/>.</param>
public record OpenTab(int Covers, int? CustomerId = null, string? GuestName = null);
public record UpdateTab(int? TableId, int? Covers);
/// <param name="Lines">The items on this bill. Leave out to bill everything still unbilled.</param>
/// <param name="WalletCode">With payment method "Wallet": the code texted to the member (<paramref name="CustomerPhone"/>).</param>
public record BillRequest(string PaymentMethod, List<OrderLineRequest>? Lines = null,
    int? DiscountId = null, string? CustomerPhone = null, string? CustomerName = null, int RedeemPoints = 0, string? WalletCode = null,
    /// <summary>With "Credit": the khata it goes on. With "QR": the transaction number the cashier checked.</summary>
    int? CreditAccountId = null, string? PaymentReference = null,
    /// <summary>With "Room": the hotel guest's stay it goes on.</summary>
    int? StayId = null);
public record CreateBills(List<BillRequest> Bills);
public record CloseTab(bool Force = false);
/// <summary>A dish sent back, burnt or ordered by mistake: take it off a round, with the reason.</summary>
public record RemoveItem(int MenuItemId, int Quantity, string? Reason);

public record TabSummaryDto(int Id, int Covers, DateTimeOffset OpenedAt, int Rounds, decimal Total, bool Billing);
public record TableDto(int Id, string Name, int Seats, string? Area, int SortOrder, bool Active, TabSummaryDto? Tab, string? Call = null, DateTimeOffset? CallAt = null);
public record TabLineDto(int MenuItemId, string Name, int Quantity, decimal UnitPrice);
public record TabDto(int Id, int OutletId, int TableId, string TableName, int Covers, string Status, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt,
    string Currency, IReadOnlyList<OrderDto> Rounds, IReadOnlyList<TabLineDto> Remaining, decimal RemainingTotal, IReadOnlyList<OrderDto> Bills);

/// <summary>Dine-in tables: open a tab when guests sit, send rounds to the kitchen, then bill it in one go or split by items.</summary>
public static class Tables
{
    /// <summary>Bills a table's tab: one bill or a split by items. Used by the till and by guests paying from their phone.</summary>
    public static async Task<IResult> BillAsync(int outletId, int tabId, CreateBills req, AppDb db, PaymentService payments, TimeProvider clock, ClaimsPrincipal user,
        decimal walletCashback = 0)
    {
        var outlet = await db.Outlets.FindAsync(outletId);
        if (outlet is null) return Results.NotFound();
        var country = Countries.Get(outlet.CountryCode);
        if (req.Bills is not { Count: > 0 and <= 20 }) return Problem("Make 1 to 20 bills.");
        if (req.Bills.FirstOrDefault(b => b.PaymentMethod is not (Wallets.Method or CreditAccounts.Method or OwnQr.Method or Stays.Method) && !country.PaymentMethods.Contains(b.PaymentMethod)) is { } badPay)
            return Problem($"{badPay.PaymentMethod} is not accepted in {country.Name}.");
        if (req.Bills.Any(b => b.PaymentMethod == Wallets.Method) && !Parts.Has(Part.Regulars)) return Problem(Parts.Missing(Part.Regulars));
        if (req.Bills.Count(b => b.Lines is null) > 1) return Problem("Only one bill can take everything that's left.");
        // Bills paid from a member's wallet: check it's them (the code texted to their phone) before anything is saved.
        var payers = new Dictionary<BillRequest, Customer>();
        foreach (var b in req.Bills.Where(b => b.PaymentMethod == Wallets.Method))
        {
            var (who, walletError) = await Wallets.PayerAsync(db, outlet.CountryCode, b.CustomerPhone, b.WalletCode, null, clock.GetUtcNow());
            if (walletError is not null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["wallet"] = [walletError] });
            payers[b] = who!;
        }
        var khatas = new Dictionary<BillRequest, CreditAccount>();
        foreach (var b in req.Bills.Where(b => b.PaymentMethod == CreditAccounts.Method))
        {
            var (khata, khataError) = await CreditAccounts.ForBillAsync(db, outletId, b.CreditAccountId);
            if (khataError is not null) return Problem(khataError);
            khatas[b] = khata!;
        }
        var qrBills = req.Bills.Where(b => b.PaymentMethod == OwnQr.Method).ToList();
        foreach (var b in qrBills)
            if (await OwnQr.ProblemAsync(db, outlet, b.PaymentReference) is { } qrProblem) return Problem(qrProblem);
        if (qrBills.Select(b => OwnQr.CleanReference(b.PaymentReference)).Distinct().Count() < qrBills.Count) return Problem("Each bill paid by QR needs its own transaction number.");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(4, {tabId})");
        var rooms = new Dictionary<BillRequest, (Stay Stay, string Room)>();
        foreach (var b in req.Bills.Where(b => b.PaymentMethod == Stays.Method).OrderBy(b => b.StayId))
        {
            var (stay, room, roomError) = await Stays.ForBillAsync(db, outletId, b.StayId);
            if (roomError is not null) return Problem(roomError);
            rooms[b] = (stay!, room!);
        }
        var tab = await db.Tabs.SingleOrDefaultAsync(x => x.Id == tabId && x.OutletId == outletId);
        if (tab is null) return Results.NotFound();
        if (tab.Status != TabStatus.Open) return Results.Conflict("This bill is closed.");
        var table = (await db.Tables.FindAsync(tab.TableId))!;
        var (remaining, _) = await RemainingAsync(db, tabId);
        if (remaining.Count == 0) return Results.Conflict("Everything on this table has been billed.");

        // The bill that takes the rest comes after the ones that name their items.
        var asked = req.Bills.OrderBy(b => b.Lines is null).ToList();
        var (divided, splitError) = BillSplit.Divide([.. remaining.Select(r => new SplitItem(r.MenuItemId, r.Name, r.UnitPrice, r.Quantity))],
            [.. asked.Select(b => b.Lines?.Select(l => new SplitWant(l.MenuItemId, l.Quantity)).ToList())]);
        if (divided is null) return Problem(splitError!);
        var planned = asked.Zip(divided, (b, items) => (Req: b,
            Lines: items.Select(i => new OrderLine { MenuItemId = i.MenuItemId, Name = i.Name, Quantity = i.Quantity, UnitPrice = i.UnitPrice }).ToList())).ToList();

        var now = clock.GetUtcNow();
        var bills = new List<Order>();
        foreach (var (b, lines) in planned)
        {
            var (priced, offerError) = await Loyalty.PriceAsync(db, payments.Settings, user, outlet, country, lines.Sum(l => l.UnitPrice * l.Quantity),
                new OfferRequest(b.DiscountId, b.CustomerPhone, b.CustomerName, b.RedeemPoints), now);
            if (priced is null) return Problem(offerError!);
            var totals = priced.Totals;
            var payer = payers.GetValueOrDefault(b);
            if (payer is not null && Wallets.Problem(payer, totals.Total) is { } walletProblem)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["wallet"] = [walletProblem] });
            var khata = khatas.GetValueOrDefault(b);
            if (khata is not null && CreditAccounts.Problem(khata, totals.Total) is { } khataProblem) return Problem(khataProblem);
            var immediate = payer is not null || khata is not null || rooms.ContainsKey(b) || b.PaymentMethod == OwnQr.Method || PaymentService.IsImmediate(b.PaymentMethod);
            if (totals.Total == 0 && !immediate) return Problem("Nothing is left to pay on a bill. Use Cash.");
            var bill = new Order
            {
                OutletId = outletId, Number = await Orders.NextNumberAsync(db, outletId), Type = OrderType.DineIn, Kind = OrderKind.TabBill,
                TabId = tab.Id, TableName = table.Name, PaymentMethod = b.PaymentMethod,
                StayId = rooms.TryGetValue(b, out var onRoom) ? onRoom.Stay.Id : null, RoomName = onRoom.Room,
                Status = immediate ? OrderStatus.Served : OrderStatus.AwaitingPayment,
                Currency = country.Currency, Subtotal = totals.Subtotal, Tax = totals.Tax, Total = totals.Total,
                CreatedAt = now, ReceivedAt = now, UpdatedAt = now, Lines = lines,
            };
            if (immediate)
                bill.Payments.Add(new Payment { OutletId = outletId, Method = b.PaymentMethod, Amount = totals.Total, Currency = country.Currency,
                    Status = PaymentStatus.Paid, CreatedAt = now, PaidAt = now, TransactionId = b.PaymentMethod == OwnQr.Method ? OwnQr.CleanReference(b.PaymentReference) : null });
            Loyalty.Stamp(bill, priced);
            db.Orders.Add(bill);
            try
            {
                await db.SaveChangesAsync(); // each bill gets its number before the next one is counted
                if (payer is not null)
                {
                    Wallets.Spend(db, payer, bill, bill.Total, walletCashback, user.UserIdOrNull(), now);
                    await db.SaveChangesAsync();
                }
                if (khata is not null)
                {
                    CreditAccounts.Charge(db, khata, bill, bill.Total, user.UserId(), now);
                    await db.SaveChangesAsync();
                }
                if (onRoom.Stay is not null)
                {
                    Stays.Charge(db, onRoom.Stay, bill, user.UserId(), now);
                    await db.SaveChangesAsync();
                }
            }
            catch (DbUpdateConcurrencyException) when (khata is not null)
            {
                return Results.Conflict("This khata was used at the same moment somewhere else. Check its balance and try again.");
            }
            catch (DbUpdateConcurrencyException) when (payer is not null)
            {
                return Results.Conflict("The wallet was used at the same moment somewhere else. Check its balance and try again.");
            }
            await Loyalty.CommitAsync(db, payments.Settings, bill, priced, now);
            bills.Add(bill);
        }
        await tx.CommitAsync();

        foreach (var bill in bills.Where(b => b.Status == OrderStatus.AwaitingPayment))
            await payments.StartAsync(bill, outlet, bill.PaymentMethod);
        await CloseIfSettledAsync(db, tab.Id, now);
        db.ChangeTracker.Clear();
        return Results.Ok(await Build(db, (await db.Tabs.FindAsync(tab.Id))!));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Tables").ForOutlet([.. Roles.OutletRoles, Roles.TableManager]);

        g.MapGet("/tables", async (int outletId, AppDb db) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            if (outlet is null) return Results.NotFound();
            var country = Countries.Get(outlet.CountryCode);
            var tables = await db.Tables.Where(t => t.OutletId == outletId).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
            var tabs = await db.Tabs.Where(t => t.OutletId == outletId && t.Status == TabStatus.Open).ToListAsync();
            var ids = tabs.Select(t => t.Id).ToList();
            var orders = await db.Orders.Include(o => o.Lines)
                .Where(o => o.TabId != null && ids.Contains(o.TabId.Value) && o.Status != OrderStatus.Cancelled).ToListAsync();
            return Results.Ok(tables.Select(t =>
            {
                var tab = tabs.SingleOrDefault(x => x.TableId == t.Id);
                TabSummaryDto? summary = null;
                if (tab is not null)
                {
                    var mine = orders.Where(o => o.TabId == tab.Id).ToList();
                    var rounds = mine.Where(o => o.Kind == OrderKind.TabRound).ToList();
                    var sum = rounds.SelectMany(o => o.Lines).Sum(l => l.UnitPrice * l.Quantity);
                    summary = new TabSummaryDto(tab.Id, tab.Covers, tab.OpenedAt, rounds.Count, Billing.Calculate(country, sum).Total,
                        mine.Any(o => o.Kind == OrderKind.TabBill));
                }
                return new TableDto(t.Id, t.Name, t.Seats, t.Area, t.SortOrder, t.Active, summary, tab is null ? null : t.CallKind, tab is null ? null : t.CallAt);
            }));
        });

        g.MapPost("/tables", async (int outletId, SaveTable req, AppDb db) =>
        {
            if (Invalid(req) is { } bad) return bad;
            if (await db.Tables.AnyAsync(t => t.OutletId == outletId && t.Name == req.Name.Trim())) return Results.Conflict($"There is already a table {req.Name.Trim()}.");
            var t = new DiningTable { OutletId = outletId, Name = req.Name.Trim(), Seats = req.Seats, Area = Clean(req.Area), SortOrder = req.SortOrder, Active = req.Active };
            db.Tables.Add(t);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/tables/{t.Id}", new TableDto(t.Id, t.Name, t.Seats, t.Area, t.SortOrder, t.Active, null));
        }).ForOutlet(Roles.Manager);

        g.MapPut("/tables/{tableId:int}", async (int outletId, int tableId, SaveTable req, AppDb db) =>
        {
            if (Invalid(req) is { } bad) return bad;
            var t = await db.Tables.SingleOrDefaultAsync(x => x.Id == tableId && x.OutletId == outletId);
            if (t is null) return Results.NotFound();
            if (await db.Tables.AnyAsync(x => x.OutletId == outletId && x.Id != tableId && x.Name == req.Name.Trim()))
                return Results.Conflict($"There is already a table {req.Name.Trim()}.");
            if (!req.Active && await db.Tabs.AnyAsync(x => x.TableId == tableId && x.Status == TabStatus.Open))
                return Results.Conflict("This table has guests. Close its bill first.");
            (t.Name, t.Seats, t.Area, t.SortOrder, t.Active) = (req.Name.Trim(), req.Seats, Clean(req.Area), req.SortOrder, req.Active);
            await db.SaveChangesAsync();
            return Results.Ok(new TableDto(t.Id, t.Name, t.Seats, t.Area, t.SortOrder, t.Active, null));
        }).ForOutlet(Roles.Manager);

        g.MapPost("/tables/{tableId:int}/tabs", async (int outletId, int tableId, OpenTab req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var t = await db.Tables.SingleOrDefaultAsync(x => x.Id == tableId && x.OutletId == outletId);
            if (t is null) return Results.NotFound();
            if (!t.Active) return Results.Conflict("This table isn't in use.");
            if (req.Covers is < 1 or > 100) return Results.ValidationProblem(new Dictionary<string, string[]> { ["covers"] = ["Enter how many guests, 1 to 100."] });
            if (await db.Tabs.AnyAsync(x => x.TableId == tableId && x.Status == TabStatus.Open)) return Results.Conflict($"{t.Name} already has guests.");
            if (req.CustomerId is int cid)
            {
                var country = await db.Outlets.Where(o => o.Id == outletId).Select(o => o.CountryCode).SingleAsync();
                if (!await db.Customers.AnyAsync(c => c.Id == cid && c.CountryCode == country)) return Results.NotFound();
            }
            var tab = new TableTab { OutletId = outletId, TableId = tableId, Covers = req.Covers, Status = TabStatus.Open, OpenedAt = clock.GetUtcNow(), OpenedByUserId = user.UserId(),
                CustomerId = req.CustomerId, GuestName = string.IsNullOrWhiteSpace(req.GuestName) ? null : req.GuestName.Trim()[..Math.Min(req.GuestName.Trim().Length, 60)] };
            db.Tabs.Add(tab);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Results.Conflict($"{t.Name} was just opened on another device."); }
            return Results.Created($"/api/outlets/{outletId}/tabs/{tab.Id}", await Build(db, tab));
        }).ForOutlet(Roles.TableRoles);

        g.MapGet("/tabs/{tabId:int}", async (int outletId, int tabId, AppDb db) =>
            await db.Tabs.SingleOrDefaultAsync(x => x.Id == tabId && x.OutletId == outletId) is { } tab ? Results.Ok(await Build(db, tab)) : Results.NotFound());

        // Move guests to another table, or change how many there are.
        g.MapPut("/tabs/{tabId:int}", async (int outletId, int tabId, UpdateTab req, AppDb db) =>
        {
            var tab = await db.Tabs.SingleOrDefaultAsync(x => x.Id == tabId && x.OutletId == outletId);
            if (tab is null) return Results.NotFound();
            if (tab.Status != TabStatus.Open) return Results.Conflict("This bill is closed.");
            if (req.Covers is int c)
            {
                if (c is < 1 or > 100) return Results.ValidationProblem(new Dictionary<string, string[]> { ["covers"] = ["Enter how many guests, 1 to 100."] });
                tab.Covers = c;
            }
            if (req.TableId is int to && to != tab.TableId)
            {
                var t = await db.Tables.SingleOrDefaultAsync(x => x.Id == to && x.OutletId == outletId && x.Active);
                if (t is null) return Results.NotFound();
                if (await db.Tabs.AnyAsync(x => x.TableId == to && x.Status == TabStatus.Open)) return Results.Conflict($"{t.Name} already has guests.");
                tab.TableId = to;
            }
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Results.Conflict("That table was just taken on another device."); }
            return Results.Ok(await Build(db, tab));
        }).ForOutlet(Roles.TableRoles);

        g.MapPost("/tabs/{tabId:int}/bills", (int outletId, int tabId, CreateBills req, AppDb db, PaymentService payments, TimeProvider clock, ClaimsPrincipal user, HttpContext http) =>
            BillAsync(outletId, tabId, req, db, payments, clock, user, Wallets.CashbackPercent(http))).ForOutlet(Roles.Manager, Roles.Cashier);

        // One dish comes off the table, whether or not the kitchen has started. Anything already on a bill is refunded on that bill instead.
        g.MapPost("/orders/{orderId:int}/remove-item", async (int outletId, int orderId, RemoveItem req, AppDb db, IHubContext<KitchenHub> hub, HttpContext http, TimeProvider clock) =>
        {
            var reason = req.Reason?.Trim() ?? "";
            if (reason.Length is < 3 or > 200) return Wrong("reason", "Say why it comes off the bill, in up to 200 letters.");
            var tabId = await db.Orders.Where(o => o.Id == orderId && o.OutletId == outletId && o.Kind == OrderKind.TabRound).Select(o => o.TabId).SingleOrDefaultAsync();
            if (tabId is not int id) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(4, {id})");
            var tab = await db.Tabs.SingleAsync(t => t.Id == id);
            if (tab.Status != TabStatus.Open) return Results.Conflict("This bill is closed.");
            var (remaining, orders) = await RemainingAsync(db, id);
            var round = orders.SingleOrDefault(o => o.Id == orderId);
            if (round is null) return Results.Conflict("This round is already cancelled.");
            var line = round.Lines.FirstOrDefault(l => l.MenuItemId == req.MenuItemId);
            if (line is null || req.Quantity < 1 || req.Quantity > line.Quantity) return Wrong("quantity", line is null ? "That dish isn't on this round." : $"Take off 1 to {line.Quantity}.");
            if (req.Quantity > (remaining.SingleOrDefault(r => r.MenuItemId == line.MenuItemId && r.UnitPrice == line.UnitPrice)?.Quantity ?? 0))
                return Results.Conflict($"{line.Name} is already on a bill. Refund that bill, or cancel it if it hasn't been paid.");

            var now = clock.GetUtcNow();
            // Food the kitchen has started is used up, so only an untouched dish goes back into stock.
            if (round.Status == OrderStatus.New) await StockCounts.PutBackAsync(db, outletId, [(line.MenuItemId, req.Quantity)]);
            line.Quantity -= req.Quantity;
            if (line.Quantity == 0) { round.Lines.Remove(line); db.Remove(line); }
            var totals = Billing.Calculate(Countries.Get((await db.Outlets.FindAsync(outletId))!.CountryCode), round.Lines.Sum(l => l.UnitPrice * l.Quantity));
            (round.Subtotal, round.Tax, round.Total, round.UpdatedAt) = (totals.Subtotal, totals.Tax, totals.Total, now);
            if (round.Lines.Count == 0) round.Status = OrderStatus.Cancelled;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"#{round.Number}: {req.Quantity} {line.Name} off the bill, {reason}");
            await hub.Clients.Group(KitchenHub.Group(outletId)).SendAsync("orderChanged", Orders.ToDto(round));
            await CloseIfSettledAsync(db, id, now);
            return Results.Ok(await Build(db, tab));
        }).ForOutlet(Roles.Manager);

        // Guests left without ordering, or the table was opened by mistake. With items not yet billed only a manager can force it.
        g.MapPost("/tabs/{tabId:int}/close", async (int outletId, int tabId, CloseTab req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var tab = await db.Tabs.SingleOrDefaultAsync(x => x.Id == tabId && x.OutletId == outletId);
            if (tab is null) return Results.NotFound();
            if (tab.Status != TabStatus.Open) return Results.Conflict("This bill is already closed.");
            if (await db.Orders.AnyAsync(o => o.TabId == tabId && o.Kind == OrderKind.TabBill && o.Status == OrderStatus.AwaitingPayment))
                return Results.Conflict("A bill on this table is still waiting for payment.");
            var (remaining, _) = await RemainingAsync(db, tabId);
            if (remaining.Count > 0)
            {
                if (!req.Force) return Results.Conflict("This table still has items to bill.");
                http.AuditNote($"closed with {remaining.Sum(r => r.Quantity)} items unbilled");
                if (!http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
            }
            var billed = await db.Orders.AnyAsync(o => o.TabId == tabId && o.Kind == OrderKind.TabBill && o.Status != OrderStatus.Cancelled);
            tab.Status = billed ? TabStatus.Closed : TabStatus.Cancelled;
            tab.ClosedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.Ok(await Build(db, tab));
        }).ForOutlet(Roles.TableRoles);
    }

    public sealed record Left(int MenuItemId, string Name, decimal UnitPrice)
    {
        public int Quantity { get; set; }
    }

    /// <summary>What the rounds ordered minus what live bills already hold, by item and price.</summary>
    public static async Task<(List<Left> Remaining, List<Order> Orders)> RemainingAsync(AppDb db, int tabId)
    {
        var orders = await db.Orders.Include(o => o.Lines).Include(o => o.Payments)
            .Where(o => o.TabId == tabId && o.Status != OrderStatus.Cancelled).OrderBy(o => o.Id).ToListAsync();
        var left = orders.Where(o => o.Kind == OrderKind.TabRound).SelectMany(o => o.Lines)
            .GroupBy(l => (l.MenuItemId, l.UnitPrice))
            .Select(x => new Left(x.Key.MenuItemId, x.First().Name, x.Key.UnitPrice) { Quantity = x.Sum(l => l.Quantity) }).ToList();
        foreach (var l in orders.Where(o => o.Kind == OrderKind.TabBill).SelectMany(o => o.Lines))
            if (left.FirstOrDefault(r => r.MenuItemId == l.MenuItemId && r.UnitPrice == l.UnitPrice) is { } r) r.Quantity -= l.Quantity;
        return (left.Where(r => r.Quantity > 0).ToList(), orders);
    }

    /// <summary>Closes a tab once every item is on a bill and every bill is paid.</summary>
    public static async Task CloseIfSettledAsync(AppDb db, int tabId, DateTimeOffset now, CancellationToken ct = default)
    {
        var tab = await db.Tabs.FindAsync([tabId], ct);
        if (tab is null || tab.Status != TabStatus.Open) return;
        var (remaining, orders) = await RemainingAsync(db, tabId);
        var bills = orders.Where(o => o.Kind == OrderKind.TabBill).ToList();
        if (remaining.Count > 0 || bills.Count == 0 || bills.Any(b => b.Status == OrderStatus.AwaitingPayment)) return;
        tab.Status = TabStatus.Closed;
        tab.ClosedAt = now;
        await db.SaveChangesAsync(ct);
    }

    static async Task<TabDto> Build(AppDb db, TableTab tab)
    {
        var outlet = (await db.Outlets.FindAsync(tab.OutletId))!;
        var country = Countries.Get(outlet.CountryCode);
        var table = (await db.Tables.FindAsync(tab.TableId))!;
        var (remaining, _) = await RemainingAsync(db, tab.Id);
        var all = await db.Orders.Include(o => o.Lines).Include(o => o.Payments).Where(o => o.TabId == tab.Id).OrderBy(o => o.Id).ToListAsync();
        var sum = remaining.Sum(r => r.UnitPrice * r.Quantity);
        return new TabDto(tab.Id, tab.OutletId, tab.TableId, table.Name, tab.Covers, tab.Status.ToString(), tab.OpenedAt, tab.ClosedAt, country.Currency,
            all.Where(o => o.Kind == OrderKind.TabRound).Select(Orders.ToDto).ToList(),
            remaining.Select(r => new TabLineDto(r.MenuItemId, r.Name, r.Quantity, r.UnitPrice)).ToList(),
            sum == 0 ? 0 : Billing.Calculate(country, sum).Total,
            all.Where(o => o.Kind == OrderKind.TabBill).Select(Orders.ToDto).ToList());
    }

    static IResult? Invalid(SaveTable req)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 20) errors.Add("Give the table a name of up to 20 characters.");
        if (req.Seats is < 1 or > 50) errors.Add("Seats must be 1 to 50.");
        if (req.Area?.Trim().Length > 30) errors.Add("Keep the area name to 30 characters.");
        return errors.Count > 0 ? Results.ValidationProblem(new Dictionary<string, string[]> { ["table"] = errors.ToArray() }) : null;
    }

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static IResult Wrong(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["bills"] = [message] });
}
