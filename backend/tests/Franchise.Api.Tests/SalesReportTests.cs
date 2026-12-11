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

public class SalesPeriodTests
{
    [Fact]
    public void Weeks_start_on_monday_and_months_on_the_first()
    {
        Assert.Equal(new DateOnly(2026, 12, 7), SalesReport.PeriodStart(new DateOnly(2026, 12, 11), SalesGroup.Week));
        Assert.Equal(new DateOnly(2026, 12, 7), SalesReport.PeriodStart(new DateOnly(2026, 12, 7), SalesGroup.Week));
        Assert.Equal(new DateOnly(2026, 12, 7), SalesReport.PeriodStart(new DateOnly(2026, 12, 13), SalesGroup.Week));
        Assert.Equal(new DateOnly(2026, 12, 1), SalesReport.PeriodStart(new DateOnly(2026, 12, 31), SalesGroup.Month));
    }
}

[Collection("db")]
public class SalesReportTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    int thamel, connaught, number = 5000;

    static DateTimeOffset Utc(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    async Task<Order> Add(AppDb db, int outletId, string currency, decimal total, decimal tax, DateTimeOffset at, string method = "Cash",
        OrderStatus status = OrderStatus.Served, int quantity = 1)
    {
        var item = await db.MenuItems.OrderBy(m => m.Id).FirstAsync();
        var o = new Order
        {
            OutletId = outletId, Number = ++number, Type = OrderType.DineIn, Status = status, PaymentMethod = method, Currency = currency,
            Subtotal = total - tax, Tax = tax, Total = total, CreatedAt = at, ReceivedAt = at, UpdatedAt = at,
            Lines = [new OrderLine { MenuItemId = item.Id, Name = item.Name, Quantity = quantity, UnitPrice = (currency == "INR" ? total - tax : total) / quantity }],
            Payments = [new Payment { OutletId = outletId, Method = method, Amount = total, Currency = currency, Status = PaymentStatus.Paid, CreatedAt = at, PaidAt = at }],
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
        // xUnit makes a new instance per test, but the database is shared by the class: add the orders once.
        if (await db.Orders.AnyAsync(o => o.Number > 5000)) return;

        // 18:20 UTC is 00:05 the next day in Kathmandu, but 23:50 the same day in Delhi.
        await Add(db, thamel, "NPR", 1600, 184.07m, Utc(11, 10, 18, 20), "eSewa");
        await Add(db, connaught, "INR", 1050, 50, Utc(11, 10, 18, 20), "UPI", quantity: 3);
        await Add(db, connaught, "INR", 2100, 100, Utc(11, 11, 6, 0), "Cash");
        await Add(db, connaught, "INR", 999, 47.57m, Utc(11, 11, 7, 0), status: OrderStatus.Cancelled);
        await Add(db, connaught, "INR", 500, 23.81m, Utc(11, 11, 8, 0), "UPI", status: OrderStatus.AwaitingPayment);
        var refunded = await Add(db, thamel, "NPR", 3200, 368.14m, Utc(11, 11, 9, 0), "Khalti");
        db.Refunds.Add(new Refund { OutletId = thamel, OrderId = refunded.Id, PaymentId = refunded.Payments[0].Id, Method = "Khalti", Amount = 800,
            Currency = "NPR", Status = RefundStatus.Processed, Reason = "Cold food", CreatedAt = Utc(11, 11, 10, 0) });
        db.Refunds.Add(new Refund { OutletId = thamel, OrderId = refunded.Id, PaymentId = refunded.Payments[0].Id, Method = "Khalti", Amount = 400,
            Currency = "NPR", Status = RefundStatus.Failed, Reason = "Failed one", CreatedAt = Utc(11, 11, 10, 0) });
        // The two days before, for the comparison.
        await Add(db, connaught, "INR", 1575, 75, Utc(11, 9, 6, 0));
        await db.SaveChangesAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    async Task<SalesReportDto> Get(HttpClient http, string query) => (await http.GetFromJsonAsync<SalesReportDto>($"/api/reports/sales?{query}", Json))!;

    [Fact]
    public async Task Each_outlet_counts_days_on_its_own_clock()
    {
        var hq = await factory.As("hq");
        var tenth = await Get(hq, "from=2026-11-10&to=2026-11-10");
        Assert.Equal(0, tenth.Outlets.Single(o => o.OutletId == thamel).Orders);
        Assert.Equal(1, tenth.Outlets.Single(o => o.OutletId == connaught).Orders);
        var eleventh = await Get(hq, "from=2026-11-11&to=2026-11-11");
        Assert.Equal(2, eleventh.Outlets.Single(o => o.OutletId == thamel).Orders);
    }

    [Fact]
    public async Task Totals_leave_out_cancelled_and_unpaid_and_take_off_refunds_in_inr()
    {
        var hq = await factory.As("hq");
        var r = await Get(hq, "from=2026-11-10&to=2026-11-11&groupBy=Day");
        var nepal = r.Outlets.Single(o => o.OutletId == thamel);
        Assert.Equal(4800, nepal.Gross);
        Assert.Equal(800, nepal.Refunds);
        Assert.Equal(4000, nepal.Net);
        Assert.Equal(2500, nepal.NetInr); // 4000 NPR at 1.6
        var india = r.Outlets.Single(o => o.OutletId == connaught);
        Assert.Equal(3150, india.Net);
        Assert.Equal(2, india.Orders);

        Assert.Equal(2500 + 3150, r.Totals.NetInr);
        Assert.Equal(4, r.Totals.Orders);
        Assert.Equal(2, r.Periods.Count);
        Assert.Equal(r.Totals.NetInr, r.Periods.Sum(p => p.NetInr));

        // The two days before (8 and 9 Nov) had one order of 1575 INR.
        Assert.Equal(1575, r.Previous.NetInr);
        Assert.Equal(Math.Round((5650m - 1575m) / 1575m, 4), r.NetChange);

        Assert.Equal(["Cash", "Khalti", "UPI", "eSewa"], r.PaymentMix.Select(m => m.Method)); // 2100, 2000 (3200 NPR), 1050, 1000 (1600 NPR) INR
        Assert.Equal(1m, r.PaymentMix.Sum(m => m.Share), 2);
        Assert.Equal(24, r.Hours.Count);
        Assert.Equal(1, r.Hours.Single(h => h.Hour == 0).Orders); // Kathmandu 00:05
        Assert.Equal(1, r.Hours.Single(h => h.Hour == 23).Orders); // Delhi 23:50
        Assert.NotEmpty(r.TopItems);
    }

    [Fact]
    public async Task Managers_see_only_their_outlet_and_cashiers_see_none()
    {
        var manager = await factory.As("thamel.manager");
        var own = await Get(manager, "from=2026-11-10&to=2026-11-11");
        Assert.Equal(thamel, own.Outlets.Single().OutletId);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/reports/sales?outletId={connaught}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.cashier")).GetAsync("/api/reports/sales")).StatusCode);
    }

    [Fact]
    public async Task Ranges_are_checked_and_long_ranges_group_by_month()
    {
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.GetAsync("/api/reports/sales?from=2026-11-12&to=2026-11-10")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.GetAsync("/api/reports/sales?from=2025-01-01&to=2026-11-10")).StatusCode);
        var year = await Get(hq, "from=2026-01-01&to=2026-12-31");
        Assert.Equal(SalesGroup.Month, year.GroupBy);
        Assert.Equal(12, year.Periods.Count);
        Assert.Equal("Nov 2026", year.Periods[10].Label);
    }

    [Fact]
    public async Task Csv_has_a_row_per_outlet_per_day()
    {
        var hq = await factory.As("hq");
        var res = await hq.GetAsync($"/api/reports/sales.csv?from=2026-11-10&to=2026-11-11&outletId={thamel}");
        Assert.Equal("text/csv", res.Content.Headers.ContentType!.MediaType);
        var lines = (await res.Content.ReadAsStringAsync()).Trim().Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.Equal("2026-11-11,Thamel,Nepal,NPR,2,4800.00,552.21,800.00,4000.00,2500.00", lines[2]);
    }
}
