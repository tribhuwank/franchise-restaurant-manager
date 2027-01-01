using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.MenuSupply;
using Franchise.Api.Modules.Selling;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public record EngineeredDish(int Id, string Name, string Category, int Sold, decimal Price, decimal NetPrice, decimal PlateCost, decimal Profit, double? FoodCostPercent,
    decimal TotalProfit, double Popularity, string Class, bool CostComplete, IReadOnlyList<string> Spiked, string Advice);
public record MenuEngineering(string Currency, int Days, decimal AverageProfit, double PopularityLine, IReadOnlyList<EngineeredDish> Dishes, IReadOnlyList<PriceSpike> Spikes);

public record ZTax(string Name, decimal Rate, decimal Taxable, decimal Tax, decimal CollectedByApps);
public record ZChannel(string Channel, int Orders, decimal Gross, decimal Commission, decimal CommissionTax, decimal TaxKeptByApp, decimal ExpectedPayout);
public record ZReport(DateOnly Date, string Outlet, string Currency, int Bills, int Covers, decimal Gross, decimal Discounts, decimal NetSales, decimal Tips,
    decimal Refunds, int Voids, decimal VoidAmount, ZTax Tax, IReadOnlyList<PosMethod> Methods, IReadOnlyList<ZChannel> Channels,
    IReadOnlyList<TillDto> Drawers, decimal PettyCashOut, decimal PettyCashIn, decimal? CashOverShort, DateTimeOffset PrintedAt);

/// <param name="CountDifference">Stock counted as missing less stock found, at cost. Below zero when more was found.</param>
public record PrimeDay(DateOnly Date, decimal Revenue, decimal FoodCost, decimal Waste, decimal CountDifference, decimal Labour, double? PrimePercent);
public record PrimeCost(string Currency, int Days, decimal Revenue, decimal FoodCost, decimal Waste, decimal CountDifference, decimal Labour, decimal Prime, double? PrimePercent,
    double? FoodPercent, double? LabourPercent, string Band, double Low, double High, int UnpricedDishes, IReadOnlyList<PrimeDay> Daily, string Note);

/// <summary>
/// An outlet's money views for the manager: menu engineering (what each dish earns and how often it sells), the end-of-day Z-report
/// with tax, delivery-app commissions and petty cash, and prime cost (food plus labour) against the 55 to 65% of sales benchmark.
/// </summary>
public static class OutletMoney
{
    public const double PrimeLow = 55, PrimeHigh = 65;

    static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Menu engineering classes: popular (sells at least 70% of a fair share) by profitable (earns at least the average profit per plate).</summary>
    public static string Classify(bool popular, bool profitable) => (popular, profitable) switch
    {
        (true, true) => "Star",
        (true, false) => "Plowhorse",
        (false, true) => "Puzzle",
        _ => "Dog",
    };

    static string Advice(string cls) => cls switch
    {
        "Star" => "Keep it as it is and keep it on top of the menu.",
        "Plowhorse" => "Sells well but earns little: raise the price a little or make the portion cheaper to make.",
        "Puzzle" => "Earns well but few order it: give it a better spot, a photo, or have staff suggest it.",
        _ => "Sells little and earns little: rework it or take it off.",
    };

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Outlet money").ForOutlet(Roles.Manager);

        g.In(Part.Stock).MapGet("/menu-engineering", async (int outletId, int? days, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var span = Math.Clamp(days ?? 28, 7, 180);
            var now = clock.GetUtcNow();
            var since = now.AddDays(-span);
            var costing = await Costing.BuildAsync(db, o.CountryCode, Costing.DefaultTarget);
            var sold = await (from l in db.OrderLines join x in db.Orders on l.OrderId equals x.Id
                    where x.OutletId == outletId && x.CreatedAt >= since && x.Kind != OrderKind.TabBill
                        && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment
                    group l by l.MenuItemId into s select new { Id = s.Key, Qty = s.Sum(l => l.Quantity) })
                .ToDictionaryAsync(x => x.Id, x => x.Qty);
            var spikes = await Procurement.SpikesAsync(db, o.CountryCode, now);
            var off = await db.MenuExclusions.Where(x => x.OutletId == outletId).Select(x => x.MenuItemId).ToListAsync();
            var dishes = costing.Dishes.Where(d => d.Active && d.Price is not null && d.NetPrice is > 0 && !off.Contains(d.Id)).ToList();
            var total = dishes.Sum(d => sold.GetValueOrDefault(d.Id));
            // A dish is popular when it sells at least 70% of what an equal share would be.
            var line = dishes.Count == 0 ? 0 : 0.7 / dishes.Count;
            var avgProfit = total == 0 ? 0 : R2(dishes.Sum(d => (d.NetPrice!.Value - d.Cost) * sold.GetValueOrDefault(d.Id)) / total);
            var rows = dishes.Select(d =>
            {
                var n = sold.GetValueOrDefault(d.Id);
                var profit = R2(d.NetPrice!.Value - d.Cost);
                var share = total == 0 ? 0 : (double)n / total;
                var cls = Classify(share >= line && n > 0, profit >= avgProfit);
                var hit = spikes.Where(s => s.Dishes.Contains(d.Name)).Select(s => $"{s.Ingredient} +{s.ChangePercent:0}%").ToList();
                return new EngineeredDish(d.Id, d.Name, d.Category, n, d.Price!.Value, d.NetPrice.Value, d.Cost, profit,
                    d.Unpriced.Count == 0 && d.Lines.Count > 0 ? Math.Round((double)(d.Cost / d.NetPrice.Value) * 100, 1) : null,
                    R2(profit * n), Math.Round(share * 100, 1), cls, d.Unpriced.Count == 0 && d.Lines.Count > 0, hit,
                    hit.Count > 0 ? $"{Advice(cls)} Ingredient prices rose: check the price." : Advice(cls));
            }).OrderByDescending(d => d.TotalProfit).ToList();
            return Results.Ok(new MenuEngineering(costing.Currency, span, avgProfit, Math.Round(line * 100, 1), rows, spikes));
        });

