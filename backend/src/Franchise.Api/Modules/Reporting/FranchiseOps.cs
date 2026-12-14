using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public enum OpsPeriod { Week, Month, Days30 }

public record FranchiseKpi(decimal? Value, decimal? Change, string Basis);
public record RoyaltyRow(int OutletId, string Outlet, string Currency, DateOnly? Month, decimal Royalty, decimal Marketing, decimal FeesAndTax,
    decimal Collected, decimal Outstanding, decimal OutstandingInr, decimal PastDue, int? DaysLate, string Status);
public record ComplianceRow(int OutletId, string Outlet, DateOnly? AuditDate, string? AuditName, int? Score, int? PreviousScore, int CriticalFails,
    bool? Pass, int OpenActions, int OverdueActions, int DailyDone, int DailyTotal);
public record RankingRow(int Rank, int OutletId, string Outlet, string City, string CountryCode, string Franchisee, string Currency,
    decimal Sales, decimal SalesInr, int Orders, decimal? Change, string RoyaltyStatus, int? AuditScore);
public record WorkItem(string Kind, string Tone, int? OutletId, string? Outlet, string Text, string Href);
public record StageCount(string Stage, int Count);
public record FranchiseOpsDto(OpsPeriod Period, DateOnly From, DateOnly To, int Days, string ReportingCurrency, int OutletsOpen, int OutletsTrading,
    decimal SalesInr, decimal? SalesChange, FranchiseKpi SameStore, FranchiseKpi AverageUnitVolume, FranchiseKpi Compliance,
    decimal? CollectionRate, decimal OutstandingInr, decimal PastDueInr, int PastDueOutlets,
    IReadOnlyList<RoyaltyRow> Royalties, IReadOnlyList<ComplianceRow> Audits, IReadOnlyList<RankingRow> Ranking, IReadOnlyList<WorkItem> Worklist,
    IReadOnlyList<StageCount> Pipeline, int OpeningSoon, int OpenedThisYear, int OpenComplaints, int OverdueComplaints);

/// <summary>
/// The franchise owner's view across every outlet: system sales, same-store growth, average sales per outlet, audit scores,
/// royalty collection and what needs chasing. Sales are net of refunds, in INR at the fixed peg (NPR at 1.6 to the rupee).
/// </summary>
public static class FranchiseOps
{
    /// <summary>An issued royalty statement is past due this many days after it was issued.</summary>
    public const int PayWithinDays = 15;
    /// <summary>An audit passes at this score (out of 100) with no critical fails.</summary>
    public const int PassMark = 80;
    /// <summary>An outlet with no audit for this long is flagged on the worklist.</summary>
    public const int AuditEveryDays = 90;
    static readonly LeadStage[] Open = [LeadStage.New, LeadStage.Contacted, LeadStage.Qualified, LeadStage.Applied, LeadStage.Approved, LeadStage.Agreement, LeadStage.FitOut];
    static readonly LeadStage[] Soon = [LeadStage.Approved, LeadStage.Agreement, LeadStage.FitOut];

    /// <summary>The dates a period covers, counted on head office's (India) calendar up to today, and the same number of days before.</summary>
    public static (DateOnly From, DateOnly To) Range(OpsPeriod period, DateOnly today) => period switch
    {
        OpsPeriod.Week => (SalesReport.PeriodStart(today, SalesGroup.Week), today),
        OpsPeriod.Month => (new DateOnly(today.Year, today.Month, 1), today),
        _ => (today.AddDays(-29), today),
    };

    /// <summary>Growth of a group's sales against an earlier period, or null with nothing to compare against.</summary>
    public static decimal? Growth(decimal now, decimal before) => before > 0 ? Math.Round((now - before) / before, 4) : null;

