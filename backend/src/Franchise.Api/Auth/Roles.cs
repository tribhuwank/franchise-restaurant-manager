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

    public static readonly string[] HeadOfficeRoles = [Owner, HeadOffice];
    /// <summary>Outlet roles that work the till, kitchen and stock. Riders are left out on purpose.</summary>
    public static readonly string[] OutletRoles = [Manager, Cashier, Cook];
    /// <summary>Everyone who belongs to an outlet, riders included.</summary>
    public static readonly string[] OutletStaff = [.. OutletRoles, Rider];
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
}
