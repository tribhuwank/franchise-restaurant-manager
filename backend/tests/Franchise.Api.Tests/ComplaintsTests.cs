using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

[Collection("db")]
public class ComplaintsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task A_website_complaint_is_replied_to_resolved_with_wallet_credit_reopened_and_closed()
    {
        var anon = factory.CreateClient();
        var manager = await factory.As("thamel.manager");
        var cashier = await factory.As("thamel.cashier");
        var hq = await factory.As("hq");
        var thamel = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        (await manager.PutAsJsonAsync($"/api/outlets/{thamel}/sms-gateway", new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "p" }, Json)).EnsureSuccessStatusCode();

        // Checks on what the customer sends.
        var body = new { outletId = (int?)thamel, trackingCode = (string?)null, name = "Sita Sharma", phone = "9841000777", category = "Food safety",
            details = "Found a piece of plastic in my momo." };
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/complaints", body with { phone = "12" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/complaints", body with { category = "Weather" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/complaints", body with { trackingCode = "NOPE" }, Json)).StatusCode);

        var res = await anon.PostAsJsonAsync("/api/shop/complaints", body, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var pub = (await res.Content.ReadFromJsonAsync<ComplaintPublic>(Json))!;
        Assert.Equal("Open", pub.Status);
        Assert.InRange((pub.DueAt - pub.CreatedAt).TotalHours, 3.9, 4.1); // food safety: 4 hour target (placeholder)
        Assert.Contains(factory.Alerts.All, s => s.Channel == "sms" && s.Text.Contains($"/help/{pub.Code}") && s.Text.Contains("4 hours"));

        // The outlet sees it first, adds a private note (not shown to the customer) and a public reply.
        var list = (await cashier.GetFromJsonAsync<OutletComplaints>($"/api/outlets/{thamel}/complaints", Json))!;
        var c = list.Open.Single(x => x.Code == pub.Code);
        Assert.True(c.Urgent);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/complaints/{c.Id}/resolve", new { resolution = "x", remedy = "Apology" }, Json)).StatusCode);
        (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/complaints/{c.Id}/notes", new { text = "Checked the batch: wrapper from the cling film roll.", @public = false }, Json)).EnsureSuccessStatusCode();
        var replied = (await (await manager.PostAsJsonAsync($"/api/outlets/{thamel}/complaints/{c.Id}/notes", new { text = "We're so sorry. We've checked the kitchen and are calling you now." }, Json))
            .Content.ReadFromJsonAsync<ComplaintDto>(Json))!;
        Assert.Equal("InProgress", replied.Status);
        Assert.NotNull(replied.FirstReplyAt);
        pub = (await anon.GetFromJsonAsync<ComplaintPublic>($"/api/shop/complaints/{pub.Code}", Json))!;
        var reply = Assert.Single(pub.Replies);
        Assert.StartsWith("Nepali Grains", reply.Author);
        (await anon.PostAsJsonAsync($"/api/shop/complaints/{pub.Code}/reply", new { text = "Thanks for calling." }, Json)).EnsureSuccessStatusCode();

        // Too early for feedback; goodwill above the manager's limit needs head office.
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync($"/api/shop/complaints/{pub.Code}/feedback", new { satisfied = true }, Json)).StatusCode);
        var url = $"/api/outlets/{thamel}/complaints/{c.Id}/resolve";
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(url, new { resolution = "Refunded the dish", remedy = "WalletCredit", amount = 5000 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(url, new { resolution = "Refunded the dish", remedy = "WalletCredit" }, Json)).StatusCode);
        var done = (await (await manager.PostAsJsonAsync(url, new { resolution = "Retrained the wrap station; credit for the meal.", remedy = "WalletCredit", amount = 500 }, Json))
            .Content.ReadFromJsonAsync<ComplaintDto>(Json))!;
        Assert.Equal("Resolved", done.Status);
        Assert.True(done.HasWallet);
        Assert.Contains(factory.Alerts.All, s => s.Text.Contains("500.00 NPR to your Nepali Grains wallet"));

        // Not happy: opens again with a new target; then resolved with a gift card and closed as happy.
        pub = (await (await anon.PostAsJsonAsync($"/api/shop/complaints/{pub.Code}/feedback", new { satisfied = false, text = "I'd like to hear from the manager." }, Json))
            .Content.ReadFromJsonAsync<ComplaintPublic>(Json))!;
        Assert.Equal("Open", pub.Status);
        var card = (await (await hq.PostAsJsonAsync(url, new { resolution = "Manager called; gift card for a family meal.", remedy = "GiftCard", amount = 2500 }, Json))
            .Content.ReadFromJsonAsync<ComplaintDto>(Json))!;
        Assert.NotNull(card.GiftCardCode); // head office can go above the manager's limit
        Assert.Equal(1, card.Reopened);
        pub = (await (await anon.PostAsJsonAsync($"/api/shop/complaints/{pub.Code}/feedback", new { satisfied = true }, Json)).Content.ReadFromJsonAsync<ComplaintPublic>(Json))!;
        Assert.Equal("Closed", pub.Status);
        Assert.Equal(card.GiftCardCode, pub.GiftCardCode);
        Assert.DoesNotContain(pub.Replies, r => r.Text.Contains("cling film")); // private note stays private

        // Books: both goodwill credits are a cost (6130), owed to the customer until spent.
        (await hq.PostAsync("/api/accounting/post", null)).EnsureSuccessStatusCode();
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{thamel}/journals", Json))!;
        Assert.Contains(journals, j => j.Source == "wallet-goodwill" && j.Lines.Any(l => l.AccountCode == "6130" && l.Debit == 500) && j.Lines.Any(l => l.AccountCode == "2510" && l.Credit == 500));
        Assert.Contains(journals, j => j.Source == "gift-card" && j.Lines.Any(l => l.AccountCode == "6130" && l.Debit == 2500) && j.Lines.Any(l => l.AccountCode == "2500" && l.Credit == 2500));

        // Head office overview.
        var all = (await hq.GetFromJsonAsync<ComplaintOverview>("/api/complaints", Json))!;
        var row = all.Outlets.Single(o => o.OutletId == thamel);
        Assert.True(row.Received >= 1);
        Assert.Equal(100, row.SatisfiedPercent);
        Assert.True(row.GoodwillInr > 0);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/complaints")).StatusCode);
    }

    [Fact]
    public async Task Staff_log_complaints_at_the_till_and_low_ratings_open_one()
    {
        var anon = factory.CreateClient();
        var cashier = await factory.As("lakeside.cashier");
        var manager = await factory.As("lakeside.manager");
        var lakeside = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;

        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{lakeside}/complaints",
            new { name = "Ram", category = "Billing", details = "Charged twice", orderNumber = 999999 }, Json)).StatusCode);
        var logged = (await (await cashier.PostAsJsonAsync($"/api/outlets/{lakeside}/complaints",
            new { name = "Ram", phone = "9846000222", category = "Billing", details = "Charged twice for a lassi", channel = "Phone" }, Json)).Content.ReadFromJsonAsync<ComplaintDto>(Json))!;
        Assert.Equal("Phone", logged.Channel);
        Assert.InRange((logged.DueAt - logged.CreatedAt).TotalHours, 23.9, 24.1);
        var staff = (await manager.GetFromJsonAsync<OutletComplaints>($"/api/outlets/{lakeside}/complaints", Json))!.Staff;
        var assigned = (await (await manager.PostAsJsonAsync($"/api/outlets/{lakeside}/complaints/{logged.Id}/assign", new { userId = staff[0].Id }, Json)).Content.ReadFromJsonAsync<ComplaintDto>(Json))!;
        Assert.Equal(staff[0].Name, assigned.AssignedTo);
        var resolved = (await (await manager.PostAsJsonAsync($"/api/outlets/{lakeside}/complaints/{logged.Id}/resolve", new { resolution = "Refunded the second charge at the till.", remedy = "Refund", amount = 150 }, Json))
            .Content.ReadFromJsonAsync<ComplaintDto>(Json))!;
        Assert.Equal("Refund", resolved.Remedy);

        // A finished delivery rated 1 star opens a complaint for the outlet to call back.
        var shopOutlet = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{lakeside}", Json))!;
        var t = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{lakeside}/orders", new
        {
            type = "Delivery", name = "Gita", phone = "9846000333", paymentMethod = "Cash", zoneId = shopOutlet.Zones.Single(z => z.Name == "Within 3 km").Id,
            address = "Lakeside Road 8", latitude = shopOutlet.Latitude, longitude = shopOutlet.Longitude, lines = new[] { new { menuItemId = shopOutlet.Menu[0].Id, quantity = 1 } },
        }, Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        var cook = await factory.As("lakeside.cook");
        var rider = await factory.As("lakeside.rider");
        var order = (await manager.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{lakeside}/orders?open=true", Json))!.Single(x => x.TrackingCode == t.Code);
        await cook.PostAsync($"/api/outlets/{lakeside}/orders/{order.Id}/advance", null);
        await cook.PostAsync($"/api/outlets/{lakeside}/orders/{order.Id}/advance", null);
        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{lakeside}/deliveries", Json))!.Single(d => d.OrderId == order.Id);
        var url = $"/api/outlets/{lakeside}/deliveries/{job.Id}";
        (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).EnsureSuccessStatusCode();
        (await rider.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        (await rider.PostAsJsonAsync($"{url}/delivered", new { cashCollected = t.Total, reason = "Handed over" }, Json)).EnsureSuccessStatusCode();
        (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/rate", new { food = 1, rider = 5, comment = "Cold and soggy" }, Json)).EnsureSuccessStatusCode();

        var open = (await manager.GetFromJsonAsync<OutletComplaints>($"/api/outlets/{lakeside}/complaints", Json))!.Open;
        var fromRating = open.Single(c => c.Channel == "Rating");
        Assert.Equal(order.Id, fromRating.OrderId);
        Assert.Equal("Food quality", fromRating.Category);
        Assert.Contains("Cold and soggy", fromRating.Details);
        Assert.Equal("9846000333", fromRating.Phone);
    }
}
