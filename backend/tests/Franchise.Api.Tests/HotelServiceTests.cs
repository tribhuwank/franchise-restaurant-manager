using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Trips, events and other services a hotel books, on a room's bill or their own, and asked for on the website.</summary>
[Collection("db")]
public class HotelServiceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static int names;

    static async Task<T> Read<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }

    static async Task Refused(HttpStatusCode status, string words, Task<HttpResponseMessage> call)
    {
        var res = await call;
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == status, $"{(int)res.StatusCode} {text}");
        Assert.Contains(words, text);
    }

    async Task<T> InDb<T>(Func<AppDb, IServiceProvider, Task<T>> work)
    {
        using var scope = factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider);
    }

    sealed record Hotel(HttpClient Desk, HttpClient Manager, HttpClient Guest, int Outlet, string Url, int Type, int Room, DateOnly Today)
    {
        public Task<HttpResponseMessage> Post(string path, object body) => Desk.PostAsJsonAsync(Url + path, body, Json);
        public Task<HttpResponseMessage> Boss(string path, object body) => Manager.PostAsJsonAsync(Url + path, body, Json);
        public Task<HttpResponseMessage> Ask(object body) => Guest.PostAsJsonAsync($"/api/shop/hotels/{Outlet}/bookings", body, Json);
        public async Task<ServiceDto> Service(string name, object service)
        {
            var s = JsonSerializer.SerializeToNode(new { kind = "Wellness", name, price = 1130, per = "Person", minutes = 60 }, Json)!.AsObject();
            foreach (var (k, v) in JsonSerializer.SerializeToNode(service, Json)!.AsObject()) s[k] = v?.DeepClone();
            return await Read<ServiceDto>(await Boss("/services", s));
        }
        public object Book(int service, int people = 1, string time = "10:00", int day = 1, int? hours = null, int? stayId = null, decimal? price = null, string name = "Mina Rai") =>
            new { serviceId = service, date = Today.AddDays(day), time, people, name, phone = "9841000060", hours, stayId, price };
        public async Task<StayDto> Bill(int? id) => (await Desk.GetFromJsonAsync<StayDto>($"{Url}/stays/{id}", Json))!;
        public async Task<HotelBookingRow> Row(int id) => (await Desk.GetFromJsonAsync<HotelDiary>($"{Url}/bookings?days=60", Json))!.Bookings.Single(b => b.Id == id);
    }

    async Task<Hotel> Open()
    {
        var (desk, manager) = (await factory.As("thamel.frontdesk"), await factory.As("thamel.manager"));
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var url = $"/api/outlets/{outlet}/hotel";
        (await manager.PutAsJsonAsync($"{url}/settings", new { on = true, checkIn = "14:00", checkOut = "12:00", consent = true })).EnsureSuccessStatusCode();
        await InDb((db, _) => db.Outlets.Where(o => o.Id == outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.TaxRegistration, "600000001").SetProperty(o => o.LegalName, "Thamel Foods Pvt Ltd")
            .SetProperty(o => o.Address, "Thamel, Kathmandu").SetProperty(o => o.Phone, "014000000")));
        var n = Interlocked.Increment(ref names);
        var type = await Read<RoomTypeDto>(await manager.PostAsJsonAsync($"{url}/types", new { name = $"Suite {n}", sleeps = 2, rate = 2260 }));
        var room = (await Read<JsonElement>(await manager.PostAsJsonAsync($"{url}/rooms", new { name = $"S{n}", typeId = type.Id }))).GetProperty("id").GetInt32();
        return new(desk, manager, factory.CreateClient(), outlet, url, type.Id, room, (await desk.GetFromJsonAsync<HotelBoard>(url, Json))!.Today);
    }

    static object Cash(decimal amount) => new { payments = new[] { new { amount, method = "Cash" } } };

    [Fact]
    public async Task Trips_and_treks_need_a_licence()
    {
        var h = await Open();
        await Refused(HttpStatusCode.BadRequest, "travel agency licence", h.Boss("/services", new { kind = "Trip", name = "Nagarkot sunrise", price = 2000, per = "Person", minutes = 300 }));
        await Refused(HttpStatusCode.BadRequest, "trekking agency licence", h.Boss("/services", new { kind = "Trek", name = "Langtang", price = 60000, per = "Person", minutes = 10080, partner = "Everest Treks" }));
        await Refused(HttpStatusCode.Forbidden, "", h.Post("/services", new { kind = "Other", name = "Bike", price = 500, per = "Person", minutes = 60 }));
        await Refused(HttpStatusCode.BadRequest, "start times", h.Boss("/services", new { kind = "Other", name = "Bike", price = 500, per = "Person", minutes = 60, times = new[] { "6 am" } }));

        // A partner agency is paid by the guest, so nothing goes on the hotel's bill.
        var trek = await h.Service("Langtang trek", new { kind = "Trek", price = 60000, minutes = 10080, partner = "Everest Treks", licenceNo = "1234/070" });
        var b = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(trek.Id, people: 2, time: "06:00", day: 3)));
        Assert.Equal((120000m, (int?)null, "Everest Treks"), (b.Amount, b.StayId, b.Partner));
        Assert.Equal(h.Today.AddDays(10), b.EndDate);
        // The hotel's own trip is.
        var trip = await h.Service("Nagarkot sunrise", new { kind = "Trip", licenceNo = "987/080" });
        Assert.NotNull((await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(trip.Id)))).StayId);
    }

    [Fact]
    public async Task Places_and_halls_cant_be_sold_twice()
    {
        var h = await Open();
        var yoga = await h.Service("Yoga", new { capacity = 5 });
        await Refused(HttpStatusCode.BadRequest, "up to 5", h.Post("/bookings", h.Book(yoga.Id, people: 6)));
        await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(yoga.Id, people: 3)));
        await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(yoga.Id, people: 2, time: "10:30")));
        await Refused(HttpStatusCode.Conflict, "full", h.Post("/bookings", h.Book(yoga.Id, time: "10:30")));
        // Three are there until 11:00 and two until 11:30, so before 10:30 there are two places and after 11:00 three.
        await Refused(HttpStatusCode.Conflict, "full", h.Post("/bookings", h.Book(yoga.Id, people: 1, time: "09:45")));
        await Refused(HttpStatusCode.Conflict, "Only 3 places", h.Post("/bookings", h.Book(yoga.Id, people: 4, time: "11:00")));
        await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(yoga.Id, people: 3, time: "11:00")));

        var hall = await h.Service("Garden hall", new { kind = "Event", per = "Hour", price = 5650, capacity = 200, exclusive = true });
        await Refused(HttpStatusCode.BadRequest, "how many hours", h.Post("/bookings", h.Book(hall.Id, people: 50)));
        var race = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => h.Post("/bookings", h.Book(hall.Id, people: 50, hours: 4))));
        Assert.Equal(1, race.Count(r => r.IsSuccessStatusCode));
        await Refused(HttpStatusCode.Conflict, "already booked", h.Post("/bookings", h.Book(hall.Id, people: 10, time: "13:00", hours: 1)));
        var after = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(hall.Id, people: 10, time: "14:00", hours: 2)));
        Assert.Equal((11300m, "16:00"), (after.Amount, after.EndTime));
        await Refused(HttpStatusCode.Conflict, "already booked", h.Desk.PutAsJsonAsync($"{h.Url}/bookings/{after.Id}", h.Book(hall.Id, people: 10, time: "13:00", hours: 2), Json));
        await Refused(HttpStatusCode.BadRequest, "Only a manager", h.Post("/bookings", h.Book(hall.Id, time: "20:00", hours: 1, price: 100)));
        await Refused(HttpStatusCode.BadRequest, "later day", h.Post("/bookings", h.Book(yoga.Id, day: -1)));
    }

    [Fact]
    public async Task A_booking_without_a_room_gets_its_own_bill_and_tax_invoice()
    {
        var h = await Open();
        var hall = await h.Service("Banquet hall", new { kind = "Event", per = "Hour", price = 5650, capacity = 200, exclusive = true });
        var before = (await h.Desk.GetFromJsonAsync<HotelBoard>(h.Url, Json))!;
        async Task<decimal> Services() => (await h.Manager.GetFromJsonAsync<HotelReport>($"{h.Url}/report", Json))!.Services;
        var services = await Services();
        var b = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(hall.Id, people: 80, day: 0, time: "23:00", hours: 2)));
        Assert.Equal((11300m, "Own bill", true, 11300m), (b.Amount, b.Bill, b.BillOpen, b.Due));
        // It isn't a guest in a room: nothing on the board, in the lists, or for the till.
        var board = (await h.Desk.GetFromJsonAsync<HotelBoard>(h.Url, Json))!;
        Assert.Equal((before.Arrivals.Count, before.Free, before.InHouse), (board.Arrivals.Count, board.Free, board.InHouse));
        Assert.DoesNotContain((await h.Desk.GetFromJsonAsync<List<StayRow>>($"{h.Url}/stays", Json))!, s => s.Id == b.StayId);
        Assert.Contains((await h.Desk.GetFromJsonAsync<List<StayRow>>($"{h.Url}/stays?open=true", Json))!, s => s.Id == b.StayId && s.Visit);
        await Refused(HttpStatusCode.Conflict, "no room", h.Post($"/stays/{b.StayId}/check-in", new { roomId = h.Room }));

        // Longer, then a discount, an advance and the rest.
        b = await Read<HotelBookingRow>(await h.Desk.PutAsJsonAsync($"{h.Url}/bookings/{b.Id}", h.Book(hall.Id, people: 80, day: 0, time: "23:00", hours: 3), Json));
        Assert.Equal((16950m, 16950m), (b.Amount, b.Due));
        var line = (await h.Bill(b.StayId)).Lines.Single(l => !l.Voided);
        Assert.StartsWith("Banquet hall, ", line.Text);
        await Refused(HttpStatusCode.Conflict, "is a booking", h.Boss($"/stays/{b.StayId}/lines/{line.Id}/undo", new { }));
        await Read<StayDto>(await h.Boss($"/stays/{b.StayId}/discounts", new { amount = 1130, reason = "Regular guest" }));
        await Refused(HttpStatusCode.BadRequest, "Enter up to", h.Boss($"/stays/{b.StayId}/discounts", new { amount = 15821, reason = "Too much" }));
        await Read<StayDto>(await h.Post($"/stays/{b.StayId}/payments", new { amount = 5000, method = "Cash" }));
        await Refused(HttpStatusCode.BadRequest, "left to pay", h.Post($"/stays/{b.StayId}/check-out", Cash(1)));
        // Nobody without a room is on the guest register, so a big bill asks for their address here.
        await Refused(HttpStatusCode.BadRequest, "name and address", h.Post($"/stays/{b.StayId}/check-out", Cash(10820)));
        var bill = await Read<StayDto>(await h.Post($"/stays/{b.StayId}/check-out", new { payments = new[] { new { amount = 10820, method = "Cash" } }, buyerAddress = "Patan, Lalitpur" }));
        Assert.Equal((StayStatus.CheckedOut, 15820m, 0m, 1820m), (bill.Stay.Status, bill.Stay.Total, bill.Stay.Due, bill.Tax));
        var inv = (await h.Desk.GetFromJsonAsync<InvoiceDto>($"/api/outlets/{h.Outlet}/orders/{bill.BillOrderId}/invoice", Json))!;
        Assert.Contains("Banquet hall", inv.Text);
        Assert.Equal((15820m, 1820m), (inv.Total, bill.Tax));

        await InDb<object?>(async (db, sp) =>
        {
            await Accounting.PostAsync(db, sp.GetRequiredService<TimeProvider>());
            var sums = await (from l in db.JournalLines join j in db.Journals on l.JournalId equals j.Id join a in db.Accounts on l.AccountId equals a.Id
                where j.SourceKey == "stay:" + b.StayId select new { a.Code, Net = l.Debit - l.Credit }).ToListAsync();
            Assert.Equal((0m, -14000m), (sums.Sum(x => x.Net), sums.Where(x => x.Code == "4200").Sum(x => x.Net)));
            return null;
        });
        // The bill is closed: the hours can't change, and money back is a manager's refund with a credit note.
        await Refused(HttpStatusCode.Conflict, "already closed", h.Desk.PutAsJsonAsync($"{h.Url}/bookings/{b.Id}", h.Book(hall.Id, people: 80, day: 0, time: "23:00", hours: 1), Json));
        await Refused(HttpStatusCode.Forbidden, "", h.Post($"/bookings/{b.Id}/cancel", new { reason = "Rain" }));
        Assert.Equal(HotelBookingStatus.Cancelled, (await Read<HotelBookingRow>(await h.Boss($"/bookings/{b.Id}/cancel", new { reason = "Rain" }))).Status);
        Assert.Equal(15820, (await Read<StayDto>(await h.Boss($"/stays/{b.StayId}/refund", new { amount = 15820, method = "Cash", reason = "Rain" }))).Refunded);
        Assert.Equal(16950, await Services() - services);
    }

    [Fact]
    public async Task A_room_guest_has_it_on_the_room_and_cancelling_takes_it_off()
    {
        var h = await Open();
        var spa = await h.Service("Head massage", new { });
        var stay = await Read<StayDto>(await h.Post("/stays", new { typeId = h.Type, arrive = h.Today.AddDays(1), depart = h.Today.AddDays(2), adults = 1, guestName = "Mina Rai", phone = "9841000060" }));
        var id = stay.Stay.Id;
        var b = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(spa.Id, people: 2, stayId: id)));
        Assert.Equal((id, 4520m), (b.StayId, b.Due));
        await Refused(HttpStatusCode.BadRequest, "still open", h.Post("/bookings", h.Book(spa.Id, stayId: 999999)));
        // Cancelled before it starts: off the bill again.
        await Read<HotelBookingRow>(await h.Post($"/bookings/{b.Id}/cancel", new { reason = "Changed their mind" }));
        Assert.Equal(2260, (await h.Bill(id)).Stay.Total);
        await Refused(HttpStatusCode.Conflict, "Only a confirmed", h.Post($"/bookings/{b.Id}/cancel", new { reason = "Again" }));

        // Didn't come: the charge stays, or a manager takes it off.
        var missed = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(spa.Id, stayId: id)));
        await Refused(HttpStatusCode.Conflict, "hasn't started", h.Post($"/bookings/{missed.Id}/cancel", new { reason = "x", noShow = true }));
        await Refused(HttpStatusCode.Conflict, "hasn't started", h.Post($"/bookings/{missed.Id}/done", new { }));
        await InDb((db, _) => db.HotelBookings.Where(x => x.Id == missed.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.StartAt, DateTimeOffset.UtcNow.AddHours(-1))));
        await Refused(HttpStatusCode.Forbidden, "", h.Post($"/bookings/{missed.Id}/cancel", new { reason = "Asleep", noShow = true }));
        Assert.Equal(HotelBookingStatus.NoShow, (await Read<HotelBookingRow>(await h.Post($"/bookings/{missed.Id}/cancel", new { reason = "Asleep", noShow = true, keepCharge = true }))).Status);
        Assert.Equal(3390, (await h.Bill(id)).Stay.Total);

        // The room is cancelled, and what was booked with it goes too.
        var last = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(spa.Id, stayId: id)));
        await Read<StayDto>(await h.Post($"/stays/{id}/cancel", new { reason = "Flight cancelled" }));
        Assert.Equal(HotelBookingStatus.Cancelled, (await h.Row(last.Id)).Status);
        Assert.Equal(0, (await h.Bill(id)).Stay.Total);

        // Without a room: an unpaid bill with nothing on it closes itself, a paid one waits for a manager.
        var own = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(spa.Id)));
        await Read<HotelBookingRow>(await h.Post($"/bookings/{own.Id}/cancel", new { reason = "Ill" }));
        Assert.Equal(StayStatus.Cancelled, (await h.Bill(own.StayId)).Stay.Status);
        var paid = await Read<HotelBookingRow>(await h.Post("/bookings", h.Book(spa.Id)));
        await Read<StayDto>(await h.Post($"/stays/{paid.StayId}/payments", new { amount = 1130, method = "Cash" }));
        await Refused(HttpStatusCode.Forbidden, "", h.Post($"/bookings/{paid.Id}/cancel", new { reason = "Ill" }));
        await Read<HotelBookingRow>(await h.Boss($"/bookings/{paid.Id}/cancel", new { reason = "Ill" }));
        Assert.Equal((StayStatus.Booked, -1130m), ((await h.Bill(paid.StayId)).Stay.Status, (await h.Bill(paid.StayId)).Stay.Due));
        Assert.Equal((StayStatus.Cancelled, 0m), (await Read<StayDto>(await h.Boss($"/stays/{paid.StayId}/cancel", new { reason = "Ill", giveBackMethod = "Cash" }))) is { } x ? (x.Stay.Status, x.Stay.Due) : default);
    }

    [Fact]
    public async Task Guests_ask_on_the_website_and_the_front_desk_answers()
    {
        var h = await Open();
        var spa = await h.Service("Hot stone", new { online = true, capacity = 2, times = new[] { "10:00", "15:00" }, noticeHours = 2 });
        var hidden = await h.Service("Staff yoga", new { });
        await InDb((db, _) => db.Outlets.Where(o => o.Id == h.Outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.HotelTerms, (string?)null).SetProperty(o => o.HotelOnline, false)));
        Assert.Equal(HttpStatusCode.NotFound, (await h.Guest.GetAsync($"/api/shop/hotels/{h.Outlet}")).StatusCode);
        // The law's details first.
        await Refused(HttpStatusCode.BadRequest, "cancellation terms", h.Manager.PutAsJsonAsync($"{h.Url}/online", new { on = true }));
        await Refused(HttpStatusCode.Forbidden, "", h.Desk.PutAsJsonAsync($"{h.Url}/online", new { on = true, terms = "Free until the day before." }));
        Assert.Empty((await Read<OnlineSettings>(await h.Manager.PutAsJsonAsync($"{h.Url}/online", new { on = true, terms = "Free until the day before." }))).Missing);
        Assert.Contains((await h.Guest.GetFromJsonAsync<List<ShopHotel>>("/api/shop/hotels", Json))!, x => x.Id == h.Outlet);

        var (from, to) = (h.Today.AddDays(2), h.Today.AddDays(4));
        var page = (await h.Guest.GetFromJsonAsync<ShopHotelPage>($"/api/shop/hotels/{h.Outlet}?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", Json))!;
        Assert.Equal(("Thamel Foods Pvt Ltd", "600000001", "Free until the day before."), (page.LegalName, page.TaxNumber, page.Terms));
        Assert.True(page.Rooms.Single(r => r.Id == h.Type).Free);
        Assert.Equal(["10:00", "15:00"], page.Services.Single(s => s.Id == spa.Id).Times);
        Assert.DoesNotContain(page.Services, s => s.Id == hidden.Id);

        // A room: asking holds nothing, confirming makes the booking.
        object Room(string phone = "+44 7700 900123", bool acceptTerms = true, int people = 2) => new { name = "Anna Berg", phone, people, typeId = h.Type, arrive = from, depart = to, acceptTerms };
        await Refused(HttpStatusCode.BadRequest, "accept", h.Ask(Room(acceptTerms: false)));
        await Refused(HttpStatusCode.BadRequest, "sleeps 2", h.Ask(Room(people: 3)));
        var first = await Read<ShopHotelBooking>(await h.Ask(Room()));
        var second = await Read<ShopHotelBooking>(await h.Ask(Room("+44 7700 900124")));
        Assert.Equal((HotelBookingStatus.Requested, 4520m, true), (first.Status, first.Amount, first.CanCancel));
        var diary = (await h.Desk.GetFromJsonAsync<HotelDiary>($"{h.Url}/bookings", Json))!;
        int Id(string code) => diary.Requests.Single(r => r.Link.EndsWith(code)).Id;
        Assert.True((await h.Desk.GetFromJsonAsync<HotelBoard>(h.Url, Json))!.Requests >= 2);
        var row = await Read<HotelBookingRow>(await h.Post($"/bookings/{Id(first.Code)}/confirm", new { }));
        var stay = await h.Bill(row.StayId);
        Assert.Equal((StayStatus.Booked, from, "Website", 4520m), (stay.Stay.Status, stay.Stay.Arrive, stay.Stay.Source, stay.Stay.Total));
        await Refused(HttpStatusCode.Conflict, "already answered", h.Post($"/bookings/{Id(first.Code)}/confirm", new { }));
        await Refused(HttpStatusCode.Conflict, "No room", h.Post($"/bookings/{Id(second.Code)}/confirm", new { }));
        await Refused(HttpStatusCode.BadRequest, "why", h.Post($"/bookings/{Id(second.Code)}/decline", new { }));
        await Read<HotelBookingRow>(await h.Post($"/bookings/{Id(second.Code)}/decline", new { reason = "We are full that week" }));
        async Task<ShopHotelBooking> See(string code) => (await h.Guest.GetFromJsonAsync<ShopHotelBooking>($"/api/shop/hotel-bookings/{code}", Json))!;
        Assert.Equal((HotelBookingStatus.Declined, "We are full that week"), ((await See(second.Code)).Status, (await See(second.Code)).Reason));
        await Refused(HttpStatusCode.Conflict, "No room", h.Ask(Room("+44 7700 900125")));
        // The guest sees the dates the front desk changed, and can't cancel by themselves any more.
        await Read<StayDto>(await h.Desk.PutAsJsonAsync($"{h.Url}/stays/{row.StayId}", new { typeId = h.Type, arrive = from, depart = to.AddDays(1), adults = 2, guestName = "Anna Berg", source = "Website" }, Json));
        Assert.Equal((HotelBookingStatus.Confirmed, to.AddDays(1), 6780m), (await See(first.Code)) is { } v ? (v.Status, v.Depart!.Value, v.Amount) : default);
        await Refused(HttpStatusCode.Conflict, "call them", h.Guest.PostAsJsonAsync($"/api/shop/hotel-bookings/{first.Code}/cancel", new { }));

        // A service, charged to the room once confirmed.
        object Spa(string time = "10:00", int people = 1, int day = 2, string phone = "9841000061", int? service = null) =>
            new { name = "Anna Berg", phone, people, serviceId = service ?? spa.Id, date = h.Today.AddDays(day), time, acceptTerms = true };
        await Refused(HttpStatusCode.BadRequest, "starts at", h.Ask(Spa("11:00")));
        await Refused(HttpStatusCode.BadRequest, "2 hours ahead", h.Ask(Spa(day: -1)));
        await Refused(HttpStatusCode.BadRequest, "Pick a service", h.Ask(Spa(service: hidden.Id)));
        var massage = await Read<ShopHotelBooking>(await h.Ask(Spa(people: 2)));
        diary = (await h.Desk.GetFromJsonAsync<HotelDiary>($"{h.Url}/bookings", Json))!;
        var done = await Read<HotelBookingRow>(await h.Post($"/bookings/{Id(massage.Code)}/confirm", new { stayId = row.StayId }));
        Assert.Equal((row.StayId, 9040m), (done.StayId, done.Due));
        await Refused(HttpStatusCode.Conflict, "full", h.Ask(Spa()));

        // Changing their mind before the answer, and no flood of requests from one number.
        var codes = new List<string>();
        for (var i = 0; i < 5; i++) codes.Add((await Read<ShopHotelBooking>(await h.Ask(Spa("15:00", day: 3 + i)))).Code);
        await Refused(HttpStatusCode.Conflict, "several requests", h.Ask(Spa("15:00", day: 9)));
        Assert.Equal(HotelBookingStatus.Cancelled, (await Read<ShopHotelBooking>(await h.Guest.PostAsJsonAsync($"/api/shop/hotel-bookings/{codes[0]}/cancel", new { }))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await h.Guest.GetAsync("/api/shop/hotel-bookings/NOTACODE")).StatusCode);
        await Refused(HttpStatusCode.Conflict, "There are", h.Manager.PutAsJsonAsync($"{h.Url}/settings", new { on = false, checkIn = "14:00", checkOut = "12:00", consent = true }));

        // What's kept about a person is found by their number, and can be cleared once nothing is open.
        await InDb<object?>(async (db, _) =>
        {
            Assert.True(await GuestRegister.StayingAsync(db, [h.Outlet], "9841000061"));
            Assert.Contains("Anna Berg", JsonSerializer.Serialize(await GuestRegister.CollectAsync(db, [h.Outlet], "9841000061")));
            await GuestRegister.ForgetAsync(db, [h.Outlet], "9841000061", "Removed");
            Assert.False(await db.HotelBookings.AnyAsync(b => b.Phone == "9841000061"));
            Assert.Equal("Removed", await db.HotelBookings.Where(b => b.Code == massage.Code).Select(b => b.Name).SingleAsync());
            return null;
        });
        await InDb((db, _) => db.HotelBookings.Where(b => b.OutletId == h.Outlet && b.Status == HotelBookingStatus.Requested).ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, HotelBookingStatus.Declined)));
    }
}
