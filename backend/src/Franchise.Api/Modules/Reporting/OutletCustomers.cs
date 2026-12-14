using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Growth;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public record OutletCustomerRow(int Id, string Phone, string? Name, int Points, decimal Wallet, int Orders, decimal Spent, DateTimeOffset? LastOrderAt,
    bool MarketingOptIn, int OpenComplaints);
public record RatingRow(int OrderNumber, int Food, int? Rider, string? Comment, string? Customer, DateTimeOffset At);
public record OutletCustomers(string Currency, int Members, int NewThisMonth, int Regulars, int OptedIn, double? FoodStars, double? RiderStars, int Ratings,
    IReadOnlyList<OutletCustomerRow> List, IReadOnlyList<RatingRow> RecentRatings);
public record CustomerOrderRow(int Id, int Number, DateTimeOffset At, string Type, string Status, string Method, decimal Total, string Items, int PointsEarned, int PointsRedeemed);
public record CustomerComplaintRow(string Code, string Category, string Status, DateTimeOffset At, string? Resolution);
public record OutletCustomerProfile(CustomerDto Customer, string Currency, decimal Wallet, int Orders, decimal Spent, decimal AverageBill, string? Favourite,
    DateTimeOffset? FirstOrderAt, IReadOnlyList<CustomerOrderRow> RecentOrders, IReadOnlyList<LoyaltyEntryDto> Points,
    IReadOnlyList<CustomerComplaintRow> Complaints, IReadOnlyList<RatingRow> Ratings);

