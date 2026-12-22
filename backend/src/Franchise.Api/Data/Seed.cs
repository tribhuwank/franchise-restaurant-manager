using Franchise.Api.Domain;
using Franchise.Api.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Data;

/// <summary>Sample data for development: two outlets in Nepal, two in India.</summary>
public static class Seed
{
    public static async Task RunAsync(AppDb db)
    {
        if (await db.Outlets.AnyAsync()) return;

        var outlets = new[]
        {
            new Outlet { Name = "Thamel", City = "Kathmandu", Region = "Bagmati", CountryCode = "NP", DailyTarget = 150000, OnlineOrdering = true, Latitude = 27.7154, Longitude = 85.3123 },
            new Outlet { Name = "Lakeside", City = "Pokhara", Region = "Gandaki", CountryCode = "NP", DailyTarget = 110000, OnlineOrdering = true, Latitude = 28.2096, Longitude = 83.9586 },
            new Outlet { Name = "Connaught Place", City = "Delhi", Region = "Delhi", CountryCode = "IN", DailyTarget = 95000, OnlineOrdering = true, Latitude = 28.6315, Longitude = 77.2167 },
            new Outlet { Name = "Koramangala", City = "Bengaluru", Region = "Karnataka", CountryCode = "IN", DailyTarget = 88000, OnlineOrdering = true, Latitude = 12.9352, Longitude = 77.6245 },
        };
        db.Outlets.AddRange(outlets);

        var ing = new Dictionary<string, (Ingredient I, decimal Par)>
        {
            ["bun"] = (new() { Name = "Burger buns", Unit = "pcs" }, 120),
            ["patty"] = (new() { Name = "Veg patties", Unit = "pcs" }, 100),
            ["chicken"] = (new() { Name = "Chicken", Unit = "kg" }, 25),
            ["paneer"] = (new() { Name = "Paneer", Unit = "kg" }, 15),
            ["dough"] = (new() { Name = "Pizza dough", Unit = "balls" }, 80),
            ["cheese"] = (new() { Name = "Cheese", Unit = "kg" }, 20),
            ["rice"] = (new() { Name = "Basmati rice", Unit = "kg" }, 40),
            ["fries"] = (new() { Name = "Frozen fries", Unit = "kg" }, 30),
            ["milk"] = (new() { Name = "Milk", Unit = "L" }, 30),
            ["coffee"] = (new() { Name = "Coffee beans", Unit = "kg" }, 6),
        };
        db.Ingredients.AddRange(ing.Values.Select(v => v.I));

        (string Name, string Cat, decimal Inr, decimal Cost, (string, decimal)[] Recipe)[] menu =
        [
            ("Classic veg burger", "Burgers", 189, 62, [("bun", 1), ("patty", 1), ("cheese", 0.03m)]),
            ("Crispy chicken burger", "Burgers", 239, 88, [("bun", 1), ("chicken", 0.15m)]),
            ("Paneer tikka burger", "Burgers", 219, 79, [("bun", 1), ("paneer", 0.12m)]),
            ("Margherita pizza", "Pizza", 299, 84, [("dough", 1), ("cheese", 0.12m)]),
            ("Chicken tikka pizza", "Pizza", 379, 121, [("dough", 1), ("cheese", 0.1m), ("chicken", 0.12m)]),
            ("Chicken biryani bowl", "Bowls", 279, 96, [("rice", 0.2m), ("chicken", 0.15m)]),
            ("Paneer rice bowl", "Bowls", 249, 82, [("rice", 0.2m), ("paneer", 0.12m)]),
            ("Peri peri fries", "Sides", 129, 31, [("fries", 0.18m)]),
            ("Cold coffee", "Drinks", 149, 38, [("milk", 0.25m), ("coffee", 0.02m)]),
        ];
        foreach (var m in menu)
        {
            db.MenuItems.Add(new MenuItem
            {
                Name = m.Name, Category = m.Cat, FoodCostInr = m.Cost,
                Prices =
                [
                    new MenuPrice { CountryCode = "IN", Price = m.Inr },
                    // Nepal menu price includes VAT; rounded to the nearest 10 rupees.
                    new MenuPrice { CountryCode = "NP", Price = Math.Round(m.Inr * 1.6m * 1.13m / 10) * 10 },
                ],
                Recipe = m.Recipe.Select(r => new RecipeLine { Ingredient = ing[r.Item1].I, Quantity = r.Item2 }).ToList(),
            });
        }
        await db.SaveChangesAsync();

        foreach (var o in outlets)
        {
            foreach (var (i, par) in ing.Values)
                db.StockLevels.Add(new StockLevel { OutletId = o.Id, IngredientId = i.Id, ParLevel = par, Quantity = par });
            var np = o.CountryCode == "NP";
            db.Staff.AddRange(
                new Staff { OutletId = o.Id, Name = np ? "Sujan Shrestha" : "Ananya Rao", Role = StaffRole.Manager, HourlyRate = np ? 400 : 300 },
                new Staff { OutletId = o.Id, Name = np ? "Bibek Thapa" : "Kabir Reddy", Role = StaffRole.Cook, HourlyRate = np ? 210 : 190 },
                new Staff { OutletId = o.Id, Name = np ? "Rojina Tamang" : "Meera Pillai", Role = StaffRole.Cashier, HourlyRate = np ? 180 : 160 });
            db.Tables.AddRange(DefaultTables(o.Id));
            db.DeliveryZones.AddRange(OwnDelivery.DefaultZones(o.Id, o.CountryCode));
            db.Agreements.Add(new FranchiseAgreement
            {
                OutletId = o.Id, FranchiseeName = $"{o.City} Foods Pvt Ltd", RoyaltyRate = 0.06m, MarketingRate = 0.02m,
                MonthlyFee = np ? 15000 : 10000, FeeTaxRate = np ? 0.13m : 0.18m, StartDate = new DateOnly(2026, 1, 1),
            });
        }
        db.Discounts.AddRange(
            new Discount { Name = "Staff meal 50%", Kind = DiscountKind.Percent, Value = 50, ManagerOnly = true },
            new Discount { Name = "Weekday lunch 10%", Kind = DiscountKind.Percent, Value = 10, MaxAmount = 0 },
            new Discount { Name = "Rs 100 off over Rs 1,000", Kind = DiscountKind.Amount, Value = 100, MinSpend = 1000, CountryCode = "NP" },
            new Discount { Name = "₹50 off over ₹500", Kind = DiscountKind.Amount, Value = 50, MinSpend = 500, CountryCode = "IN" });
        // Demo suppliers with made-up prices. NPR prices are the INR price times 1.6.
        (string Key, decimal Inr)[] cost = [("bun", 8), ("patty", 22), ("chicken", 260), ("paneer", 380), ("dough", 14), ("cheese", 480),
            ("rice", 110), ("fries", 150), ("milk", 60), ("coffee", 900)];
        SupplierPrice[] Prices(decimal rate, params string[] keys) =>
            cost.Where(x => keys.Contains(x.Key)).Select(x => new SupplierPrice { IngredientId = ing[x.Key].I.Id, UnitPrice = Math.Round(x.Inr * rate) }).ToArray();
        string[] fresh = ["chicken", "paneer", "milk", "cheese"], dry = ["bun", "patty", "dough", "rice", "fries", "coffee"];
        db.Suppliers.AddRange(
            new Supplier { Name = "Valley Fresh Traders", CountryCode = "NP", Phone = "9800000001", LeadDays = 1, Prices = [.. Prices(1.6m, fresh)] },
            new Supplier { Name = "Himal Dry Goods", CountryCode = "NP", Phone = "9800000002", LeadDays = 3, Prices = [.. Prices(1.6m, dry)] },
            new Supplier { Name = "Southside Fresh Foods", CountryCode = "IN", Phone = "9000000001", LeadDays = 1, Prices = [.. Prices(1m, fresh)] },
            new Supplier { Name = "Capital Wholesale", CountryCode = "IN", Phone = "9000000002", LeadDays = 2, Prices = [.. Prices(1m, dry.Concat(["cheese"]).ToArray())] });
        await db.SaveChangesAsync();
    }

