using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Tests;

/// <summary>Tools for proving that data doesn't cross over: records with a tell-tale word in them, random requests to every address, and fingerprints of the data.</summary>
static class Isolation
{
    /// <summary>A new seed each run, printed when a test fails. Set FRANCHISE_TEST_SEED to run the same random requests again.</summary>
    public static int Seed { get; } = int.TryParse(Environment.GetEnvironmentVariable("FRANCHISE_TEST_SEED"), out var s) ? s : Random.Shared.Next();

    /// <summary>Puts one of everything an outlet keeps into the database, with the word in every name and note.</summary>
    public static async Task MarkOutletAsync(AppDb db, int outletId, string word)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var o = (await db.Outlets.FindAsync(outletId))!;
        var c = Countries.Get(o.CountryCode);
        var user = await db.Users.OrderBy(u => u.Id).FirstAsync();
        var menu = await db.MenuItems.OrderBy(m => m.Id).FirstOrDefaultAsync();
        if (menu is null)
        {
            db.MenuItems.Add(menu = new MenuItem { Name = $"Dish {word}", Category = "Mains", Prices = [new MenuPrice { CountryCode = o.CountryCode, Price = 100 }] });
            db.Ingredients.Add(new Ingredient { Name = $"Flour {word}", Unit = "kg" });
            await db.SaveChangesAsync();
        }
        var ingredient = await db.Ingredients.OrderBy(i => i.Id).FirstAsync();
        // The registered name is not marked: customers have to be shown who sells to them, so it is public.
        (o.LegalName, o.Address, o.TaxRegistration, o.Region) = ("Test Foods", "Main Road", c.Code == "NP" ? "123456789" : "29ABCDE1234F1Z5", "Karnataka");
        var table = new DiningTable { OutletId = outletId, Name = $"T {word}", Seats = 4, QrToken = $"qr{word}{outletId}" };
        db.AddRange(table,
            new Staff { OutletId = outletId, Name = $"Staff {word}", Role = StaffRole.Cook, HourlyRate = 200 },
            new Reservation { OutletId = outletId, Code = $"B{word}", Name = $"Guest {word}", Phone = "9841111111", PartySize = 2, At = now.AddHours(3), Note = word, Source = "Phone", CreatedAt = now },
            new Complaint { OutletId = outletId, Code = $"C{word}", Name = $"Unhappy {word}", Channel = "Phone", Category = "Food", Details = word, CreatedAt = now, DueAt = now.AddDays(1), Currency = c.Currency },
            new Equipment { OutletId = outletId, Name = $"Oven {word}", Kind = "Oven", Notes = word, CreatedAt = now },
            new CateringOrder { OutletId = outletId, Code = $"K{word}", Currency = c.Currency, CustomerName = $"Party {word}", Phone = "9841111112", EventDate = today.AddDays(5), Guests = 20, Notes = word, CreatedAt = now },
            new CreditAccount { OutletId = outletId, Name = $"Khata {word}", Phone = "9841111113", Limit = 1000, Note = word, CreatedAt = now },
            new WasteEntry { OutletId = outletId, IngredientId = ingredient.Id, Quantity = 1, Note = word, Currency = c.Currency, LoggedBy = word, At = now },
            new Notice { OutletId = outletId, Title = $"Notice {word}", Body = word, CreatedByUserId = user.Id, CreatedAt = now });
        await db.SaveChangesAsync();
        var tab = new TableTab { OutletId = outletId, TableId = table.Id, Covers = 2, Status = TabStatus.Open, OpenedAt = now, OpenedByUserId = user.Id, GuestName = $"Tab {word}" };
        db.Add(tab);
        await db.SaveChangesAsync();
        Order Sale(int number, OrderKind kind) => new()
        {
            OutletId = outletId, Number = number, Type = OrderType.DineIn, Status = OrderStatus.New, Kind = kind, TabId = kind == OrderKind.TabRound ? tab.Id : null, TableName = $"T {word}",
            PaymentMethod = "Cash", Currency = c.Currency, Subtotal = 100, Tax = 0, Total = 100, CreatedAt = now, ReceivedAt = now, UpdatedAt = now, ContactName = $"Buyer {word}", Note = word,
            Lines = [new OrderLine { MenuItemId = menu.Id, Name = $"Special {word}", Quantity = 1, UnitPrice = 100 }],
            Payments = kind == OrderKind.TabRound ? [] : [new Payment { OutletId = outletId, Method = "Cash", Amount = 100, Currency = c.Currency, Status = PaymentStatus.Paid, CreatedAt = now, PaidAt = now }],
        };
        var sale = Sale(90001, OrderKind.Normal);
        db.AddRange(sale, Sale(90002, OrderKind.TabRound));
        await db.SaveChangesAsync();
        db.Add(new Invoice { OutletId = outletId, OrderId = sale.Id, Number = $"{outletId}/{word}/1", FiscalYear = "2083/84", Sequence = 90001, IssuedAt = now, IssuedByUserId = user.Id, SellerName = $"{word} Foods",
            SellerTaxId = o.TaxRegistration!, BuyerName = $"Buyer {word}", Currency = c.Currency, Taxable = 100, Tax = 0, Total = 100, IssuedByName = word });
        await db.SaveChangesAsync();
        await MarkHotelAsync(db, o, word, now, today, user.Id);
    }

    /// <summary>A room with guests in it, a booking and a visitor. Passport details are the most private thing an outlet keeps.</summary>
    static async Task MarkHotelAsync(AppDb db, Outlet o, string word, DateTimeOffset now, DateOnly today, int userId)
    {
        if (o.CountryCode != "NP") return;
        o.Hotel = true;
        var type = new RoomType { OutletId = o.Id, Name = $"Type {word}", Sleeps = 2, Rate = 1130, Note = word };
        db.Add(type);
        await db.SaveChangesAsync();
        var room = new Room { OutletId = o.Id, TypeId = type.Id, Name = $"R {word}", Floor = word };
        db.Add(room);
        await db.SaveChangesAsync();
        Stay Party(StayStatus status, int? roomId, DateOnly arrive) => new()
        {
            OutletId = o.Id, TypeId = type.Id, RoomId = roomId, Status = status, Arrive = arrive, Depart = arrive.AddDays(2), Adults = 1, GuestName = $"Lodger {word}", Phone = "9841111116", Source = "Phone",
            Meals = "None", Rate = 1130, Currency = "NPR", Note = word, CreatedAt = now, CreatedByUserId = userId, CheckedInAt = status == StayStatus.InHouse ? now : null,
            Guests = [new StayGuest { OutletId = o.Id, Name = $"Lodger {word}", Nationality = "GB", IdType = "Passport", IdNumber = $"P{word}", Address = word, AddedAt = now }],
            Entries = [new StayEntry { OutletId = o.Id, Kind = StayEntryKind.Extra, Amount = 100, Note = word, At = now, UserId = userId }],
        };
        var stay = Party(StayStatus.InHouse, room.Id, today);
        db.AddRange(stay, Party(StayStatus.Booked, null, today.AddDays(5)));
        await db.SaveChangesAsync();
        db.Add(new StayVisitor { StayId = stay.Id, OutletId = o.Id, Name = $"Visitor {word}", Phone = "9841111117", IdType = "Citizenship", IdNumber = word, ArrivedAt = now });
        var service = new HotelService { OutletId = o.Id, Name = $"Massage {word}", Kind = ServiceKind.Wellness, Price = 1130, Minutes = 60, Description = word, LicenceNo = word };
        db.Add(service);
        await db.SaveChangesAsync();
        HotelBooking Asked(HotelBookingStatus status) => new() { OutletId = o.Id, Code = $"{status.ToString()[..4]}{o.Id}{word}"[..Math.Min(16, 4 + $"{o.Id}{word}".Length)], ServiceId = service.Id, StartAt = now.AddHours(1),
            EndAt = now.AddHours(2), Status = status, Name = $"Walker {word}", Phone = "9841111118", People = 1, UnitPrice = 1130, Amount = 1130, Currency = "NPR", Note = word, CreatedAt = now };
        db.AddRange(Asked(HotelBookingStatus.Requested), Asked(HotelBookingStatus.Confirmed));
        await db.SaveChangesAsync();
    }

    /// <summary>And one of everything a restaurant's head office keeps.</summary>
    public static async Task MarkHeadOfficeAsync(AppDb db, string country, int outletId, string word)
    {
        var now = DateTimeOffset.UtcNow;
        db.AddRange(new Supplier { Name = $"Supplier {word}", CountryCode = country, Contact = word },
            new Discount { Name = $"Offer {word}", Kind = DiscountKind.Percent, Value = 5 },
            new Customer { CountryCode = country, Phone = "9841111114", Name = $"Member {word}", Points = 500, GuestNote = word, CreatedAt = now },
            new Campaign { Name = $"Campaign {word}", Text = word, CreatedAt = now, CreatedByUserId = 1 },
            new GiftCard { Code = $"NG{word}", CountryCode = country, Currency = "NPR", Value = 100, Balance = 100, SoldAtOutletId = outletId, SoldBy = word, PaymentMethod = "Cash", BuyerName = word, CreatedAt = now },
            new FranchiseLead { Name = $"Lead {word}", Phone = "9841111115", CountryCode = country, City = word, CreatedAt = now, StageChangedAt = now },
            new TrainingCourse { Title = $"Course {word}", UpdatedAt = now },
            new OpsTemplate { Name = $"Checklist {word}", Items = "[]" });
        await db.SaveChangesAsync();
    }

    /// <summary>Every address of the API with these methods, apart from signing in and the accounts themselves (they would lock the test out).</summary>
    public static List<(string Method, string Pattern)> Routes(EndpointDataSource endpoints, params string[] methods) =>
        [.. from e in endpoints.Endpoints.OfType<RouteEndpoint>() let path = "/" + e.RoutePattern.RawText!.TrimStart('/')
            where path.StartsWith("/api/") && !Regex.IsMatch(path, "/auth|/users|password|two-step")
            from m in e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [] where methods.Contains(m) orderby path, m select (m, path)];

    /// <summary>Fills an address with random numbers for ids, and something believable for the rest.</summary>
    public static string Fill(string pattern, Random random, int outletId, string country) => Regex.Replace(pattern, @"\{\*{0,2}(\w+)[^}]*\}", m => m.Groups[1].Value switch
    {
        "outletId" => $"{outletId}",
        "book" when pattern.Contains("tax-books") => new[] { "sales", "returns", "cancelled", "all-bills" }[random.Next(4)],
        "book" => random.Next(2) == 0 ? $"{outletId}" : "hq",
        "country" => country,
        "month" => "2026-12",
        "date" or "day" or "week" => $"{DateTime.UtcNow:yyyy-MM-dd}",
        _ => $"{random.Next(1, 25)}",
    });

    /// <summary>One body that fits most of what the API is sent, so random changes get past the first checks.</summary>
    public static HttpRequestMessage Request(string method, string url, Random random, int outletId)
    {
        var id = random.Next(1, 25);
        // Guests can book on the website of any outlet, but only on a quarter hour. Never on one, or these requests make a real booking at the other outlet.
        var soon = DateTime.UtcNow.AddHours(5);
        var at = soon.Date.AddHours(soon.Hour).AddMinutes(7);
        return new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = method == "GET" ? null : new StringContent($$"""
                {"name":"Changed","title":"Changed","reason":"Changed","note":"Changed","text":"Changed","body":"Changed","amount":1,"quantity":1,"active":false,"phone":"9812345678",
                 "customerName":"Changed","limit":5,"seats":3,"covers":3,"partySize":3,"status":"Cancelled","method":"Cash","paymentMethod":"Cash","force":true,"menuItemId":{{id}},"tableId":{{id}},
                 "ingredientId":{{id}},"staffId":{{id}},"tabId":{{id}},"outletId":{{outletId}},"customerId":{{id}},"creditAccountId":{{id}},"countedCash":0,"openingFloat":0,"type":"DineIn",
                 "at":"{{at:O}}","lines":[{"menuItemId":{{id}},"quantity":1,"ingredientId":{{id}}}],"bills":[{"paymentMethod":"Cash"}],"value":1,"price":1,"kind":"Other","details":"Changed",
                 "typeId":{{id}},"roomId":{{id}},"rate":500,"sleeps":2,"adults":1,"guestName":"Changed","source":"Phone","meals":"None","nationality":"NP","idType":"Citizenship","idNumber":"1234567",
                 "arrive":"{{DateTime.UtcNow.AddDays(20):yyyy-MM-dd}}","depart":"{{DateTime.UtcNow.AddDays(21):yyyy-MM-dd}}","from":"{{DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}}","to":"{{DateTime.UtcNow.AddDays(1):yyyy-MM-dd}}"}
                """, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
    }

    /// <summary>A fingerprint of every table, or only of one outlet's rows in the tables that belong to outlets.</summary>
    public static async Task<Dictionary<string, string>> FingerprintAsync(AppDb db, int? outletId = null)
    {
        var prints = new Dictionary<string, string>();
        foreach (var t in db.Model.GetEntityTypes().Where(t => t.GetTableName() is not null && (outletId is null || t.FindProperty("OutletId") is not null)))
        {
            var table = $"{t.GetSchema()}.\"{t.GetTableName()}\"";
#pragma warning disable EF1002 // table names come from the model
            prints[table] = await db.Database.SqlQueryRaw<string>(
                $"SELECT coalesce(md5(string_agg(x::text, '|' ORDER BY x::text)), '') AS \"Value\" FROM {table} x {(outletId is null ? "" : $"WHERE \"OutletId\" = {outletId}")}").SingleAsync();
#pragma warning restore EF1002
        }
        return prints;
    }
}
