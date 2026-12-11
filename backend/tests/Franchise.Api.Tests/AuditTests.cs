using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class AuditTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Changes_and_refusals_are_recorded_with_who_and_where_but_reads_are_not()
    {
        var cashier = await factory.As("thamel.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        var lunch = (await cashier.GetFromJsonAsync<List<DiscountDto>>($"/api/outlets/{outlet}/discounts", Json))!.Single(d => d.Name == "Weekday lunch 10%");
        var res = await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Cash", discountId = lunch.Id, lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json);
        var order = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        // A cashier can't cancel a paid order, and can't add tables.
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tables", new { name = "X", seats = 2 })).StatusCode);
        var manager = await factory.As("thamel.manager");
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)).StatusCode);

        var hq = await factory.As("hq");
        var log = (await hq.GetFromJsonAsync<AuditPage>($"/api/audit?outletId={outlet}", Json))!.Entries;
        var placed = log.Single(e => e.Action == "Order placed" && e.Note!.Contains($"#{order.Number}"));
        Assert.Equal("Cashier", placed.Role);
        Assert.Equal("Thamel", placed.Outlet);
        Assert.Equal(201, placed.Status);
        Assert.Contains("discount", placed.Note);
        Assert.Contains(log, e => e.Action == "Order cancelled" && e.Status == 403 && e.Role == "Cashier");
        Assert.Contains(log, e => e.Action == "Order cancelled" && e.Status == 200 && e.Role == "Manager");
        Assert.Contains(log, e => e.Action == "POST /api/outlets/{outletId}/tables" && e.Status == 403);
        Assert.DoesNotContain(log, e => e.Method == "GET");
        Assert.DoesNotContain(log, e => e.Path.Contains("login"));

        var refused = (await hq.GetFromJsonAsync<AuditPage>($"/api/audit?outletId={outlet}&refused=true", Json))!.Entries;
        Assert.All(refused, e => Assert.True(e.Status >= 400));

        // Managers read their own outlet's log only; cashiers can't read it.
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/outlets/{outlet}/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/audit")).StatusCode);
    }

    [Fact]
    public async Task The_database_refuses_to_change_or_delete_entries()
    {
        var hq = await factory.As("hq");
        await hq.PostAsJsonAsync("/api/discounts", new { name = "Audit probe", kind = "Percent", value = 5 }, Json);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        Assert.True(await db.AuditEntries.AnyAsync(e => e.Action == "Offer added"));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM \"AuditEntries\""));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("UPDATE \"AuditEntries\" SET \"Status\" = 200"));
    }
}
