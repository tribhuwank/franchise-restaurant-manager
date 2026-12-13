using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class CateringTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task A_website_request_is_quoted_accepted_confirmed_by_deposit_prepped_delivered_and_booked()
    {
        var web = factory.CreateClient();
        var manager = await factory.As("connaughtplace.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var shop = (await web.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!;
        var dish = shop.Menu.OrderBy(m => m.Id).First();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var ask = new { outletId = outlet, name = "Priya Nair", phone = "9876543210", company = "Acme Ltd", eventDate = today.AddDays(10), eventTime = "13:00", guests = 40,
            delivery = true, address = "Acme office, Connaught Place", notes = "Lunch buffet", lines = new[] { new { menuItemId = dish.Id, quantity = 40 } } };
        Assert.Contains("days before", await (await web.PostAsJsonAsync("/api/shop/catering", ask with { eventDate = today.AddDays(1) }, Json)).Content.ReadAsStringAsync());
        Assert.Contains("guests or more", await (await web.PostAsJsonAsync("/api/shop/catering", ask with { guests = 4 }, Json)).Content.ReadAsStringAsync());
        var made = await web.PostAsJsonAsync("/api/shop/catering", ask, Json);
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var code = (await made.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("code").GetString()!;
        Assert.Equal(HttpStatusCode.Conflict, (await web.PostAsync($"/api/shop/catering/{code}/accept", null)).StatusCode); // not priced yet

        var list = (await manager.GetFromJsonAsync<List<CateringDto>>($"/api/outlets/{outlet}/catering", Json))!;
        var c = list.Single(x => x.Code == code);
        Assert.Equal("Requested", c.Status);
        Assert.Equal(dish.Price * 40 * 1.05m, c.Total); // India: 5% GST on top

        // 10% bulk discount and a 500 delivery fee: (40 × price × 0.9 + 500) + 5% GST; 50% deposit.
        var cook = await factory.As("connaughtplace.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PutAsJsonAsync($"/api/outlets/{outlet}/catering/{c.Id}/quote", new { lines = ask.lines, discountPercent = 10, deliveryFee = 500 }, Json)).StatusCode);
        c = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/catering/{c.Id}/quote", new { lines = ask.lines, discountPercent = 10, deliveryFee = 500 }, Json))
            .Content.ReadFromJsonAsync<CateringDto>(Json))!;
        var sub = Math.Round(dish.Price * 40 * 0.9m, 2) + 500;
        Assert.Equal(sub, c.Subtotal);
        Assert.Equal(Math.Round(sub * 0.05m, 2), c.Tax);
        Assert.Equal(Math.Round(c.Total / 2, 0, MidpointRounding.AwayFromZero), c.DepositDue);
        var pub = (await (await web.PostAsync($"/api/shop/catering/{code}/accept", null)).Content.ReadFromJsonAsync<CateringPublic>(Json))!;
        Assert.Equal("Accepted", pub.Status);
        Assert.Equal("Priya", pub.CustomerName);

        // A part payment doesn't confirm it; reaching the deposit does.
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/catering/{c.Id}/payments", new { amount = 1, method = "eSewa" }, Json)).StatusCode);
        c = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/catering/{c.Id}/payments", new { amount = 1000, method = "UPI", reference = "UPI123" }, Json)).Content.ReadFromJsonAsync<CateringDto>(Json))!;
        Assert.Equal("Accepted", c.Status);
        c = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/catering/{c.Id}/payments", new { amount = c.DepositDue - 1000, method = "Bank" }, Json)).Content.ReadFromJsonAsync<CateringDto>(Json))!;
        Assert.Equal("Confirmed", c.Status);

        // The cook sees the prep list with ingredients from the dish's recipe.
        var prep = (await cook.GetFromJsonAsync<CateringPrep>($"/api/outlets/{outlet}/catering/prep?days=14", Json))!;
        Assert.Equal(40, Assert.Single(prep.Events).Lines.Single().Quantity);
        Assert.NotEmpty(prep.Ingredients);

        // Delivered with the balance still owed, then paid in cash: closed.
        c = (await (await manager.PostAsync($"/api/outlets/{outlet}/catering/{c.Id}/delivered", null)).Content.ReadFromJsonAsync<CateringDto>(Json))!;
        Assert.Equal("Delivered", c.Status);
        c = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/catering/{c.Id}/payments", new { amount = c.Balance, method = "Cash" }, Json)).Content.ReadFromJsonAsync<CateringDto>(Json))!;
        Assert.Equal("Closed", c.Status);

        var hq = await factory.As("hq");
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!.Where(j => j.Source == "catering").ToList();
        Assert.Equal(c.Total, journals.Sum(j => j.Lines.Where(l => l.AccountCode == "2600").Sum(l => l.Credit)));
        Assert.Equal(c.Total, journals.Sum(j => j.Lines.Where(l => l.AccountCode == "2600").Sum(l => l.Debit)));
        Assert.Equal(c.Subtotal, journals.Sum(j => j.Lines.Where(l => l.AccountCode == "4000").Sum(l => l.Credit)));
        var all = (await hq.GetFromJsonAsync<CateringOverview>("/api/catering", Json))!;
        Assert.Contains(all.Orders, x => x.Id == c.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/catering")).StatusCode);
    }
}
