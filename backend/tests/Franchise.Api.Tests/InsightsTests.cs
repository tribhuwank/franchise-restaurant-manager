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

[Collection("db")]
public class InsightsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Same_weekday_average_counts_recent_weeks_more_and_skips_days_before_opening()
    {
        var target = new DateOnly(2026, 12, 14);
        var (v, lo, hi, n) = Insights.SameWeekday(target, new DateOnly(2026, 1, 1), target.AddDays(-1), d => d >= target.AddDays(-28) ? 2000 : 1000);
        Assert.Equal(8, n);
        Assert.Equal(1722m, Math.Round(v!.Value));
        Assert.Equal((1000m, 2000m), (lo, hi));
        // Opened three weeks ago: only those three weeks count.
        Assert.Equal(3, Insights.SameWeekday(target, target.AddDays(-21), target.AddDays(-1), _ => 500).Weeks);
        Assert.Null(Insights.SameWeekday(target, target, target.AddDays(-1), _ => 500).Value);
    }

    [Fact]
    public async Task Owner_sees_forecast_prep_best_and_worst_dishes_and_busy_hours()
    {
        var owner = await factory.As("owner");
        var manager = await factory.As("koramangala.manager");
        var outlets = (await owner.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!;
        var kor = outlets.Single(o => o.Name == "Koramangala");
        var ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, ist).DateTime);
        var tomorrow = today.AddDays(1);
        int dishId, quietId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var menu = await db.MenuItems.Where(m => m.Active).OrderBy(m => m.Id).ToListAsync();
            (dishId, quietId) = (menu[0].Id, menu[^1].Id);
            var n = 90000;
            for (var d = today.AddDays(-56); d < today; d = d.AddDays(1))
            {
                var busy = d.DayOfWeek == tomorrow.DayOfWeek && d >= today.AddDays(-28);
                var at = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(new TimeOnly(13, 10)), ist), TimeSpan.Zero);
                db.Orders.Add(new Order
                {
                    OutletId = kor.Id, Number = n++, Type = OrderType.DineIn, Status = OrderStatus.Served, PaymentMethod = "Cash", Currency = "INR",
                    Subtotal = busy ? 2000 : 1000, Total = busy ? 2000 : 1000, CreatedAt = at, ReceivedAt = at, UpdatedAt = at, Kind = OrderKind.Normal,
                    Lines = [new OrderLine { MenuItemId = dishId, Name = menu[0].Name, Quantity = d.DayOfWeek == tomorrow.DayOfWeek && busy ? 2 : 1, UnitPrice = busy ? 1000 : 1000 }],
                });
            }
            await db.SaveChangesAsync();
        }

        var all = (await owner.GetFromJsonAsync<InsightsDto>("/api/insights?days=28", Json))!;
        var k = all.Outlets.Single(o => o.OutletId == kor.Id);
        Assert.Equal(28, k.Orders);
        Assert.Equal(1000m * 24 + 2000m * 4, k.Sales);
        Assert.Equal(0.143m, k.Change); // 32,000 against 28,000 the 4 weeks before
        var next = k.Forecast.Single(f => f.Date == tomorrow);
        Assert.Equal(1722m, next.Sales);
        Assert.Equal((1000m, 2000m, 8), (next.Low, next.High, next.Weeks));
        Assert.Equal(1m * 1000, k.Forecast.Single(f => f.Date == tomorrow.AddDays(1)).Sales);
        Assert.Equal(2, Assert.Single(k.Prep).Quantity);
        Assert.Equal(tomorrow, k.PrepFor);
        Assert.EndsWith("13:00", k.BusiestTime);
        Assert.Equal(28, all.Heat.Sum(row => row[13]));
        Assert.Equal(dishId, all.Best[0].MenuItemId);
        Assert.Contains(all.Worst, d => d.MenuItemId == quietId && d.Quantity == 0);
        Assert.Contains("same weekday", all.Method);

        // A manager sees only their own outlet.
        var mine = (await manager.GetFromJsonAsync<InsightsDto>("/api/insights", Json))!;
        Assert.Equal(kor.Id, Assert.Single(mine.Outlets).OutletId);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/insights?outletId={outlets.First(o => o.Id != kor.Id).Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("koramangala.cashier")).GetAsync("/api/insights")).StatusCode);
    }
}
