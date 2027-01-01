using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public record OutletTodayDto(decimal Sales, int Orders, decimal AverageBill, decimal Target, decimal OfTarget);
public record OutletPeriodDto(OpsPeriod Period, DateOnly From, DateOnly To, int Days, decimal Sales, int Orders, decimal AverageBill,
    decimal Target, decimal OfTarget, decimal? Change, decimal? OrdersChange, IReadOnlyList<SalesReport.OutletDay> Daily);
public record OutletDishDto(string Name, int Quantity, decimal Amount);
public record OutletMethodDto(string Method, int Orders, decimal Amount, decimal Share);
public record OutletLiveDto(int Waiting, int Preparing, int Ready, int OpenTables, int Tables, int Covers, int TableCalls, int BookingsLeft, int DeliveriesOut);
public record OutletStockLineDto(string Ingredient, string Unit, decimal Quantity, decimal ReorderAt, decimal Par, bool Out);
public record OutletStaffDto(string Name, string Role, DateTimeOffset Since);
public record OutletRotaGapDto(string Name, string Role, TimeOnly Start);
public record OutletRoyaltyDto(string Status, decimal Outstanding, decimal PastDue, int? DaysLate, DateOnly? DueBy,
    DateOnly? LatestMonth, decimal LatestTotal, decimal LatestNetSales, decimal RoyaltyRate, decimal MarketingRate, string? Franchisee);
public record OutletAuditDto(DateOnly? Date, string? Name, int? Score, int? PreviousScore, int CriticalFails, bool? Pass, DateOnly? NextDue,
    int DailyDone, int DailyTotal, int OpenActions, int OverdueActions, IReadOnlyList<OutletActionDto> Actions);
public record OutletActionDto(string Text, DateOnly Due, bool Critical, bool Overdue);
public record OutletComplaintDto(int Id, string Name, string Category, string Channel, bool Urgent, string Status, DateTimeOffset CreatedAt, DateTimeOffset DueAt, bool Overdue);
public record OutletRatingDto(decimal? Average, int Count);
public record OutletTaskDto(string Kind, string Tone, string Text);
public record OutletDashboardDto(int OutletId, string Outlet, string City, string CountryCode, string Currency, DateOnly Date, DateTimeOffset At,
    OutletTodayDto Today, OutletPeriodDto Period, IReadOnlyList<OutletDishDto> TopDishes, IReadOnlyList<OutletMethodDto> PaymentMix,
    IReadOnlyList<SalesReport.OutletAmount> Hours, OutletLiveDto Live, int LowStock, IReadOnlyList<OutletStockLineDto> Stock,
    IReadOnlyList<OutletStaffDto> OnShift, int RotaToday, IReadOnlyList<OutletRotaGapDto> NotClockedIn, OutletRoyaltyDto Royalty, OutletAuditDto Audit,
    int OpenComplaints, int OverdueComplaints, IReadOnlyList<OutletComplaintDto> Complaints, OutletRatingDto Rating,
    int EquipmentFaults, int UrgentFaults, IReadOnlyList<OutletTaskDto> Tasks);

