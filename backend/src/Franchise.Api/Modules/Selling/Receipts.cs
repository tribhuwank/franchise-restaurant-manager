using System.Globalization;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record ReceiptLine(string Name, int Quantity, decimal UnitPrice, decimal Amount);
public record ReceiptDto(
    string Title, string OutletName, string? LegalName, string? Address, string? TaxRegistrationLabel, string? TaxRegistration,
    int OrderNumber, string LocalTime, string OrderType, IReadOnlyList<ReceiptLine> Lines,
    decimal Subtotal, string TaxLabel, decimal Tax, decimal Total, string Currency, string PaymentMethod, string? Footer,
    decimal Discount, string? DiscountLabel, int PointsEarned,
    /// <summary>Own delivery: name, phone, address and directions for the rider.</summary>
    string? DeliverTo,
    /// <summary>The same receipt as plain text, 42 characters wide, for 80 mm thermal printers.</summary>
    string Text,
    /// <summary>Nepal: the date in the Bikram Sambat calendar.</summary>
    string? Miti = null,
    /// <summary>The hotel room this bill was charged to.</summary>
    string? RoomName = null,
    /// <summary>The food licence as printed, for example "FSSAI: 12345678901234".</summary>
    string? FoodLicence = null);
public record OutletDetails(int Id, string Name, string City, string CountryCode, string? LegalName, string? Address, string? TaxRegistration,
    string? ReceiptFooter, string? Region, string? Phone, bool OnlineOrdering, double? Latitude = null, double? Longitude = null, string? FoodLicence = null);
public record UpdateOutletDetails(string? LegalName, string? Address, string? TaxRegistration, string? ReceiptFooter, string? Region = null, string? Phone = null, double? Latitude = null, double? Longitude = null, string? FoodLicence = null);

public static class Receipts
{
    public const int Width = 42;

