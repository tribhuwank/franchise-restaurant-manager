using System.Net;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record RetryPayment(string Method);
public record SettlePayment(string Method, string? Reference);

public static class PaymentEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/orders/{orderId:int}").WithTags("Payments").ForOutlet(Roles.Manager, Roles.Cashier);

        static Task<Order?> Load(AppDb db, int outletId, int orderId) =>
            db.Orders.Include(o => o.Lines).Include(o => o.Payments).SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);

        // The POS calls this every few seconds while the customer pays.
        g.MapPost("/payment/check", async (int outletId, int orderId, AppDb db, PaymentService svc) =>
        {
            var order = await Load(db, outletId, orderId);
            if (order is null) return Results.NotFound();
            var latest = order.Payments.OrderByDescending(p => p.Id).FirstOrDefault();
            if (latest is not null) await svc.CheckAsync(latest);
            return Results.Ok(Orders.ToDto((await Load(db, outletId, orderId))!));
        });

        // Try a wallet or UPI again, the same one or another, after a failure.
        g.MapPost("/payment/retry", async (int outletId, int orderId, RetryPayment req, AppDb db, PaymentService svc) =>
        {
            var order = await Load(db, outletId, orderId);
            if (order is null) return Results.NotFound();
            if (order.Status != OrderStatus.AwaitingPayment) return Results.Conflict("This order isn't waiting for payment.");
            var outlet = (await db.Outlets.FindAsync(outletId))!;
            if (PaymentService.IsImmediate(req.Method) || !Countries.Get(outlet.CountryCode).PaymentMethods.Contains(req.Method))
                return Results.BadRequest($"{req.Method} can't be started here.");
            // The customer may have paid the first try a moment ago; asking for the money again would take it twice.
            var open = order.Payments.Where(p => p.Status == PaymentStatus.Pending).ToList();
            foreach (var p in open) await svc.CheckAsync(p);
            if (open.Any(p => p.Status == PaymentStatus.Paid)) return Results.Ok(Orders.ToDto((await Load(db, outletId, orderId))!));
            foreach (var p in open) p.Status = PaymentStatus.Cancelled;
            await db.SaveChangesAsync();
            await svc.StartAsync(order, outlet, req.Method);
            return Results.Ok(Orders.ToDto((await Load(db, outletId, orderId))!));
        });

        // Cash or card instead of a wallet that failed or that the customer doesn't want to use.
        g.MapPost("/payment/settle", async (int outletId, int orderId, SettlePayment req, AppDb db, PaymentService svc) =>
        {
            if (!PaymentService.IsImmediate(req.Method) && req.Method != OwnQr.Method) return Results.BadRequest("Settle with Cash, Card or QR.");
            if (req.Method == OwnQr.Method && await OwnQr.ProblemAsync(db, (await db.Outlets.FindAsync(outletId))!, req.Reference) is { } qrProblem) return Results.BadRequest(qrProblem);
            var order = await Load(db, outletId, orderId);
            if (order is null) return Results.NotFound();
            if (order.Status != OrderStatus.AwaitingPayment) return Results.Conflict("This order isn't waiting for payment.");
            // A wallet payment might have gone through a moment ago; check before taking money twice.
            var open = order.Payments.Where(p => p.Status == PaymentStatus.Pending).ToList();
            foreach (var p in open) await svc.CheckAsync(p);
            if (open.Any(p => p.Status == PaymentStatus.Paid)) return Results.Conflict("The wallet payment just went through. Don't take cash.");
            await svc.SettleAsync(order, req.Method, req.Method == OwnQr.Method ? OwnQr.CleanReference(req.Reference) : req.Reference);
            return Results.Ok(Orders.ToDto((await Load(db, outletId, orderId))!));
        });

        // Cashiers can cancel an unpaid order; once it's paid and in the kitchen only a manager can.
        g.MapPost("/cancel", async (int outletId, int orderId, HttpContext http, AppDb db, PaymentService svc, RefundService refunds) =>
        {
            var order = await Load(db, outletId, orderId);
            if (order is null) return Results.NotFound();
            http.AuditNote($"#{order.Number} {order.Total} {order.Currency}, was {order.Status}");
            if (order.Kind == OrderKind.TabRound)
            {
                // A round hasn't been paid for yet, so cancelling it just takes it off the table's bill.
                if (!http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
                if (order.Status != OrderStatus.New) return Results.Conflict($"This round is already {order.Status}.");
                if (await db.Orders.AnyAsync(b => b.TabId == order.TabId && b.Kind == OrderKind.TabBill && b.Status != OrderStatus.Cancelled))
                    return Results.Conflict("This table has already been billed. Cancel the bill first.");
                await svc.CancelAsync(order);
                db.ChangeTracker.Clear();
                return Results.Ok(Orders.ToDto((await Load(db, outletId, orderId))!));
            }
            var unpaid = order.Status == OrderStatus.AwaitingPayment;
            if (!unpaid && order.Status != OrderStatus.New) return Results.Conflict($"Order is already {order.Status}.");
            if (!unpaid && !http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
            if (unpaid)
            {
                foreach (var p in order.Payments.Where(p => p.Status == PaymentStatus.Pending).ToList()) await svc.CheckAsync(p);
                if (order.Payments.Any(p => p.Status == PaymentStatus.Paid)) return Results.Conflict("The payment just went through, so the order went to the kitchen.");
            }
            if (unpaid) await svc.CancelAsync(order);
            else
            {
                // A paid order is cancelled by refunding it in full, so the money given back is on record.
                try { await refunds.RefundAsync(order, null, "Order cancelled", http.User.UserId()); }
                catch (RefundException e) { return Results.Problem(e.Message, statusCode: e.Status); }
            }
            db.ChangeTracker.Clear();
            return Results.Ok(Orders.ToDto((await Load(db, outletId, orderId))!));
        });

        MapCustomerPages(app);
    }

    /// <summary>Pages the customer's phone opens from the QR code, and the pages providers send them back to. No sign-in.</summary>
    static void MapCustomerPages(IEndpointRouteBuilder app)
    {
        var pay = app.MapGroup("/pay").ExcludeFromDescription().AllowAnonymous();

        pay.MapGet("/esewa/{publicId:guid}", async (Guid publicId, AppDb db, PaymentService svc, PaymentOptions options) =>
        {
            var p = await db.Payments.IgnoreQueryFilters().Include(x => x.Order).SingleOrDefaultAsync(x => x.PublicId == publicId && x.Method == "eSewa");
            if (p is null || p.Status != PaymentStatus.Pending) return Page("This payment link has closed", "Ask the cashier for a new one.");
            var esewa = svc.Gateway<EsewaGateway>();
            var fields = string.Join("", esewa.FormFields(p, p.Order!).Select(f => $"<input type=\"hidden\" name=\"{Enc(f.Key)}\" value=\"{Enc(f.Value)}\">"));
            return Results.Content($$"""
                <!DOCTYPE html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Pay with eSewa</title></head>
                <body style="font:18px system-ui;text-align:center;padding:40px 16px">
                <form id="f" method="POST" action="{{Enc(options.Esewa.FormUrl)}}">{{fields}}
                <p>{{Enc(p.Currency)}} {{p.Amount:0.00}}</p><button style="font-size:18px;padding:12px 24px">Pay with eSewa</button></form>
                <script>document.getElementById('f').submit()</script></body></html>
                """, "text/html");
        });

        pay.MapGet("/esewa/return", async (string data, AppDb db, PaymentService svc, IConfiguration cfg) =>
        {
            var r = svc.Gateway<EsewaGateway>().ReadReturn(data);
            if (r is null || !Guid.TryParse(r.TransactionUuid, out _)) return Page("We couldn't confirm this payment", "Show this screen to the cashier.");
            var p = await db.Payments.IgnoreQueryFilters().Include(x => x.Order).SingleOrDefaultAsync(x => x.ProviderReference == r.TransactionUuid && x.Method == "eSewa");
            if (p is null) return Page("We couldn't find this payment", "Show this screen to the cashier.");
            if (r.Status == "COMPLETE" && decimal.TryParse(r.TotalAmount.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture, out var paid) && paid == p.Amount)
                await svc.ApplyAsync(p, new CheckResult(CheckState.Paid, r.TransactionCode));
            else await svc.CheckAsync(p);
            return Finished(p, cfg);
        });

        pay.MapGet("/esewa/failed/{publicId:guid}", () => Page("Payment not finished", "Nothing was charged. Ask the cashier to try again or pay another way."));

        pay.MapGet("/khalti/return", async (string? pidx, AppDb db, PaymentService svc, IConfiguration cfg) =>
        {
            var p = pidx is null ? null : await db.Payments.IgnoreQueryFilters().Include(x => x.Order).SingleOrDefaultAsync(x => x.ProviderReference == pidx && x.Method == "Khalti");
            if (p is null) return Page("We couldn't find this payment", "Show this screen to the cashier.");
            await svc.CheckAsync(p); // Never trust the return link alone: ask Khalti.
            return Finished(p, cfg);
        });

        pay.MapGet("/fonepay/{publicId:guid}", async (Guid publicId, AppDb db, PaymentService svc, TimeProvider clock) =>
        {
            var p = await db.Payments.IgnoreQueryFilters().Include(x => x.Order).SingleOrDefaultAsync(x => x.PublicId == publicId && x.Method == "Fonepay");
            if (p is null || p.Status != PaymentStatus.Pending) return Page("This payment link has closed", "Ask the cashier for a new one.");
            return Results.Redirect(svc.Gateway<FonepayGateway>().RedirectUrl(p, p.Order!, clock.GetUtcNow()));
        });

        pay.MapGet("/fonepay/return", async (HttpContext http, AppDb db, PaymentService svc, IConfiguration cfg) =>
        {
            var r = svc.Gateway<FonepayGateway>().ReadReturn(k => http.Request.Query[k].FirstOrDefault());
            if (r is null) return Page("We couldn't confirm this payment", "Show this screen to the cashier.");
            var p = await db.Payments.IgnoreQueryFilters().Include(x => x.Order).SingleOrDefaultAsync(x => x.ProviderReference == r.Prn && x.Method == "Fonepay");
            if (p is null) return Page("We couldn't find this payment", "Show this screen to the cashier.");
            var ok = r.Success && decimal.TryParse(r.PaidAmount, System.Globalization.CultureInfo.InvariantCulture, out var paid) && paid == p.Amount;
            await svc.ApplyAsync(p, ok ? new CheckResult(CheckState.Paid, r.TransactionId) : new CheckResult(CheckState.Failed, Detail: "Fonepay payment failed."));
            return Finished(p, cfg);
        });
    }

    static string Enc(string s) => WebUtility.HtmlEncode(s);

    /// <summary>Where the provider sends the customer back: website orders go to their tracking page, till orders get a short page.</summary>
    static IResult Finished(Payment p, IConfiguration cfg)
    {
        var site = Hosting.CurrentRestaurant.SiteUrl(cfg, "");
        if (p.Order is { Kind: OrderKind.GiftCardSale, TrackingCode: { } gift } && !string.IsNullOrWhiteSpace(site))
            return Results.Redirect($"{site.TrimEnd('/')}/gifts/bought/{gift}");
        if (p.Order?.TrackingCode is { } code && !string.IsNullOrWhiteSpace(site))
            return Results.Redirect($"{site.TrimEnd('/')}/track/{code}");
        if (p.Status == PaymentStatus.Paid && p.Order?.Status == OrderStatus.Cancelled) return Page("This order was cancelled", "Your payment came in after that, so the restaurant will send it back. Show this screen to the cashier.");
        if (p.Status == PaymentStatus.Cancelled && p.TransactionId is not null) return Page("This order was already paid", "You paid twice, so the restaurant will send this payment back. Show this screen to the cashier.");
        return p.Status == PaymentStatus.Paid ? Page("Paid, thank you", "Your order is with the kitchen.") : Page("Payment not finished", "Ask the cashier for help.");
    }

    static IResult Page(string title, string text) => Results.Content($"""
        <!DOCTYPE html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{Enc(title)}</title></head>
        <body style="font:18px/1.5 system-ui;text-align:center;padding:48px 16px"><h1 style="font-size:26px">{Enc(title)}</h1><p>{Enc(text)}</p></body></html>
        """, "text/html");
}
