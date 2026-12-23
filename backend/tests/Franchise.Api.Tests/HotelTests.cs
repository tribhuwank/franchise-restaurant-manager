using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Franchise.Api.Tests;

/// <summary>A hotel with a restaurant: rooms, bookings, the guest register, dinners on the room, and one tax invoice at check-out.</summary>
[Collection("db")]
public class HotelTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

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

    static int names;

    sealed record Desk(HttpClient Cashier, HttpClient Manager, int Outlet, string Url, int Type, List<int> Rooms, DateOnly Today, int Pizza)
    {
        public Task<HttpResponseMessage> Post(string path, object body) => Cashier.PostAsJsonAsync(Url + path, body, Json);
        public Task<HttpResponseMessage> Boss(string path, object body) => Manager.PostAsJsonAsync(Url + path, body, Json);
        public object Booking(int nights = 1, int from = 0, int adults = 1, int children = 0, int? roomId = null, decimal? rate = null, object? advance = null) =>
            new { typeId = Type, arrive = Today.AddDays(from), depart = Today.AddDays(from + nights), adults, children, guestName = "Hari Shrestha", phone = "9841000050", roomId, rate, advance };
        public static object Guest(string name = "Hari Shrestha", string nationality = "NP", string idType = "Citizenship", string idNumber = "27-01-70-01234", object? more = null)
        {
            var g = JsonSerializer.SerializeToNode(new { name, nationality, idType, idNumber, phone = "9841000050", address = "Ilam-4, Ilam" }, Json)!.AsObject();
            if (more is not null) foreach (var (k, v) in JsonSerializer.SerializeToNode(more, Json)!.AsObject()) g[k] = v?.DeepClone();
            return g;
        }
        /// <summary>Books, registers and checks in one guest.</summary>
        public async Task<StayDto> Arrive(int room, int nights = 1, decimal? rate = null, object? advance = null)
        {
            var s = await Read<StayDto>(await Boss("/stays", Booking(nights, rate: rate, advance: advance)));
            await Read<GuestDto>(await Post($"/stays/{s.Stay.Id}/guests", Guest()));
            return await Read<StayDto>(await Post($"/stays/{s.Stay.Id}/check-in", new { roomId = Rooms[room] }));
        }
        public Task<HttpResponseMessage> Dinner(int? stay, int quantity = 1) => Cashier.PostAsJsonAsync($"/api/outlets/{Outlet}/orders",
            new { type = "DineIn", paymentMethod = "Room", stayId = stay, lines = new[] { new { menuItemId = Pizza, quantity } } }, Json);
        public async Task<StayDto> Stay(int id) => (await Cashier.GetFromJsonAsync<StayDto>($"{Url}/stays/{id}", Json))!;
    }

    /// <summary>A room type of its own with two rooms, so the tests don't share rooms.</summary>
    async Task<Desk> Open(decimal rate = 2260, string slug = "thamel", bool pan = true)
    {
        var (cashier, manager) = (await factory.As($"{slug}.cashier"), await factory.As($"{slug}.manager"));
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var url = $"/api/outlets/{outlet}/hotel";
        (await manager.PutAsJsonAsync($"{url}/settings", new { on = true, checkIn = "14:00", checkOut = "12:00", consent = true })).EnsureSuccessStatusCode();
        await InDb((db, _) => db.Outlets.Where(o => o.Id == outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.TaxRegistration, pan ? "600000001" : null).SetProperty(o => o.LegalName, "Thamel Foods Pvt Ltd")));
        var n = Interlocked.Increment(ref names);
        var type = await Read<RoomTypeDto>(await manager.PostAsJsonAsync($"{url}/types", new { name = $"Type {n}", sleeps = 3, rate }));
        var rooms = new List<int>();
        foreach (var name in new[] { $"{n}01", $"{n}02" })
            rooms.Add((await Read<JsonElement>(await manager.PostAsJsonAsync($"{url}/rooms", new { name, typeId = type.Id }))).GetProperty("id").GetInt32());
        var pizza = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza").Id;
        return new(cashier, manager, outlet, url, type.Id, rooms, (await cashier.GetFromJsonAsync<HotelBoard>(url, Json))!.Today, pizza);
    }

    [Fact]
    public async Task Only_a_manager_in_nepal_can_switch_it_on()
    {
        var delhi = await factory.As("connaughtplace.manager");
        var outlet = (await delhi.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var on = new { on = true, checkIn = "14:00", checkOut = "12:00", consent = true };
        await Refused(HttpStatusCode.BadRequest, "Nepal for now", delhi.PutAsJsonAsync($"/api/outlets/{outlet}/hotel/settings", on));
        var d = await Open();
        await Refused(HttpStatusCode.Forbidden, "", d.Cashier.PutAsJsonAsync($"{d.Url}/settings", on));
        await Refused(HttpStatusCode.Forbidden, "", d.Post("/types", new { name = "X", sleeps = 1, rate = 1 }));
        await Refused(HttpStatusCode.Forbidden, "", delhi.GetAsync(d.Url));
        await Refused(HttpStatusCode.Forbidden, "", (await factory.As("thamel.cook")).GetAsync(d.Url));
    }

    [Fact]
    public async Task Rooms_cant_be_sold_twice()
    {
        var d = await Open();
        var a = await Read<StayDto>(await d.Post("/stays", d.Booking(3, from: 5)));
        Assert.Equal((3, 6780m), (a.Stay.Nights, a.Stay.Total));
        await Read<StayDto>(await d.Post("/stays", d.Booking(2, from: 6, roomId: d.Rooms[0])));
        await Refused(HttpStatusCode.Conflict, "free for all", d.Post("/stays", d.Booking(1, from: 7)));
        await Refused(HttpStatusCode.Conflict, "isn't free", d.Post("/stays", d.Booking(1, from: 7, roomId: d.Rooms[0])));
        // The morning they leave, the room is free for the next guest.
        await Read<StayDto>(await d.Post("/stays", d.Booking(1, from: 8, roomId: d.Rooms[0])));
        // Many people press Book at once for the last room.
        var race = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => d.Post("/stays", d.Booking(1, from: 5))));
        Assert.Equal(1, race.Count(r => r.StatusCode == HttpStatusCode.Created));
        // The booking can be cancelled, and then the room can be sold again.
        await Read<StayDto>(await d.Post($"/stays/{a.Stay.Id}/cancel", new { reason = "Flight cancelled" }));
        await Read<StayDto>(await d.Post("/stays", d.Booking(1, from: 7)));
        // Cashiers can't sell below the price.
        await Refused(HttpStatusCode.BadRequest, "Only a manager", d.Post("/stays", d.Booking(1, from: 20, rate: 100)));
        await Refused(HttpStatusCode.BadRequest, "in the past", d.Post("/stays", d.Booking(1, from: -1)));
    }

    [Fact]
    public async Task Check_in_needs_every_guest_on_the_register()
    {
        var d = await Open();
        var s = await Read<StayDto>(await d.Post("/stays", d.Booking(2, adults: 2, children: 1)));
        var url = $"/stays/{s.Stay.Id}";
        await Refused(HttpStatusCode.BadRequest, "3 more guests", d.Post($"{url}/check-in", new { roomId = d.Rooms[0], consent = true }));
        await Refused(HttpStatusCode.BadRequest, "passport", d.Post($"{url}/guests", Desk.Guest("Anna Berg", "DE", "Driving licence", "C01X00T47")));
        await Refused(HttpStatusCode.BadRequest, "number on the document", d.Post($"{url}/guests", Desk.Guest(idNumber: "")));
        var hari = await Read<GuestDto>(await d.Post($"{url}/guests", Desk.Guest()));
        Assert.Equal("••••234", hari.IdNumber);
        await Read<GuestDto>(await d.Post($"{url}/guests", Desk.Guest("Anna Berg", "DE", "Passport", "C01X00T47")));
        var child = Desk.Guest("Asha", idType: "Birth certificate", idNumber: "BC-77", more: new { birthDate = d.Today.AddYears(-9), phone = (string?)null });
        var asha = await Read<GuestDto>(await d.Post($"{url}/guests", child));
        Assert.True(asha.Minor);
        await Refused(HttpStatusCode.BadRequest, "Asha is under 18", d.Post($"{url}/check-in", new { roomId = d.Rooms[0], consent = true }));
        await Read<GuestDto>(await d.Cashier.PutAsJsonAsync($"{d.Url}/guests/{asha.Id}", new { name = "Asha", nationality = "NP", idType = "Birth certificate", address = "Ilam", birthDate = d.Today.AddYears(-9),
            guardianName = "Hari Shrestha", guardianRelation = "Father" }, Json));
        await Refused(HttpStatusCode.BadRequest, "consent form", d.Post($"{url}/check-in", new { roomId = d.Rooms[0] }));
        // A dirty room can't be given.
        (await d.Cashier.PutAsJsonAsync($"{d.Url}/rooms/{d.Rooms[0]}/state", new { state = "Dirty" })).EnsureSuccessStatusCode();
        await Refused(HttpStatusCode.Conflict, "isn't clean", d.Post($"{url}/check-in", new { roomId = d.Rooms[0], consent = true }));
        (await d.Cashier.PutAsJsonAsync($"{d.Url}/rooms/{d.Rooms[0]}/state", new { state = "Clean" })).EnsureSuccessStatusCode();
        s = await Read<StayDto>(await d.Post($"{url}/check-in", new { roomId = d.Rooms[0], consent = true }));
        Assert.Equal(StayStatus.InHouse, s.Stay.Status);
        Assert.NotNull(s.ConsentAt);
        // Once in, nobody can be taken off the register.
        await Refused(HttpStatusCode.Conflict, "stay in the register", d.Cashier.DeleteAsync($"{d.Url}/guests/{hari.Id}"));

        // The whole number is for a manager, and each look is written down.
        await Refused(HttpStatusCode.Forbidden, "", d.Post($"/guests/{hari.Id}/document", new { }));
        Assert.Equal("27-01-70-01234", (await Read<JsonElement>(await d.Boss($"/guests/{hari.Id}/document", new { }))).GetProperty("idNumber").GetString());
        Assert.True(await InDb((db, _) => db.AuditEntries.AnyAsync(a => a.Action == "Guest's document number looked at")));
        Assert.DoesNotContain("01234", await d.Cashier.GetStringAsync($"{d.Url}/register"));

        // Anna waits for FNMIS until staff say it's done.
        var waiting = (await d.Cashier.GetFromJsonAsync<Register>($"{d.Url}/register?waiting=true", Json))!;
        var anna = waiting.Rows.Single(r => r.StayId == s.Stay.Id).Guest;
        Assert.Equal("Anna Berg", anna.Name);
        await Read<GuestDto>(await d.Cashier.PutAsJsonAsync($"{d.Url}/guests/{anna.Id}/fnmis", new { done = true }));
        Assert.DoesNotContain((await d.Cashier.GetFromJsonAsync<Register>($"{d.Url}/register?waiting=true", Json))!.Rows, r => r.Guest.Id == anna.Id);

        // Somebody visits, and leaves.
        await Refused(HttpStatusCode.BadRequest, "identity document", d.Post($"{url}/visitors", new { name = "Gita", phone = "9841000051", idType = "Citizenship", idNumber = "" }));
        var gita = await Read<VisitorDto>(await d.Post($"{url}/visitors", new { name = "Gita", phone = "9841000051", idType = "Citizenship", idNumber = "11-22-33" }));
        Assert.NotNull((await Read<VisitorDto>(await d.Post($"/visitors/{gita.Id}/left", new { }))).LeftAt);

        await Refused(HttpStatusCode.Forbidden, "", d.Post("/register/export", new { from = d.Today, to = d.Today }));
        await Refused(HttpStatusCode.BadRequest, "first and last date", d.Boss("/register/export", new { }));
        var csv = await (await d.Boss("/register/export", new { from = d.Today, to = d.Today })).Content.ReadAsStringAsync();
        Assert.Contains("C01X00T47", csv);
        await Refused(HttpStatusCode.Conflict, "haven't left", d.Boss($"/guests/{anna.Id}/erase", new { }));
        s = await d.Stay(s.Stay.Id);
        await Read<StayDto>(await d.Post($"{url}/check-out", new { payments = new[] { new { amount = s.TotalToday, method = "Cash" } } }));
        // Details the authorities still need can't be erased.
        foreach (var done in new[] { false, true })
        {
            await Read<GuestDto>(await d.Cashier.PutAsJsonAsync($"{d.Url}/guests/{anna.Id}/fnmis", new { done }));
            if (!done) await Refused(HttpStatusCode.Conflict, "FNMIS", d.Boss($"/guests/{anna.Id}/erase", new { }));
        }
        Assert.True((await Read<GuestDto>(await d.Boss($"/guests/{anna.Id}/erase", new { }))).Erased);
        Assert.Null(await InDb((db, _) => db.StayGuests.Where(g => g.Id == anna.Id).Select(g => g.Address).SingleAsync()));
    }

    [Fact]
    public async Task Dinner_goes_on_the_room_and_check_out_makes_one_tax_invoice()
    {
        var d = await Open();
        (await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/till/open", new { openingFloat = 100 })).EnsureSuccessStatusCode();
        await Refused(HttpStatusCode.BadRequest, "Pick the guest", d.Dinner(null));
        var booked = await Read<StayDto>(await d.Post("/stays", d.Booking(1)));
        await Refused(HttpStatusCode.BadRequest, "isn't staying", d.Dinner(booked.Stay.Id));
        await Read<StayDto>(await d.Post($"/stays/{booked.Stay.Id}/cancel", new { reason = "Test" }));

        var s = await d.Arrive(0, nights: 1, advance: new { amount = 1000, method = "Cash" });
        var id = s.Stay.Id;
        var dinner = await Read<OrderDto>(await d.Dinner(id, 2));
        Assert.Equal(("New", "Room"), (dinner.Status, dinner.PaymentMethod)); // the kitchen gets it at once
        Assert.Equal(s.Stay.RoomName, dinner.RoomName);
        var receipt = await d.Cashier.GetStringAsync($"/api/outlets/{d.Outlet}/orders/{dinner.Id}/receipt");
        Assert.Contains("Charged to room", receipt);
        // It gets no invoice of its own: that would count the sale twice.
        await Refused(HttpStatusCode.Conflict, "at check-out", d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders/{dinner.Id}/invoice", new { }));
        var lunch = await Read<OrderDto>(await d.Dinner(id));
        (await d.Manager.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders/{lunch.Id}/refunds", new { reason = "Cold" })).EnsureSuccessStatusCode();
        await Read<StayDto>(await d.Post($"/stays/{id}/extras", new { name = "Laundry", price = 113, quantity = 2 }));
        await Read<StayDto>(await d.Boss($"/stays/{id}/discounts", new { amount = 226, reason = "Late hot water" }));
        await Refused(HttpStatusCode.Forbidden, "", d.Post($"/stays/{id}/discounts", new { amount = 1, reason = "x" }));

        s = await d.Stay(id);
        var total = 2260 + dinner.Total;
        Assert.Equal((total, 1000m, total - 1000), (s.Stay.Total, s.Stay.Paid, s.Stay.Due));
        await Refused(HttpStatusCode.BadRequest, "left to pay", d.Post($"/stays/{id}/check-out", new { payments = new[] { new { amount = 5, method = "Cash" } } }));
        await Refused(HttpStatusCode.Conflict, "has changed", d.Post($"/stays/{id}/check-out", new { expectedTotal = 1, payments = Array.Empty<object>() }));
        var till = (await d.Cashier.GetFromJsonAsync<TillState>($"/api/outlets/{d.Outlet}/till", Json))!.Open!;
        Assert.Equal(1000m, till.CashHotel);
        Assert.Equal(1100m + till.CashSales + till.CashKhata - till.CashRefunds, till.ExpectedCash);

        s = await Read<StayDto>(await d.Post($"/stays/{id}/check-out", new { expectedTotal = total, payments = new object[] { new { amount = 500, method = "Cash" }, new { amount = total - 1500, method = "Card" } } }));
        Assert.Equal((StayStatus.CheckedOut, 0m), (s.Stay.Status, s.Stay.Due));
        var roomNet = Math.Round(2260 / 1.13m, 2);
        Assert.Equal(dinner.Tax + 2260 - roomNet, s.Tax);
        var inv = (await d.Cashier.GetFromJsonAsync<InvoiceDto>($"/api/outlets/{d.Outlet}/orders/{s.BillOrderId}/invoice", Json))!;
        Assert.Equal((total, s.InvoiceNumber), (inv.Total, inv.Number));
        Assert.Contains("Laundry", inv.Text);
        Assert.Contains("Margherita", inv.Text);
        await Refused(HttpStatusCode.BadRequest, "isn't staying", d.Dinner(id));
        await Refused(HttpStatusCode.Conflict, "", d.Post($"/stays/{id}/extras", new { name = "Tea", price = 10 }));
        await Refused(HttpStatusCode.Conflict, "checked out", d.Manager.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders/{dinner.Id}/refunds", new { reason = "Late" }));
        // The room waits to be cleaned.
        Assert.Equal(RoomState.Dirty, (await d.Cashier.GetFromJsonAsync<HotelBoard>(d.Url, Json))!.Rooms.Single(r => r.Id == d.Rooms[0]).State);
        // The bill of the stay isn't a restaurant sale: it isn't in the orders or the kitchen.
        Assert.DoesNotContain((await d.Cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{d.Outlet}/orders", Json))!, o => o.Id == s.BillOrderId);
        var book = (await d.Manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{d.Outlet}/tax-books/sales", Json))!;
        Assert.Single(book.Rows, r => r.Number == inv.Number && r.Total == total);

        await Refused(HttpStatusCode.Forbidden, "", d.Post($"/stays/{id}/refund", new { amount = 113, method = "Cash", reason = "No hot water" }));
        await Refused(HttpStatusCode.BadRequest, "left to refund", d.Boss($"/stays/{id}/refund", new { amount = total + 1, method = "Cash", reason = "x" }));
        s = await Read<StayDto>(await d.Boss($"/stays/{id}/refund", new { amount = 113, method = "Cash", reason = "No hot water" }));
        Assert.Equal(113, s.Refunded);
        var back = (await d.Manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{d.Outlet}/tax-books/returns", Json))!.Rows.Single(r => r.AgainstNumber == inv.Number);
        Assert.Equal((113m, 13m), (back.Total, back.Tax));

        await InDb<object?>(async (db, sp) =>
        {
            await Accounting.PostAsync(db, sp.GetRequiredService<TimeProvider>());
            await Accounting.PostAsync(db, sp.GetRequiredService<TimeProvider>()); // twice does nothing more
            var sums = await (from l in db.JournalLines join j in db.Journals on l.JournalId equals j.Id join x in db.Accounts on l.AccountId equals x.Id
                where j.OutletId == d.Outlet && (j.SourceKey == $"stay:{id}" || j.SourceKey == $"sale:{dinner.Id}" || j.SourceKey == $"sale:{lunch.Id}" || j.Memo.Contains("Hari") || j.Source == "refund")
                select new { x.Code, j.SourceKey, Net = l.Debit - l.Credit }).ToListAsync();
            Assert.Equal(0, sums.Sum(x => x.Net));
            Assert.Equal(-roomNet, sums.Where(x => x.SourceKey == $"stay:{id}" && x.Code == "4200").Sum(x => x.Net));
            // What guests owe the hotel (1060) ends at what the open bills say.
            var owed = await (from l in db.JournalLines join j in db.Journals on l.JournalId equals j.Id join x in db.Accounts on l.AccountId equals x.Id
                where j.OutletId == d.Outlet && x.Code == "1060" select l.Debit - l.Credit).SumAsync();
            var open = await db.StayEntries.Where(e => e.OutletId == d.Outlet && db.Stays.Any(x => x.Id == e.StayId && x.Status != StayStatus.CheckedOut)).SumAsync(e => e.Amount);
            Assert.Equal(open, owed);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => db.StayEntries.ExecuteDeleteAsync());
            Assert.Contains("cannot be changed", ex.MessageText);
            return null;
        });
    }

    [Fact]
    public async Task Big_bills_name_the_guest_and_a_company_can_pay_on_khata()
    {
        var d = await Open(rate: 12000);
        var khata = await Read<CreditStatement>(await d.Manager.PostAsJsonAsync($"/api/outlets/{d.Outlet}/khata", new { name = "Everest Treks", phone = "9841000077", limit = 20000 }));
        var s = await d.Arrive(0);
        var url = $"/stays/{s.Stay.Id}/check-out";
        var pay = new object[] { new { amount = 2000, method = "Cash" }, new { amount = 10000, method = "Credit" } };
        await Refused(HttpStatusCode.BadRequest, "", d.Post(url, new { payments = pay }));
        Assert.Equal(StayStatus.InHouse, (await d.Stay(s.Stay.Id)).Stay.Status);
        s = await Read<StayDto>(await d.Post(url, new { payments = pay, creditAccountId = khata.Account.Id }));
        Assert.Equal(10000, (await d.Cashier.GetFromJsonAsync<CreditStatement>($"/api/outlets/{d.Outlet}/khata/{khata.Account.Id}", Json))!.Account.Balance);
        var inv = (await d.Cashier.GetFromJsonAsync<InvoiceDto>($"/api/outlets/{d.Outlet}/orders/{s.BillOrderId}/invoice", Json))!;
        Assert.Contains("Hari Shrestha", inv.Text);
        Assert.Contains("Ilam", inv.Text);
        await InDb<object?>(async (db, sp) => { await Accounting.PostAsync(db, sp.GetRequiredService<TimeProvider>()); return null; });
    }

    [Fact]
    public async Task Advances_come_back_when_a_booking_is_cancelled_or_too_much_was_paid()
    {
        var d = await Open();
        var s = await Read<StayDto>(await d.Post("/stays", d.Booking(2, from: 3, advance: new { amount = 2000, method = "Cash" })));
        await Refused(HttpStatusCode.Forbidden, "", d.Post($"/stays/{s.Stay.Id}/cancel", new { reason = "Ill", giveBackMethod = "Cash" }));
        await Refused(HttpStatusCode.BadRequest, "given back", d.Boss($"/stays/{s.Stay.Id}/cancel", new { reason = "Ill", keep = 565 }));
        s = await Read<StayDto>(await d.Boss($"/stays/{s.Stay.Id}/cancel", new { reason = "Ill", keep = 565, giveBackMethod = "Cash" }));
        Assert.Equal((StayStatus.Cancelled, 565m, 0m, 65m), (s.Stay.Status, s.Stay.Total, s.Stay.Due, s.Tax));
        Assert.NotNull(s.InvoiceNumber);

        // Booked and paid three nights, leaves after one.
        s = await d.Arrive(0, nights: 3, advance: new { amount = 6780, method = "Card" });
        Assert.Equal((6780m, 1, 2260m), (s.Stay.Total, s.NightsToday, s.TotalToday));
        await Refused(HttpStatusCode.BadRequest, "given back", d.Post($"/stays/{s.Stay.Id}/check-out", new { }));
        s = await Read<StayDto>(await d.Post($"/stays/{s.Stay.Id}/check-out", new { giveBackMethod = "Cash" }));
        Assert.Equal((2260m, 2260m), (s.Stay.Total, s.Stay.Paid));
    }

    [Fact]
    public async Task A_table_can_split_its_bill_between_cash_and_a_room()
    {
        var d = await Open(pan: false);
        var s = await d.Arrive(0);
        var table = (await d.Cashier.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{d.Outlet}/tables", Json))!.First(t => t.Tab is null);
        var tab = await Read<TabDto>(await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/tables/{table.Id}/tabs", new { covers = 2 }));
        (await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders", new { type = "DineIn", paymentMethod = "Tab", tabId = tab.Id, lines = new[] { new { menuItemId = d.Pizza, quantity = 2 } } }, Json)).EnsureSuccessStatusCode();
        var billed = await Read<TabDto>(await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/tabs/{tab.Id}/bills", new { bills = new object[] {
            new { paymentMethod = "Cash", lines = new[] { new { menuItemId = d.Pizza, quantity = 1 } } }, new { paymentMethod = "Room", stayId = s.Stay.Id } } }, Json));
        Assert.Equal("Closed", billed.Status);
        var onRoom = billed.Bills.Single(b => b.PaymentMethod == "Room").Total;
        s = await d.Stay(s.Stay.Id);
        Assert.Equal(2260 + onRoom, s.Stay.Total);
        // Moved to another room, the bill goes with them, and the old room needs cleaning.
        s = await Read<StayDto>(await d.Post($"/stays/{s.Stay.Id}/move", new { roomId = d.Rooms[1] }));
        Assert.Equal(2260 + onRoom, s.Stay.Total);
        // No PAN yet: the stay still ends, without a tax invoice.
        s = await Read<StayDto>(await d.Post($"/stays/{s.Stay.Id}/check-out", new { payments = new[] { new { amount = s.Stay.Due, method = "Cash" } } }));
        Assert.Null(s.InvoiceNumber);
        Assert.False(s.TaxReady);
    }

    [Fact]
    public async Task Room_income_is_not_a_restaurant_sale()
    {
        var d = await Open(slug: "lakeside");
        async Task<decimal> Sales() => (await d.Manager.GetFromJsonAsync<PosDay>($"/api/outlets/{d.Outlet}/pos/day", Json))!.Sales;
        var before = await Sales();
        var s = await d.Arrive(0);
        var dinner = await Read<OrderDto>(await d.Dinner(s.Stay.Id));
        s = await d.Stay(s.Stay.Id);
        await Read<StayDto>(await d.Post($"/stays/{s.Stay.Id}/check-out", new { payments = new[] { new { amount = s.Stay.Due, method = "Cash" } } }));
        Assert.Equal(before + dinner.Total, await Sales());
        var report = (await d.Manager.GetFromJsonAsync<HotelReport>($"{d.Url}/report", Json))!;
        Assert.Equal(dinner.Total, report.FoodToRooms);
        await Refused(HttpStatusCode.Forbidden, "", d.Cashier.GetAsync($"{d.Url}/report"));
        Assert.Equal(HttpStatusCode.OK, (await d.Cashier.GetAsync($"{d.Url}/calendar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As("thamel.manager")).GetAsync($"/api/outlets/1/hotel/stays/{s.Stay.Id}")).StatusCode);
    }

    /// <summary>What the front desk may ask the server for. Everything else that needs a sign-in must turn them away.</summary>
    static readonly string[] FrontDeskMay =
    [
        "/api/me", "/api/me/*", "/api/devices", "/api/devices/*", "/api/outlets", "/api/outlets/{id:int}", "/api/assistant",
        "/api/outlets/{outletId:int}/rota", // when they work; only a manager changes it
        "/api/outlets/{outletId:int}/hotel", "/api/outlets/{outletId:int}/hotel/*", "/api/outlets/{outletId:int}/orders/{orderId:int}/invoice", "/api/outlets/{outletId:int}/orders/{orderId:int}/invoice/*",
    ];

    [Fact]
    public async Task The_front_desk_reaches_nothing_but_the_hotel()
    {
        var d = await Open();
        var http = await factory.As("thamel.frontdesk");
        var random = new Random(Isolation.Seed);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>();
        var open = endpoints.Endpoints.OfType<RouteEndpoint>().Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null).Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/')).ToHashSet();
        bool Allowed(string path) => FrontDeskMay.Contains(path) || FrontDeskMay.Any(a => a.EndsWith("/*") && path.StartsWith(a[..^1]));
        var (problems, refused) = (new List<string>(), 0);
        foreach (var (method, pattern) in Isolation.Routes(endpoints, "GET", "POST", "PUT", "PATCH", "DELETE"))
        {
            if (open.Contains(pattern) || Allowed(pattern.TrimEnd('/'))) continue;
            var url = Isolation.Fill(pattern, random, d.Outlet, "NP");
            var res = await http.SendAsync(Isolation.Request(method, url, random, d.Outlet));
            // Two kinds of request are turned down for their shape before anybody asks who sent them: uploads, and waste without a real reason.
            if (res.StatusCode == HttpStatusCode.UnsupportedMediaType) res = await http.PostAsync(url, new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "a.png" } });
            else if (method == "POST" && pattern.EndsWith("/waste")) res = await http.PostAsJsonAsync(url, new { ingredientId = 1, quantity = 1, reason = "Spoiled" });
            if (res.StatusCode == HttpStatusCode.Forbidden) refused++; else problems.Add($"{method} {pattern} gave {(int)res.StatusCode}");
        }
        Assert.True(problems.Count == 0, $"seed {Isolation.Seed}\n" + string.Join("\n", problems));
        Assert.True(refused > 300, $"only {refused} requests refused");
    }

    [Fact]
    public async Task The_front_desk_looks_after_a_guest_from_arrival_to_invoice()
    {
        var boss = await Open();
        var d = boss with { Cashier = await factory.As("thamel.frontdesk") };
        var s = await d.Arrive(0);
        await Read<OrderDto>(await boss.Dinner(s.Stay.Id));
        s = await d.Stay(s.Stay.Id);
        var khata = await Read<CreditStatement>(await d.Manager.PostAsJsonAsync($"/api/outlets/{d.Outlet}/khata", new { name = "Annapurna Tours", phone = "9841000078", limit = 50000 }));
        var url = $"/stays/{s.Stay.Id}/check-out";
        await Refused(HttpStatusCode.BadRequest, "Ask a manager", d.Post(url, new { payments = new[] { new { amount = s.Stay.Due, method = "Credit" } }, creditAccountId = khata.Account.Id }));
        s = await Read<StayDto>(await d.Post(url, new { payments = new[] { new { amount = s.Stay.Due, method = "Cash" } } }));
        var inv = await Read<InvoiceDto>(await d.Cashier.GetAsync($"/api/outlets/{d.Outlet}/orders/{s.BillOrderId}/invoice"));
        Assert.Equal(s.InvoiceNumber, inv.Number);
        (await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders/{s.BillOrderId}/invoice/print", new { })).EnsureSuccessStatusCode();
        await Refused(HttpStatusCode.Forbidden, "", d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders/{s.BillOrderId}/invoice/cancel", new { reason = "No" }));

        // A restaurant sale's invoice is none of their business, and nor are prices, reports and whole passport numbers.
        var sale = await Read<OrderDto>(await d.Manager.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders", new { type = "TakeAway", paymentMethod = "Cash", lines = new[] { new { menuItemId = d.Pizza, quantity = 1 } } }, Json));
        await Refused(HttpStatusCode.Forbidden, "", d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders/{sale.Id}/invoice", new { }));
        await Refused(HttpStatusCode.Forbidden, "", d.Cashier.GetAsync($"{d.Url}/report"));
        await Refused(HttpStatusCode.Forbidden, "", d.Post("/types", new { name = "X", sleeps = 1, rate = 1 }));
        await Refused(HttpStatusCode.Forbidden, "", d.Cashier.PutAsJsonAsync($"{d.Url}/settings", new { on = true, checkIn = "14:00", checkOut = "12:00", consent = true }));
    }

    [Fact]
    public async Task A_hotel_without_a_restaurant_hides_it_and_can_bring_it_back()
    {
        var d = await Open();
        object Settings(bool only, bool on = true) => new { on, checkIn = "14:00", checkOut = "12:00", consent = true, only };
        async Task<OutletDto> Outlet() => (await d.Cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single();
        await InDb((db, _) => db.Orders.Where(o => o.OutletId == d.Outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Served)));
        await InDb((db, _) => db.Outlets.Where(o => o.Id == d.Outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.OnlineOrdering, true).SetProperty(o => o.QrOrdering, true).SetProperty(o => o.Bookings, false)));
        var sale = await Read<OrderDto>(await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/orders", new { type = "TakeAway", paymentMethod = "Cash", lines = new[] { new { menuItemId = d.Pizza, quantity = 1 } } }, Json));
        await Refused(HttpStatusCode.Conflict, "open orders", d.Manager.PutAsJsonAsync($"{d.Url}/settings", Settings(true)));
        Assert.False((await Outlet()).HotelOnly);
        await InDb((db, _) => db.Orders.Where(o => o.Id == sale.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Served)));

        // Guests at a table who haven't paid yet count too.
        var table = (await d.Cashier.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{d.Outlet}/tables", Json))!.First(t => t.Tab is null);
        await Read<TabDto>(await d.Cashier.PostAsJsonAsync($"/api/outlets/{d.Outlet}/tables/{table.Id}/tabs", new { covers = 2 }));
        await Refused(HttpStatusCode.Conflict, "open orders or tables", d.Manager.PutAsJsonAsync($"{d.Url}/settings", Settings(true)));
        await InDb((db, _) => db.Tabs.Where(t => t.OutletId == d.Outlet).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TabStatus.Closed)));
        var booking = new Reservation { OutletId = d.Outlet, Code = "HOTELONLY", Name = "Asha Lama", Phone = "9841000090", PartySize = 2, At = DateTimeOffset.UtcNow.AddDays(1), Source = "Phone", CreatedAt = DateTimeOffset.UtcNow };
        await InDb((db, _) => { db.Add(booking); return db.SaveChangesAsync(); });
        await Refused(HttpStatusCode.Conflict, "table bookings", d.Manager.PutAsJsonAsync($"{d.Url}/settings", Settings(true)));
        await InDb((db, _) => db.Reservations.Where(r => r.Id == booking.Id).ExecuteDeleteAsync());

        Assert.True((await Read<HotelSettings>(await d.Manager.PutAsJsonAsync($"{d.Url}/settings", Settings(true)))).Only);
        Assert.True((await Outlet()).HotelOnly);
        // Orders nobody would see are no longer taken from customers.
        Assert.False(await InDb((db, _) => db.Outlets.Where(o => o.Id == d.Outlet).AnyAsync(o => o.OnlineOrdering || o.QrOrdering || o.Bookings)));
        Assert.False((await Read<HotelSettings>(await d.Manager.PutAsJsonAsync($"{d.Url}/settings", Settings(false)))).Only);
        Assert.False((await Outlet()).HotelOnly);
        // What it stopped comes back, and what was already off stays off.
        Assert.True(await InDb((db, _) => db.Outlets.Where(o => o.Id == d.Outlet).AnyAsync(o => o.OnlineOrdering && o.QrOrdering && !o.Bookings)));
        await InDb((db, _) => db.Outlets.Where(o => o.Id == d.Outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.Bookings, true)));
    }

    [Fact]
    public async Task A_manager_adds_front_desk_sign_ins_for_their_own_outlet()
    {
        var d = await Open();
        object User(int outlet) => new { username = $"desk{Interlocked.Increment(ref names)}.{outlet}", displayName = "Maya Gurung", password = "FrontDesk2083!", role = "FrontDesk", outletId = outlet };
        (await d.Manager.PostAsJsonAsync("/api/users", User(d.Outlet))).EnsureSuccessStatusCode();
        await Refused(HttpStatusCode.Forbidden, "", d.Manager.PostAsJsonAsync("/api/users", User(d.Outlet + 1)));
        await Refused(HttpStatusCode.Forbidden, "", (await factory.As("thamel.frontdesk")).PostAsJsonAsync("/api/users", User(d.Outlet)));
    }
}
