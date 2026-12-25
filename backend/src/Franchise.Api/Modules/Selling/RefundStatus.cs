using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <summary>Money coming back to the customer, as they see it on their order.</summary>
/// <param name="Status">Due (the restaurant hasn't started it), Sending, Returned or Failed (the restaurant has to try again).</param>
/// <param name="At">When it was returned; before that, when this step began.</param>
public record TrackRefund(decimal Amount, string Method, string Status, DateTimeOffset At);

/// <summary>How far a refund has really come. The books count it as soon as it's entered; the customer only once the money has left.</summary>
public static class RefundStatusOf
{
    /// <summary>Put back by the app itself the moment the refund is entered.</summary>
    static readonly string[] AtOnce = [Wallets.Method, GiftCards.Method, CreditAccounts.Method, Stays.Method];

    /// <summary>
    /// A person has to send or hand over this money and hasn't said they did: from the outlet's eSewa, Fonepay or bank app for any order,
    /// and by cash or card when the customer follows the order from home. At the counter, cash and card are handed over there and then.
    /// </summary>
    public static bool AwaitsStaff(Refund r, Order o) => r is { Status: RefundStatus.Processed, ByProvider: false, HandedBackAt: null }
        && o.Kind != OrderKind.StayBill && !AtOnce.Contains(r.Method) && (o.TrackingCode is not null || !PaymentService.IsImmediate(r.Method));

    /// <summary>Cash orders count as paid from the start, but a customer who hasn't handed any over has nothing to get back.</summary>
    public static bool MoneyIsIn(string paidBy, Order o, DeliveryJob? job) =>
        paidBy != "Cash" || (job is null ? !o.Online || o.Status == OrderStatus.Served : job is { Status: DeliveryStatus.Delivered, CashCollected: > 0 });

    /// <summary>The customer got no food: cancelled, or it couldn't be delivered.</summary>
    public static bool NoFood(Order o, DeliveryJob? job) => o.Status == OrderStatus.Cancelled || job?.Status == DeliveryStatus.Failed;

    public static DateTimeOffset NoFoodSince(Order o, DeliveryJob? job) => job is { Status: DeliveryStatus.Failed, FinishedAt: { } at } ? at : o.UpdatedAt;

    /// <summary>Everything to tell the customer, oldest first. Expects the order's payments and all its refunds.</summary>
    public static List<TrackRefund> ForCustomer(Order o, DeliveryJob? job, IReadOnlyList<Refund> refunds)
    {
        var paid = o.Payments.Where(p => p.Status == PaymentStatus.Paid).MaxBy(p => p.Id);
        if (paid is null || !MoneyIsIn(paid.Method, o, job)) return [];
        var list = refunds.Where(r => r.Status != RefundStatus.Failed).OrderBy(r => r.Id).Select(r =>
            r.Status == RefundStatus.Pending || AwaitsStaff(r, o)
                ? new TrackRefund(r.Amount, r.Method, "Sending", r.CreatedAt)
                : new TrackRefund(r.Amount, r.Method, "Returned", r.HandedBackAt ?? r.ProcessedAt ?? r.CreatedAt)).ToList();
        var left = paid.Amount - list.Sum(r => r.Amount);
        if (left <= 0) return list;
        // Only the last try matters: an earlier one that failed was put right by the next.
        var failed = refunds.MaxBy(r => r.Id) is { Status: RefundStatus.Failed } f ? f : null;
        if (NoFood(o, job)) list.Add(new(left, failed?.Method ?? paid.Method, failed is null ? "Due" : "Failed", failed?.CreatedAt ?? NoFoodSince(o, job)));
        else if (failed is not null) list.Add(new(Math.Min(left, failed.Amount), failed.Method, "Failed", failed.CreatedAt));
        return list;
    }
}
