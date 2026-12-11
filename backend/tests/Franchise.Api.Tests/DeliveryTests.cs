using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class DeliveryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet, OutletMenuItemDto Item)> Setup(string user)
    {
        var http = await factory.As(user);
        var outlet = (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Available);
        return (http, outlet, item);
    }

    static Task<HttpResponseMessage> Place(HttpClient http, int outlet, int itemId, int qty, string channel, string? id, string? pay = null) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new
        {
            type = "Takeaway", paymentMethod = pay ?? channel, channel, channelOrderId = id,
            lines = new[] { new { menuItemId = itemId, quantity = qty } },
        }, Json);

    [Fact]
    public async Task Tills_see_their_countrys_apps()
    {
        var (http, outlet, _) = await Setup("koramangala.cashier");
        var apps = (await http.GetFromJsonAsync<List<ChannelDto>>($"/api/outlets/{outlet}/channels", Json))!;
        Assert.Equal(["Swiggy", "Zomato"], apps.Select(a => a.Name).ToArray());
        var (np, npOutlet, _) = await Setup("thamel.cashier");
        Assert.Equal(["Foodmandu", "Pathao Food"], (await np.GetFromJsonAsync<List<ChannelDto>>($"/api/outlets/{npOutlet}/channels", Json))!.Select(a => a.Name).ToArray());
    }

    [Fact]
    public async Task A_zomato_order_goes_to_the_kitchen_paid_counts_commission_and_zomato_pays_the_gst()
    {
        var (http, outlet, item) = await Setup("koramangala.cashier");
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 1, "Zomato", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 1, "Foodmandu", "F-1")).StatusCode); // Nepal only
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 1, "Zomato", "Z-1", pay: "Cash")).StatusCode);

        var res = await Place(http, outlet, item.Id, 4, "Zomato", " 7781203 ");
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var order = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("Delivery", order.Type);
        Assert.Equal("New", order.Status);
        Assert.Equal("Paid", order.Payment!.Status);
        Assert.Equal("7781203", order.ChannelOrderId);
        Assert.True(order.TaxPaidByPlatform);
        Assert.Equal(Math.Round(order.Subtotal * 0.25m, 2), order.Commission);
        Assert.Contains((await http.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{outlet}/orders?open=true", Json))!, o => o.Id == order.Id);

        // Entered twice by mistake.
        Assert.Equal(HttpStatusCode.Conflict, (await Place(http, outlet, item.Id, 4, "Zomato", "7781203")).StatusCode);
        // Under GST section 9(5) Zomato issues the customer's invoice.
        var manager = await factory.As("koramangala.manager");
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/invoice", new { }, Json)).StatusCode);

        var report = (await manager.GetFromJsonAsync<PayoutReport>("/api/reports/delivery", Json))!;
        var row = Assert.Single(report.Rows);
        Assert.Equal("Zomato", row.Channel);
        Assert.Equal(order.Total, row.Gross);
        Assert.Equal(order.Tax, row.TaxPaidByPlatform);
        var commissionTax = Math.Round(order.Commission * 0.18m, 2);
        Assert.Equal(commissionTax, row.CommissionTax);
        Assert.Equal(order.Total - order.Tax - order.Commission - commissionTax, row.ExpectedPayout);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/reports/delivery")).StatusCode);
    }

    [Fact]
    public async Task A_foodmandu_order_keeps_its_vat_with_the_outlet()
    {
        var (http, outlet, item) = await Setup("lakeside.cashier");
        var order = (await (await Place(http, outlet, item.Id, 2, "Foodmandu", "FM-99")).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.False(order.TaxPaidByPlatform);
        Assert.Equal(item.Price * 2, order.Total); // Nepal prices include VAT
        var hq = await factory.As("hq");
        var row = (await hq.GetFromJsonAsync<PayoutReport>($"/api/reports/delivery?outletId={outlet}", Json))!.Rows.Single(r => r.Channel == "Foodmandu");
        Assert.Equal(0m, row.TaxPaidByPlatform);
        Assert.Equal(order.Total - row.Commission - row.CommissionTax, row.ExpectedPayout);

        // Head office sets the real contract rate.
        var foodmandu = (await hq.GetFromJsonAsync<List<ChannelDto>>("/api/channels", Json))!.Single(c => c.Code == "Foodmandu");
        var saved = await hq.PutAsJsonAsync($"/api/channels/{foodmandu.Id}", new { commissionRate = 0.18, commissionTaxRate = 0.13, collectsTax = false, active = true });
        Assert.Equal(0.18m, (await saved.Content.ReadFromJsonAsync<ChannelDto>(Json))!.CommissionRate);
    }
}
