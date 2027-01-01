using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class BookingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static readonly TimeZoneInfo Kathmandu = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");

    static DateTimeOffset Tomorrow(int hour, int minute = 0)
    {
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Kathmandu).DateTime).AddDays(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), Kathmandu), TimeSpan.Zero);
    }
    static string TomorrowDate => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Kathmandu).DateTime).AddDays(1).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Guests_book_online_get_texts_and_staff_seat_them_and_run_the_waitlist()
    {
        var manager = await factory.As("thamel.manager");
        var cashier = await factory.As("thamel.cashier");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway", new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "p" }, Json)).EnsureSuccessStatusCode();
        var guest = factory.CreateClient();

        // Free times for tomorrow, every half hour in the default hours.
        var day = (await guest.GetFromJsonAsync<SlotDay>($"/api/shop/outlets/{outlet}/booking-slots?date={TomorrowDate}&size=2", Json))!;
        Assert.True(day.Open);
        Assert.Equal(22, day.Slots.Count); // 11:00 to 21:30
        Assert.All(day.Slots, s => Assert.True(s.Free));

        // Book: a confirmation text with the link to see or cancel.
        var res = await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "Asha", phone = "9841000001", partySize = 2, at = Tomorrow(19) }, Json);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var booking = (await res.Content.ReadFromJsonAsync<GuestBooking>(Json))!;
        Assert.Equal("Booked", booking.Status);
        Assert.True(booking.CanCancel);
        var sms = Assert.Single(factory.Alerts.To("+9779841000001"));
        Assert.Contains($"https://shop.test/booking/{booking.Code}", sms.Text);
        Assert.Contains("table for 2", sms.Text);

        // Not twice for the same phone, not off the half hour, not past the limit.
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "Asha", phone = "9841000001", partySize = 2, at = Tomorrow(20) }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "B", phone = "9841000002", partySize = 2, at = Tomorrow(19, 10) }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "B", phone = "9841000002", partySize = 11, at = Tomorrow(19) }, Json)).StatusCode);

        // Two tables seat six. A third party of six around the same time doesn't fit.
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "Big 1", phone = "9841000003", partySize = 6, at = Tomorrow(19) }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "Big 2", phone = "9841000004", partySize = 6, at = Tomorrow(19, 30) }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "Big 3", phone = "9841000005", partySize = 6, at = Tomorrow(20) }, Json)).StatusCode);
        var six = (await guest.GetFromJsonAsync<SlotDay>($"/api/shop/outlets/{outlet}/booking-slots?date={TomorrowDate}&size=6", Json))!;
        Assert.False(six.Slots.Single(s => s.At == Tomorrow(20)).Free);
        Assert.True(six.Slots.Single(s => s.At == Tomorrow(21)).Free); // the 7:00 table is free again by 9:00

        // The guest cancels from their link; the time frees up.
        var cancel = (await (await guest.PostAsync($"/api/shop/bookings/{booking.Code}/cancel", null)).Content.ReadFromJsonAsync<GuestBooking>(Json))!;
        Assert.Equal("Cancelled", cancel.Status);
        Assert.False(cancel.CanCancel);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsync($"/api/shop/bookings/{booking.Code}/cancel", null)).StatusCode);

        // Staff see the day, book by phone for a guest, and seat them: the table's bill opens.
        var list = (await cashier.GetFromJsonAsync<BookingDay>($"/api/outlets/{outlet}/bookings?date={TomorrowDate}", Json))!;
        Assert.Equal(3, list.Bookings.Count);
        Assert.True(list.Settings.Sms);
        var phoned = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/bookings", new { name = "Ravi", phone = "9841000006", partySize = 3, at = Tomorrow(13), note = "Birthday" }, Json))
            .Content.ReadFromJsonAsync<BookingDto>(Json))!;
        Assert.Equal("staff", phoned.Source);
        Assert.NotNull(phoned.Table);
        Assert.Single(factory.Alerts.To("+9779841000006"));

        // The reminder goes two hours before, once.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var sender = scope.ServiceProvider.GetRequiredService<ISmsSender>();
            var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
            Assert.Equal(1, await Bookings.RemindAsync(db, sender, cfg, Tomorrow(12)));
            Assert.Equal(0, await Bookings.RemindAsync(db, sender, cfg, Tomorrow(12, 15)));
        }
        var reminders = factory.Alerts.To("+9779841000006");
        Assert.Equal(2, reminders.Count);
        Assert.Contains(reminders, s => s.Text.Contains("see you at 1:00 PM"));

        var seated = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/bookings/{phoned.Id}/seat", new { }, Json)).Content.ReadFromJsonAsync<BookingDto>(Json))!;
        Assert.Equal("Seated", seated.Status);
        var tables = (await cashier.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{outlet}/tables", Json))!;
        Assert.Equal(3, tables.Single(t => t.Id == seated.TableId).Tab!.Covers);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsync($"/api/outlets/{outlet}/bookings/{phoned.Id}/no-show", null)).StatusCode);

        // Walk-ins: on the list with a text, their place in line, "your table is ready", then seated.
        var w1 = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/waitlist", new { name = "Mina", phone = "9841000007", partySize = 2 }, Json)).Content.ReadFromJsonAsync<WaitDto>(Json))!;
        var w2 = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/waitlist", new { name = "Hari", partySize = 4 }, Json)).Content.ReadFromJsonAsync<WaitDto>(Json))!;
        Assert.Equal((1, 15), (w1.Position, w1.QuoteMinutes));
        Assert.Equal((2, 25), (w2.Position, w2.QuoteMinutes));
        Assert.Contains($"https://shop.test/wait/{w1.Code}", Assert.Single(factory.Alerts.To("+9779841000007")).Text);
        Assert.Equal(2, (await guest.GetFromJsonAsync<GuestWait>($"/api/shop/wait/{w2.Code}", Json))!.Position);
        (await cashier.PostAsync($"/api/outlets/{outlet}/waitlist/{w1.Id}/ready", null)).EnsureSuccessStatusCode();
        Assert.Contains(factory.Alerts.To("+9779841000007"), s => s.Text.Contains("your table is ready"));
        var free = tables.First(t => t.Tab is null && t.Seats >= 2);
        Assert.Equal("Seated", (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/waitlist/{w1.Id}/seat", new { tableId = free.Id }, Json)).Content.ReadFromJsonAsync<WaitDto>(Json))!.Status);
        Assert.Equal(1, (await guest.GetFromJsonAsync<GuestWait>($"/api/shop/wait/{w2.Code}", Json))!.Position);
        (await cashier.PostAsync($"/api/outlets/{outlet}/waitlist/{w2.Id}/left", null)).EnsureSuccessStatusCode();
        Assert.Empty((await cashier.GetFromJsonAsync<BookingDay>($"/api/outlets/{outlet}/bookings", Json))!.Waiting);

        // The manager can stop online bookings; cashiers can't change that.
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/booking-settings", new { bookings = false }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/booking-settings", new { bookings = true, hours = "late" }, Json)).StatusCode);
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/booking-settings", new { bookings = false, hours = "12:00-20:00", maxParty = 8 }, Json)).EnsureSuccessStatusCode();
        var off = (await guest.GetFromJsonAsync<SlotDay>($"/api/shop/outlets/{outlet}/booking-slots?date={TomorrowDate}", Json))!;
        Assert.False(off.Open);
        Assert.Empty(off.Slots);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "C", phone = "9841000008", partySize = 2, at = Tomorrow(14) }, Json)).StatusCode);
    }

    [Fact]
    public async Task Guests_booking_at_the_same_moment_never_get_the_same_table()
    {
        var manager = await factory.As("lakeside.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var all = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => factory.CreateClient()
            .PostAsJsonAsync($"/api/shop/outlets/{outlet}/bookings", new { name = "Asha", phone = $"98410010{i:00}", partySize = 2, at = Tomorrow(19) }, Json)));
        Assert.All(all, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        var day = (await manager.GetFromJsonAsync<BookingDay>($"/api/outlets/{outlet}/bookings?date={TomorrowDate}", Json))!;
        Assert.Equal(all.Count(r => r.IsSuccessStatusCode), day.Bookings.Count);
        Assert.Equal(day.Bookings.Count, day.Bookings.Select(b => b.TableId).Distinct().Count());
    }
}
