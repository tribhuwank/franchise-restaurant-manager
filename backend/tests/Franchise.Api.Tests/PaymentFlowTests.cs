using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class PaymentFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet, OutletMenuItemDto Item)> Setup(string user)
    {
        var http = await factory.As(user);
        var outlet = (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        return (http, outlet, item);
    }

    static async Task<OrderDto> Place(HttpClient http, int outlet, int itemId, string pay)
    {
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = pay, lines = new[] { new { menuItemId = itemId, quantity = 1 } } }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    static async Task<List<OrderDto>> Kitchen(HttpClient http, int outlet) => (await http.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{outlet}/orders?open=true", Json))!;

    [Fact]
    public async Task Cash_order_is_paid_and_goes_straight_to_the_kitchen()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        var order = await Place(http, outlet, item.Id, "Cash");
        Assert.Equal("New", order.Status);
        Assert.Equal("Paid", order.Payment!.Status);
        Assert.Contains(await Kitchen(http, outlet), o => o.Id == order.Id);
    }

    [Fact]
    public async Task Wallet_order_waits_for_payment_then_reaches_the_kitchen()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        Assert.Equal("AwaitingPayment", order.Status);
        Assert.Equal("Pending", order.Payment!.Status);
        Assert.StartsWith("https://pay.test/", order.Payment.CheckoutUrl);
        Assert.DoesNotContain(await Kitchen(http, outlet), o => o.Id == order.Id);

        var still = (await (await http.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/check", null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("AwaitingPayment", still.Status);

        factory.Khalti.Next = CheckState.Paid;
        var paid = (await (await http.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/check", null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("New", paid.Status);
        Assert.Equal("Paid", paid.Payment!.Status);
        Assert.Equal("TX-1", paid.Payment.TransactionId);
        Assert.Contains(await Kitchen(http, outlet), o => o.Id == order.Id);
        factory.Khalti.Next = CheckState.Pending;
    }

    [Fact]
    public async Task Unpaid_orders_are_left_out_of_sales()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        var hq = await factory.As("hq");
        async Task<decimal> Sales() => (await hq.GetFromJsonAsync<FranchiseDayDto>("/api/reports/today", Json))!.Outlets.Single(o => o.OutletId == outlet).Sales;
        var before = await Sales();
        factory.Khalti.Next = CheckState.Pending;
        await Place(http, outlet, item.Id, "Khalti");
        Assert.Equal(before, await Sales());
    }

    [Fact]
    public async Task Cancelling_an_unpaid_order_puts_its_ingredients_back()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        var owner = await factory.As("owner");
        async Task<decimal> Dough() => (await owner.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.First(s => s.Name == "Pizza dough").Quantity;
        var before = await Dough();
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        Assert.Equal(before - 1, await Dough());

        var cancelled = (await (await http.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal("Cancelled", cancelled.Payment!.Status);
        Assert.Equal(before, await Dough());
    }

    [Fact]
    public async Task Only_a_manager_cancels_a_paid_order()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        var order = await Place(http, outlet, item.Id, "Cash");
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)).StatusCode);
        var manager = await factory.As("thamel.manager");
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Provider_not_set_up_fails_the_attempt_and_card_settles_it()
    {
        var (http, outlet, _) = await Setup("koramangala.cashier");
        var item = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Available);
        var order = await Place(http, outlet, item.Id, "UPI");
        Assert.Equal("AwaitingPayment", order.Status);
        Assert.Equal("Failed", order.Payment!.Status);
        Assert.Contains("isn't set up", order.Payment.Error);

        var settled = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/settle", new { method = "Card", reference = "SLIP-77" });
        var dto = (await settled.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("New", dto.Status);
        Assert.Equal("Card", dto.PaymentMethod);
        Assert.Equal("SLIP-77", dto.Payment!.TransactionId);
    }

    [Fact]
    public async Task Settling_in_cash_is_refused_if_the_wallet_payment_just_went_through()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        factory.Khalti.Next = CheckState.Paid;
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/settle", new { method = "Cash" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        factory.Khalti.Next = CheckState.Pending;
    }

    [Fact]
    public async Task Esewa_customer_page_posts_a_signed_form_and_a_signed_return_marks_it_paid()
    {
        var (http, outlet, item) = await Setup("thamel.cashier");
        var order = await Place(http, outlet, item.Id, "eSewa");
        Assert.Equal("Pending", order.Payment!.Status);
        var anon = factory.CreateClient();
        var path = new Uri(order.Payment.CheckoutUrl!).AbsolutePath;
        var page = await anon.GetStringAsync(path);
        Assert.Contains("rc-epay.esewa.com.np", page);
        Assert.Contains("name=\"signature\"", page);

        var uuid = new Uri(order.Payment.CheckoutUrl!).Segments[^1];
        var total = order.Total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var names = "transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names";
        var sig = EsewaGateway.Sign("8gBm/:&EnhH.1/q(", $"transaction_code=000X,status=COMPLETE,total_amount={total},transaction_uuid={uuid},product_code=EPAYTEST,signed_field_names={names}");
        var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["transaction_code"] = "000X", ["status"] = "COMPLETE", ["total_amount"] = total, ["transaction_uuid"] = uuid,
            ["product_code"] = "EPAYTEST", ["signed_field_names"] = names, ["signature"] = sig,
        })));
        var back = await anon.GetStringAsync($"/pay/esewa/return?data={Uri.EscapeDataString(data)}");
        Assert.Contains("Paid, thank you", back);

        var after = (await (await http.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/check", null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("New", after.Status);
        Assert.Equal("000X", after.Payment!.TransactionId);

        var forged = await anon.GetStringAsync($"/pay/esewa/return?data={Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"status\":\"COMPLETE\"}")))}");
        Assert.Contains("confirm this payment", forged);
    }

    [Fact]
    public async Task Trying_again_first_checks_whether_the_customer_has_already_paid()
    {
        var (http, outlet, item) = await Setup("lakeside.cashier");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        factory.Khalti.Next = CheckState.Paid;
        var after = (await (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/retry", new { method = "Khalti" }, Json)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal(("New", "Paid"), (after.Status, after.Payment!.Status));
    }

    async Task<Payment> Late(int order, CheckState answer)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var p = await db.Payments.OrderBy(x => x.Id).FirstAsync(x => x.OrderId == order);
        await scope.ServiceProvider.GetRequiredService<PaymentService>().ApplyAsync(p, new CheckResult(answer, "TX-LATE"));
        return p;
    }

    [Fact]
    public async Task Money_that_arrives_after_a_cancelled_order_is_kept_on_record_to_give_back()
    {
        var (http, outlet, item) = await Setup("lakeside.cashier");
        var manager = await factory.As("lakeside.manager");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        (await http.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(PaymentStatus.Cancelled, (await Late(order.Id, CheckState.Failed)).Status);
        Assert.Equal(PaymentStatus.Paid, (await Late(order.Id, CheckState.Paid)).Status);
        Assert.DoesNotContain(await Kitchen(http, outlet), o => o.Id == order.Id);
        var due = (await manager.GetFromJsonAsync<List<RefundDue>>($"/api/outlets/{outlet}/refunds-due", Json))!;
        Assert.Contains(due, d => d.OrderId == order.Id);
    }

    [Fact]
    public async Task A_late_payment_of_an_earlier_try_pays_the_order_that_is_still_waiting()
    {
        var (http, outlet, item) = await Setup("lakeside.cashier");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/retry", new { method = "Khalti" }, Json)).EnsureSuccessStatusCode();
        await Late(order.Id, CheckState.Paid);
        Assert.Contains(await Kitchen(http, outlet), o => o.Id == order.Id);
        using var scope = factory.Services.CreateScope();
        // The newer try is closed, so the customer can't pay it as well.
        Assert.DoesNotContain(await scope.ServiceProvider.GetRequiredService<AppDb>().Payments.Where(p => p.OrderId == order.Id).ToListAsync(), p => p.Status == PaymentStatus.Pending);
    }

    [Fact]
    public async Task Managers_are_told_when_an_order_settled_in_cash_is_then_paid_by_wallet_too()
    {
        var (http, outlet, item) = await Setup("lakeside.cashier");
        var manager = await factory.As("lakeside.manager");
        factory.Khalti.Next = CheckState.Pending;
        var order = await Place(http, outlet, item.Id, "Khalti");
        (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/payment/settle", new { method = "Cash" }, Json)).EnsureSuccessStatusCode();
        var late = await Late(order.Id, CheckState.Paid);
        Assert.Equal(PaymentStatus.Cancelled, late.Status); // the sale itself was paid in cash, once
        Assert.Contains("paid twice", late.LastError);
        Assert.Equal("TX-LATE", late.TransactionId);
    }
}
