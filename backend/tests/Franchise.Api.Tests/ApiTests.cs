using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    // Head office can use every endpoint; role limits are covered in AccessTests.
    HttpClient http = null!;
    public async Task InitializeAsync() => http = await factory.As("owner");
    public Task DisposeAsync() => Task.CompletedTask;

    async Task<OutletDto> Outlet(string country) =>
        (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.First(o => o.CountryCode == country);

    async Task<List<OutletMenuItemDto>> MenuOf(int outletId) =>
        (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outletId}/menu", Json))!;

    async Task<List<StockDto>> StockOf(int outletId) =>
        (await http.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outletId}/stock", Json))!;

    Task<HttpResponseMessage> Place(int outletId, string pay, params (int Id, int Qty)[] lines) =>
        http.PostAsJsonAsync($"/api/outlets/{outletId}/orders",
            new { type = "Takeaway", paymentMethod = pay, lines = lines.Select(l => new { menuItemId = l.Id, quantity = l.Qty }) }, Json);

    [Fact]
    public async Task Lists_two_outlets_in_each_country_with_local_currency()
    {
        var outlets = await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json);
        Assert.Equal(2, outlets!.Count(o => o.CountryCode == "NP" && o.Currency == "NPR"));
        Assert.Equal(2, outlets!.Count(o => o.CountryCode == "IN" && o.Currency == "INR"));
    }

    [Fact]
    public async Task India_order_adds_gst_and_takes_recipe_out_of_stock()
    {
        var o = await Outlet("IN");
        var burger = (await MenuOf(o.Id)).First(m => m.Name == "Classic veg burger");
        var bunsBefore = (await StockOf(o.Id)).First(s => s.Name == "Burger buns").Quantity;

        var res = await Place(o.Id, "UPI", (burger.Id, 2));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var order = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;

        Assert.Equal("INR", order.Currency);
        Assert.Equal(burger.Price * 2, order.Subtotal);
        Assert.Equal(Math.Round(burger.Price * 2 * 0.05m, 2), order.Tax);
        Assert.Equal(order.Subtotal + order.Tax, order.Total);
        Assert.Equal(bunsBefore - 2, (await StockOf(o.Id)).First(s => s.Name == "Burger buns").Quantity);
    }

    [Fact]
    public async Task Nepal_order_total_equals_menu_price_with_vat_inside()
    {
        var o = await Outlet("NP");
        var pizza = (await MenuOf(o.Id)).First(m => m.Name == "Margherita pizza");
        var order = (await (await Place(o.Id, "eSewa", (pizza.Id, 1))).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("NPR", order.Currency);
        Assert.Equal(pizza.Price, order.Total);
        Assert.Equal(order.Total, order.Subtotal + order.Tax);
    }

    [Fact]
    public async Task Rejects_a_payment_method_not_used_in_that_country()
    {
        var o = await Outlet("NP");
        var item = (await MenuOf(o.Id)).First();
        var res = await Place(o.Id, "UPI", (item.Id, 1));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Rejects_items_the_outlet_has_switched_off()
    {
        var o = await Outlet("IN");
        var item = (await MenuOf(o.Id)).First(m => m.Name == "Cold coffee");
        await http.PutAsJsonAsync($"/api/outlets/{o.Id}/menu/{item.Id}/availability", new { available = false }, Json);
        Assert.False((await MenuOf(o.Id)).First(m => m.Id == item.Id).Available);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(o.Id, "Cash", (item.Id, 1))).StatusCode);
        await http.PutAsJsonAsync($"/api/outlets/{o.Id}/menu/{item.Id}/availability", new { available = true }, Json);
    }

    [Fact]
    public async Task Kitchen_moves_a_ticket_from_new_to_served_and_no_further()
    {
        var o = await Outlet("IN");
        var item = (await MenuOf(o.Id)).First();
        var order = (await (await Place(o.Id, "Cash", (item.Id, 1))).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        foreach (var expected in new[] { "Preparing", "Ready", "Served" })
        {
            var r = await http.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);
            Assert.Equal(expected, (await r.Content.ReadFromJsonAsync<OrderDto>(Json))!.Status);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null)).StatusCode);
    }

    [Fact]
    public async Task Purchase_order_tops_up_to_par_when_received()
    {
        var o = await Outlet("NP");
        var item = (await MenuOf(o.Id)).First(m => m.Name == "Peri peri fries");
        for (var i = 0; i < 12; i++) await Place(o.Id, "Cash", (item.Id, 10)); // 21.6 kg of a 30 kg par
        var fries = (await StockOf(o.Id)).First(s => s.Name == "Frozen fries");
        Assert.True(fries.Low);

        var po = (await (await http.PostAsJsonAsync($"/api/outlets/{o.Id}/purchase-orders", new { ingredientId = fries.IngredientId }, Json))
            .Content.ReadFromJsonAsync<PurchaseOrderDto>(Json))!;
        Assert.Equal(Math.Ceiling(fries.ParLevel - fries.Quantity), po.Quantity);
        Assert.Equal(po.Quantity, (await StockOf(o.Id)).First(s => s.Name == "Frozen fries").OnOrder);

        await http.PostAsync($"/api/outlets/{o.Id}/purchase-orders/{po.Id}/receive", null);
        var after = (await StockOf(o.Id)).First(s => s.Name == "Frozen fries");
        Assert.False(after.Low);
        Assert.Equal(0, after.OnOrder);
    }

    [Fact]
    public async Task Staff_clock_in_and_out_once_each()
    {
        var o = await Outlet("IN");
        var s = (await http.GetFromJsonAsync<List<StaffDto>>($"/api/outlets/{o.Id}/staff", Json))!.First();
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/outlets/{o.Id}/staff/{s.Id}/clock-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync($"/api/outlets/{o.Id}/staff/{s.Id}/clock-in", null)).StatusCode);
        Assert.True((await http.GetFromJsonAsync<List<StaffDto>>($"/api/outlets/{o.Id}/staff", Json))!.First(x => x.Id == s.Id).ClockedIn);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/outlets/{o.Id}/staff/{s.Id}/clock-out", null)).StatusCode);
    }

    [Fact]
    public async Task Head_office_report_converts_nepal_sales_to_inr()
    {
        var o = await Outlet("NP");
        var item = (await MenuOf(o.Id)).First();
        await Place(o.Id, "Khalti", (item.Id, 1));
        var r = (await http.GetFromJsonAsync<FranchiseDayDto>("/api/reports/today", Json))!;
        var row = r.Outlets.First(x => x.OutletId == o.Id);
        Assert.Equal("INR", r.ReportingCurrency);
        Assert.Equal(Math.Round(row.Sales / 1.6m, 2), row.SalesInr);
        Assert.Equal(r.Outlets.Sum(x => x.SalesInr), r.SalesInr);
    }
}