    public static ReceiptDto Build(Outlet outlet, Order order, DeliveryJob? job = null)
    {
        var c = Countries.Get(outlet.CountryCode);
        var local = TimeZoneInfo.ConvertTime(order.CreatedAt, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone));
        var taxLabel = c.TaxMode == TaxMode.Inclusive
            ? $"{c.TaxName} {c.TaxRate * 100:0.##}% (included)"
            : $"{c.TaxName} {c.TaxRate * 100:0.##}%";
        var lines = order.Lines.Select(l => new ReceiptLine(l.Name, l.Quantity, l.UnitPrice, l.UnitPrice * l.Quantity)).ToList();
        if (order.DeliveryFee > 0) lines.Add(new ReceiptLine(DeliveryCharge.Name, 1, order.DeliveryFee, order.DeliveryFee));
        var type = order.Type switch { OrderType.DineIn => "Dine in", OrderType.Takeaway => "Takeaway", _ => "Delivery" };
        var r = new ReceiptDto("Receipt", outlet.Name, outlet.LegalName, outlet.Address,
            string.IsNullOrWhiteSpace(outlet.TaxRegistration) ? null : c.TaxRegistrationLabel, outlet.TaxRegistration,
            order.Number, local.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture), type, lines,
            order.Subtotal, taxLabel, order.Tax, order.Total, order.Currency, order.PaymentMethod, outlet.ReceiptFooter,
            order.Discount, order.DiscountLabel, order.PointsEarned,
            job is null ? null : string.Join("\n", new[] { job.CustomerName, job.Phone, job.Address, job.Note }.Where(x => !string.IsNullOrWhiteSpace(x))), "", BikramSambat.Miti(c, order.CreatedAt), order.RoomName, LicenceLine(outlet));
        return r with { Text = ToText(r, c) };
    }

    /// <summary>India wants the FSSAI number on every food bill.</summary>
    public static string? LicenceLine(Outlet o) => string.IsNullOrWhiteSpace(o.FoodLicence) ? null : $"{(o.CountryCode == "IN" ? "FSSAI" : "Food licence")}: {o.FoodLicence}";

    static string Money(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);

    static string ToText(ReceiptDto r, CountryRules c)
    {
        var sb = new StringBuilder();
        void Center(string? s) { if (string.IsNullOrWhiteSpace(s)) return; foreach (var part in Wrap(s, Width)) sb.AppendLine(part.PadLeft((Width + part.Length) / 2)); }
        void Pair(string left, string right)
        {
            var room = Width - right.Length - 1;
            var parts = Wrap(left, Math.Max(room, 10)).ToList();
            for (var i = 0; i < parts.Count - 1; i++) sb.AppendLine(parts[i]);
            sb.AppendLine(parts[^1].PadRight(Width - right.Length) + right);
        }
        var rule = new string('-', Width);

        Center(Brand.Name.ToUpperInvariant());
        Center(r.LegalName ?? r.OutletName);
        if (r.LegalName is not null) Center(r.OutletName);
        Center(r.Address);
        if (r.TaxRegistration is not null) Center($"{r.TaxRegistrationLabel}: {r.TaxRegistration}");
        Center(r.FoodLicence);
        sb.AppendLine(rule);
        Pair($"Order #{r.OrderNumber}", r.OrderType);
        sb.AppendLine(r.LocalTime);
        if (r.Miti is not null) sb.AppendLine($"Miti {r.Miti}");
        if (r.DeliverTo is not null)
        {
            sb.AppendLine(rule);
            sb.AppendLine("Deliver to:");
            foreach (var line in r.DeliverTo.Split('\n')) foreach (var part in Wrap(line, Width)) sb.AppendLine(part);
        }
        sb.AppendLine(rule);
        foreach (var l in r.Lines)
        {
            sb.AppendLine(l.Name.Length <= Width ? l.Name : l.Name[..Width]);
            Pair($"  {l.Quantity} x {Money(l.UnitPrice)}", Money(l.Amount));
        }
        sb.AppendLine(rule);
        if (r.Discount > 0) Pair($"Discount ({r.DiscountLabel})", "-" + Money(r.Discount));
        if (c.TaxMode == TaxMode.Exclusive)
        {
            Pair("Subtotal", Money(r.Subtotal));
            Pair(r.TaxLabel, Money(r.Tax));
        }
        Pair($"Total {r.Currency}", Money(r.Total));
        if (c.TaxMode == TaxMode.Inclusive)
        {
            Pair($"  Taxable amount", Money(r.Subtotal));
            Pair($"  {r.TaxLabel}", Money(r.Tax));
        }
        Pair("Paid by", r.PaymentMethod == CreditAccounts.Method ? "Credit (khata), not yet paid" : r.RoomName is not null ? "At check-out, not yet paid" : r.PaymentMethod);
        if (r.RoomName is not null)
        {
            Pair("Charged to room", r.RoomName);
            sb.AppendLine().AppendLine("Guest's name:").AppendLine().AppendLine("Guest's signature:").AppendLine();
        }
        if (r.PointsEarned > 0) Pair("Loyalty points earned", r.PointsEarned.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine(rule);
        Center(r.Footer ?? "Thank you");
        return sb.ToString();
    }

    static IEnumerable<string> Wrap(string text, int width)
    {
        var line = new StringBuilder();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            while (w.Length > width) { if (line.Length > 0) { yield return line.ToString(); line.Clear(); } yield return w[..width]; w = w[width..]; }
            if (line.Length > 0 && line.Length + 1 + w.Length > width) { yield return line.ToString(); line.Clear(); }
            if (line.Length > 0) line.Append(' ');
            line.Append(w);
        }
        if (line.Length > 0) yield return line.ToString();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/outlets/{outletId:int}/orders/{orderId:int}/receipt", async (int outletId, int orderId, AppDb db) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            var order = await db.Orders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);
            if (outlet is null || order is null) return Results.NotFound();
            return Results.Ok(Build(outlet, order, await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == orderId)));
        }).WithTags("Orders").ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        app.MapGet("/api/outlets/{id:int}/details", async (int id, AppDb db) =>
            await db.Outlets.FindAsync(id) is { } o
                ? Results.Ok(new OutletDetails(o.Id, o.Name, o.City, o.CountryCode, o.LegalName, o.Address, o.TaxRegistration, o.ReceiptFooter, o.Region, o.Phone, o.OnlineOrdering, o.Latitude, o.Longitude, o.FoodLicence))
                : Results.NotFound()).WithTags("Outlets").RequireAuthorization(Access.HeadOfficePolicy);

        app.MapPut("/api/outlets/{id:int}/details", async (int id, UpdateOutletDetails req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(id);
            if (o is null) return Results.NotFound();
            static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
            o.LegalName = Clean(req.LegalName, 120);
            o.Address = Clean(req.Address, 200);
            o.TaxRegistration = Clean(req.TaxRegistration, 30);
            o.ReceiptFooter = Clean(req.ReceiptFooter, 120);
            if (req.Region is not null) o.Region = Clean(req.Region, 40);
            if (req.FoodLicence is not null) o.FoodLicence = Clean(req.FoodLicence, 60);
            if (req.Phone is not null) o.Phone = Clean(req.Phone, 20);
            if (req.Latitude is not null || req.Longitude is not null)
            {
                if (!Geo.Valid(req.Latitude, req.Longitude)) return Results.BadRequest("Enter the outlet's position as latitude and longitude, for example 27.7154, 85.3123.");
                (o.Latitude, o.Longitude) = (req.Latitude, req.Longitude);
            }
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).WithTags("Outlets").RequireAuthorization(Access.HeadOfficePolicy);
    }
}