        g.MapGet("/z-report", async (int outletId, DateOnly? date, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var day = date ?? Pos.Today(c, now);
            var (start, end) = Pos.DayBounds(c, day);
            var pos = await Pos.DayAsync(db, o, day);
            var orders = await db.Orders.Where(x => x.OutletId == outletId && x.Kind != OrderKind.TabRound && x.CreatedAt >= start && x.CreatedAt < end
                    && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment)
                .Select(x => new { x.Subtotal, x.Tax, x.Total, x.Tip, x.Discount, x.Channel, x.Commission, x.TaxPaidByPlatform }).ToListAsync();
            var covers = await db.Tabs.Where(t => t.OutletId == outletId && t.OpenedAt >= start && t.OpenedAt < end && t.Status != TabStatus.Cancelled).SumAsync(t => (int?)t.Covers) ?? 0;
            var own = orders.Where(x => !x.TaxPaidByPlatform).ToList();
            var tax = new ZTax(c.TaxName, c.TaxRate, R2(own.Sum(x => x.Total - x.Tax)), R2(own.Sum(x => x.Tax)),
                R2(orders.Where(x => x.TaxPaidByPlatform).Sum(x => x.Tax)));
            var channelRates = await db.Channels.Where(x => x.CountryCode == o.CountryCode).ToDictionaryAsync(x => x.Code, x => x.CommissionTaxRate);
            var channels = orders.Where(x => x.Channel != null).GroupBy(x => x.Channel!).Select(x =>
            {
                var commission = x.Sum(y => y.Commission);
                var commissionTax = R2(commission * channelRates.GetValueOrDefault(x.Key));
                var kept = x.Where(y => y.TaxPaidByPlatform).Sum(y => y.Tax);
                var gross = x.Sum(y => y.Total);
                return new ZChannel(x.Key, x.Count(), gross, commission, commissionTax, kept, R2(gross - commission - commissionTax - kept));
            }).OrderByDescending(x => x.Gross).ToList();

            var sessions = await db.TillSessions.Include(s => s.Movements)
                .Where(s => s.OutletId == outletId && s.OpenedAt < end && (s.ClosedAt == null || s.ClosedAt >= start)).OrderBy(s => s.OpenedAt).ToListAsync();
            var drawers = new List<TillDto>();
            foreach (var s in sessions) drawers.Add(await Pos.BuildAsync(db, s, now));
            var closed = drawers.Where(d => d.Difference is not null).ToList();
            return Results.Ok(new ZReport(day, o.Name, c.Currency, pos.Bills, covers, R2(orders.Sum(x => x.Total) + orders.Sum(x => x.Discount)), pos.Discounts,
                R2(orders.Sum(x => x.Total - x.Tax)), R2(orders.Sum(x => x.Tip)), pos.Refunds, pos.Voids, pos.VoidAmount, tax, pos.Methods, channels, drawers,
                drawers.Sum(d => d.PaidOut), drawers.Sum(d => d.PaidIn), closed.Count == 0 ? null : closed.Sum(d => d.Difference!.Value), now));
        });

        g.In(Part.Stock).MapGet("/prime-cost", async (int outletId, int? days, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
            var span = Math.Clamp(days ?? 7, 1, 90);
            var now = clock.GetUtcNow();
            var today = Pos.Today(c, now);
            var first = today.AddDays(-(span - 1));
            var (start, _) = Pos.DayBounds(c, first);
            DateOnly Local(DateTimeOffset t) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t, tz).DateTime);

