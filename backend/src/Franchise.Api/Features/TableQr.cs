using System.Security.Claims;
using System.Security.Cryptography;
using Franchise.Api.Alerts;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Payments;
using Franchise.Api.Realtime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record QrRound(int Number, string Status, DateTimeOffset At, IReadOnlyList<OrderLineDto> Lines);
public record QrBill(int Number, string Status, decimal Total, TrackPayment? Payment);
public record QrTable(string Outlet, string City, string Table, string Currency, string TaxMode, decimal TaxRate, string TaxName, bool Open, bool Ordering,
    string? Closed, IReadOnlyList<ShopMenuItem> Menu, IReadOnlyList<QrRound> Rounds, IReadOnlyList<OrderLineDto> ToPay, decimal Subtotal, decimal Tax, decimal Total,
    IReadOnlyList<QrBill> Bills, IReadOnlyList<string> PayMethods, string? Call);
public record QrOrder(List<OrderLineRequest> Lines, Guid? ClientOrderId);
/// <param name="Phone">With method "Wallet": the member's mobile number, and the <paramref name="Code"/> texted to it.</param>
public record QrPay(string Method, string? Phone = null, string? Code = null);
public record QrWalletCode(string Phone);
public record QrCall(string Kind);
public record TableQrDto(int TableId, string Table, string? Area, string Url, bool Active);
public record SetQrOrdering(bool On);

/// <summary>
/// Ordering from the table: each table's QR code opens a page where seated guests add rounds to the table's open bill,
/// call staff, and pay the bill with a wallet. Ordering works only while staff have the table open, so a photo of the
/// code can't send food to an empty table.
/// </summary>
public static class TableQr
{
    const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";
    public const int MaxItemsPerRound = 30;
    static readonly TimeSpan CallGap = TimeSpan.FromMinutes(1);

