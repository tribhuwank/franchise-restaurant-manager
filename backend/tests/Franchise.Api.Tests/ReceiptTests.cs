using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

public class ReceiptTextTests
{
    static Order Sample(string currency, decimal sub, decimal tax, decimal total) => new()
    {
        Number = 1042, Type = OrderType.DineIn, PaymentMethod = "eSewa", Currency = currency, Subtotal = sub, Tax = tax, Total = total,
        CreatedAt = new DateTimeOffset(2026, 12, 11, 6, 0, 0, TimeSpan.Zero),
        Lines = [new OrderLine { Name = "A very long menu item name that will certainly not fit on one line", Quantity = 2, UnitPrice = 340 }],
    };

    [Fact]
    public void Nepal_receipt_shows_vat_inside_the_total_in_kathmandu_time()
    {
        var outlet = new Outlet { Name = "Thamel", City = "Kathmandu", CountryCode = "NP", LegalName = "Sample Foods Pvt Ltd", TaxRegistration = "123456789" };
        var r = Receipts.Build(outlet, Sample("NPR", 601.77m, 78.23m, 680m));
        Assert.Equal("VAT 13% (included)", r.TaxLabel);
        Assert.Equal("PAN", r.TaxRegistrationLabel);
        Assert.Equal("11 Dec 2026, 11:45", r.LocalTime); // UTC+5:45
        Assert.Contains("Total NPR", r.Text);
        Assert.StartsWith("NEPALI GRAINS", r.Text.TrimStart());
        Assert.Contains("PAN: 123456789", r.Text);
        Assert.DoesNotContain("Subtotal", r.Text);
    }

    [Fact]
    public void India_receipt_adds_gst_below_the_subtotal()
    {
        var outlet = new Outlet { Name = "Koramangala", City = "Bengaluru", CountryCode = "IN" };
        var r = Receipts.Build(outlet, Sample("INR", 680m, 34m, 714m));
        Assert.Equal("GST 5%", r.TaxLabel);
        Assert.Null(r.TaxRegistrationLabel);
        Assert.Equal("11 Dec 2026, 11:30", r.LocalTime); // UTC+5:30
        Assert.True(r.Text.IndexOf("Subtotal") < r.Text.IndexOf("GST 5%"));
        Assert.Contains("714.00", r.Text);
    }

    [Fact]
    public void Every_text_line_fits_an_80mm_printer()
    {
        var outlet = new Outlet { Name = "Lakeside", City = "Pokhara", CountryCode = "NP", Address = "Lakeside Road, Ward 6, Pokhara, Gandaki Province, Nepal", ReceiptFooter = "Thank you for dining with us. Please come again soon!" };
        var r = Receipts.Build(outlet, Sample("NPR", 601.77m, 78.23m, 680m));
        Assert.All(r.Text.Split('\n'), l => Assert.True(l.TrimEnd('\r').Length <= Receipts.Width, $"Too wide: '{l}'"));
    }
}

[Collection("db")]
public class ReceiptApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Cashier_gets_a_receipt_with_outlet_details_set_by_head_office()
    {
        var cashier = await factory.As("thamel.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single();
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.NoContent, (await hq.PutAsJsonAsync($"/api/outlets/{outlet.Id}/details",
            new { legalName = "Sample Foods Pvt Ltd", address = "Thamel, Kathmandu", taxRegistration = "600000000", receiptFooter = "Dhanyabad" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync($"/api/outlets/{outlet.Id}/details", new { legalName = "x" })).StatusCode);

        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet.Id}/menu", Json))!.First(m => m.Available);
        var order = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet.Id}/orders",
            new { type = "DineIn", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;

        var receipt = (await cashier.GetFromJsonAsync<ReceiptDto>($"/api/outlets/{outlet.Id}/orders/{order.Id}/receipt", Json))!;
        Assert.Equal(order.Number, receipt.OrderNumber);
        Assert.Equal(order.Total, receipt.Total);
        Assert.Contains("PAN: 600000000", receipt.Text);
        Assert.Contains("Dhanyabad", receipt.Text);

        var cook = await factory.As("thamel.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync($"/api/outlets/{outlet.Id}/orders/{order.Id}/receipt")).StatusCode);
    }
}