    /// <summary>A new restaurant's first outlet: tables and delivery areas to start with, and an empty menu and stock list for its head office to fill.</summary>
    public static async Task FirstOutletAsync(AppDb db, string name, string city, string country, string legalName)
    {
        var o = new Outlet { Name = name, City = city, CountryCode = country, LegalName = legalName, OnlineOrdering = false };
        db.Outlets.Add(o);
        await db.SaveChangesAsync();
        db.Tables.AddRange(DefaultTables(o.Id));
        db.DeliveryZones.AddRange(OwnDelivery.DefaultZones(o.Id, country));
        await db.SaveChangesAsync();
    }

    /// <summary>Eight tables to start with: six of four inside, two of six on the terrace. Managers rename and add their own.</summary>
    public static IEnumerable<DiningTable> DefaultTables(int outletId) => Enumerable.Range(1, 8).Select(n => new DiningTable
    {
        OutletId = outletId, Name = $"T{n}", Seats = n <= 6 ? 4 : 6, Area = n <= 6 ? "Inside" : "Terrace", SortOrder = n,
    });

    /// <summary>Development and test only: one sign-in per role, all with the same password.</summary>
    public const string DemoPassword = "ChangeMe123!";

    public static async Task DemoUsersAsync(AppDb db, IPasswordHasher<AppUser> hasher)
    {
        if (await db.Users.AnyAsync()) return;
        var users = new List<AppUser>
        {
            new() { Username = "owner", DisplayName = "Franchise owner", Role = Roles.Owner, PasswordHash = "" },
            new() { Username = "hq", DisplayName = "Head office", Role = Roles.HeadOffice, PasswordHash = "" },
        };
        foreach (var o in await db.Outlets.OrderBy(o => o.Id).ToListAsync())
        {
            var slug = new string(o.Name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
            foreach (var role in Roles.OutletStaff)
                users.Add(new() { Username = $"{slug}.{role.ToLowerInvariant()}", DisplayName = $"{o.Name} {role.ToLowerInvariant()}", Role = role, OutletId = o.Id, PasswordHash = "" });
        }
        foreach (var u in users)
        {
            u.PasswordHash = hasher.HashPassword(u, DemoPassword);
            u.CreatedAt = DateTimeOffset.UtcNow;
        }
        db.Users.AddRange(users);
        await db.SaveChangesAsync();
    }
}
