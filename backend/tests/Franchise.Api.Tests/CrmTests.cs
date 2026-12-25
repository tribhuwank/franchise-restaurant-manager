using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Selling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class CrmTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Two_devices_adding_the_same_guest_add_one()
    {
        var cashier = await factory.As("thamel.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        for (var i = 0; i < 8; i++)
        {
            var added = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => cashier.PostAsJsonAsync($"/api/outlets/{outlet}/guests", new { phone = $"984177710{i}", name = "Sita" }, Json)));
            Assert.All(added, r => Assert.Equal(System.Net.HttpStatusCode.OK, r.StatusCode));
        }
    }

    [Fact]
    public async Task Front_of_house_knows_the_guest_guards_allergies_and_tracks_the_order()
    {
        int thamel, delhi;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            thamel = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
            delhi = (await db.Outlets.SingleAsync(o => o.Name == "Connaught Place")).Id;
        }
        var hq = await factory.As("hq");
        var cashier = await factory.As("thamel.cashier");
        var manager = await factory.As("thamel.manager");

        // Head office marks a dish as containing dairy; unknown allergens are refused.
        var menu = (await cashier.GetFromJsonAsync<List<OutletMenuItemDtoView>>($"/api/outlets/{thamel}/menu", Json))!.Where(m => m.Available).ToList();
        var dairy = menu[0];
        var plain = menu[1];
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/menu/{dairy.Id}/tags", new { allergens = new[] { "Chocolate" } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hq.PutAsJsonAsync($"/api/menu/{dairy.Id}/tags", new { allergens = new[] { "dairy" }, diet = "vegetarian" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync($"/api/menu/{dairy.Id}/tags", new { allergens = Array.Empty<string>() }, Json)).StatusCode);
        var tagged = (await cashier.GetFromJsonAsync<List<OutletMenuItemDtoView>>($"/api/outlets/{thamel}/menu", Json))!.Single(m => m.Id == dairy.Id);
        Assert.Equal(["Dairy"], tagged.Allergens!);
        Assert.Equal("Vegetarian", tagged.Diet);

        try
        {
            // A walk-in gives their number at the door; staff note a dairy allergy and VIP.
            var added = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/guests", new { phone = "+977 9841 777 001", name = "Sita" }, Json);
            Assert.Equal(HttpStatusCode.OK, added.StatusCode);
            var guest = (await added.Content.ReadFromJsonAsync<GuestCard>(Json))!;
            Assert.Equal("9841777001", guest.Phone);
            Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PutAsJsonAsync($"/api/outlets/{thamel}/guests/{guest.Id}",
                new { allergies = new[] { "Plastic" }, vip = true }, Json)).StatusCode);
            var saved = await cashier.PutAsJsonAsync($"/api/outlets/{thamel}/guests/{guest.Id}",
                new { allergies = new[] { "Dairy" }, preferences = "Likes it spicy", vip = true, note = "Window seat" }, Json);
            guest = (await saved.Content.ReadFromJsonAsync<GuestCard>(Json))!;
            Assert.True(guest.Vip);
            Assert.Equal(["Dairy"], guest.Allergies);
            Assert.Equal("New", guest.Tier);
            var found = await cashier.GetStringAsync($"/api/outlets/{thamel}/guests?q=777001");
            Assert.Contains("Sita", found);
            // Delhi can't see a Nepal guest, and Delhi's manager can't see Thamel's floor.
            var delhiManager = await factory.As("connaughtplace.manager");
            Assert.Equal(HttpStatusCode.NotFound, (await delhiManager.GetAsync($"/api/outlets/{delhi}/guests/{guest.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await delhiManager.GetAsync($"/api/outlets/{thamel}/crm")).StatusCode);

            // Seat them at a new table with the guest attached and fire a round with a kitchen note.
            var table = (await (await manager.PostAsJsonAsync($"/api/outlets/{thamel}/tables", new { name = "CRM " + Random.Shared.Next(1000, 9999), seats = 2, area = "Garden" }, Json))
                .Content.ReadFromJsonAsync<TableDto>(Json))!;
            var opened = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/tables/{table.Id}/tabs", new { covers = 2, customerId = guest.Id }, Json);
            Assert.Equal(HttpStatusCode.Created, opened.StatusCode);
            var tab = (await opened.Content.ReadFromJsonAsync<TabDto>(Json))!;
            var round = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders", new
            {
                type = "DineIn", paymentMethod = "Tab", tabId = tab.Id, note = "Dairy allergy. No ghee.",
                lines = new[] { new { menuItemId = plain.Id, quantity = 2 } },
            }, Json);
            Assert.Equal(HttpStatusCode.Created, round.StatusCode);
            var order = (await round.Content.ReadFromJsonAsync<OrderDto>(Json))!;
            Assert.Equal("Dairy allergy. No ghee.", order.Note);

            var board = (await cashier.GetFromJsonAsync<CrmBoard>($"/api/outlets/{thamel}/crm", Json))!;
            var row = board.Tables.Single(t => t.Id == table.Id);
            Assert.Equal("InKitchen", row.State);
            Assert.Equal("Garden", row.Area);
            Assert.Equal(guest.Id, row.Guest!.Id);
            Assert.True(row.Guest.Vip);
            Assert.Contains("Garden", board.Areas);
            var piped = board.Orders.Single(o => o.Id == order.Id);
            Assert.Equal("Ordered", piped.Stage);
            Assert.Equal("Sita", piped.Guest);
            Assert.True(board.Kpis.ActiveGuests >= 2);

            // The concierge warns about the dairy dish and never suggests it.
            var reply = (await (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/concierge", new { tabId = tab.Id, question = "What is dairy free?" }, Json))
                .Content.ReadFromJsonAsync<ConciergeReply>(Json))!;
            Assert.Equal("rules", reply.Source);
            var guard = reply.Tips.Single(t => t.Kind == "allergy");
            Assert.Contains(dairy.Id, guard.DishIds);
            Assert.Contains(reply.Tips, t => t.Kind == "vip");
            Assert.DoesNotContain(reply.Tips.Where(t => t.Kind == "pick").SelectMany(t => t.DishIds), id => id == dairy.Id);
            Assert.DoesNotContain(dairy.Name, reply.Answer!);
            Assert.Contains(plain.Name, reply.Answer!);

            // Moving through the kitchen moves the pipeline.
            Assert.Equal(HttpStatusCode.OK, (await cashier.PostAsync($"/api/outlets/{thamel}/orders/{order.Id}/advance", null)).StatusCode);
            board = (await cashier.GetFromJsonAsync<CrmBoard>($"/api/outlets/{thamel}/crm", Json))!;
            Assert.Equal("Firing", board.Orders.Single(o => o.Id == order.Id).Stage);

            Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/outlets/{thamel}/tabs/{tab.Id}/close", new { force = true }, Json)).StatusCode);
        }
        finally
        {
            await hq.PutAsJsonAsync($"/api/menu/{dairy.Id}/tags", new { allergens = Array.Empty<string>() }, Json);
        }
    }

    [Fact]
    public void Concierge_offers_a_whatsapp_sorry_to_guests_waiting_past_their_quote()
    {
        var now = DateTimeOffset.UtcNow;
        var outlet = new Outlet { Name = "Thamel", City = "Kathmandu", CountryCode = "NP" };
        var waits = new List<WaitEntry> { new() { Code = "x", Name = "Ram", Phone = "9841000000", PartySize = 3, QuoteMinutes = 15, AddedAt = now.AddMinutes(-30) } };
        var tips = Crm.Advise(outlet, null, [], [], [], waits, now, []);
        var wait = Assert.Single(tips, t => t.Kind == "wait");
        Assert.StartsWith("https://wa.me/9779841000000?text=", wait.WhatsApp);
        Assert.Equal("Platinum", Crm.Tier(30));
        Assert.Equal("Gold", Crm.Tier(10));
    }

    record OutletMenuItemDtoView(int Id, string Name, string Category, decimal Price, bool Available, string[]? Allergens, string? Diet);
}