/// <summary>
/// One outlet's own dashboard, for its manager (and head office looking at that outlet): today's and the period's sales in the outlet's
/// currency, live orders and tables, stock to reorder, who is working, royalties owed to head office, the latest audit and complaints.
/// </summary>
public static class OutletDashboard
{
    static decimal R(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);
    static decimal Share(decimal part, decimal whole) => whole == 0 ? 0 : Math.Round(part / whole, 4);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/outlets/{outletId:int}/dashboard", async (int outletId, OpsPeriod? period, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            return Results.Ok(await BuildAsync(db, o, period is { } p && Enum.IsDefined(p) ? p : OpsPeriod.Days30, clock.GetUtcNow()));
        }).WithTags("Reports").ForOutlet(Roles.Manager);
    }

    /// <summary>One outlet's dashboard. Callers check who may see it.</summary>
    public static async Task<OutletDashboardDto> BuildAsync(AppDb db, Outlet o, OpsPeriod p, DateTimeOffset now)
    {
        var c = Countries.Get(o.CountryCode);
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone));
        var today = DateOnly.FromDateTime(local.DateTime);
        var dayStart = new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
        var dayEnd = dayStart.AddDays(1);

        // ---- Sales, on the outlet's own calendar and in its own currency.
        var (from, to) = FranchiseOps.Range(p, today);
        var days = to.DayNumber - from.DayNumber + 1;
        var cur = await SalesReport.OutletDetailAsync(db, o, from, to);
        var prev = (await SalesReport.OutletTotalsAsync(db, [o], from.AddDays(-days), from.AddDays(-1)))[0];
        var todayRow = cur.Days.Single(d => d.Day == today);
        var todayDto = new OutletTodayDto(R(todayRow.Net), todayRow.Orders, todayRow.Orders == 0 ? 0 : R(todayRow.Net / todayRow.Orders),
            o.DailyTarget, Share(todayRow.Net, o.DailyTarget));
        var target = o.DailyTarget * days;
        var periodDto = new OutletPeriodDto(p, from, to, days, R(cur.Net), cur.Orders, cur.Orders == 0 ? 0 : R(cur.Net / cur.Orders),
            target, Share(cur.Net, target), FranchiseOps.Growth(cur.Net, prev.Net), FranchiseOps.Growth(cur.Orders, prev.Orders),
            [.. cur.Days.Select(d => d with { Net = R(d.Net) })]);
        var dishes = cur.Items.Take(10).Select(i => new OutletDishDto(i.Name, i.Count, R(i.Amount))).ToList();
        var methodTotal = cur.Methods.Sum(m => m.Amount);
        var mix = cur.Methods.Select(m => new OutletMethodDto(m.Name, m.Count, R(m.Amount), Share(m.Amount, methodTotal))).ToList();

        // ---- Live: open orders (the kitchen works on rounds; bills are only payments), tables, bookings and deliveries.
        var open = await db.Orders.Where(x => x.OutletId == o.Id && x.Kind != OrderKind.TabBill && x.CreatedAt >= now.AddHours(-24)
                && (x.Status == OrderStatus.New || x.Status == OrderStatus.AwaitingPayment || x.Status == OrderStatus.Preparing || x.Status == OrderStatus.Ready))
            .GroupBy(x => x.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        int Open(params OrderStatus[] s) => open.Where(x => s.Contains(x.Key)).Sum(x => x.Count);
        var tables = await db.Tables.Where(t => t.OutletId == o.Id && t.Active).Select(t => new { t.Id, t.CallKind }).ToListAsync();
        var tabs = await db.Tabs.Where(t => t.OutletId == o.Id && t.Status == TabStatus.Open).Select(t => t.Covers).ToListAsync();
        var bookings = await db.Reservations.CountAsync(r => r.OutletId == o.Id && r.Status == BookingStatus.Booked && r.At >= now && r.At < dayEnd);
        var deliveries = await db.Orders.CountAsync(x => x.OutletId == o.Id && x.Type == OrderType.Delivery && x.CreatedAt >= now.AddHours(-24)
            && x.Status == OrderStatus.Ready);
        var live = new OutletLiveDto(Open(OrderStatus.New, OrderStatus.AwaitingPayment), Open(OrderStatus.Preparing), Open(OrderStatus.Ready),
            tabs.Count, tables.Count, tabs.Sum(), tables.Count(t => t.CallKind != null), bookings, deliveries);

        // ---- Stock that has fallen to its reorder point, emptiest first.
        var stock = (await db.StockLevels.Include(s => s.Ingredient).Where(s => s.OutletId == o.Id && s.ParLevel > 0).ToListAsync())
            .Where(s => s.IsLow).OrderBy(s => s.ReorderPoint == 0 ? 0 : s.Quantity / s.ReorderPoint).ThenBy(s => s.Ingredient!.Name)
            .Select(s => new OutletStockLineDto(s.Ingredient!.Name, s.Ingredient.Unit, s.Quantity, s.ReorderPoint, s.ParLevel, s.Quantity <= 0)).ToList();

        // ---- People: who is clocked in, and who the rota expected by now but hasn't clocked in.
        var staff = await db.Staff.Where(s => s.OutletId == o.Id).Select(s => new { s.Id, s.Name, s.Role }).ToListAsync();
        var names = staff.ToDictionary(s => s.Id);
        var shifts = await db.Shifts.Where(s => s.ClockOut == null && db.Staff.Any(x => x.Id == s.StaffId && x.OutletId == o.Id))
            .OrderBy(s => s.ClockIn).Select(s => new { s.StaffId, s.ClockIn }).ToListAsync();
        var onShift = shifts.Where(s => names.ContainsKey(s.StaffId))
            .Select(s => new OutletStaffDto(names[s.StaffId].Name, names[s.StaffId].Role.ToString(), s.ClockIn)).ToList();
        var rota = await db.RotaShifts.Where(r => r.OutletId == o.Id && r.Date == today && r.Published).ToListAsync();
        var clockedToday = await db.Shifts.Where(s => s.ClockIn >= dayStart && db.Staff.Any(x => x.Id == s.StaffId && x.OutletId == o.Id))
            .Select(s => s.StaffId).Distinct().ToListAsync();
        var nowTime = TimeOnly.FromDateTime(local.DateTime);
        var gaps = rota.Where(r => r.Start <= nowTime && r.End > nowTime && !clockedToday.Contains(r.StaffId) && !shifts.Any(s => s.StaffId == r.StaffId)
                && names.ContainsKey(r.StaffId))
            .OrderBy(r => r.Start).Select(r => new OutletRotaGapDto(names[r.StaffId].Name, names[r.StaffId].Role.ToString(), r.Start)).ToList();

        // ---- Royalties this outlet owes head office.
        var agreement = await db.Agreements.FirstOrDefaultAsync(a => a.OutletId == o.Id);
        var statements = await db.RoyaltyStatements.Where(s => s.OutletId == o.Id && s.Status != StatementStatus.Draft).ToListAsync();
        var unpaid = statements.Where(s => s.Status == StatementStatus.Issued).ToList();
        var late = unpaid.Where(s => s.IssuedAt is { } at && at.AddDays(FranchiseOps.PayWithinDays) < now).ToList();
        var latest = statements.MaxBy(s => s.Month);
        var firstDue = unpaid.Where(s => s.IssuedAt != null).Select(s => s.IssuedAt!.Value.AddDays(FranchiseOps.PayWithinDays)).DefaultIfEmpty().Min();
        var royalty = new OutletRoyaltyDto(
            agreement is null ? "No agreement" : late.Count > 0 ? "Past due" : unpaid.Count > 0 ? "Due" : statements.Any(s => s.Status == StatementStatus.Paid) ? "Current" : "Nothing billed",
            unpaid.Sum(s => s.Total), late.Sum(s => s.Total),
            late.Count == 0 ? null : late.Max(s => (int)(now - s.IssuedAt!.Value.AddDays(FranchiseOps.PayWithinDays)).TotalDays),
            unpaid.Count == 0 || firstDue == default ? null : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(firstDue, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime),
            latest?.Month, latest?.Total ?? 0, latest?.NetSales ?? 0, agreement?.RoyaltyRate ?? 0, agreement?.MarketingRate ?? 0, agreement?.FranchiseeName);

        // ---- Audits, today's checklists and fixes still to do.
        var audits = await db.OpsRuns.Where(r => r.OutletId == o.Id && r.Kind == OpsKind.Audit && r.CompletedAt != null)
            .OrderByDescending(r => r.CompletedAt).Take(2).ToListAsync();
        int? Score(OpsRun? r) => r?.Score is decimal s ? (int)Math.Round(s * 100) : null;
        var last = audits.FirstOrDefault();
        var templates = await db.OpsTemplates.Where(t => t.Active && t.Kind == OpsKind.Daily && (t.CountryCode == null || t.CountryCode == o.CountryCode))
            .Select(t => t.Id).ToListAsync();
        var doneToday = await db.OpsRuns.Where(r => r.OutletId == o.Id && r.Kind == OpsKind.Daily && r.Date == today && r.CompletedAt != null)
            .Select(r => r.TemplateId).Distinct().ToListAsync();
        var actions = await db.OpsActions.Where(a => a.OutletId == o.Id && a.Status == OpsActionStatus.Open).OrderBy(a => a.Due).ToListAsync();
        var audit = new OutletAuditDto(last?.Date, last?.Name, Score(last), Score(audits.Skip(1).FirstOrDefault()), last?.CriticalFails ?? 0,
            last is null ? null : Score(last) >= FranchiseOps.PassMark && last.CriticalFails == 0, last?.Date.AddDays(FranchiseOps.AuditEveryDays),
            templates.Count(doneToday.Contains), templates.Count, actions.Count, actions.Count(a => a.Due < today),
            [.. actions.Take(5).Select(a => new OutletActionDto(a.Text, a.Due, a.Critical, a.Due < today))]);

        // ---- Customers: open complaints and how they rate the food.
        var complaints = await db.Complaints.Where(x => x.OutletId == o.Id && (x.Status == ComplaintStatus.Open || x.Status == ComplaintStatus.InProgress))
            .OrderBy(x => x.DueAt).ToListAsync();
        var periodStart = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), local.Offset).ToUniversalTime();
        var ratings = await db.OrderRatings.Where(r => r.OutletId == o.Id && r.At >= periodStart).Select(r => r.Food).ToListAsync();
        var faults = await db.EquipmentJobs.Where(j => j.OutletId == o.Id && j.Status == EquipmentJobStatus.Open && j.Kind == EquipmentJobKind.Breakdown)
            .Select(j => j.Urgent).ToListAsync();

        // ---- What the manager should do next, most pressing first.
        var tasks = new List<OutletTaskDto>();
        var refundsDue = await RefundReminders.DueAsync(db, o.Id, now);
        if (refundsDue.Count > 0)
            tasks.Add(new("Refund", refundsDue[0].Overdue || refundsDue[0].DaysLeft <= RefundReminders.UrgentDaysLeft ? "bad" : "warn",
                $"{RefundReminders.Count(refundsDue.Count)}: the first is order #{refundsDue[0].Number}, {RefundReminders.Left(refundsDue[0])}. See Bills & cash"));
        string M(decimal v) => $"{(c.Currency == "NPR" ? "Rs" : "₹")} {R(v):#,##0}";
        if (late.Count > 0) tasks.Add(new("Royalty", "bad", $"Royalties past due: {M(royalty.PastDue)}, {royalty.DaysLate} day{(royalty.DaysLate == 1 ? "" : "s")} late"));
        else if (unpaid.Count > 0) tasks.Add(new("Royalty", "warn", $"Royalties of {M(royalty.Outstanding)} to pay by {royalty.DueBy:d MMM}"));
        foreach (var x in complaints.Where(x => x.DueAt < now).Take(3))
            tasks.Add(new("Complaint", "bad", $"Reply to {x.Name}: {x.Category.ToLowerInvariant()} complaint is past its reply target"));
        if (audit.OverdueActions > 0) tasks.Add(new("Audit", "bad", $"{audit.OverdueActions} audit fix{(audit.OverdueActions == 1 ? " is" : "es are")} overdue"));
        if (audit.Pass == false) tasks.Add(new("Audit", "bad", $"Last audit failed at {audit.Score}%: fix the findings before the next visit"));
        var outCount = stock.Count(s => s.Out);
        if (outCount > 0) tasks.Add(new("Stock", "bad", $"{outCount} item{(outCount == 1 ? " has" : "s have")} run out: {string.Join(", ", stock.Where(s => s.Out).Take(3).Select(s => s.Ingredient))}"));
        if (stock.Count > outCount) tasks.Add(new("Stock", "warn", $"{stock.Count - outCount} item{(stock.Count - outCount == 1 ? " is" : "s are")} low: order before they run out"));
        if (gaps.Count > 0) tasks.Add(new("Staff", "warn", $"{string.Join(", ", gaps.Take(3).Select(g => g.Name))} {(gaps.Count == 1 ? "is" : "are")} on the rota now but not clocked in"));
        if (faults.Any(u => u)) tasks.Add(new("Equipment", "bad", $"{faults.Count(u => u)} urgent equipment breakdown{(faults.Count(u => u) == 1 ? "" : "s")} open"));
        if (audit.DailyTotal > audit.DailyDone && nowTime >= new TimeOnly(11, 0))
            tasks.Add(new("Checklist", "warn", $"{audit.DailyTotal - audit.DailyDone} of {audit.DailyTotal} daily checklists not done today"));
        if (live.TableCalls > 0) tasks.Add(new("Tables", "warn", $"{live.TableCalls} table{(live.TableCalls == 1 ? " is" : "s are")} calling for staff or the bill"));
        // What the restaurant doesn't have is left empty, whatever was recorded before.
        bool stocks = Parts.Has(Part.Stock), staffed = Parts.Has(Part.Staff), regulars = Parts.Has(Part.Regulars), franchise = Parts.Has(Part.Franchise);
        tasks.RemoveAll(t => t.Kind switch { "Royalty" => !franchise, "Complaint" => !regulars, "Stock" => !stocks, "Staff" or "Equipment" => !staffed, _ => false });
        if (!stocks) stock = [];
        if (!staffed) { onShift = []; rota = []; gaps = []; faults = []; }
        if (!regulars) { complaints = []; ratings = []; }
        if (!franchise) royalty = new("No agreement", 0, 0, null, null, null, 0, 0, 0, 0, null);
        tasks = [.. tasks.OrderBy(t => t.Tone == "bad" ? 0 : 1)];

        return new OutletDashboardDto(o.Id, o.Name, o.City, o.CountryCode, c.Currency, today, now, todayDto, periodDto, dishes, mix,
            cur.Hours, live, stock.Count, [.. stock.Take(8)], onShift, rota.Count, gaps, royalty, audit,
            complaints.Count, complaints.Count(x => x.DueAt < now),
            [.. complaints.Take(5).Select(x => new OutletComplaintDto(x.Id, x.Name, x.Category, x.Channel, x.Urgent, x.Status.ToString(), x.CreatedAt, x.DueAt, x.DueAt < now))],
            new OutletRatingDto(ratings.Count == 0 ? null : Math.Round((decimal)ratings.Average(), 1), ratings.Count),
            faults.Count, faults.Count(u => u), tasks);
    }
}
