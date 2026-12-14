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
public class OutletDashboardTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Manager_sees_only_their_outlet_in_its_own_currency()
    {
        var now = DateTimeOffset.UtcNow;
        int kor, thamel;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var outlets = await db.Outlets.ToListAsync();
            (kor, thamel) = (outlets.Single(o => o.Name == "Koramangala").Id, outlets.Single(o => o.Name == "Thamel").Id);
            var userId = (await db.Users.FirstAsync(u => u.Username == "owner")).Id;
            var n = 80000;
            Order O(int outlet, string cur, decimal total, DateTimeOffset at, OrderStatus status = OrderStatus.Served, string dish = "Momo") => new()
            {
                OutletId = outlet, Number = n++, Type = OrderType.DineIn, Status = status, PaymentMethod = "Cash", Currency = cur,
                Subtotal = total, Total = total, CreatedAt = at, ReceivedAt = at, UpdatedAt = at, Kind = OrderKind.Normal,
                Lines = [new OrderLine { MenuItemId = 1, Name = dish, Quantity = 2, UnitPrice = total / 2 }],
            };
            // Thamel sold today and 10 days ago, and has one order in the kitchen. Koramangala sold too, which Thamel must not see.
            db.Orders.AddRange(O(thamel, "NPR", 1600, now.AddMinutes(-5)), O(thamel, "NPR", 800, now.AddDays(-10), dish: "Thukpa"),
                O(thamel, "NPR", 400, now.AddMinutes(-2), OrderStatus.Preparing), O(kor, "INR", 5000, now.AddMinutes(-5)));
            // Stock: one ingredient run out at Thamel.
            var low = await db.StockLevels.Include(s => s.Ingredient).FirstAsync(s => s.OutletId == thamel && s.ParLevel > 0);
            low.Quantity = 0;
            // People: the manager is clocked in.
            var boss = await db.Staff.FirstAsync(s => s.OutletId == thamel);
            db.Shifts.Add(new Shift { StaffId = boss.Id, ClockIn = now.AddHours(-2) });
            // Royalties: a statement issued 20 days ago is past due. An audit at 70% failed.
            db.Agreements.RemoveRange(db.Agreements.Where(a => a.OutletId == thamel));
            db.Agreements.Add(new FranchiseAgreement { OutletId = thamel, FranchiseeName = "Himal Foods", RoyaltyRate = 0.06m, MarketingRate = 0.02m });
            db.RoyaltyStatements.Add(new RoyaltyStatement { OutletId = thamel, Month = new DateOnly(2026, 10, 1), Currency = "NPR", NetSales = 100000, Royalty = 6000,
                Marketing = 2000, Total = 8000, Status = StatementStatus.Issued, CreatedAt = now.AddDays(-20), IssuedAt = now.AddDays(-20) });
            db.OpsRuns.Add(new OpsRun { OutletId = thamel, TemplateId = 1, Name = "Hygiene audit", Kind = OpsKind.Audit, Date = DateOnly.FromDateTime(now.AddDays(-3).UtcDateTime),
                Items = "[]", StartedAt = now.AddDays(-3), StartedByUserId = userId, CompletedAt = now.AddDays(-3), CompletedByUserId = userId, Score = 0.7m });
            db.Complaints.Add(new Complaint { Code = "dash-1", OutletId = thamel, Name = "Asha", Channel = "Website", Category = "Food quality", Details = "Cold momo",
                Status = ComplaintStatus.Open, CreatedAt = now.AddDays(-2), DueAt = now.AddDays(-1), Currency = "NPR" });
            await db.SaveChangesAsync();
        }

        var manager = await factory.As("thamel.manager");
        var d = (await manager.GetFromJsonAsync<OutletDashboardDto>($"/api/outlets/{thamel}/dashboard?period=Days30", Json))!;
        Assert.Equal(("Thamel", "NPR"), (d.Outlet, d.Currency));
        Assert.Equal((2000m, 2), (d.Today.Sales, d.Today.Orders)); // the Preparing order counts as a sale; Koramangala's doesn't
        Assert.Equal((2800m, 3, 30), (d.Period.Sales, d.Period.Orders, d.Period.Days));
        Assert.Equal(30, d.Period.Daily.Count);
        Assert.Equal("Momo", d.TopDishes[0].Name);
        Assert.Equal(1, d.Live.Preparing);
        Assert.Contains(d.Stock, s => s.Out);
        Assert.Contains(d.OnShift, s => s.Role == "Manager");
        Assert.Equal(("Past due", 8000m, "Himal Foods"), (d.Royalty.Status, d.Royalty.PastDue, d.Royalty.Franchisee));
        Assert.Equal((70, false), (d.Audit.Score, d.Audit.Pass));
        Assert.Equal((1, 1), (d.OpenComplaints, d.OverdueComplaints));
        Assert.Equal("bad", d.Tasks[0].Tone);
        Assert.Contains(d.Tasks, t => t.Kind == "Royalty" && t.Text.Contains("Rs 8,000"));
        Assert.Contains(d.Tasks, t => t.Kind == "Complaint" && t.Text.Contains("Asha"));

        // Another outlet's dashboard is closed to this manager, and cashiers don't get one.
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/outlets/{kor}/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.cashier")).GetAsync($"/api/outlets/{thamel}/dashboard")).StatusCode);
        // Head office can open any outlet's.
        var hq = (await (await factory.As("hq")).GetFromJsonAsync<OutletDashboardDto>($"/api/outlets/{kor}/dashboard?period=Week", Json))!;
        Assert.Equal(("INR", 5000m), (hq.Currency, hq.Today.Sales));
        Assert.Equal(OpsPeriod.Week, hq.Period.Period);
    }
}
