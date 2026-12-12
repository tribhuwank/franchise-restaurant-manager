using System.Text.Json;

namespace Franchise.Api.Domain;

/// <summary>
/// Delivery areas on the map: an area is a shape drawn around the outlet and/or a road-distance limit.
/// The delivery charge can grow with the distance when the customer's spot is known.
/// </summary>
public static class Areas
{
    public const int MaxPoints = 60;
    /// <summary>Straight-line distance times this is roughly the distance by road in a city.</summary>
    public const double RoadFactor = 1.4;

    public static IReadOnlyList<double[]>? Points(DeliveryZone z)
    {
        if (string.IsNullOrEmpty(z.Shape)) return null;
        try { return JsonSerializer.Deserialize<List<double[]>>(z.Shape); } catch (JsonException) { return null; }
    }

    /// <summary>A shape the server accepts: 3 to 60 valid points, stored as [[lat,lng],…]; null clears it.</summary>
    public static (string? Shape, string? Error) Clean(IReadOnlyList<double[]>? points)
    {
        if (points is null || points.Count == 0) return (null, null);
        if (points.Count is < 3 or > MaxPoints) return (null, $"Draw the area with 3 to {MaxPoints} points.");
        if (points.Any(p => p is not { Length: 2 } || !Geo.Valid(p[0], p[1]))) return (null, "Some points of the area aren't on the map.");
        return (JsonSerializer.Serialize(points.Select(p => new[] { Math.Round(p[0], 6), Math.Round(p[1], 6) })), null);
    }

    /// <summary>Road distance from the outlet, when both positions are known.</summary>
    public static double? RoadKm(Outlet o, double? lat, double? lng) =>
        Geo.Valid(o.Latitude, o.Longitude) && Geo.Valid(lat, lng)
            ? Math.Round(Geo.Km(o.Latitude!.Value, o.Longitude!.Value, lat!.Value, lng!.Value) * RoadFactor, 1) : null;

    /// <summary>True when the area is on the map: it has a shape or a distance limit.</summary>
    public static bool Mapped(DeliveryZone z) => !string.IsNullOrEmpty(z.Shape) || z.MaxKm is not null;

    /// <summary>Whether a spot is inside a mapped area: inside its shape (if any) and within its distance limit (if any).</summary>
    public static bool Covers(DeliveryZone z, Outlet o, double lat, double lng)
    {
        if (!Mapped(z)) return false;
        if (Points(z) is { } shape && !Inside(shape, lat, lng)) return false;
        if (z.MaxKm is double max && (RoadKm(o, lat, lng) is not double km || km > max)) return false;
        return true;
    }

    /// <summary>The first mapped area, in the outlet's order, that covers the spot.</summary>
    public static DeliveryZone? Find(IEnumerable<DeliveryZone> zones, Outlet o, double lat, double lng) =>
        zones.Where(z => z.Active).OrderBy(z => z.SortOrder).ThenBy(z => z.Fee).FirstOrDefault(z => Covers(z, o, lat, lng));

    /// <summary>The area's charge plus its per-km amount when the spot is known (whole rupees). Without a spot, the flat charge.</summary>
    public static decimal Fee(DeliveryZone z, Outlet o, double? lat, double? lng) =>
        z.FeePerKm > 0 && RoadKm(o, lat, lng) is double km ? z.Fee + Math.Round(z.FeePerKm * (decimal)km, 0, MidpointRounding.AwayFromZero) : z.Fee;

    /// <summary>Ray casting: is the point inside the polygon?</summary>
    public static bool Inside(IReadOnlyList<double[]> poly, double lat, double lng)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            double yi = poly[i][0], xi = poly[i][1], yj = poly[j][0], xj = poly[j][1];
            if ((yi > lat) != (yj > lat) && lng < (xj - xi) * (lat - yi) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }
}
