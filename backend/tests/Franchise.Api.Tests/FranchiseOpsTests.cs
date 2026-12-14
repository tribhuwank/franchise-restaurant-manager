using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class FranchiseOpsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Periods_count_back_from_today_on_head_office_calendar()
    {
        var today = new DateOnly(2026, 12, 17); // a Thursday
        Assert.Equal((new DateOnly(2026, 12, 14), today), FranchiseOps.Range(OpsPeriod.Week, today));
        Assert.Equal((new DateOnly(2026, 12, 1), today), FranchiseOps.Range(OpsPeriod.Month, today));
        Assert.Equal((new DateOnly(2026, 11, 18), today), FranchiseOps.Range(OpsPeriod.Days30, today));
        Assert.Equal(0.25m, FranchiseOps.Growth(125, 100));
        Assert.Null(FranchiseOps.Growth(125, 0));
    }

    [Fact]
    public async Task Owner_sees_sales_royalties_audits_ranking_and_worklist()
    {
        var owner = await factory.As("owner");
        var now = DateTimeOffset.UtcNow;
        int kor, thamel, lakeside, cp;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var outlets = await db.Outlets.ToListAsync();
            (kor, thamel, lakeside, cp) = (outlets.Single(o => o.Name == "Koramangala").Id, outlets.Single(o => o.Name == "Thamel").Id,
                outlets.Single(o => o.Name == "Lakeside").Id, outlets.Single(o => o.Name == "Connaught Place").Id);
            var userId = (await db.Users.FirstAsync(u => u.Username == "owner")).Id;
            var n = 70000;
            Order O(int outlet, string cur, decimal total, DateTimeOffset at) => new()
            {
                OutletId = outlet, Number = n++, Type = OrderType.DineIn, Status = OrderStatus.Served, PaymentMethod = "Cash", Currency = cur,
                Subtotal = total, Total = total, CreatedAt = at, ReceivedAt = at, UpdatedAt = at, Kind = OrderKind.Normal,
            };
            // Koramangala: ₹3,000 in the last 30 days against ₹2,000 in the 30 before. Thamel: Rs 16,000 (₹10,000) this period only.
            db.Orders.AddRange(O(kor, "INR", 1000, now.AddDays(-2)), O(kor, "INR", 2000, now.AddDays(-5)), O(kor, "INR", 2000, now.AddDays(-45)),
                O(thamel, "NPR", 16000, now.AddDays(-3)));
            db.RoyaltyStatements.AddRange(
                new RoyaltyStatement { OutletId = thamel, Month = new DateOnly(2026, 10, 1), Currency = "NPR", Royalty = 5000, Marketing = 2000, Fee = 1000, Tax = 130, Total = 8130,
                    Status = StatementStatus.Issued, CreatedAt = now.AddDays(-25), IssuedAt = now.AddDays(-25) },
                new RoyaltyStatement { OutletId = kor, Month = new DateOnly(2026, 10, 1), Currency = "INR", Royalty = 3000, Marketing = 1000, Fee = 500, Tax = 90, Total = 4590,
                    Status = StatementStatus.Paid, CreatedAt = now.AddDays(-25), IssuedAt = now.AddDays(-25), PaidAt = now.AddDays(-20) });
            OpsRun Audit(int outlet, decimal score, int critical, int daysAgo) => new()
            {
                OutletId = outlet, TemplateId = 1, Name = "Hygiene audit", Kind = OpsKind.Audit, Date = DateOnly.FromDateTime(now.AddDays(-daysAgo).UtcDateTime), Items = "[]",
                StartedAt = now.AddDays(-daysAgo), StartedByUserId = userId, CompletedAt = now.AddDays(-daysAgo), CompletedByUserId = userId, Score = score, CriticalFails = critical,
            };
            db.OpsRuns.AddRange(Audit(lakeside, 0.6m, 1, 3), Audit(cp, 0.8m, 0, 40), Audit(cp, 0.9m, 0, 5));
            await db.SaveChangesAsync();
        }

        var d = (await owner.GetFromJsonAsync<FranchiseOpsDto>("/api/reports/franchise?period=Days30", Json))!;
        Assert.Equal(30, d.Days);
        Assert.Equal(4, d.OutletsOpen);
        Assert.Equal(2, d.OutletsTrading);
        Assert.Equal(13000m, d.SalesInr);
        Assert.Equal(5.5m, d.SalesChange); // ₹13,000 against ₹2,000
        Assert.Equal(0.5m, d.SameStore.Value); // only Koramangala sold in both periods
        Assert.Contains("1 outlet selling in both", d.SameStore.Basis);
        Assert.Equal(6500m, d.AverageUnitVolume.Value);

        // Royalties: Thamel's statement is past due, Koramangala's is paid.
        Assert.Equal(0.5m, Math.Round(d.CollectionRate!.Value, 1)); // ₹4,590 paid of ₹9,671 billed
        var t = d.Royalties.First();
        Assert.Equal((thamel, "Past due", 8130m, 10), (t.OutletId, t.Status, t.PastDue, t.DaysLate));
        Assert.Equal(1, d.PastDueOutlets);
        Assert.Equal("Current", d.Royalties.Single(r => r.OutletId == kor).Status);

        // Audits: Lakeside failed, Connaught Place up 10 points; the system score is the average of the latest ones.
        var lk = d.Audits.Single(a => a.OutletId == lakeside);
        Assert.Equal((60, false, 1), (lk.Score, lk.Pass, lk.CriticalFails));
        Assert.Equal((90, 80, true), (d.Audits.Single(a => a.OutletId == cp).Score, d.Audits.Single(a => a.OutletId == cp).PreviousScore, d.Audits.Single(a => a.OutletId == cp).Pass));
        Assert.Equal(75m, d.Compliance.Value);
        Assert.Equal(10m, d.Compliance.Change);

        // Ranking by sales in rupees, with franchisee and royalty standing.
        Assert.Equal([thamel, kor], d.Ranking.Take(2).Select(r => r.OutletId));
        Assert.Equal((16000m, "NPR", "Past due"), (d.Ranking[0].Sales, d.Ranking[0].Currency, d.Ranking[0].RoyaltyStatus));
        Assert.Equal(0.5m, d.Ranking[1].Change);

        // The worklist leads with what's late or failed.
        Assert.Equal("bad", d.Worklist[0].Tone);
        Assert.Contains(d.Worklist, w => w.Kind == "Royalty" && w.OutletId == thamel && w.Text.Contains("Rs 8,130"));
        Assert.Contains(d.Worklist, w => w.Kind == "Audit" && w.OutletId == lakeside && w.Text.Contains("failed"));
        Assert.Contains(d.Worklist, w => w.Kind == "Audit" && w.OutletId == kor && w.Text == "Never audited");

        var week = (await owner.GetFromJsonAsync<FranchiseOpsDto>("/api/reports/franchise?period=Week", Json))!;
        Assert.Equal(OpsPeriod.Week, week.Period);
        Assert.InRange(week.Days, 1, 7);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("koramangala.manager")).GetAsync("/api/reports/franchise")).StatusCode);
    }
}
