namespace Franchise.Api.Modules.Hotel;

/// <summary>For a hotel with a restaurant: rooms, bookings, check-in and check-out, the guest register and one bill for the stay.</summary>
public static class HotelModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted) { }

    public static void Map(IEndpointRouteBuilder app)
    {
        Rooms.Map(app);
        Stays.Map(app);
        GuestRegister.Map(app);
        HotelServices.Map(app);
        HotelBookings.Map(app);
        HotelShop.Map(app);
    }
}