    static decimal R(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports/franchise", async (OpsPeriod? period, AppDb db, TimeProvider clock) =>
        {
            var p = period ?? OpsPeriod.Days30;
            var now = clock.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.India.TimeZone)).DateTime);
            var (from, to) = Range(p, today);
            var days = to.DayNumber - from.DayNumber + 1;
            var outlets = await db.Outlets.OrderBy(o => o.Id).ToListAsync();
            var byId = outlets.ToDictionary(o => o.Id);
            CountryRules C(int outletId) => Countries.Get(byId[outletId].CountryCode);

            // ---- Sales: this period, the period before, and the same dates a year ago.
            var cur = (await SalesReport.OutletTotalsAsync(db, outlets, from, to)).ToDictionary(x => x.OutletId);
            var prev = (await SalesReport.OutletTotalsAsync(db, outlets, from.AddDays(-days), from.AddDays(-1))).ToDictionary(x => x.OutletId);
            var lastYear = (await SalesReport.OutletTotalsAsync(db, outlets, from.AddYears(-1), to.AddYears(-1))).ToDictionary(x => x.OutletId);
            var firstSale = (await db.Orders.Where(o => o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.AwaitingPayment)
                .GroupBy(o => o.OutletId).Select(g => new { g.Key, First = g.Min(o => o.CreatedAt) }).ToListAsync())
                .ToDictionary(x => x.Key, x => DateOnly.FromDateTime(x.First.UtcDateTime));
            var salesInr = cur.Values.Sum(x => x.NetInr);
            var prevInr = prev.Values.Sum(x => x.NetInr);

            // Same-store: outlets open 13+ months against the same dates last year; until there are any, outlets that sold in both periods against the period before.
            var mature = outlets.Where(o => firstSale.TryGetValue(o.Id, out var f) && f <= from.AddYears(-1)).Select(o => o.Id).ToList();
            FranchiseKpi sameStore;
            if (mature.Count > 0)
                sameStore = new(Growth(mature.Sum(id => cur[id].NetInr), mature.Sum(id => lastYear[id].NetInr)), null,
                    $"Against the same dates last year, {mature.Count} outlet{(mature.Count == 1 ? "" : "s")} open 13+ months");
            else
            {
                var both = outlets.Where(o => cur[o.Id].Orders > 0 && prev[o.Id].Orders > 0).Select(o => o.Id).ToList();
                sameStore = new(both.Count == 0 ? null : Growth(both.Sum(id => cur[id].NetInr), both.Sum(id => prev[id].NetInr)), null,
                    both.Count == 0 ? "No outlet has a full period before this one yet" : $"Against the {days} days before, {both.Count} outlet{(both.Count == 1 ? "" : "s")} selling in both (none open 13 months yet)");
            }

            // Average unit volume: sales per trading outlet, scaled to a 30-day month.
            decimal? Auv(IEnumerable<SalesPeriodOutletDto> rows)
            {
                var trading = rows.Where(r => r.Orders > 0).ToList();
                return trading.Count == 0 ? null : R(trading.Average(r => r.NetInr) * 30 / days);
            }
            var auv = Auv(cur.Values);
            var auvPrev = Auv(prev.Values);
            var auvKpi = new FranchiseKpi(auv, auv is null || auvPrev is null ? null : Growth(auv.Value, auvPrev.Value), "Per trading outlet, per 30 days");

            // ---- Royalties: issued statements, paid or not.
            var agreements = (await db.Agreements.ToListAsync()).ToDictionary(a => a.OutletId);
            var statements = await db.RoyaltyStatements.ToListAsync();
            var yearAgo = today.AddMonths(-12);
            var issued = statements.Where(s => s.Status != StatementStatus.Draft).ToList();
            // Collection counts statements paid, or due by now (issued more than PayWithinDays ago), from the last 12 months.
            var recent = issued.Where(s => s.Month >= yearAgo && (s.Status == StatementStatus.Paid || s.IssuedAt is { } at && at.AddDays(PayWithinDays) < now)).ToList();
            var billedInr = recent.Sum(s => Billing.ToInr(C(s.OutletId), s.Total));
            var collectionRate = billedInr > 0 ? Math.Round(recent.Where(s => s.Status == StatementStatus.Paid).Sum(s => Billing.ToInr(C(s.OutletId), s.Total)) / billedInr, 4) : (decimal?)null;
            var royalties = new List<RoyaltyRow>();
            foreach (var o in outlets)
            {
                var mine = statements.Where(s => s.OutletId == o.Id).ToList();
                if (mine.Count == 0 && !agreements.ContainsKey(o.Id)) continue;
                var latest = mine.Where(s => s.Status != StatementStatus.Draft).MaxBy(s => s.Month) ?? mine.MaxBy(s => s.Month);
                var unpaid = mine.Where(s => s.Status == StatementStatus.Issued).ToList();
                var late = unpaid.Where(s => s.IssuedAt is { } at && at.AddDays(PayWithinDays) < now).ToList();
                var outstanding = unpaid.Sum(s => s.Total);
                int? daysLate = late.Count == 0 ? null : late.Max(s => (int)(now - s.IssuedAt!.Value.AddDays(PayWithinDays)).TotalDays);
                var status = !agreements.ContainsKey(o.Id) ? "No agreement" : late.Count > 0 ? "Past due" : unpaid.Count > 0 ? "Due" : mine.Any(s => s.Status == StatementStatus.Paid) ? "Current" : "Nothing billed";
                royalties.Add(new RoyaltyRow(o.Id, o.Name, Countries.Get(o.CountryCode).Currency, latest?.Month, latest?.Royalty ?? 0, latest?.Marketing ?? 0,
                    (latest?.Fee ?? 0) + (latest?.Tax ?? 0), mine.Where(s => s.Status == StatementStatus.Paid && s.Month >= yearAgo).Sum(s => s.Total),
                    outstanding, Billing.ToInr(Countries.Get(o.CountryCode), outstanding), late.Sum(s => s.Total), daysLate, status));
            }
            royalties = [.. royalties.OrderByDescending(r => r.PastDue > 0).ThenByDescending(r => r.OutstandingInr).ThenBy(r => r.Outlet)];
            var pastDueInr = royalties.Sum(r => Billing.ToInr(C(r.OutletId), r.PastDue));

            // ---- Audits and checklists.
            var audits = await db.OpsRuns.Where(r => r.Kind == OpsKind.Audit && r.CompletedAt != null).OrderByDescending(r => r.CompletedAt).ToListAsync();
            var actions = await db.OpsActions.Where(a => a.Status == OpsActionStatus.Open).ToListAsync();
            var dailyTemplates = await db.OpsTemplates.Where(t => t.Active && t.Kind == OpsKind.Daily).ToListAsync();
            var compliance = new List<ComplianceRow>();
            foreach (var o in outlets)
            {
                var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone)).DateTime);
                var mine = audits.Where(a => a.OutletId == o.Id).Take(2).ToList();
                var last = mine.FirstOrDefault();
                var prevAudit = mine.Skip(1).FirstOrDefault();
                int? Score(OpsRun? r) => r?.Score is decimal s ? (int)Math.Round(s * 100) : null;
                var templates = dailyTemplates.Where(t => t.CountryCode == null || t.CountryCode == o.CountryCode).Select(t => t.Id).ToList();
                var doneToday = await db.OpsRuns.Where(r => r.OutletId == o.Id && r.Kind == OpsKind.Daily && r.Date == local && r.CompletedAt != null).Select(r => r.TemplateId).Distinct().ToListAsync();
                var open = actions.Where(a => a.OutletId == o.Id).ToList();
                compliance.Add(new ComplianceRow(o.Id, o.Name, last?.Date, last?.Name, Score(last), Score(prevAudit), last?.CriticalFails ?? 0,
                    last is null ? null : Score(last) >= PassMark && last.CriticalFails == 0, open.Count, open.Count(a => a.Due < local),
                    templates.Count(doneToday.Contains), templates.Count));
            }
            var scored = compliance.Where(c => c.Score is not null).ToList();
            var withBoth = scored.Where(c => c.PreviousScore is not null).ToList();
            var complianceKpi = new FranchiseKpi(scored.Count == 0 ? null : Math.Round((decimal)scored.Average(c => c.Score!.Value), 1),
                withBoth.Count == 0 ? null : Math.Round((decimal)withBoth.Average(c => c.Score!.Value - c.PreviousScore!.Value), 1),
                scored.Count == 0 ? "No audits done yet" : $"Average of the latest audit at {scored.Count} of {outlets.Count} outlets");

            // ---- Ranking.
            var ranking = outlets.Select(o => (o, s: cur[o.Id])).OrderByDescending(x => x.s.NetInr).ThenBy(x => x.o.Name)
                .Select((x, i) => new RankingRow(i + 1, x.o.Id, x.o.Name, x.o.City, x.o.CountryCode,
                    agreements.TryGetValue(x.o.Id, out var a) ? a.FranchiseeName : "Company-owned", Countries.Get(x.o.CountryCode).Currency,
                    R(x.s.Net), R(x.s.NetInr), x.s.Orders, Growth(x.s.Net, prev[x.o.Id].Net),
                    royalties.FirstOrDefault(r => r.OutletId == x.o.Id)?.Status ?? "No agreement", compliance.First(c => c.OutletId == x.o.Id).Score))
                .ToList();

            // ---- Openings pipeline and complaints.
            var leads = await db.FranchiseLeads.Select(l => new { l.Id, l.Name, l.City, l.Stage, l.NextStep, l.NextStepDue }).ToListAsync();
            var pipeline = Open.Select(s => new StageCount(s.ToString(), leads.Count(l => l.Stage == s))).ToList();
            var openedThisYear = await db.FranchiseLeadEvents.CountAsync(e => e.Kind == "Stage" && e.Text.Contains("→ Opened") && e.At >= now.AddYears(-1));
            var complaints = await db.Complaints.Where(c => c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress)
                .Select(c => new { c.OutletId, c.DueAt }).ToListAsync();

            // ---- Worklist: what head office should chase, worst first.
            var work = new List<WorkItem>();
            foreach (var r in royalties.Where(r => r.PastDue > 0))
                work.Add(new("Royalty", "bad", r.OutletId, r.Outlet, $"Royalties past due: {Money(r.PastDue, r.Currency)}, {r.DaysLate} day{(r.DaysLate == 1 ? "" : "s")} late", "/royalties"));
            var lastMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
            var notIssued = agreements.Keys.Count(id => byId.ContainsKey(id) && !statements.Any(s => s.OutletId == id && s.Month == lastMonth && s.Status != StatementStatus.Draft));
            if (notIssued > 0)
                work.Add(new("Royalty", "warn", null, null, $"{notIssued} royalty statement{(notIssued == 1 ? "" : "s")} for {lastMonth:MMMM yyyy} not issued yet", "/royalties"));
            foreach (var c in compliance)
            {
                if (c.Pass == false)
                    work.Add(new("Audit", "bad", c.OutletId, c.Outlet, $"Last audit failed: {c.Score}%{(c.CriticalFails > 0 ? $" with {c.CriticalFails} critical" : "")}", "/operations"));
                if (c.AuditDate is null)
                    work.Add(new("Audit", "warn", c.OutletId, c.Outlet, "Never audited", "/operations"));
                else if (c.AuditDate < today.AddDays(-AuditEveryDays))
                    work.Add(new("Audit", "warn", c.OutletId, c.Outlet, $"No audit since {c.AuditDate:d MMM yyyy}", "/operations"));
                if (c.OverdueActions > 0)
                    work.Add(new("Actions", "bad", c.OutletId, c.Outlet, $"{c.OverdueActions} audit fix{(c.OverdueActions == 1 ? "" : "es")} overdue", "/operations"));
            }
            foreach (var g in complaints.Where(c => c.DueAt < now).GroupBy(c => c.OutletId))
                work.Add(new("Complaint", "bad", g.Key, byId.GetValueOrDefault(g.Key)?.Name, $"{g.Count()} complaint{(g.Count() == 1 ? "" : "s")} past the reply target", "/complaints"));
            foreach (var l in leads.Where(l => Open.Contains(l.Stage) && l.NextStepDue is { } d && d < today).OrderBy(l => l.NextStepDue).Take(5))
                work.Add(new("Lead", "warn", null, null, $"Follow up {l.Name} ({l.City}): {l.NextStep ?? "next step"} was due {l.NextStepDue:d MMM}", "/franchise-sales"));
            work = [.. work.OrderBy(w => w.Tone == "bad" ? 0 : 1)];

            return Results.Ok(new FranchiseOpsDto(p, from, to, days, "INR", outlets.Count, cur.Values.Count(x => x.Orders > 0),
                R(salesInr), Growth(salesInr, prevInr), sameStore, auvKpi, complianceKpi,
                collectionRate, R(royalties.Sum(r => r.OutstandingInr)), R(pastDueInr), royalties.Count(r => r.PastDue > 0),
                royalties, compliance, ranking, work, pipeline, leads.Count(l => Soon.Contains(l.Stage)), openedThisYear,
                complaints.Count, complaints.Count(c => c.DueAt < now)));
        }).WithTags("Reports").RequireAuthorization(Access.HeadOfficePolicy);
    }

    static string Money(decimal v, string currency) => $"{(currency == "NPR" ? "Rs" : "₹")} {R(v):#,##0}";
}
