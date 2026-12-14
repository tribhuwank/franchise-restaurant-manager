using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Platform;
using Franchise.Api.Modules.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class OutletCustomersNoticesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Customer_book_lists_only_people_who_ordered_here()
    {
        int thamel, lakeside, here, elsewhere;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            thamel = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
            lakeside = (await db.Outlets.SingleAsync(o => o.Name == "Lakeside")).Id;
            var a = new Customer { CountryCode = "NP", Phone = "9841990001", Name = "Book Here", Points = 40, CreatedAt = DateTimeOffset.UtcNow };
            var b = new Customer { CountryCode = "NP", Phone = "9841990002", Name = "Book Elsewhere", CreatedAt = DateTimeOffset.UtcNow };
            db.Customers.AddRange(a, b);
            await db.SaveChangesAsync();
            (here, elsewhere) = (a.Id, b.Id);
            var now = DateTimeOffset.UtcNow;
            Order O(int outlet, int customer, int n) => new()
            {
                OutletId = outlet, Number = n, Type = OrderType.Takeaway, Status = OrderStatus.Served, PaymentMethod = "Cash", Currency = "NPR",
                Subtotal = 500, Total = 500, CreatedAt = now, ReceivedAt = now, UpdatedAt = now, Kind = OrderKind.Normal, CustomerId = customer,
                Lines = [new OrderLine { MenuItemId = 1, Name = "Momo", Quantity = 1, UnitPrice = 500 }],
            };
            db.Orders.AddRange(O(thamel, here, 91001), O(thamel, here, 91002), O(lakeside, elsewhere, 91003));
            await db.SaveChangesAsync();
        }
        var manager = await factory.As("thamel.manager");
        var book = (await manager.GetFromJsonAsync<OutletCustomers>($"/api/outlets/{thamel}/customer-book?q=Book", Json))!;
        var row = Assert.Single(book.List);
        Assert.Equal((here, 2, 1000m), (row.Id, row.Orders, row.Spent));
        var profile = (await manager.GetFromJsonAsync<OutletCustomerProfile>($"/api/outlets/{thamel}/customer-book/{here}", Json))!;
        Assert.Equal(("Momo", 2), (profile.Favourite, profile.Orders));
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/outlets/{thamel}/customer-book/{elsewhere}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/outlets/{lakeside}/customer-book")).StatusCode);
    }

    [Fact]
    public async Task Head_office_notice_reaches_the_right_outlets_and_counts_reads()
    {
        int thamel;
        using (var scope = factory.Services.CreateScope())
            thamel = (await scope.ServiceProvider.GetRequiredService<AppDb>().Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/notices", new { title = "", body = "x" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await hq.PostAsJsonAsync("/api/notices", new { title = "Nepal price list", body = "New prices from Sunday.", countryCode = "NP" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await hq.PostAsJsonAsync("/api/notices", new { title = "India only", body = "GST update.", countryCode = "IN" }, Json)).StatusCode);

        var manager = await factory.As("thamel.manager");
        var mine = (await manager.GetFromJsonAsync<List<NoticeDto>>($"/api/outlets/{thamel}/notices", Json))!;
        var np = Assert.Single(mine, n => n.Title == "Nepal price list");
        Assert.DoesNotContain(mine, n => n.Title == "India only");
        Assert.False(np.Read);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/outlets/{thamel}/notices/{np.Id}/read", null)).StatusCode);
        Assert.True((await manager.GetFromJsonAsync<List<NoticeDto>>($"/api/outlets/{thamel}/notices", Json))!.Single(n => n.Id == np.Id).Read);

        var all = (await hq.GetFromJsonAsync<List<NoticeDto>>("/api/notices", Json))!;
        var sent = all.Single(n => n.Id == np.Id);
        Assert.Equal("Nepal outlets", sent.For);
        Assert.True(sent.ReadBy >= 1 && sent.Managers >= 2);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/notices")).StatusCode);
    }
}