    public static string NewToken() => string.Create(16, 0, (span, _) => { for (var i = 0; i < span.Length; i++) span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]; });

    public static string Url(IConfiguration cfg, string token) => $"{(cfg["Shop:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/')}/t/{token}";

    static async Task<(DiningTable? Table, Outlet? Outlet, TableTab? Tab)> FindAsync(AppDb db, string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length != 16) return (null, null, null);
        var t = await db.Tables.SingleOrDefaultAsync(x => x.QrToken == token && x.Active);
        if (t is null) return (null, null, null);
        var o = await db.Outlets.FindAsync(t.OutletId);
        var tab = await db.Tabs.Where(x => x.TableId == t.Id && x.Status == TabStatus.Open).OrderByDescending(x => x.Id).FirstOrDefaultAsync();
        return (t, o, tab);
    }

    static async Task<QrTable> BuildAsync(AppDb db, DiningTable t, Outlet o, TableTab? tab)
    {
        var c = Countries.Get(o.CountryCode);
        var rounds = new List<QrRound>();
        var toPay = new List<OrderLineDto>();
        var bills = new List<QrBill>();
        if (tab is not null)
        {
            var (remaining, orders) = await Tables.RemainingAsync(db, tab.Id);
            rounds = orders.Where(x => x.Kind == OrderKind.TabRound).Select(x => new QrRound(x.Number, x.Status.ToString(), x.CreatedAt,
                x.Lines.Select(l => new OrderLineDto(l.MenuItemId, l.Name, l.Quantity, l.UnitPrice)).ToList())).ToList();
            toPay = remaining.Select(r => new OrderLineDto(r.MenuItemId, r.Name, r.Quantity, r.UnitPrice)).ToList();
            bills = orders.Where(x => x.Kind == OrderKind.TabBill).Select(x =>
            {
                var p = x.Payments.OrderByDescending(p => p.Id).FirstOrDefault();
                return new QrBill(x.Number, x.Status.ToString(), x.Total, p is null ? null : new TrackPayment(p.Method, p.Status.ToString(), p.CheckoutUrl, p.QrImageUrl, p.LastError));
            }).ToList();
        }
        var totals = Billing.Calculate(c, toPay.Sum(l => l.UnitPrice * l.Quantity));
        string? closed = !o.QrOrdering ? "Ordering from the table is off here. Please order with our staff."
            : tab is null ? "Your table isn't open yet. Ask our staff to seat you, then you can order here." : null;
        var call = t.CallAt is { } at && t.CallKind is not null && DateTimeOffset.UtcNow - at < TimeSpan.FromMinutes(30) ? t.CallKind : null;
        return new QrTable(o.Name, o.City, t.Name, c.Currency, c.TaxMode.ToString(), c.TaxRate, c.TaxName, tab is not null, closed is null, closed,
            await Shop.MenuAsync(db, o), rounds, toPay, totals.Subtotal, totals.Tax, totals.Total, bills, [.. Shop.OnlineMethods(c).Where(m => m != "Cash"), .. o.SmsAlerts && !string.IsNullOrEmpty(o.SmsGatewayUrl) ? [Wallets.Method] : Array.Empty<string>()], call);
    }

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["table"] = [message] });

    public static void Map(IEndpointRouteBuilder app)
    {
        // ---- Guests (no sign-in; the QR secret is the key) ----
        var g = app.MapGroup("/api/shop/table/{token}").WithTags("Table QR").AllowAnonymous();

        g.MapGet("/", async (string token, AppDb db) =>
        {
            var (t, o, tab) = await FindAsync(db, token);
            return t is null || o is null ? Results.NotFound() : Results.Ok(await BuildAsync(db, t, o, tab));
        });

        g.MapPost("/order", async (string token, QrOrder req, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock, PaymentService payments, HttpContext http) =>
        {
            var (t, o, tab) = await FindAsync(db, token);
            if (t is null || o is null) return Results.NotFound();
            if (!o.QrOrdering) return Problem("Ordering from the table is off here. Please order with our staff.");
            if (tab is null) return Problem("Your table isn't open yet. Ask our staff to seat you, then you can order here.");
            if (req.Lines is not { Count: > 0 } || req.Lines.Sum(l => l.Quantity) > MaxItemsPerRound || req.Lines.Any(l => l.Quantity is < 1 or > 20))
                return Problem($"Send 1 to {MaxItemsPerRound} items at a time.");
            if ((await Tables.RemainingAsync(db, tab.Id)).Orders.Any(x => x.Kind == OrderKind.TabBill && x.Status == OrderStatus.AwaitingPayment))
                return Problem("Your bill is being paid. Ask our staff if you'd like anything more.");
            // The round is placed as if by the till, with the table's bill as the payment; no offers or staff identity are involved.
            var result = await Orders.PlaceAsync(o.Id, new CreateOrder(OrderType.DineIn, Orders.Tab, req.Lines, ClientOrderId: req.ClientOrderId, TabId: tab.Id),
                db, hub, clock, payments, http);
            return result switch
            {
                Created<OrderDto> or Ok<OrderDto> => Results.Ok(await BuildAsync(db, t, o, tab)),
                _ => result,
            };
        }).RequireRateLimiting(Shop.RateLimit);

        // Paying from a Nepali Grains wallet at the table: the guest asks for a code on their own phone first.
        g.MapPost("/wallet-code", async (string token, QrWalletCode req, AppDb db, ISmsSender sms, TimeProvider clock) =>
        {
            var (t, o, tab) = await FindAsync(db, token);
            if (t is null || o is null) return Results.NotFound();
            if (tab is null) return Problem("There's no open bill on this table.");
            if (!o.SmsAlerts || string.IsNullOrEmpty(o.SmsGatewayUrl)) return Problem("Wallet payments aren't available at this table. Please pay our staff.");
            var phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone);
            if (phone is null) return Problem($"Enter your {Countries.Get(o.CountryCode).Name} mobile number.");
            var c = await db.Customers.SingleOrDefaultAsync(x => x.CountryCode == o.CountryCode && x.Phone == phone);
            // The same answer whether or not the number has a wallet, so the page can't be used to look up members.
            if (c is not null && c.WalletBalance > 0) await Wallets.SendCodeAsync(db, sms, o, c, clock.GetUtcNow());
            return Results.Ok(new WalletCodeSent(true, new string('•', phone.Length - 3) + phone[^3..], Wallets.CodeMinutes));
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapPost("/pay", async (string token, QrPay req, AppDb db, PaymentService payments, TimeProvider clock, HttpContext http) =>
        {
            var (t, o, tab) = await FindAsync(db, token);
            if (t is null || o is null) return Results.NotFound();
            if (tab is null) return Problem("There's no open bill on this table.");
            var c = Countries.Get(o.CountryCode);
            var wallet = req.Method == Wallets.Method && o.SmsAlerts && !string.IsNullOrEmpty(o.SmsGatewayUrl);
            if (!wallet && (!Shop.OnlineMethods(c).Contains(req.Method) || req.Method == "Cash")) return Problem($"Pay with {string.Join(", ", Shop.OnlineMethods(c).Where(m => m != "Cash"))}, or pay our staff.");
            var (remaining, orders) = await Tables.RemainingAsync(db, tab.Id);
            if (orders.Any(x => x.Kind == OrderKind.TabBill && x.Status == OrderStatus.AwaitingPayment)) return Results.Ok(await BuildAsync(db, t, o, tab));
            if (remaining.Count == 0) return Problem("Nothing is left to pay.");
            var bill = wallet ? new BillRequest(req.Method, CustomerPhone: req.Phone, WalletCode: req.Code) : new BillRequest(req.Method);
            var result = await Tables.BillAsync(o.Id, tab.Id, new CreateBills([bill]), db, payments, clock, new ClaimsPrincipal(new ClaimsIdentity()), Wallets.CashbackPercent(http));
            if (result is not Ok<TabDto>) return result;
            db.ChangeTracker.Clear();
            return Results.Ok(await BuildAsync(db, (await db.Tables.FindAsync(t.Id))!, o, await db.Tabs.FindAsync(tab.Id)));
        }).RequireRateLimiting(Shop.RateLimit);

        // After paying in the wallet app: asks the wallet whether the money arrived.
        g.MapPost("/check", async (string token, AppDb db, PaymentService payments) =>
        {
            var (t, o, tab) = await FindAsync(db, token);
            if (t is null || o is null) return Results.NotFound();
            // A tab closes once paid, so look at the table's most recent tab, open or not.
            var last = tab ?? await db.Tabs.Where(x => x.TableId == t.Id).OrderByDescending(x => x.Id).FirstOrDefaultAsync();
            if (last is not null)
                foreach (var p in await db.Payments.Where(p => p.Status == PaymentStatus.Pending && db.Orders.Any(x => x.Id == p.OrderId && x.TabId == last.Id)).ToListAsync())
                    await payments.CheckAsync(p);
            db.ChangeTracker.Clear();
            var fresh = await db.Tabs.Where(x => x.TableId == t.Id && x.Status == TabStatus.Open).FirstOrDefaultAsync();
            var dto = await BuildAsync(db, t, o, fresh);
            if (fresh is null && last is not null)
            {
                // Show the bill just paid, so the guest sees it went through.
                var paid = await db.Orders.Include(x => x.Payments).Where(x => x.TabId == last.Id && x.Kind == OrderKind.TabBill).ToListAsync();
                dto = dto with { Bills = paid.Select(x => { var p = x.Payments.OrderByDescending(p => p.Id).FirstOrDefault();
                    return new QrBill(x.Number, x.Status.ToString(), x.Total, p is null ? null : new TrackPayment(p.Method, p.Status.ToString(), null, null, p.LastError)); }).ToList() };
            }
            return Results.Ok(dto);
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapPost("/call", async (string token, QrCall req, AppDb db, IPushSender push, TimeProvider clock) =>
        {
            var (t, o, tab) = await FindAsync(db, token);
            if (t is null || o is null) return Results.NotFound();
            if (req.Kind is not ("waiter" or "bill")) return Problem("Ask for staff or for the bill.");
            if (tab is null) return Problem("Your table isn't open yet. Please wave to our staff.");
            var now = clock.GetUtcNow();
            if (t.CallAt is { } last && now - last < CallGap) return Results.Ok(await BuildAsync(db, t, o, tab));
            t.CallKind = req.Kind;
            t.CallAt = now;
            await db.SaveChangesAsync();
            var ids = await db.Users.Where(u => u.OutletId == o.Id && u.Active && (u.Role == Roles.Manager || u.Role == Roles.Cashier)).Select(u => u.Id).ToListAsync();
            var devices = await db.PushDevices.Where(d => ids.Contains(d.UserId)).ToListAsync();
            if (devices.Count > 0)
            {
                var text = req.Kind == "bill" ? $"{t.Name} would like the bill." : $"{t.Name} is asking for staff.";
                var results = await push.SendAsync(devices.Select(d => d.Token).ToList(), t.Name, text, "/tables", default);
                for (var i = 0; i < devices.Count && i < results.Count; i++)
                {
                    db.AlertLogs.Add(new AlertLog { OutletId = o.Id, At = now, Channel = "push", To = "Staff phones", Text = text, Sent = results[i].Sent, Error = results[i].Error });
                    if (results[i].Gone) db.PushDevices.Remove(devices[i]);
                }
                await db.SaveChangesAsync();
            }
            return Results.Ok(await BuildAsync(db, t, o, tab));
        }).RequireRateLimiting(Shop.RateLimit);

        // ---- Staff ----
        var s = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Table QR").ForOutlet(Roles.Manager, Roles.Cashier);

        // Each table's link for its QR code. Tables without one get one now.
        s.MapGet("/table-qr", async (int outletId, AppDb db, IConfiguration cfg) =>
        {
            var tables = await db.Tables.Where(x => x.OutletId == outletId).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync();
            foreach (var t in tables.Where(t => t.QrToken is null)) t.QrToken = NewToken();
            await db.SaveChangesAsync();
            var o = await db.Outlets.FindAsync(outletId);
            return Results.Ok(new { qrOrdering = o?.QrOrdering ?? false, tables = tables.Select(t => new TableQrDto(t.Id, t.Name, t.Area, Url(cfg, t.QrToken!), t.Active)) });
        }).ForOutlet(Roles.Manager);

        // A new code for one table, for example when a printed code was copied. The old one stops working.
        s.MapPost("/tables/{tableId:int}/qr", async (int outletId, int tableId, AppDb db, IConfiguration cfg) =>
        {
            var t = await db.Tables.SingleOrDefaultAsync(x => x.Id == tableId && x.OutletId == outletId);
            if (t is null) return Results.NotFound();
            t.QrToken = NewToken();
            await db.SaveChangesAsync();
            return Results.Ok(new TableQrDto(t.Id, t.Name, t.Area, Url(cfg, t.QrToken), t.Active));
        }).ForOutlet(Roles.Manager);

        s.MapPut("/qr-ordering", async (int outletId, SetQrOrdering req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            o.QrOrdering = req.On;
            await db.SaveChangesAsync();
            return Results.Ok(new { qrOrdering = o.QrOrdering });
        }).ForOutlet(Roles.Manager);

        s.MapPost("/tables/{tableId:int}/call/done", async (int outletId, int tableId, AppDb db) =>
        {
            var t = await db.Tables.SingleOrDefaultAsync(x => x.Id == tableId && x.OutletId == outletId);
            if (t is null) return Results.NotFound();
            t.CallKind = null;
            t.CallAt = null;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
