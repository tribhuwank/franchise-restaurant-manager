using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public record OutletDayDto(int OutletId, string Outlet, string CountryCode, string Currency, decimal Sales, decimal SalesInr, int Orders,
    decimal Target, decimal TargetInr, int LowStockLines, int StaffOnShift);
public record FranchiseDayDto(DateOnly Date, string ReportingCurrency, decimal SalesInr, decimal TargetInr, int Orders, IReadOnlyList<OutletDayDto> Outlets);

public static class Reports
{
    // Each outlet's business day runs on its own local clock.
    static TimeZoneInfo Zone(string country) => TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(country).TimeZone);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports/today", async (AppDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var outlets = await db.Outlets.OrderBy(o => o.Id).ToListAsync();
            var rows = new List<OutletDayDto>();
            foreach (var o in outlets)
            {
                var c = Countries.Get(o.CountryCode);
                var local = TimeZoneInfo.ConvertTime(now, Zone(o.CountryCode));
                var start = new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
                var day = db.Orders.Where(x => x.OutletId == o.Id && x.CreatedAt >= start && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment
                    && x.Kind != OrderKind.TabRound);
                // Money given back today on orders that still stand comes off today's sales.
                var refunded = await db.Refunds.Where(r => r.OutletId == o.Id && r.CreatedAt >= start && r.Status != RefundStatus.Failed
                    && db.Orders.Any(x => x.Id == r.OrderId && x.Status != OrderStatus.Cancelled)).SumAsync(r => (decimal?)r.Amount) ?? 0;
                var sales = (await day.SumAsync(x => (decimal?)x.Total) ?? 0) - refunded;
                var count = await day.CountAsync();
                var low = await db.StockLevels.CountAsync(s => s.OutletId == o.Id && s.ParLevel > 0 && s.Quantity <= (s.ReorderAt ?? s.ParLevel * 0.4m));
                var on = await db.Shifts.CountAsync(x => x.ClockOut == null && db.Staff.Any(s => s.Id == x.StaffId && s.OutletId == o.Id));
                rows.Add(new OutletDayDto(o.Id, o.Name, o.CountryCode, c.Currency, sales, Billing.ToInr(c, sales), count,
                    o.DailyTarget, Billing.ToInr(c, o.DailyTarget), low, on));
            }
            return new FranchiseDayDto(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone("IN")).Date), "INR",
                rows.Sum(r => r.SalesInr), rows.Sum(r => r.TargetInr), rows.Sum(r => r.Orders), rows);
        }).WithTags("Reports").RequireAuthorization(Access.HeadOfficePolicy);
    }
}
