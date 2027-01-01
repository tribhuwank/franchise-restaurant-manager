using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record PaymentDto(int Id, string Method, decimal Amount, string Currency, string Status, string? CheckoutUrl, string? QrImageUrl,
    string? TransactionId, string? Error, DateTimeOffset CreatedAt, DateTimeOffset? PaidAt);

/// <summary>Takes an order from "awaiting payment" to paid (and on to the kitchen), or to cancelled.</summary>
public sealed class PaymentService(AppDb db, IEnumerable<IPaymentGateway> gateways, IHubContext<KitchenHub> hub, TimeProvider clock, ILogger<PaymentService> log,
    ISmsSender sms, IConfiguration cfg, Settings settings, Platform.AlertSender alerts)
{
    public Settings Settings => settings;
    public static readonly string[] Immediate = ["Cash", "Card"];
    public static bool IsImmediate(string method) => Immediate.Contains(method);

    public static PaymentDto ToDto(Payment p) => new(p.Id, p.Method, p.Amount, p.Currency, p.Status.ToString(), p.CheckoutUrl, p.QrImageUrl,
        p.TransactionId, p.LastError, p.CreatedAt, p.PaidAt);

    public IPaymentGateway? Gateway(string method) => gateways.FirstOrDefault(g => g.Method == method);
    public T Gateway<T>() where T : IPaymentGateway => gateways.OfType<T>().Single();

    /// <summary>Starts a wallet or UPI payment for an order. A provider error leaves a failed attempt the cashier can see.</summary>
    public async Task<Payment> StartAsync(Order order, Outlet outlet, string method, CancellationToken ct = default)
    {
        var p = new Payment { OrderId = order.Id, OutletId = order.OutletId, Method = method, Amount = order.Total + order.Tip, Currency = order.Currency,
            Status = PaymentStatus.Pending, CreatedAt = clock.GetUtcNow() };
        db.Payments.Add(p);
        await db.SaveChangesAsync(ct);
        var g = Gateway(method);
        try
        {
            if (g is null || !g.IsConfigured) throw new PaymentException($"{method} isn't set up yet. Take this one in cash or card.");
            var started = await g.StartAsync(p, outlet, order, ct);
            p.ProviderReference = started.ProviderReference;
            p.CheckoutUrl = started.CheckoutUrl;
            p.QrImageUrl = started.QrImageUrl;
        }
        catch (Exception e) when (e is PaymentException or HttpRequestException or TaskCanceledException)
        {
            log.LogWarning(e, "Could not start {Method} payment {PaymentId}", method, p.Id);
            p.Status = PaymentStatus.Failed;
            p.LastError = e is PaymentException ? e.Message : $"Couldn't reach {method}. Try again, or take cash or card.";
        }
        await db.SaveChangesAsync(ct);
        return p;
    }

    /// <summary>Asks the provider about a payment and records the answer. One we cancelled is asked about too, since the customer may have paid it at the last moment.</summary>
    public async Task<Payment> CheckAsync(Payment p, CancellationToken ct = default)
    {
        if (p.Status is not (PaymentStatus.Pending or PaymentStatus.Cancelled) || p.ProviderReference is null) return p;
        var g = Gateway(p.Method);
        if (g is null) return p;
        CheckResult r;
        try { r = await g.CheckAsync(p, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            p.LastError = $"Couldn't reach {p.Method} to check. Trying again.";
            await db.SaveChangesAsync(ct);
            return p;
        }
        await ApplyAsync(p, r, ct);
        return p;
    }

    public async Task ApplyAsync(Payment p, CheckResult r, CancellationToken ct = default)
    {
        // Money can still arrive on a payment that was cancelled here. It must never be lost.
        var late = p.Status == PaymentStatus.Cancelled && r.State == CheckState.Paid;
        if (p.Status != PaymentStatus.Pending && !late) return;
        if (late && await db.Payments.AnyAsync(x => x.OrderId == p.OrderId && x.Id != p.Id && x.Status == PaymentStatus.Paid, ct))
        {
            await PaidTwiceAsync(p, r, ct);
            return;
        }
        switch (r.State)
        {
            case CheckState.Paid:
                p.Status = PaymentStatus.Paid;
                p.PaidAt = clock.GetUtcNow();
                p.TransactionId = r.TransactionId;
                p.LastError = null;
                foreach (var other in await db.Payments.Where(x => x.OrderId == p.OrderId && x.Id != p.Id && x.Status == PaymentStatus.Pending).ToListAsync(ct))
                    other.Status = PaymentStatus.Cancelled;
                await ReleaseToKitchenAsync(p.OrderId, p.Method, ct);
                break;
            case CheckState.Failed:
                p.Status = PaymentStatus.Failed;
                p.LastError = r.Detail ?? $"{p.Method} payment failed.";
                break;
            default:
                p.LastError = null;
                break;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The order was already settled another way, so this money belongs to the customer. The sale stays as it is and the managers are told once.</summary>
    async Task PaidTwiceAsync(Payment p, CheckResult r, CancellationToken ct)
    {
        if (p.TransactionId is not null) return;
        p.TransactionId = r.TransactionId ?? "unknown";
        p.LastError = $"The customer paid twice: this {p.Method} payment came in after the order was settled. Send it back from your {p.Method} account.";
        await db.SaveChangesAsync(ct);
        var number = await db.Orders.IgnoreQueryFilters().Where(o => o.Id == p.OrderId).Select(o => o.Number).SingleAsync(ct);
        log.LogWarning("Payment {PaymentId} arrived after order {OrderId} was settled another way", p.Id, p.OrderId);
        await alerts.ManagersAsync(p.OutletId, $"Order #{number} was paid twice",
            $"{p.Currency} {p.Amount:0.##} by {p.Method} (transaction {p.TransactionId}) came in after the order was settled. Send it back to the customer from your {p.Method} account.", "/orders", ct);
    }

    /// <summary>Takes cash or a card instead (or first). Any wallet attempt still open is cancelled.</summary>
    public async Task<Payment> SettleAsync(Order order, string method, string? reference, CancellationToken ct = default)
    {
        foreach (var open in await db.Payments.Where(x => x.OrderId == order.Id && x.Status == PaymentStatus.Pending).ToListAsync(ct))
            open.Status = PaymentStatus.Cancelled;
        var now = clock.GetUtcNow();
        var p = new Payment { OrderId = order.Id, OutletId = order.OutletId, Method = method, Amount = order.Total + order.Tip, Currency = order.Currency,
            Status = PaymentStatus.Paid, CreatedAt = now, PaidAt = now, TransactionId = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim() };
        db.Payments.Add(p);
        await db.SaveChangesAsync(ct);
        await ReleaseToKitchenAsync(order.Id, method, ct);
        await db.SaveChangesAsync(ct);
        return p;
    }

    async Task ReleaseToKitchenAsync(int orderId, string method, CancellationToken ct)
    {
        var order = await db.Orders.IgnoreQueryFilters().Include(o => o.Lines).Include(o => o.Payments).SingleAsync(o => o.Id == orderId, ct);
        if (order.Status != OrderStatus.AwaitingPayment) return;
        // A gift card bought online: the money is in, so issue the card.
        if (order.Kind == OrderKind.GiftCardSale)
        {
            order.Status = OrderStatus.Served;
            order.PaymentMethod = method;
            order.UpdatedAt = clock.GetUtcNow();
            await GiftCards.IssuePurchaseAsync(db, sms, cfg, settings, order, method, clock.GetUtcNow(), ct);
            return;
        }
        // A table's bill has nothing left to cook: paying it settles it.
        order.Status = order.Kind == OrderKind.TabBill ? OrderStatus.Served : OrderStatus.New;
        order.PaymentMethod = method;
        order.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await Loyalty.EarnAsync(db, settings, order, clock.GetUtcNow(), ct);
        if (order.TabId is int tabId) await Tables.CloseIfSettledAsync(db, tabId, clock.GetUtcNow(), ct);
        await hub.Clients.Group(KitchenHub.Group(order.OutletId)).SendAsync("orderChanged", Orders.ToDto(order), ct);
    }

    /// <summary>Cancels an order: open payments are cancelled and its ingredients go back into stock. A second cancel of the same order does nothing.</summary>
    public async Task CancelAsync(Order order, CancellationToken ct = default)
    {
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await MenuSupply.StockCounts.LockAsync(db, order.OutletId);
            if (await db.Orders.IgnoreQueryFilters().AnyAsync(o => o.Id == order.Id && o.Status == OrderStatus.Cancelled, ct)) return;
            foreach (var open in await db.Payments.Where(x => x.OrderId == order.Id && x.Status == PaymentStatus.Pending).ToListAsync(ct))
                open.Status = PaymentStatus.Cancelled;
            // A table's bill took nothing from stock (its rounds did), so nothing goes back.
            if (order.Kind != OrderKind.TabBill) await MenuSupply.StockCounts.PutBackAsync(db, order.OutletId, order.Lines.Select(l => (l.MenuItemId, l.Quantity)), ct);
            order.Status = OrderStatus.Cancelled;
            order.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        // Points spent on it go back to the member, and any it earned are taken back.
        await Loyalty.ReverseAsync(db, order, 0, 0, all: true, clock.GetUtcNow(), ct);
        await hub.Clients.Group(KitchenHub.Group(order.OutletId)).SendAsync("orderChanged", Orders.ToDto(order), ct);
    }
}