/// <summary>
/// The outlet's own customers: loyalty members who have ordered there, what they spent, their points and wallet, complaints and ratings.
/// Read-only; points, wallet top-ups and complaints are changed through their own modules.
/// </summary>
public static class OutletCustomersReport
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/customer-book").WithTags("Customers").ForOutlet(Roles.Manager);

        g.MapGet("/", async (int outletId, string? q, string? sort, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var sold = db.Orders.Where(x => x.OutletId == outletId && x.CustomerId != null && x.Kind != OrderKind.TabRound
                && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment);
            var stats = await sold.GroupBy(x => x.CustomerId!.Value)
                .Select(g => new { Id = g.Key, Orders = g.Count(), Spent = g.Sum(x => x.Total), Last = g.Max(x => x.CreatedAt), First = g.Min(x => x.CreatedAt) })
                .ToListAsync();
            var ids = stats.Select(s => s.Id).ToList();
            var customers = await db.Customers.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
            var open = await db.Complaints.Where(c => c.OutletId == outletId && c.Phone != null && c.Status != ComplaintStatus.Resolved)
                .Select(c => c.Phone!).ToListAsync();
            var rows = stats.Where(s => customers.ContainsKey(s.Id)).Select(s =>
            {
                var c = customers[s.Id];
                return new OutletCustomerRow(c.Id, c.Phone, c.Name, c.Points, c.WalletBalance, s.Orders, s.Spent, s.Last, c.MarketingOptIn,
                    open.Count(p => p.EndsWith(c.Phone[^Math.Min(10, c.Phone.Length)..])));
            });
            if (!string.IsNullOrWhiteSpace(q))
            {
                var t = q.Trim();
                rows = rows.Where(r => r.Phone.Contains(t) || (r.Name?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false));
            }
            var list = (sort switch
            {
                "spent" => rows.OrderByDescending(r => r.Spent),
                "orders" => rows.OrderByDescending(r => r.Orders),
                "points" => rows.OrderByDescending(r => r.Points),
                _ => rows.OrderByDescending(r => r.LastOrderAt),
            }).Take(300).ToList();

            var ratings = await db.OrderRatings.Where(r => r.OutletId == outletId && r.At >= now.AddDays(-90)).ToListAsync();
            var recent = await RatingsAsync(db, outletId, null, 12);
            var monthStart = now.AddDays(-30);
            return Results.Ok(new OutletCustomers(Countries.Get(o.CountryCode).Currency, stats.Count, stats.Count(s => s.First >= monthStart),
                stats.Count(s => s.Orders >= 3), customers.Values.Count(c => c.MarketingOptIn),
                ratings.Count == 0 ? null : Math.Round(ratings.Average(r => r.Food), 1),
                ratings.Any(r => r.Rider is not null) ? Math.Round(ratings.Where(r => r.Rider is not null).Average(r => r.Rider!.Value), 1) : null,
                ratings.Count, list, recent));
        });

        g.MapGet("/{customerId:int}", async (int outletId, int customerId, AppDb db, Settings settings) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var c = await db.Customers.FindAsync(customerId);
            if (o is null || c is null || c.CountryCode != o.CountryCode) return Results.NotFound();
            var orders = await db.Orders.Include(x => x.Lines).Where(x => x.OutletId == outletId && x.CustomerId == customerId && x.Kind != OrderKind.TabRound)
                .OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync();
            // Only customers who have ordered here: other outlets' customers stay private to those outlets.
            if (orders.Count == 0) return Results.NotFound();
            var sold = orders.Where(x => x.Status is not (OrderStatus.Cancelled or OrderStatus.AwaitingPayment)).ToList();
            var favourite = sold.SelectMany(x => x.Lines).GroupBy(l => l.Name).OrderByDescending(g => g.Sum(l => l.Quantity)).Select(g => g.Key).FirstOrDefault();
            var points = await db.LoyaltyEntries.Where(e => e.CustomerId == customerId).OrderByDescending(e => e.Id).Take(30)
                .Select(e => new LoyaltyEntryDto(e.Points, e.Reason, e.OrderId, e.CreatedAt)).ToListAsync();
            var tail = c.Phone[^Math.Min(10, c.Phone.Length)..];
            var complaints = await db.Complaints.Where(x => x.OutletId == outletId && x.Phone != null && x.Phone.EndsWith(tail)).OrderByDescending(x => x.CreatedAt).Take(20)
                .Select(x => new CustomerComplaintRow(x.Code, x.Category, x.Status.ToString(), x.CreatedAt, x.Resolution)).ToListAsync();
            var spent = sold.Sum(x => x.Total);
            return Results.Ok(new OutletCustomerProfile(Loyalty.ToDto(c, settings), Countries.Get(o.CountryCode).Currency, c.WalletBalance, sold.Count, spent,
                sold.Count == 0 ? 0 : Math.Round(spent / sold.Count, 2), favourite, sold.Count == 0 ? null : sold.Min(x => x.CreatedAt),
                orders.Take(25).Select(x => new CustomerOrderRow(x.Id, x.Number, x.CreatedAt, x.Type.ToString(), x.Status.ToString(), x.PaymentMethod, x.Total,
                    string.Join(", ", x.Lines.Select(l => $"{l.Quantity} × {l.Name}")), x.PointsEarned, x.PointsRedeemed)).ToList(),
                points, complaints, await RatingsAsync(db, outletId, customerId, 10)));
        });
    }

    static async Task<List<RatingRow>> RatingsAsync(AppDb db, int outletId, int? customerId, int take)
    {
        var q = db.OrderRatings.Where(r => r.OutletId == outletId).Join(db.Orders, r => r.OrderId, x => x.Id, (r, x) => new { r, x });
        if (customerId is int cid) q = q.Where(z => z.x.CustomerId == cid);
        var rows = await q.OrderByDescending(z => z.r.At).Take(take).Select(z => new { z.r, z.x.Number, z.x.ContactName, z.x.CustomerId }).ToListAsync();
        var ids = rows.Where(z => z.CustomerId != null).Select(z => z.CustomerId!.Value).Distinct().ToList();
        var names = await db.Customers.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        return rows.Select(z => new RatingRow(z.Number, z.r.Food, z.r.Rider, z.r.Comment,
            z.ContactName ?? (z.CustomerId is int i ? names.GetValueOrDefault(i) : null), z.r.At)).ToList();
    }
}
