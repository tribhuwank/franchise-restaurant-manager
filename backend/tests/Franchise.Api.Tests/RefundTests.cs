using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Franchise.Api.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

public class WebhookSignatureTests
{
    [Fact]
    public void Razorpay_signature_is_hex_hmac_sha256_of_the_raw_body()
    {
        const string body = """{"event":"qr_code.credited"}""";
        var sig = Convert.ToHexStringLower(HMACSHA256.HashData("s3cret"u8.ToArray(), Encoding.UTF8.GetBytes(body)));
        Assert.True(RazorpayUpiGateway.ValidSignature(body, sig, "s3cret"));
        Assert.False(RazorpayUpiGateway.ValidSignature(body + " ", sig, "s3cret"));
        Assert.False(RazorpayUpiGateway.ValidSignature(body, sig, ""));
        Assert.False(RazorpayUpiGateway.ValidSignature(body, null, "s3cret"));
    }
}

[Collection("db")]
public class RefundTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Cashier, HttpClient Manager, int Outlet, int ItemId)> Setup(string slug)
    {
        var cashier = await factory.As($"{slug}.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        return (cashier, await factory.As($"{slug}.manager"), outlet, item.Id);
    }

    static async Task<OrderDto> Place(HttpClient http, int outlet, int itemId, string pay, int quantity = 1)
    {
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = pay, lines = new[] { new { menuItemId = itemId, quantity } } }, Json);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    static string Url(int outlet, int order) => $"/api/outlets/{outlet}/orders/{order}/refunds";

    static async Task<RefundDto> Refund(HttpClient http, int outlet, int order, decimal? amount, string reason = "Cold food")
    {
        var res = await http.PostAsJsonAsync(Url(outlet, order), new { amount, reason }, Json);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<RefundDto>(Json))!;
    }

    async Task<T> InDb<T>(Func<AppDb, Task<T>> f)
    {
        using var scope = factory.Services.CreateScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    async Task<decimal> TodaySales(int outlet)
    {
        var hq = await factory.As("hq");
        return (await hq.GetFromJsonAsync<FranchiseDayDto>("/api/reports/today", Json))!.Outlets.Single(o => o.OutletId == outlet).Sales;
    }

    [Fact]
    public async Task Manager_refunds_part_of_a_cash_bill_and_cannot_refund_more_than_was_paid()
    {
        var (cashier, manager, outlet, item) = await Setup("thamel");
        var order = await Place(cashier, outlet, item, "Cash", quantity: 2);
        var before = await TodaySales(outlet);

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync(Url(outlet, order.Id), new { amount = 100, reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(Url(outlet, order.Id), new { amount = 100, reason = " " })).StatusCode);

        var r = await Refund(manager, outlet, order.Id, 100);
        Assert.Equal(RefundStatus.Processed, r.Status);
        Assert.False(r.ByProvider);
        Assert.Contains("cash drawer", r.Instruction);
        Assert.Contains("REFUND", r.Text);
        Assert.Equal(before - 100, await TodaySales(outlet));

        var tooMuch = await manager.PostAsJsonAsync(Url(outlet, order.Id), new { amount = order.Total, reason = "Again" });
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);

        var summary = (await manager.GetFromJsonAsync<RefundSummaryDto>(Url(outlet, order.Id), Json))!;
        Assert.Equal(order.Total - 100, summary.Left);
        Assert.Single(summary.Refunds);
        // A partial refund leaves the order with the kitchen.
        Assert.Equal(OrderStatus.New, await InDb(db => db.Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync()));
    }

    [Fact]
    public async Task Full_refund_before_cooking_cancels_the_order_and_restocks()
    {
        var (cashier, manager, outlet, item) = await Setup("lakeside");
        Task<decimal> Dough() => InDb(db => db.StockLevels.Where(s => s.OutletId == outlet && s.IngredientId == db.Ingredients.Single(i => i.Name == "Pizza dough").Id)
            .Select(s => s.Quantity).SingleAsync());
        var start = await Dough();
        var order = await Place(cashier, outlet, item, "Card");
        Assert.True(await Dough() < start);

        var r = await Refund(manager, outlet, order.Id, null, "Customer left");
        Assert.Equal(order.Total, r.Amount);
        Assert.Contains("card terminal", r.Instruction);
        Assert.Equal(OrderStatus.Cancelled, await InDb(db => db.Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync()));
        Assert.Equal(start, await Dough());
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync(Url(outlet, order.Id), new { reason = "Again" })).StatusCode);
    }

    [Fact]
    public async Task Khalti_refund_goes_through_khalti_and_a_failed_one_leaves_the_money_refundable()
    {
        var (cashier, manager, outlet, item) = await Setup("thamel");
        factory.Khalti.Next = CheckState.Paid;
        var order = await Place(cashier, outlet, item, "Khalti");
        await cashier.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/check", null);

        factory.Khalti.NextRefund = RefundState.Failed;
        var failed = await Refund(manager, outlet, order.Id, 50);
        Assert.Equal(RefundStatus.Failed, failed.Status);
        Assert.Contains("didn't go through", failed.Instruction);
        Assert.Equal(order.Total, (await manager.GetFromJsonAsync<RefundSummaryDto>(Url(outlet, order.Id), Json))!.Left);

        factory.Khalti.NextRefund = RefundState.Processed;
        var ok = await Refund(manager, outlet, order.Id, 50);
        Assert.Equal(RefundStatus.Processed, ok.Status);
        Assert.True(ok.ByProvider);
        Assert.Equal((50m, false), factory.Khalti.Refunds[^1]);
    }

    [Fact]
    public async Task Refund_on_an_invoiced_order_gets_a_credit_note()
    {
        var (cashier, manager, outlet, item) = await Setup("koramangala");
        var hq = await factory.As("hq");
        (await hq.PutAsJsonAsync($"/api/outlets/{outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = "29ABCDE1234F1Z5" })).EnsureSuccessStatusCode();
        var order = await Place(cashier, outlet, item, "Cash");
        var invoice = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/invoice", new { }, Json)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;

        var r = await Refund(manager, outlet, order.Id, 105);
        Assert.Equal($"{outlet}/C2627/00001", r.CreditNoteNumber);
        Assert.Equal(invoice.Number, r.CreditNoteFor);
        Assert.Equal(5m, r.CreditNoteTax); // 105 including 5% GST is 100 + 5
        Assert.Contains("CREDIT NOTE", r.Text);
        Assert.Contains("CGST 2.5%", r.Text);
        Assert.All(r.Text.Split('\n'), l => Assert.True(l.TrimEnd('\r').Length <= Receipts.Width, $"Too wide: '{l}'"));
    }

    HttpRequestMessage Webhook(string body, string? secret = ApiFactory.WebhookSecret)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/webhooks/razorpay") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add("X-Razorpay-Signature", Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret!), Encoding.UTF8.GetBytes(body))));
        return req;
    }

    [Fact]
    public async Task Razorpay_webhooks_release_paid_upi_orders_and_finish_refunds()
    {
        factory.Upi.Configured = true;
        var (cashier, manager, outlet, item) = await Setup("connaughtplace");
        var order = await Place(cashier, outlet, item, "UPI");
        Assert.Equal("AwaitingPayment", order.Status);
        var qr = await InDb(db => db.Payments.Where(p => p.OrderId == order.Id).Select(p => p.ProviderReference!).SingleAsync());
        var http = factory.CreateClient();
        var credited = """{"event":"qr_code.credited","payload":{"qr_code":{"entity":{"id":"QR"}}}}""".Replace("QR", qr);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Webhook(credited, "wrong-secret"))).StatusCode);
        Assert.Equal(OrderStatus.AwaitingPayment, await InDb(db => db.Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync()));

        // The webhook only prompts a check with Razorpay; the order moves on what Razorpay's API says.
        factory.Upi.Next = CheckState.Paid;
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Webhook(credited))).StatusCode);
        Assert.Equal(OrderStatus.New, await InDb(db => db.Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync()));

        factory.Upi.NextRefund = RefundState.Pending;
        var r = await Refund(manager, outlet, order.Id, 50);
        Assert.Equal(RefundStatus.Pending, r.Status);
        var processed = """{"event":"refund.processed","payload":{"refund":{"entity":{"id":"RID"}}}}""".Replace("RID", r.ProviderRefundId);
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Webhook(processed))).StatusCode);
        var after = (await manager.GetFromJsonAsync<RefundSummaryDto>(Url(outlet, order.Id), Json))!.Refunds.Single();
        Assert.Equal(RefundStatus.Processed, after.Status);
    }

    [Fact]
    public async Task Server_checks_open_wallet_payments_by_itself()
    {
        var (cashier, _, outlet, item) = await Setup("lakeside");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(cashier, outlet, item, "Khalti");
        factory.Khalti.Next = CheckState.Paid;
        var checkedCount = await factory.Services.GetRequiredService<PaymentWatcher>().CheckOpenPaymentsAsync();
        Assert.True(checkedCount >= 1);
        Assert.Equal(OrderStatus.New, await InDb(db => db.Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync()));
    }
}
