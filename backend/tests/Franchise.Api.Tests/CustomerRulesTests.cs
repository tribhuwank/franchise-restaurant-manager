using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>What the law wants a customer to see, and the personal data we stop keeping. See docs/CUSTOMER-RULES.md.</summary>
[Collection("db")]
public class CustomerRulesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    static async Task<ShopOutlet> Outlet(HttpClient anon, string name)
    {
        var all = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        return (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{all.Single(o => o.Name == name).Id}", Json))!;
    }

    static async Task Set(HttpClient hq, params (string Key, string Scope, string Value)[] values) =>
        (await hq.PutAsJsonAsync("/api/settings", new { values = values.Select(v => new { key = v.Key, scope = v.Scope, value = v.Value }) }, Json)).EnsureSuccessStatusCode();

    static async Task<Track> Pickup(HttpClient anon, ShopOutlet o, string phone, string pay = "Cash")
    {
        var res = await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", new { type = "Pickup", name = "Asha Shrestha", phone, paymentMethod = pay,
            lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 2 } } }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<Track>(Json))!;
    }

    [Fact]
    public async Task The_company_details_head_office_fills_in_are_public_and_nothing_is_made_up()
    {
        var hq = await factory.As("hq");
        var anon = factory.CreateClient();
        var before = (await anon.GetFromJsonAsync<ShopAbout>("/api/shop/about", Json))!;
        Assert.Equal(["NP", "IN"], before.Companies.Select(c => c.CountryCode));
        Assert.Null(before.Companies[1].GrievanceName);
        Assert.Equal((90, 365, 6, 7), (before.Keep.SpotsDays, before.Keep.MessagesDays, before.Keep.ContactYears, before.RefundDays));

        var page = (await hq.GetFromJsonAsync<SettingsPage>("/api/settings", Json))!;
        Assert.Equal(["NP"], page.Settings.Single(s => s.Key == "business.ecommerceListing").Values.Select(v => v.Scope));
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync("/api/settings", new { values = new[] { new { key = "business.ecommerceListing", scope = "IN", value = "1" } } }, Json)).StatusCode);

        await Set(hq, ("business.ecommerceListing", "NP", "EC-2082-17"), ("business.grievanceName", "NP", "Sita Karki, customer care"), ("business.registration", "NP", "OCR 1234"));
        var np = (await anon.GetFromJsonAsync<ShopAbout>("/api/shop/about", Json))!.Companies[0];
        Assert.Equal(("EC-2082-17", "Sita Karki, customer care", "OCR 1234"), (np.EcommerceListing, np.GrievanceName, np.Registration));
        Assert.Contains(np.Outlets, o => o.Name == "Thamel" && o.Seller.TaxLabel == "PAN");
    }

    [Fact]
    public async Task Customers_see_the_seller_its_licence_and_what_is_in_a_dish()
    {
        var hq = await factory.As("hq");
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Koramangala");
        var d = (await hq.GetFromJsonAsync<OutletDetails>($"/api/outlets/{o.Id}/details", Json))!;
        async Task Save(string? licence) => (await hq.PutAsJsonAsync($"/api/outlets/{o.Id}/details",
            new { legalName = "Test Foods Pvt Ltd", address = "4th Block", taxRegistration = d.TaxRegistration, receiptFooter = d.ReceiptFooter, foodLicence = licence }, Json)).EnsureSuccessStatusCode();
        await Save("11223344556677");
        await Save(null); // an older admin page that doesn't know the field leaves it alone
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var item = await db.MenuItems.FindAsync(o.Menu[0].Id);
            (item!.Allergens, item.Diet) = ("Dairy,Nuts", "Non-vegetarian");
            await db.SaveChangesAsync();
        }

        o = await Outlet(anon, "Koramangala");
        Assert.Equal(("Test Foods Pvt Ltd", "4th Block", "GSTIN", "11223344556677"), (o.Seller!.Name, o.Seller.Address, o.Seller.TaxLabel, o.Seller.FoodLicence));
        Assert.Equal(["Dairy", "Nuts"], o.Menu[0].Allergens!.Order());
        Assert.Equal("Non-vegetarian", o.Menu[0].Diet);

        var t = await Pickup(anon, o, "9876511111");
        Assert.Equal("11223344556677", t.Seller!.FoodLicence);
        var cashier = await factory.As("koramangala.cashier");
        var order = (await cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{o.Id}/orders", Json))!.Single(x => x.Number == t.Number);
        Assert.Contains("FSSAI: 11223344556677", (await cashier.GetFromJsonAsync<ReceiptDto>($"/api/outlets/{o.Id}/orders/{order.Id}/receipt", Json))!.Text);
    }

    [Fact]
    public async Task Old_personal_details_go_and_the_sale_stays()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Thamel");
        async Task<string> Deliver(string phone)
        {
            var res = await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", new { type = "Delivery", name = "Asha Shrestha", phone, paymentMethod = "Cash", zoneId = o.Zones[0].Id,
                address = "House 12, Jyatha Marg", note = "Blue gate", latitude = o.Latitude + 0.005, longitude = o.Longitude, lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 6 } } }, Json);
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
            return (await res.Content.ReadFromJsonAsync<Track>(Json))!.Code;
        }
        string ancient = await Deliver("9841000001"), months = await Deliver("9841000002"), today = await Deliver("9841000003");
        var now = DateTimeOffset.UtcNow;

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        async Task<DeliveryJob> Job(string phone) => await db.DeliveryJobs.Include(j => j.Order).SingleAsync(j => j.Phone == phone);
        var old = await Job("9841000001"); var mid = await Job("9841000002"); var fresh = await Job("9841000003");
        var amounts = (old.Order!.Total, old.Order.Tax, old.Order.Number);
        (old.CreatedAt, old.Order.CreatedAt) = (now.AddYears(-7), now.AddYears(-7));
        (mid.CreatedAt, mid.Order!.CreatedAt) = (now.AddDays(-100), now.AddDays(-100));
        var rider = await db.Users.FirstAsync(u => u.Username == "thamel.rider");
        db.RiderPositions.RemoveRange(await db.RiderPositions.ToListAsync());
        db.RiderPositions.Add(new RiderPosition { UserId = rider.Id, OutletId = o.Id, Latitude = 27.7, Longitude = 85.3, At = now.AddDays(-2) });
        db.AlertLogs.Add(new AlertLog { OutletId = o.Id, At = now.AddDays(-400), Channel = "sms", To = "+9779841000001", Text = "Your order is on the way", Sent = true });
        db.AlertLogs.Add(new AlertLog { OutletId = o.Id, At = now.AddDays(-5), Channel = "sms", To = "+9779841000002", Text = "Your order is on the way", Sent = true });
        db.Complaints.AddRange(
            new Complaint { Code = "rules-old", OutletId = o.Id, Name = "Asha", Phone = "9841000001", Channel = "Website", Category = "Late", Details = "It was late", CreatedAt = now.AddYears(-7), DueAt = now.AddYears(-7), Currency = "NPR",
                Notes = [new ComplaintNote { Public = true, FromCustomer = true, Author = "Asha", Text = "Call me", At = now.AddYears(-7) }] },
            new Complaint { Code = "rules-new", OutletId = o.Id, Name = "Asha", Phone = "9841000002", Channel = "Website", Category = "Late", Details = "It was late", CreatedAt = now.AddYears(-4), DueAt = now.AddYears(-4), Currency = "NPR" });
        await db.SaveChangesAsync();

        var settings = scope.ServiceProvider.GetRequiredService<Settings>();
        Assert.True(await OldData.CleanAsync(db, settings, now) > 0);
        Assert.Equal(0, await OldData.CleanAsync(db, settings, now)); // nothing is touched twice
        db.ChangeTracker.Clear();

        old = await db.DeliveryJobs.Include(j => j.Order).SingleAsync(j => j.Id == old.Id);
        Assert.Equal((null, "", "Removed", null, null), (old.CustomerName, old.Phone, old.Address, old.Latitude, old.Note));
        Assert.Equal((null, null), (old.Order!.ContactName, old.Order.ContactPhone));
        Assert.Equal(amounts, (old.Order.Total, old.Order.Tax, old.Order.Number));
        mid = await Job("9841000002");
        Assert.Equal(("House 12, Jyatha Marg", null, null, null), (mid.Address, mid.Latitude, mid.Longitude, mid.Note));
        fresh = await Job("9841000003");
        Assert.NotNull(fresh.Latitude);
        Assert.Equal("Blue gate", fresh.Note);
        Assert.Empty(await db.RiderPositions.Where(p => p.UserId == rider.Id).ToListAsync());
        Assert.DoesNotContain(await db.AlertLogs.ToListAsync(), a => a.To == "+9779841000001" && a.At < now.AddDays(-365));
        Assert.Contains(await db.AlertLogs.ToListAsync(), a => a.To == "+9779841000002" && a.Text == "Your order is on the way");
        var gone = await db.Complaints.Include(c => c.Notes).SingleAsync(c => c.Code == "rules-old");
        Assert.Equal(("Removed", null, "Removed", "Removed", null), (gone.Name, gone.Phone, gone.Details, gone.Notes[0].Text, gone.Notes[0].Author));
        Assert.Equal("Asha", (await db.Complaints.SingleAsync(c => c.Code == "rules-new")).Name);
        // The customer's old links still open.
        foreach (var code in new[] { ancient, months, today }) Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/shop/track/{code}")).StatusCode);
    }

    [Fact]
    public async Task An_advert_in_Nepal_says_who_sends_it_or_is_not_sent()
    {
        var hq = await factory.As("hq");
        var manager = await factory.As("lakeside.manager");
        var cashier = await factory.As("lakeside.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))![0];
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway", new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "p" }, Json)).EnsureSuccessStatusCode();
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "Cash", customerPhone = "9841222333", customerName = "Bina Rai",
            lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).EnsureSuccessStatusCode();
        var member = (await cashier.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone=9841222333", Json))!;
        (await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/customers/{member.Id}/marketing", new { optIn = true }, Json)).EnsureSuccessStatusCode();
        var camp = (await (await hq.PostAsJsonAsync("/api/campaigns", new { name = "Momo day", text = "Momo is 20% off.", outletId = outlet }, Json)).Content.ReadFromJsonAsync<CampaignDto>(Json))!;

        await Set(hq, ("business.companyName", "NP", ""), ("business.address", "NP", ""));
        var refused = await hq.PostAsync($"/api/campaigns/{camp.Id}/send", null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Settings", await refused.Content.ReadAsStringAsync());

        await Set(hq, ("business.companyName", "NP", "Test Foods Pvt Ltd"), ("business.address", "NP", "Birgunj 21"));
        (await hq.PostAsync($"/api/campaigns/{camp.Id}/send", null)).EnsureSuccessStatusCode();
        Assert.Contains("Test Foods Pvt Ltd, Birgunj 21. Stop: https://shop.test/stop/", factory.Alerts.To("+9779841222333").Last().Text);
    }
}
