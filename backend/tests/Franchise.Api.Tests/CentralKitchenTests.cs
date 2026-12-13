using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class CentralKitchenTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    record Ing(int Id, string Name, string Unit);

    [Fact]
    public async Task A_kitchen_makes_batches_sends_them_oldest_first_and_the_outlet_receives_them_into_stock_and_the_books()
    {
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/kitchens", new { name = "X", city = "Kathmandu", countryCode = "NP", prefix = "K1" }, Json)).StatusCode);
        var k = (await (await hq.PostAsJsonAsync("/api/kitchens", new { name = "Kathmandu central kitchen", city = "Kathmandu", countryCode = "NP", prefix = "ktm" }, Json))
            .Content.ReadFromJsonAsync<KitchenSummaryDto>(Json))!;
        Assert.Equal("KTM", k.Prefix);
        var ings = (await hq.GetFromJsonAsync<List<Ing>>("/api/ingredients", Json))!;
        int Id(string n) => ings.Single(i => i.Name == n).Id;
        var basis = (await (await hq.PostAsJsonAsync("/api/ingredients", new { name = "Makhani base", unit = "kg" }, Json)).Content.ReadFromJsonAsync<Ing>(Json))!;

        (await hq.PutAsJsonAsync("/api/kitchens/recipes", new { ingredientId = basis.Id, batchYield = 5, shelfLifeDays = 2, method = "Simmer 40 minutes",
            lines = new[] { new { ingredientId = Id("Paneer"), quantity = 2m }, new { ingredientId = Id("Milk"), quantity = 1m } } }, Json)).EnsureSuccessStatusCode();
        // Nothing in the kitchen yet.
        Assert.Contains("Not enough", await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/batches", new { ingredientId = basis.Id }, Json)).Content.ReadAsStringAsync());
        (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/goods-in", new { ingredientId = Id("Paneer"), quantity = 10, unitCost = 400, supplier = "Valley Dairy" }, Json)).EnsureSuccessStatusCode();
        (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/goods-in", new { ingredientId = Id("Milk"), quantity = 5, unitCost = 80 }, Json)).EnsureSuccessStatusCode();

        var view = (await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/batches", new { ingredientId = basis.Id, batches = 1 }, Json)).Content.ReadFromJsonAsync<KitchenDto>(Json))!;
        view = (await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/batches", new { ingredientId = basis.Id, batches = 1 }, Json)).Content.ReadFromJsonAsync<KitchenDto>(Json))!;
        Assert.Equal(2, view.Batches.Count);
        Assert.EndsWith("-01", view.Batches[0].Code);
        Assert.StartsWith("KTM-", view.Batches[0].Code);
        Assert.Equal(176, view.Batches[0].UnitCost); // (2 × 400 + 80) / 5
        Assert.Equal(2, view.Batches[0].DaysLeft);
        Assert.Equal(6, view.Stock.Single(s => s.Name == "Paneer").Quantity);
        Assert.Equal(2, view.Kitchen.ExpiringSoon);

        // The outlet orders from the central kitchen; it shows up to send.
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var po = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders", new { ingredientId = basis.Id, quantity = 7 }, Json)).Content.ReadFromJsonAsync<PurchaseOrderDto>(Json))!;
        view = (await hq.GetFromJsonAsync<KitchenDto>($"/api/kitchens/{k.Id}", Json))!;
        var line = view.ToSend.Single(t => t.OutletId == outlet).Lines.Single();
        Assert.Equal(po.Id, line.PurchaseOrderId);
        Assert.Equal(10, line.Available);

        // Not to India; not more than there is; then 7 sent: all of batch 01 and 2 from batch 02.
        var delhi = (await (await factory.As("connaughtplace.manager")).GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/deliveries", new { outletId = delhi, lines = new[] { new { ingredientId = basis.Id, quantity = 1 } } }, Json)).StatusCode);
        Assert.Contains("short", await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/deliveries", new { outletId = outlet, lines = new[] { new { ingredientId = basis.Id, quantity = 50 } } }, Json)).Content.ReadAsStringAsync());
        view = (await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/deliveries",
            new { outletId = outlet, lines = new[] { new { ingredientId = basis.Id, quantity = 7m, purchaseOrderId = (int?)po.Id } } }, Json)).Content.ReadFromJsonAsync<KitchenDto>(Json))!;
        var sent = view.Deliveries.Single();
        Assert.Equal([5m, 2m], sent.Lines.Select(l => l.Quantity).ToArray());
        Assert.Equal(view.Batches[0].Code, sent.Lines[0].BatchCode);
        Assert.Empty(view.ToSend);
        Assert.Equal(3, view.Batches.Single(b => b.Remaining > 0).Remaining);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/deliveries",
            new { outletId = outlet, lines = new[] { new { ingredientId = basis.Id, quantity = 1m, purchaseOrderId = (int?)po.Id } } }, Json)).StatusCode);

        // The outlet receives it (one short), into stock; its order is filled and the goods show as "use soon".
        var cashier = await factory.As("thamel.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/kitchen-deliveries")).StatusCode);
        var cook = await factory.As("thamel.cook");
        var mine = (await cook.GetFromJsonAsync<OutletKitchenDeliveriesDto>($"/api/outlets/{outlet}/kitchen-deliveries", Json))!;
        Assert.Equal("Sent", mine.Deliveries.Single().Status);
        var got = (await (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/kitchen-deliveries/{sent.Id}/receive",
            new { lines = new[] { new { lineId = sent.Lines[1].Id, receivedQuantity = 1m } } }, Json)).Content.ReadFromJsonAsync<KitchenDeliveryDto>(Json))!;
        Assert.Equal("Received", got.Status);
        Assert.Equal(6 * 176, got.Value);
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/kitchen-deliveries/{sent.Id}/receive", new { }, Json)).StatusCode);
        var stock = (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.Single(s => s.IngredientId == basis.Id);
        Assert.Equal(6, stock.Quantity);
        Assert.Equal("Received", (await manager.GetFromJsonAsync<List<PurchaseOrderDto>>($"/api/outlets/{outlet}/purchase-orders", Json))!.Single(p => p.Id == po.Id).Status);
        mine = (await cook.GetFromJsonAsync<OutletKitchenDeliveriesDto>($"/api/outlets/{outlet}/kitchen-deliveries", Json))!;
        Assert.Equal(2, mine.UseSoon.Count);

        // Books: the outlet bought food it owes head office for; head office earned it (in rupees) and bought the raw goods.
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!;
        var j = journals.Single(x => x.Source == "kitchen");
        Assert.Equal(1056, j.Lines.Single(l => l.AccountCode == "5000").Debit);
        Assert.Equal(1056, j.Lines.Single(l => l.AccountCode == "2400").Credit);
        var hqBook = (await hq.GetFromJsonAsync<List<JournalDto>>("/api/accounting/hq/journals", Json))!;
        Assert.Equal(660, hqBook.Single(x => x.SourceKey == $"kitchen-hq:{sent.Id}").Lines.Single(l => l.AccountCode == "4520").Credit); // 1056 NPR / 1.6
        Assert.Equal(2750, hqBook.Where(x => x.Source == "kitchen-in").Sum(x => x.Lines.Single(l => l.AccountCode == "5000").Debit)); // (4000 + 400) NPR / 1.6
        Assert.True((await hq.GetFromJsonAsync<BalanceSheet>("/api/accounting/hq/balance-sheet", Json))!.Balanced);

        // A delivery cancelled before it's received puts everything back; a batch can be thrown away.
        view = (await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/deliveries", new { outletId = outlet, lines = new[] { new { ingredientId = basis.Id, quantity = 2m } } }, Json))
            .Content.ReadFromJsonAsync<KitchenDto>(Json))!;
        var second = view.Deliveries.First(d => d.Status == "Sent");
        view = (await (await hq.PostAsync($"/api/kitchens/{k.Id}/deliveries/{second.Id}/cancel", null)).Content.ReadFromJsonAsync<KitchenDto>(Json))!;
        var left = view.Batches.Single(b => b.Remaining > 0);
        Assert.Equal(3, left.Remaining);
        view = (await (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/batches/{left.Id}/discard", new { reason = "Fridge failed" }, Json)).Content.ReadFromJsonAsync<KitchenDto>(Json))!;
        Assert.Equal("Discarded", view.Batches.Single(b => b.Id == left.Id).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/kitchens")).StatusCode);
    }
}
