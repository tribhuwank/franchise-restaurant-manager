using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;
using Franchise.Api.Payments;

namespace Franchise.Api.Tests;

[Collection("db")]
public class TableQrTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    record QrList(bool QrOrdering, List<TableQrDto> Tables);

    [Fact]
    public async Task Seated_guests_order_call_staff_and_pay_from_the_table()
    {
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var codes = (await manager.GetFromJsonAsync<QrList>($"/api/outlets/{outlet}/table-qr", Json))!;
        Assert.True(codes.QrOrdering);
        var t1 = codes.Tables[0];
        Assert.StartsWith("https://shop.test/t/", t1.Url);
        var token = t1.Url.Split('/').Last();
        var guest = factory.CreateClient();

        // Before staff seat anyone, the page shows the menu but won't take orders.
        var page = (await guest.GetFromJsonAsync<QrTable>($"/api/shop/table/{token}", Json))!;
        Assert.Equal(t1.Table, page.Table);
        Assert.False(page.Ordering);
        Assert.NotEmpty(page.Menu);
        var dish = page.Menu[0];
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/table/{token}/order", new { lines = new[] { new { menuItemId = dish.Id, quantity = 1 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/api/shop/table/aaaaaaaaaaaaaaaa")).StatusCode);

        var cashier = await factory.As("thamel.cashier");
        Assert.Equal(HttpStatusCode.Created, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tables/{t1.TableId}/tabs", new { covers = 2 })).StatusCode);

        var res = await guest.PostAsJsonAsync($"/api/shop/table/{token}/order", new { lines = new[] { new { menuItemId = dish.Id, quantity = 2 } }, clientOrderId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        page = (await res.Content.ReadFromJsonAsync<QrTable>(Json))!;
        Assert.Single(page.Rounds);
        Assert.Equal("New", page.Rounds[0].Status);
        Assert.Equal(2, page.ToPay.Single().Quantity);
        Assert.Equal(2 * dish.Price, page.Total); // Nepal: prices include VAT
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/table/{token}/order", new { lines = new[] { new { menuItemId = dish.Id, quantity = 31 } } })).StatusCode);

        // The kitchen gets it as a round for the table.
        var open = (await cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{outlet}/orders?open=true", Json))!;
        Assert.Contains(open, o => o.Kind == "TabRound" && o.TableName == t1.Table);

        // Asking for the bill reaches staff phones and shows on the tables list until someone sees to it.
        const string till = "ExponentPushToken[thamel-till]";
        await cashier.PostAsJsonAsync("/api/devices", new { token = till, platform = "android" });
        page = (await (await guest.PostAsJsonAsync($"/api/shop/table/{token}/call", new { kind = "bill" })).Content.ReadFromJsonAsync<QrTable>(Json))!;
        Assert.Equal("bill", page.Call);
        Assert.Contains(factory.Alerts.To(till), a => a.Text.Contains("would like the bill"));
        var tables = (await cashier.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{outlet}/tables", Json))!;
        Assert.Equal("bill", tables.Single(x => x.Id == t1.TableId).Call);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsync($"/api/outlets/{outlet}/tables/{t1.TableId}/call/done", null)).StatusCode);

        // Paying with a wallet: the bill waits for the money, and no more rounds go in meanwhile.
        factory.Khalti.Next = CheckState.Pending;
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/table/{token}/pay", new { method = "Cash" })).StatusCode);
        page = (await (await guest.PostAsJsonAsync($"/api/shop/table/{token}/pay", new { method = "Khalti" })).Content.ReadFromJsonAsync<QrTable>(Json))!;
        var bill = Assert.Single(page.Bills);
        Assert.Equal("AwaitingPayment", bill.Status);
        Assert.StartsWith("https://pay.test/", bill.Payment!.CheckoutUrl);
        Assert.Empty(page.ToPay);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/table/{token}/order", new { lines = new[] { new { menuItemId = dish.Id, quantity = 1 } } })).StatusCode);

        factory.Khalti.Next = CheckState.Paid;
        page = (await (await guest.PostAsync($"/api/shop/table/{token}/check", null)).Content.ReadFromJsonAsync<QrTable>(Json))!;
        Assert.False(page.Open); // paid in full, so the table's bill closed
        Assert.Equal("Paid", page.Bills.Single().Payment!.Status);

        // Managers can switch it off, and give a table a new code; the old one stops working.
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/outlets/{outlet}/tables/{t1.TableId}/qr", null)).StatusCode);
        var fresh = (await (await manager.PostAsync($"/api/outlets/{outlet}/tables/{t1.TableId}/qr", null)).Content.ReadFromJsonAsync<TableQrDto>(Json))!;
        Assert.NotEqual(t1.Url, fresh.Url);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/shop/table/{token}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/qr-ordering", new { on = false })).StatusCode);
        page = (await guest.GetFromJsonAsync<QrTable>($"/api/shop/table/{fresh.Url.Split('/').Last()}", Json))!;
        Assert.Contains("off", page.Closed);
    }
}