            var bills = await db.Orders.Where(x => x.OutletId == outletId && x.Kind != OrderKind.TabRound && x.CreatedAt >= start
                    && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment)
                .Select(x => new { x.CreatedAt, Net = x.Total - x.Tax }).ToListAsync();
            var lines = await (from l in db.OrderLines join x in db.Orders on l.OrderId equals x.Id
                    where x.OutletId == outletId && x.CreatedAt >= start && x.Kind != OrderKind.TabBill
                        && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment
                    select new { x.CreatedAt, l.MenuItemId, l.Quantity }).ToListAsync();
            var costing = await Costing.BuildAsync(db, o.CountryCode, Costing.DefaultTarget);
            var plate = costing.Dishes.ToDictionary(d => d.Id, d => d.Cost);
            var unpriced = costing.Dishes.Count(d => d.Active && (d.Unpriced.Count > 0 || d.Lines.Count == 0) && lines.Any(l => l.MenuItemId == d.Id));
            var waste = await db.Waste.Where(w => w.OutletId == outletId && w.At >= start && w.UndoneAt == null).Select(w => new { w.At, Cost = (w.UnitCost ?? 0) * w.Quantity }).ToListAsync();
            var counts = (await db.StockCounts.Where(StockCounts.IsDifference).Where(x => x.OutletId == outletId && x.At >= start).ToListAsync())
                .Select(x => new { x.At, Cost = (x.OldQuantity - x.NewQuantity) * (x.UnitCost ?? 0) }).ToList();

            // Labour: hourly staff by the hours they clocked; salaried staff at their monthly pay spread over 30 days.
            var staff = await db.Staff.Where(s => s.OutletId == outletId).Select(s => new { s.Id, s.HourlyRate, s.MonthlySalary }).ToListAsync();
            var hourly = staff.Where(s => s.MonthlySalary is null).ToDictionary(s => s.Id, s => s.HourlyRate);
            var ids = hourly.Keys.ToList();
            var shifts = await db.Shifts.Where(s => ids.Contains(s.StaffId) && s.ClockIn >= start).Select(s => new { s.StaffId, s.ClockIn, s.ClockOut }).ToListAsync();
            var salaryPerDay = staff.Where(s => s.MonthlySalary is not null).Sum(s => s.MonthlySalary!.Value) / 30m;

            var daily = Enumerable.Range(0, span).Select(i => first.AddDays(i)).Select(d =>
            {
                var rev = R2(bills.Where(b => Local(b.CreatedAt) == d).Sum(b => b.Net));
                var food = R2(lines.Where(l => Local(l.CreatedAt) == d).Sum(l => plate.GetValueOrDefault(l.MenuItemId) * l.Quantity));
                var w = R2(waste.Where(x => Local(x.At) == d).Sum(x => x.Cost));
                var diff = R2(counts.Where(x => Local(x.At) == d).Sum(x => x.Cost));
                var hours = shifts.Where(s => Local(s.ClockIn) == d)
                    .Sum(s => (decimal)Math.Min(16, ((s.ClockOut ?? (d == today ? now : s.ClockIn.AddHours(8))) - s.ClockIn).TotalHours) * hourly[s.StaffId]);
                var labour = R2(hours + salaryPerDay);
                return new PrimeDay(d, rev, food, w, diff, labour, rev == 0 ? null : Math.Round((double)((food + w + diff + labour) / rev) * 100, 1));
            }).ToList();
            var revenue = daily.Sum(d => d.Revenue);
            var foodCost = daily.Sum(d => d.FoodCost);
            var wasteCost = daily.Sum(d => d.Waste);
            var labourCost = daily.Sum(d => d.Labour);
            var countDifference = daily.Sum(d => d.CountDifference);
            var prime = foodCost + wasteCost + countDifference + labourCost;
            double? Pct(decimal v) => revenue == 0 ? null : Math.Round((double)(v / revenue) * 100, 1);
            var pp = Pct(prime);
            var band = pp is null ? "No sales yet" : pp < PrimeLow ? "Below range" : pp <= PrimeHigh ? "Healthy" : "Too high";
            return Results.Ok(new PrimeCost(c.Currency, span, revenue, foodCost, wasteCost, countDifference, labourCost, prime, pp, Pct(foodCost + wasteCost + countDifference), Pct(labourCost), band,
                PrimeLow, PrimeHigh, unpriced, daily,
                "Food cost is what the dishes sold should cost by their recipes at today's cheapest supplier prices, plus logged waste and what stock counts found missing (less anything found extra). " +
                "Labour is clocked hours at each person's hourly rate, plus monthly salaries spread over 30 days. Sales are before tax."));
        });
    }
}
