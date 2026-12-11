using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

public class RoyaltyRuleTests
{
    [Fact]
    public void Royalty_marketing_fee_and_tax_add_up()
    {
        var a = new FranchiseAgreement { FranchiseeName = "X", RoyaltyRate = 0.06m, MarketingRate = 0.02m, MonthlyFee = 10000, FeeTaxRate = 0.18m };
        var s = new RoyaltyStatement { Currency = "INR" };
        Royalties.Compute(s, a, 120, 500_000);
        Assert.Equal(30_000m, s.Royalty);
        Assert.Equal(10_000m, s.Marketing);
        Assert.Equal(10_000m, s.Fee);
        Assert.Equal(9_000m, s.Tax);
        Assert.Equal(59_000m, s.Total);

        // Refunds larger than sales don't make head office owe the outlet a royalty.
        Royalties.Compute(s, a, 1, -50);
        Assert.Equal(0m, s.Royalty);
        Assert.Equal(11_800m, s.Total);
    }
}

[Collection("db")]
public class RoyaltyApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    int thamel, connaught, number = 7000;

    async Task<Order> Add(AppDb db, int outletId, string currency, decimal total, decimal tax, DateTimeOffset at, OrderKind kind = OrderKind.Normal,
        OrderStatus status = OrderStatus.Served)
    {
        var item = await db.MenuItems.OrderBy(m => m.Id).FirstAsync();
        var o = new Order
        {
            OutletId = outletId, Number = ++number, Type = OrderType.DineIn, Status = status, Kind = kind, PaymentMethod = "Cash", Currency = currency,
            Subtotal = total - tax, Tax = tax, Total = total, CreatedAt = at, ReceivedAt = at, UpdatedAt = at,
            Lines = [new OrderLine { MenuItemId = item.Id, Name = item.Name, Quantity = 1, UnitPrice = total - tax }],
            Payments = kind == OrderKind.TabRound ? [] : [new Payment { OutletId = outletId, Method = "Cash", Amount = total, Currency = currency, Status = PaymentStatus.Paid, CreatedAt = at, PaidAt = at }],
        };
        db.Orders.Add(o);
        await db.SaveChangesAsync();
        return o;
    }

    public async Task InitializeAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        thamel = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
        connaught = (await db.Outlets.SingleAsync(o => o.Name == "Connaught Place")).Id;
        if (await db.Orders.AnyAsync(o => o.Number > 7000)) return;
        static DateTimeOffset Utc(int m, int d, int h, int min = 0) => new(2026, m, d, h, min, 0, TimeSpan.Zero);
        // Delhi, November: two bills, a table round (not a sale) and a cancelled order.
        await Add(db, connaught, "INR", 105_000, 5_000, Utc(11, 5, 8));
        var refunded = await Add(db, connaught, "INR", 21_000, 1_000, Utc(11, 20, 8));
        await Add(db, connaught, "INR", 9_999, 0, Utc(11, 20, 9), OrderKind.TabRound, OrderStatus.New);
        await Add(db, connaught, "INR", 5_000, 238.10m, Utc(11, 21, 9), status: OrderStatus.Cancelled);
        // 18:30 UTC on 31 Oct is 00:00 on 1 Nov in Delhi: in November.
        await Add(db, connaught, "INR", 1_050, 50, Utc(10, 31, 18, 30));
        // 18:20 UTC on 30 Nov is 00:05 on 1 Dec in Kathmandu: not in November.
        await Add(db, thamel, "NPR", 11_300, 1_300, Utc(11, 30, 18, 20));
        await Add(db, thamel, "NPR", 22_600, 2_600, Utc(11, 30, 6));
        db.Refunds.Add(new Refund { OutletId = connaught, OrderId = refunded.Id, PaymentId = refunded.Payments[0].Id, Method = "Cash", Amount = 10_500,
            Currency = "INR", Status = RefundStatus.Processed, Reason = "Wrong order", CreatedAt = Utc(11, 22, 8) });
        await db.SaveChangesAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Head_office_bills_each_outlet_for_a_finished_month_then_issues_and_marks_it_paid()
    {
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/royalties/generate", new { month = "2099-01-01" })).StatusCode);

        var res = await hq.PostAsJsonAsync("/api/royalties/generate", new { month = "2026-11-15" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var made = (await res.Content.ReadFromJsonAsync<GenerateResult>(Json))!;
        Assert.Equal(4, made.Made);

        var delhi = made.Statements.Single(s => s.OutletId == connaught);
        Assert.Equal(new DateOnly(2026, 11, 1), delhi.Month);
        Assert.Equal(3, delhi.Orders);
        // 100,000 + 20,000 + 1,000 before GST, less the 10,000 refund before GST.
        Assert.Equal(111_000m, delhi.NetSales);
        Assert.Equal(6_660m, delhi.Royalty);
        Assert.Equal(2_220m, delhi.Marketing);
        Assert.Equal(10_000m, delhi.Fee);
        Assert.Equal(3_398.40m, delhi.Tax);
        Assert.Equal(22_278.40m, delhi.Total);
        Assert.Contains("DRAFT", delhi.Text);

        var kathmandu = made.Statements.Single(s => s.OutletId == thamel);
        Assert.Equal(20_000m, kathmandu.NetSales);
        Assert.Equal("NPR", kathmandu.Currency);
        Assert.Equal(Math.Round(kathmandu.Total / 1.6m, 2), kathmandu.TotalInr);

        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync($"/api/royalties/{delhi.Id}/paid", new { reference = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hq.PostAsync($"/api/royalties/{delhi.Id}/issue", null)).StatusCode);

        // A second run refreshes drafts and leaves the issued one alone.
        var again = (await (await hq.PostAsJsonAsync("/api/royalties/generate", new { month = "2026-11-01" })).Content.ReadFromJsonAsync<GenerateResult>(Json))!;
        Assert.Equal(0, again.Made);
        Assert.Equal(3, again.Updated);
        Assert.Contains(again.Skipped, s => s.Contains("already issued"));

        var paid = (await (await hq.PostAsJsonAsync($"/api/royalties/{delhi.Id}/paid", new { reference = "NEFT 4471" })).Content.ReadFromJsonAsync<StatementDto>(Json))!;
        Assert.Equal("Paid", paid.Status);
        Assert.Contains("ref NEFT 4471", paid.Text);

        // The outlet's manager sees issued statements only; a cashier sees none.
        var manager = await factory.As("connaughtplace.manager");
        var mine = (await manager.GetFromJsonAsync<List<StatementDto>>($"/api/outlets/{connaught}/royalties", Json))!;
        Assert.Equal(delhi.Id, Assert.Single(mine).Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/royalties/generate", new { month = "2026-11-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("connaughtplace.cashier")).GetAsync($"/api/outlets/{connaught}/royalties")).StatusCode);
    }

    [Fact]
    public async Task Head_office_sets_each_outlets_terms()
    {
        var hq = await factory.As("hq");
        var bad = await hq.PutAsJsonAsync($"/api/outlets/{thamel}/agreement", new { franchiseeName = "", royaltyRate = 0.9, marketingRate = 0, monthlyFee = 0, feeTaxRate = 0.13, startDate = "2026-01-01" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var ok = await hq.PutAsJsonAsync($"/api/outlets/{thamel}/agreement", new { franchiseeName = "Himal Foods", royaltyRate = 0.05, marketingRate = 0.01, monthlyFee = 12000, feeTaxRate = 0.13, startDate = "2026-01-01" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var all = (await hq.GetFromJsonAsync<List<AgreementDto>>("/api/agreements", Json))!;
        var t = all.Single(a => a.OutletId == thamel);
        Assert.Equal("Himal Foods", t.FranchiseeName);
        Assert.Equal("VAT", t.FeeTaxName);
    }
}
