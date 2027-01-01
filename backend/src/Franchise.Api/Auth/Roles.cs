namespace Franchise.Api.Auth;

public static class Roles
{
    /// <summary>Franchise owner: everything, including creating head office users.</summary>
    public const string Owner = "Owner";
    /// <summary>Head office staff: every outlet, the central menu and reports.</summary>
    public const string HeadOffice = "HeadOffice";
    /// <summary>Runs one outlet: orders, kitchen, stock, staff and menu availability there.</summary>
    public const string Manager = "Manager";
    /// <summary>Takes orders at one outlet.</summary>
    public const string Cashier = "Cashier";
    /// <summary>Works the kitchen display at one outlet.</summary>
    public const string Cook = "Cook";
    /// <summary>Delivers the outlet's own delivery orders and sees only those.</summary>
    public const string Rider = "Rider";

    /// <summary>Works the hotel's front desk at one outlet and reaches nothing of the restaurant.</summary>
    public const string FrontDesk = "FrontDesk";

    /// <summary>Looks after the tables at one outlet: seats guests, takes their orders and serves them. Takes no money.</summary>
    public const string TableManager = "TableManager";

    public static readonly string[] HeadOfficeRoles = [Owner, HeadOffice];
    /// <summary>Outlet roles that work the till, kitchen and stock. Riders, table managers and the front desk are left out on purpose.</summary>
    public static readonly string[] OutletRoles = [Manager, Cashier, Cook];
    /// <summary>Who may seat guests, move them and take their orders. Bills are for managers and cashiers only.</summary>
    public static readonly string[] TableRoles = [Manager, Cashier, TableManager];
    /// <summary>Who may use the hotel: bookings, check-in, the guest register and guest bills. Prices and refunds are the manager's.</summary>
    public static readonly string[] HotelRoles = [Manager, Cashier, FrontDesk];
    /// <summary>Everyone who belongs to an outlet, riders, table managers and the front desk included.</summary>
    public static readonly string[] OutletStaff = [.. OutletRoles, TableManager, Rider, FrontDesk];
    public static readonly string[] All = [.. HeadOfficeRoles, .. OutletStaff];

    public static bool IsHeadOffice(string? role) => role is Owner or HeadOffice;
}

public static class Claims
{
    public const string OutletId = "outlet_id";
    public const string DisplayName = "display_name";
    public const string SecurityStamp = "stamp";
    /// <summary>The code of the restaurant that gave the token. Left out for the first business.</summary>
    public const string Restaurant = "rest";
    /// <summary>Present while the user must change their password; the API then only allows the auth endpoints.</summary>
    public const string MustChangePassword = "pwd_change";
    /// <summary>Present when the request comes from another program with a key, not from a person.</summary>
    public const string Program = "program";
}
