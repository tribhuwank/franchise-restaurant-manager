using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>What a customer is told about money coming back, and what staff are reminded to send.</summary>
[Collection("db")]
public class RefundStatusTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<T> In<T>(Func<IServiceProvider, Task<T>> f)
    {
        using var scope = factory.Services.CreateScope();
        return await f(scope.ServiceProvider);
    }

    static async Task<T> Read<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }

    /// <summary>A website order, paid unless it's cash. Returns the tracking code, the order's id and its outlet.</summary>
    async Task<(string Code, int Id, int Outlet)> Place(string outletName, string phone, string pay, bool delivery = true)
    {
        var anon = factory.CreateClient();
        var id = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!.Single(o => o.Name == outletName).Id;
        var o = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{id}", Json))!;
        var t = await Read<Track>(await anon.PostAsJsonAsync($"/api/shop/outlets/{id}/orders", new
        {
            type = delivery ? "Delivery" : "Pickup", name = "Asha Shrestha", phone, paymentMethod = pay,
            zoneId = delivery ? o.Zones.Single(z => z.Name == "Within 3 km").Id : (int?)null, address = delivery ? "House 12, Jyatha Marg" : null,
            latitude = delivery ? o.Latitude + 0.01 : null, longitude = delivery ? o.Longitude : null,
            lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 3 } },
        }, Json));
        var order = await In(async sp =>
        {
            var db = sp.GetRequiredService<AppDb>();
            var x = await db.Orders.Include(x => x.Payments).SingleAsync(x => x.TrackingCode == t.Code);
            if (pay != "Cash") await sp.GetRequiredService<PaymentService>().ApplyAsync(x.Payments.Single(), new CheckResult(CheckState.Paid, "TX-" + t.Code));
            return x.Id;
        });
        return (t.Code, order, id);
    }

    async Task<Track> Follow(string code) => (await factory.CreateClient().GetFromJsonAsync<Track>($"/api/shop/track/{code}", Json))!;
    static string Url(int outlet, int order) => $"/api/outlets/{outlet}/orders/{order}/refunds";
    static async Task<RefundDto> Refund(HttpClient manager, int outlet, int order, decimal? amount = null) =>
        await Read<RefundDto>(await manager.PostAsJsonAsync(Url(outlet, order), new { amount, reason = "Kitchen closed early" }, Json));
    static async Task<List<RefundDue>> Due(HttpClient manager, int outlet) => (await manager.GetFromJsonAsync<List<RefundDue>>($"/api/outlets/{outlet}/refunds-due", Json))!;

    static async Task FailDelivery(HttpClient manager, int outlet, int order)
    {
        var jobs = (await manager.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!;
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/deliveries/{jobs.Single(j => j.OrderId == order).Id}/failed", new { reason = "Nobody home" })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task An_eSewa_refund_is_being_returned_until_staff_confirm_they_sent_it()
    {
        var manager = await factory.As("thamel.manager");
        var (code, id, outlet) = await Place("Thamel", "9841200001", "eSewa");
        Assert.Empty((await Follow(code)).Refunds!);

        (await manager.PostAsync($"/api/outlets/{outlet}/orders/{id}/cancel", null)).EnsureSuccessStatusCode();
        var t = await Follow(code);
        Assert.Equal("Cancelled", t.Status);
        var r = Assert.Single(t.Refunds!);
        Assert.Equal((t.Total + t.Tip, "eSewa", "Sending"), (r.Amount, r.Method, r.Status));

        var due = (await Due(manager, outlet)).Single(d => d.OrderId == id);
        Assert.Equal(("Confirm", "Cancelled", t.Total, "Asha Shrestha", "9841200001"), (due.Todo, due.Why, due.Amount, due.Name, due.Phone));
        Assert.Equal(7, due.DaysLeft);
        Assert.False(due.Overdue);

        var sent = $"{Url(outlet, id)}/{due.RefundId}/sent";
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.cashier")).PostAsync(sent, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("lakeside.manager")).PostAsync(sent, null)).StatusCode);
        var done = await Read<RefundDto>(await manager.PostAsync(sent, null));
        Assert.False(done.NeedsConfirm);
        var at = Assert.NotNull(done.HandedBackAt);
        Assert.Equal(at, (await Read<RefundDto>(await manager.PostAsync(sent, null))).HandedBackAt!.Value, TimeSpan.FromMilliseconds(1)); // pressing twice keeps the first time

        r = Assert.Single((await Follow(code)).Refunds!);
        Assert.Equal("Returned", r.Status);
        Assert.Equal(at, r.At, TimeSpan.FromMilliseconds(1));
        Assert.DoesNotContain(await Due(manager, outlet), d => d.OrderId == id);
    }

    [Fact]
    public async Task A_paid_order_that_was_not_delivered_waits_for_a_refund_and_part_refunds_leave_the_rest()
    {
        var manager = await factory.As("lakeside.manager");
        var (code, id, outlet) = await Place("Lakeside", "9841200002", "eSewa");
        await FailDelivery(manager, outlet, id);
        var t = await Follow(code);
        var r = Assert.Single(t.Refunds!);
        Assert.Equal((t.Total, "eSewa", "Due"), (r.Amount, r.Method, r.Status));
        Assert.Equal(("Refund", "NotDelivered", t.Total), (await Due(manager, outlet)).Where(d => d.OrderId == id).Select(d => (d.Todo, d.Why, d.Amount)).Single());

        await Refund(manager, outlet, id, 100);
        Assert.Equal([(100m, "Sending"), (t.Total - 100, "Due")], (await Follow(code)).Refunds!.Select(x => (x.Amount, x.Status)));
        Assert.Equal([("Confirm", 100m), ("Refund", t.Total - 100)], (await Due(manager, outlet)).Where(d => d.OrderId == id).OrderBy(d => d.Todo).Select(d => (d.Todo, d.Amount)));
    }

    [Fact]
    public async Task A_provider_refund_follows_what_the_provider_says()
    {
        var manager = await factory.As("thamel.manager");
        var (code, id, outlet) = await Place("Thamel", "9841200003", "Khalti");
        try
        {
            factory.Khalti.NextRefund = RefundState.Failed;
            await FailDelivery(manager, outlet, id);
            await Refund(manager, outlet, id);
            Assert.Equal("Failed", Assert.Single((await Follow(code)).Refunds!).Status);
            var due = (await Due(manager, outlet)).Single(d => d.OrderId == id);
            Assert.Equal(("Refund", "Refund declined"), (due.Todo, due.Error));

            factory.Khalti.NextRefund = RefundState.Pending;
            await Refund(manager, outlet, id);
            var r = Assert.Single((await Follow(code)).Refunds!); // the earlier try no longer matters
            Assert.Equal("Sending", r.Status);

            // Staff can't say it was sent for the provider, and there is nothing for them to do.
            var refund = (await manager.GetFromJsonAsync<RefundSummaryDto>(Url(outlet, id), Json))!.Refunds[^1];
            Assert.False(refund.NeedsConfirm);
            Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"{Url(outlet, id)}/{refund.Id}/sent", null)).StatusCode);
            Assert.DoesNotContain(await Due(manager, outlet), d => d.OrderId == id);

            await In(sp => sp.GetRequiredService<RefundService>().SettleAsync(refund.ProviderRefundId!, true, null));
            Assert.Equal("Returned", Assert.Single((await Follow(code)).Refunds!).Status);
        }
        finally { factory.Khalti.NextRefund = RefundState.Processed; }
    }

    [Fact]
    public async Task Cash_that_was_never_collected_is_never_shown_as_a_refund()
    {
        var manager = await factory.As("thamel.manager");
        var (failed, failedId, outlet) = await Place("Thamel", "9841200004", "Cash");
        await FailDelivery(manager, outlet, failedId);
        Assert.Empty((await Follow(failed)).Refunds!);

        var (cancelled, cancelledId, _) = await Place("Thamel", "9841200005", "Cash", delivery: false);
        (await manager.PostAsync($"/api/outlets/{outlet}/orders/{cancelledId}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Empty((await Follow(cancelled)).Refunds!);
        Assert.DoesNotContain(await Due(manager, outlet), d => d.OrderId == failedId || d.OrderId == cancelledId);
    }

    [Fact]
    public async Task Cash_paid_at_the_counter_is_returned_once_staff_have_handed_it_over()
    {
        var manager = await factory.As("thamel.manager");
        var (code, id, outlet) = await Place("Thamel", "9841200006", "Cash", delivery: false);
        await In(sp => sp.GetRequiredService<AppDb>().Orders.Where(o => o.Id == id).ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, OrderStatus.Served)));
        var refund = await Refund(manager, outlet, id, 50);
        Assert.True(refund.NeedsConfirm);
        Assert.Equal((50m, "Cash", "Sending"), (await Follow(code)).Refunds!.Select(r => (r.Amount, r.Method, r.Status)).Single());
        Assert.Equal("Refund", (await Due(manager, outlet)).Single(d => d.OrderId == id).Why);
        (await manager.PostAsync($"{Url(outlet, id)}/{refund.Id}/sent", null)).EnsureSuccessStatusCode();
        Assert.Equal("Returned", (await Follow(code)).Refunds!.Single().Status);
    }

    [Fact]
    public async Task A_refund_into_the_wallet_is_returned_at_once()
    {
        var manager = await factory.As("lakeside.manager");
        var (code, id, outlet) = await Place("Lakeside", "9841200007", "eSewa");
        await In(async sp =>
        {
            var db = sp.GetRequiredService<AppDb>();
            var member = await db.Customers.FirstOrDefaultAsync(c => c.CountryCode == "NP" && c.Phone == "9841200007");
            if (member is null) db.Customers.Add(member = new Customer { CountryCode = "NP", Phone = "9841200007", Name = "Asha Shrestha" });
            await db.SaveChangesAsync();
            return await db.Orders.Where(o => o.Id == id).ExecuteUpdateAsync(u => u.SetProperty(o => o.CustomerId, member.Id));
        });
        await FailDelivery(manager, outlet, id);
        await Read<RefundDto>(await manager.PostAsJsonAsync(Url(outlet, id), new { reason = "Asked for wallet", toWallet = true }, Json));
        var r = Assert.Single((await Follow(code)).Refunds!);
        Assert.Equal(("Wallet", "Returned"), (r.Method, r.Status));
        Assert.DoesNotContain(await Due(manager, outlet), d => d.OrderId == id);
    }

    [Fact]
    public async Task Managers_are_reminded_once_a_day_and_the_dashboard_warns_before_day_seven()
    {
        // An outlet no other test here leaves refunds at.
        var manager = await factory.As("koramangala.manager");
        factory.Upi.Configured = true;
        var (_, id, outlet) = await Place("Koramangala", "9876512008", "UPI");
        await FailDelivery(manager, outlet, id);
        (await manager.PostAsJsonAsync("/api/devices", new { token = "ExponentPushToken[refunds-manager]", platform = "android" })).EnsureSuccessStatusCode();
        var now = DateTimeOffset.UtcNow;
// Half past ten this morning in India. The alert log stamps the real time, so the reminder has to be for today.
        var ist = TimeSpan.FromMinutes(330);
        var ten = new DateTimeOffset(now.ToOffset(ist).Date, ist).AddHours(10.5).ToUniversalTime();
        Task<int> Remind(DateTimeOffset at) => In(sp => RefundReminders.RemindAsync(sp.GetRequiredService<AppDb>(), sp.GetRequiredService<AlertSender>(), at, default));

        await In(sp => sp.GetRequiredService<AppDb>().DeliveryJobs.Where(j => j.OrderId == id).ExecuteUpdateAsync(u => u.SetProperty(j => j.FinishedAt, ten.AddDays(-6))));
        await Remind(ten.AddHours(-4)); // too early in the morning
        Assert.Empty(factory.Alerts.To("ExponentPushToken[refunds-manager]"));
        await Remind(ten);
        await Remind(ten.AddHours(1));
        var alert = Assert.Single(factory.Alerts.To("ExponentPushToken[refunds-manager]"));
        Assert.Contains("1 refund to send back", alert.Text);
        Assert.Contains("1 day left", alert.Text);

        await In(sp => sp.GetRequiredService<AppDb>().DeliveryJobs.Where(j => j.OrderId == id).ExecuteUpdateAsync(u => u.SetProperty(j => j.FinishedAt, now.AddDays(-8))));
        Assert.True((await Due(manager, outlet)).Single(d => d.OrderId == id).Overdue);
        var dash = (await manager.GetFromJsonAsync<JsonElement>($"/api/outlets/{outlet}/dashboard"))!;
        Assert.Contains(dash.GetProperty("tasks").EnumerateArray(), t => t.GetProperty("kind").GetString() == "Refund" && t.GetProperty("tone").GetString() == "bad");
    }
}
