namespace Franchise.Api.Domain;

public class Outlet
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string City { get; set; }
    public required string CountryCode { get; set; }
    public decimal DailyTarget { get; set; }
    /// <summary>Registered business name printed on receipts.</summary>
    public string? LegalName { get; set; }
    public string? Address { get; set; }
    /// <summary>GSTIN in India, PAN/VAT number in Nepal.</summary>
    public string? TaxRegistration { get; set; }
    public string? ReceiptFooter { get; set; }
    public List<Staff> Staff { get; set; } = [];
}

public class MenuItem
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    /// <summary>Food cost per portion, in INR.</summary>
    public decimal FoodCostInr { get; set; }
    public bool Active { get; set; } = true;
    public List<MenuPrice> Prices { get; set; } = [];
    public List<RecipeLine> Recipe { get; set; } = [];
}

/// <summary>The menu price of an item in one country, in that country's currency, as printed on the menu.</summary>
public class MenuPrice
{
    public int Id { get; set; }
    public int MenuItemId { get; set; }
    public required string CountryCode { get; set; }
    public decimal Price { get; set; }
}

/// <summary>An item head office sells that one outlet has switched off.</summary>
public class OutletMenuExclusion
{
    public int OutletId { get; set; }
    public int MenuItemId { get; set; }
}

public class Ingredient
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Unit { get; set; }
}

public class RecipeLine
{
    public int Id { get; set; }
    public int MenuItemId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal Quantity { get; set; }
}

public class StockLevel
{
    public int OutletId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal Quantity { get; set; }
    public decimal ParLevel { get; set; }
    public bool IsLow => Quantity < ParLevel * 0.4m;
}

public enum PurchaseOrderStatus { Ordered, Received }

public class PurchaseOrder
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal Quantity { get; set; }
    public PurchaseOrderStatus Status { get; set; }
    public DateTimeOffset OrderedAt { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
}

public enum OrderType { DineIn, Takeaway, Delivery }
public enum OrderStatus { New, Preparing, Ready, Served, Cancelled }

public class Order
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int Number { get; set; }
    public OrderType Type { get; set; }
    public OrderStatus Status { get; set; }
    public required string PaymentMethod { get; set; }
    public required string Currency { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    /// <summary>When the order was taken. For an order taken offline, the device's time, within limits.</summary>
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>When the server received it.</summary>
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>Id the device made up for this order, so an order sent twice is only saved once.</summary>
    public Guid? ClientOrderId { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
}

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int MenuItemId { get; set; }
    public required string Name { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public enum StaffRole { Manager, ShiftLead, Cook, Cashier, Server, Rider }

public class Staff
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    public StaffRole Role { get; set; }
    /// <summary>Hourly rate in the outlet's currency.</summary>
    public decimal HourlyRate { get; set; }
    public List<Shift> Shifts { get; set; } = [];
}

public class Shift
{
    public int Id { get; set; }
    public int StaffId { get; set; }
    public DateTimeOffset ClockIn { get; set; }
    public DateTimeOffset? ClockOut { get; set; }
}

public class AppUser
{
    public int Id { get; set; }
    /// <summary>Sign-in name, stored lower case.</summary>
    public required string Username { get; set; }
    public required string DisplayName { get; set; }
    public required string PasswordHash { get; set; }
    public required string Role { get; set; }
    /// <summary>The outlet this person works at. Empty for head office roles.</summary>
    public int? OutletId { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}
