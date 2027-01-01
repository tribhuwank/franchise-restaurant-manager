namespace Franchise.Api.Domain;

/// <summary>The ways customers order or book food by themselves.</summary>
[Flags]
public enum CustomerOrders { None = 0, Online = 1, TableQr = 2, TableBookings = 4 }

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
    /// <summary>The kitchen's food licence: FSSAI number in India, the food office's licence in Nepal. On bills and shown to customers.</summary>
    public string? FoodLicence { get; set; }
    /// <summary>State (India) or province (Nepal). In India this is the place of supply on tax invoices.</summary>
    public string? Region { get; set; }
    /// <summary>Customers can order from this outlet on the website. A manager can pause it when the kitchen is too busy.</summary>
    public bool OnlineOrdering { get; set; }
    /// <summary>When the website takes orders, local time, as "11:00-21:30" (<see cref="Modules.Selling.OrderHours"/>). Null means at any time.</summary>
    public string? OrderHours { get; set; }
    /// <summary>The number customers call, shown on their tracking page.</summary>
    public string? Phone { get; set; }
    /// <summary>Where the outlet is, for the delivery map.</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>New deliveries go to the best free rider on duty without anyone tapping.</summary>
    public bool AutoAssign { get; set; }
    /// <summary>What a rider earns per delivery: a fixed amount plus an amount per road kilometre. Null means the country's starting values.</summary>
    public decimal? RiderBasePay { get; set; }
    public decimal? RiderPerKm { get; set; }
    /// <summary>Text messages to customers go out through an Android phone at the outlet running the open-source SMS Gateway for Android app.</summary>
    public bool SmsAlerts { get; set; }
    public string? SmsGatewayUrl { get; set; }
    public string? SmsGatewayUser { get; set; }
    public string? SmsGatewayPassword { get; set; }
    /// <summary>The kitchen tablet's address on the outlet's own Wi-Fi (like 192.168.1.20:8899), so tills can reach it when the internet is down.</summary>
    public string? KitchenAddress { get; set; }
    public DateTimeOffset? KitchenAddressAt { get; set; }
    /// <summary>Shared secret the tills sign local kitchen tickets with. Only staff of this outlet can read it.</summary>
    public string? KitchenKey { get; set; }
    /// <summary>Staff clocking in on their own phone must be within this many metres of the outlet. 0 turns the check off; null means 150.</summary>
    public int? ClockRadiusM { get; set; }
    /// <summary>Draft purchase orders are made automatically when stock falls to its reorder point.</summary>
    public bool AutoReorder { get; set; } = true;
    /// <summary>Guests can order and pay from their phone by scanning the QR code on their table, once staff have seated them.</summary>
    public bool QrOrdering { get; set; } = true;
    /// <summary>Guests can book a table on the website.</summary>
    public bool Bookings { get; set; } = true;
    /// <summary>When bookings can start, local time, as "11:00-21:30". Null means 11:00 to 21:30.</summary>
    public string? BookingHours { get; set; }
    /// <summary>The biggest party the website takes; bigger groups are asked to call. Null means 10.</summary>
    public int? BookingMaxParty { get; set; }
    /// <summary>Overtime and contribution rules for payroll as JSON (<see cref="PayrollTerms"/>). Null means the country's starting values.</summary>
    public string? PayrollTerms { get; set; }
    /// <summary>A picture of the outlet's own bank or wallet QR (Fonepay, NepalPay, UPI), shown to customers at the till, and the name printed on it.</summary>
    public string? PayQrFile { get; set; }
    public string? PayQrName { get; set; }
    /// <summary>Nepal: sends tax invoices to the tax department's billing system (CBMS). Bills issued from <see cref="CbmsFrom"/> on are sent; null means off.</summary>
    public DateTimeOffset? CbmsFrom { get; set; }
    public string? CbmsUser { get; set; }
    /// <summary>Encrypted (<see cref="Secrets"/>).</summary>
    public string? CbmsPassword { get; set; }
    /// <summary>Nepal: tax invoices are made by the separate billing program on a server in Nepal (Modules/Selling/BillingLink.cs), under this branch of its company.</summary>
    public bool BillingOn { get; set; }
    public string? BillingBranch { get; set; }
    /// <summary>Encrypted (<see cref="Secrets"/>).</summary>
    public string? BillingKey { get; set; }
    /// <summary>Starts this outlet's sale numbers at the billing server, so two installations never mean different sales by the same number.</summary>
    public string? BillingRef { get; set; }
    /// <summary>This outlet is a hotel too: rooms, stays and the guest register are switched on.</summary>
    public bool Hotel { get; set; }
    /// <summary>It has no restaurant, so the apps hide the restaurant pages. Nothing is deleted, and the server still answers them.</summary>
    public bool HotelOnly { get; set; }
    /// <summary>What <see cref="HotelOnly"/> stopped, so switching it off brings back exactly that.</summary>
    public CustomerOrders HotelOnlyStopped { get; set; }
    /// <summary>When guests can come in and must be out, local time, as "14:00" and "12:00".</summary>
    public string? HotelCheckIn { get; set; }
    public string? HotelCheckOut { get; set; }
    /// <summary>Adults sharing a room must each sign a consent form first (Nepal, notice of 26 Mangsir 2083). Kept as a switch because the rule is new and debated.</summary>
    public bool HotelConsent { get; set; } = true;
    /// <summary>Guests can ask for rooms and services on the website.</summary>
    public bool HotelOnline { get; set; }
    /// <summary>What happens to the money when a guest cancels, in the hotel's words. Must be shown before anyone books online (E-Commerce Act 2081).</summary>
    public string? HotelTerms { get; set; }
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
    /// <summary>The uploaded photo's file name. Null shows the stock photo for the dish's name, if there is one; empty shows none.</summary>
    public string? Photo { get; set; }
    /// <summary>AR menu: the stored 3D model (.glb) file name, null when none is uploaded.</summary>
    public string? ArModel { get; set; }
    /// <summary>Largest side of the model in centimetres, as read from the file, so customers see it life-size.</summary>
    public double? ArSizeCm { get; set; }
    /// <summary>Shown to customers in AR only when switched on and a model is uploaded.</summary>
    public bool ArEnabled { get; set; }
    /// <summary>Words for what the dish smells and tastes like, its heat (0 mild to 3 very hot) and the portion.</summary>
    public string? Aroma { get; set; }
    public string? Taste { get; set; }
    public int? Spice { get; set; }
    public string? Portion { get; set; }
    /// <summary>Allergens in the dish, comma separated from <see cref="Allergens.All"/>, set by head office.</summary>
    public string? Allergens { get; set; }
    /// <summary>One of <see cref="Domain.Allergens.Diets"/>, or null when nobody has said yet.</summary>
    public string? Diet { get; set; }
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
    /// <summary>Order more when stock falls to this. Null means 40% of par.</summary>
    public decimal? ReorderAt { get; set; }
    public decimal ReorderPoint => ReorderAt ?? ParLevel * 0.4m;
    public bool IsLow => ParLevel > 0 && Quantity <= ReorderPoint;
}

/// <summary>Draft orders are suggested by the app when stock runs low and wait for a manager to approve them.</summary>
public enum PurchaseOrderStatus { Ordered, Received, Draft }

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
    /// <summary>Null when ordered from the central kitchen.</summary>
    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    /// <summary>The supplier's price per unit when ordered, in the outlet's currency.</summary>
    public decimal? UnitPrice { get; set; }
    /// <summary>When it should arrive: ordered plus the supplier's lead days. For the delivery on-time record.</summary>
    public DateTimeOffset? ExpectedAt { get; set; }
    /// <summary>Goods received note: what actually came in, and any remark (short, damaged).</summary>
    public decimal? ReceivedQuantity { get; set; }
    public string? ReceiveNote { get; set; }
    /// <summary>The vendor's invoice for it, for three-way matching (order vs goods received vs invoice).</summary>
    public string? InvoiceNumber { get; set; }
    public decimal? InvoiceQuantity { get; set; }
    public decimal? InvoiceUnitPrice { get; set; }
    public DateTimeOffset? InvoicedAt { get; set; }
}

/// <summary>Every change to a supplier's price, so sudden rises can be flagged against dish costs.</summary>
public class SupplierPriceChange
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public int IngredientId { get; set; }
    public decimal OldPrice { get; set; }
    public decimal NewPrice { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
}

/// <summary>A vendor outlets in one country can order ingredients from, with its price list.</summary>
public class Supplier
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string CountryCode { get; set; }
    public string? Contact { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    /// <summary>Days from order to delivery.</summary>
    public int LeadDays { get; set; } = 1;
    public bool Active { get; set; } = true;
    public List<SupplierPrice> Prices { get; set; } = [];
}

public class SupplierPrice
{
    public int SupplierId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    /// <summary>Per ingredient unit, in the supplier's country currency.</summary>
    public decimal UnitPrice { get; set; }
}

/// <summary>An area an outlet's own riders deliver to, with its delivery charge.</summary>
public class DeliveryZone
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    /// <summary>On the same basis as menu prices: VAT included in Nepal, before GST in India.</summary>
    public decimal Fee { get; set; }
    /// <summary>Smallest menu total (after offers) the outlet delivers here.</summary>
    public decimal MinOrder { get; set; }
    /// <summary>Promised time from order to door.</summary>
    public int Minutes { get; set; } = 45;
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
    /// <summary>The area drawn on the map, as JSON [[lat,lng],…]. Null when it isn't drawn.</summary>
    public string? Shape { get; set; }
    /// <summary>Furthest road distance from the outlet this area covers.</summary>
    public double? MaxKm { get; set; }
    /// <summary>Added to Fee for each road km, when the customer's spot is known.</summary>
    public decimal FeePerKm { get; set; }
}

public enum DeliveryStatus { Waiting, Assigned, OnTheWay, Delivered, Failed }

/// <summary>One of the outlet's own deliveries: where it goes, who takes it and the cash they bring back.</summary>
/// <summary>A customer's sign-in on the ordering website. Separate from staff accounts and from loyalty members.</summary>
public class CustomerAccount
{
    public int Id { get; set; }
    public required string CountryCode { get; set; }
    /// <summary>Normalised mobile number, unique per country.</summary>
    public required string Phone { get; set; }
    public required string Name { get; set; }
    public required string PasswordHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    /// <summary>When a code texted to the number proved the person has that phone. Null: unchecked, so the wallet on the number stays closed to this account.</summary>
    public DateTimeOffset? PhoneVerifiedAt { get; set; }
    public List<SavedAddress> Addresses { get; set; } = [];
}

/// <summary>A code texted to a mobile number to check it. Kept two days, to count texts and guesses. Only a hash of the code is kept.</summary>
public class PhoneCode
{
    public int Id { get; set; }
    public required string CountryCode { get; set; }
    public required string Phone { get; set; }
    public required string CodeHash { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int Tries { get; set; }
    public bool Used { get; set; }
    /// <summary>No SMS phone could send it.</summary>
    public bool Failed { get; set; }
}

public class SavedAddress
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    /// <summary>Home, Work and so on.</summary>
    public required string Label { get; set; }
    public required string Address { get; set; }
    public string? Note { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

/// <summary>A signed-in website session. Only a hash of the token is kept.</summary>
public class CustomerSession
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>The customer's stars for a finished order: the food, and the rider for a delivery.</summary>
public class OrderRating
{
    public int OrderId { get; set; }
    public int OutletId { get; set; }
    public int Food { get; set; }
    public int? Rider { get; set; }
    public int? RiderId { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Whether a rider is working now and can be given deliveries.</summary>
public class RiderDuty
{
    public int UserId { get; set; }
    public int OutletId { get; set; }
    public bool OnDuty { get; set; }
    public DateTimeOffset Since { get; set; }
}

/// <summary>A rider's last known position, sent by the rider app while they have deliveries.</summary>
public class RiderPosition
{
    public int UserId { get; set; }
    public int OutletId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    /// <summary>How sure the phone is, in metres.</summary>
    public double? Accuracy { get; set; }
    public DateTimeOffset At { get; set; }
}

public class DeliveryJob
{
    public int Id { get; set; }
    /// <summary>The drop-off point, when the customer shared their location.</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Given out by the dispatcher rather than taken or handed over by a person.</summary>
    public bool AutoAssigned { get; set; }
    /// <summary>Riders who said no to this delivery (comma-separated ids), so it isn't offered to them again.</summary>
    public string? DeclinedBy { get; set; }
    public int OutletId { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int? ZoneId { get; set; }
    public string? ZoneName { get; set; }
    public string? CustomerName { get; set; }
    public required string Phone { get; set; }
    public required string Address { get; set; }
    public string? Note { get; set; }
    public DeliveryStatus Status { get; set; }
    public int? RiderId { get; set; }
    public string? RiderName { get; set; }
    /// <summary>What the rider collects at the door: the order total for cash orders, nothing otherwise.</summary>
    public decimal CashToCollect { get; set; }
    public decimal? CashCollected { get; set; }
    public DateTimeOffset? CashHandedInAt { get; set; }
    public int PromisedMinutes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? AssignedAt { get; set; }
    public DateTimeOffset? PickedUpAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? FailReason { get; set; }
    /// <summary>How far the rider's phone was from the drop-off point when they marked it delivered, when both were known.</summary>
    public int? AwayMeters { get; set; }
    /// <summary>What the rider said when they marked it delivered away from the drop-off point, or without a position.</summary>
    public string? AwayReason { get; set; }
    /// <summary>Road distance used for the rider's pay, when both ends have a position.</summary>
    public double? Km { get; set; }
    /// <summary>The rider's pay for this job, worked out when it finished, and the customer's tip, which goes to the rider in full.</summary>
    public decimal RiderPay { get; set; }
    public decimal Tip { get; set; }
    /// <summary>The payout this job was paid in; null while the rider is still owed for it.</summary>
    public int? PayoutId { get; set; }
}

/// <summary>A staff phone that gets push notifications through Expo's free push service.</summary>
public class PushDevice
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public required string Token { get; set; }
    public string? Platform { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}

/// <summary>A customer's browser that asked to be told about one order (standard Web Push).</summary>
public class WebPushSubscription
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public required string Endpoint { get; set; }
    public required string P256dh { get; set; }
    public required string Auth { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>How much the AI assistant was used on one day, by feature. No questions or answers are kept.</summary>
public class AiUse
{
    public int Id { get; set; }
    public DateOnly Day { get; set; }
    public required string Feature { get; set; }
    public int Requests { get; set; }
    public int Failed { get; set; }
    public long TokensIn { get; set; }
    public long TokensOut { get; set; }
}

/// <summary>Every alert sent or tried, so a manager can see why a customer or rider didn't get one.</summary>
public class AlertLog
{
    public long Id { get; set; }
    public int OutletId { get; set; }
    public int? OrderId { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>push, web or sms.</summary>
    public required string Channel { get; set; }
    public required string To { get; set; }
    public required string Text { get; set; }
    public bool Sent { get; set; }
    public string? Error { get; set; }
}

/// <summary>Money paid to a rider for their finished deliveries and tips.</summary>
public class RiderPayout
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int RiderId { get; set; }
    public required string RiderName { get; set; }
    public int Deliveries { get; set; }
    public double Km { get; set; }
    public decimal Pay { get; set; }
    public decimal Tips { get; set; }
    public decimal Total { get; set; }
    public required string Currency { get; set; }
    public required string Method { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset PaidAt { get; set; }
    public int PaidById { get; set; }
}

/// <summary>
/// Why a manager changed a stock count. Opening (the first count) and Delivery (goods that were never entered) explain stock the app didn't know about,
/// so they only raise a count and are not a difference to look into. Everything else is.
/// </summary>
public enum CountReason { Routine, Opening, Delivery, Missing, Other }

/// <summary>Stock corrected to what a manager counted. The old and new counts stay, so a loss is never quietly written over.</summary>
public class StockCount
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal OldQuantity { get; set; }
    public decimal NewQuantity { get; set; }
    public CountReason Reason { get; set; }
    public string? Note { get; set; }
    /// <summary>Lowest supplier price when counted; null when no supplier lists the ingredient.</summary>
    public decimal? UnitCost { get; set; }
    public required string Currency { get; set; }
    public int? UserId { get; set; }
    public required string CountedBy { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>Set when a manager takes a mistyped count back; the difference goes back on stock too.</summary>
    public DateTimeOffset? UndoneAt { get; set; }
}

public enum WasteReason { Expired, Spoiled, Dropped, Overproduced, Returned, Other }

/// <summary>Stock thrown away. Takes the quantity off stock and keeps what it cost.</summary>
public class WasteEntry
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal Quantity { get; set; }
    public WasteReason Reason { get; set; }
    public string? Note { get; set; }
    /// <summary>Lowest supplier price when logged; null when no supplier lists the ingredient.</summary>
    public decimal? UnitCost { get; set; }
    public required string Currency { get; set; }
    public int? UserId { get; set; }
    public required string LoggedBy { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>Set when a manager takes a mistaken entry back; the stock is put back too.</summary>
    public DateTimeOffset? UndoneAt { get; set; }
}

public enum OrderType { DineIn, Takeaway, Delivery }

public enum OrderKind
{
    /// <summary>Paid when ordered, at the counter.</summary>
    Normal,
    /// <summary>A round of food for a table, sent to the kitchen and paid later on the table's bill. Not counted as a sale itself.</summary>
    TabRound,
    /// <summary>The bill (or one part of a split bill) for a table. This is the sale: it is paid, receipted, invoiced and refunded.</summary>
    TabBill,
    /// <summary>
    /// A gift card bought on the website, kept as an order only so the online payment providers can take the money. Not food and not
    /// a sale: hidden from every order query (a global filter), and paying it issues the card.
    /// </summary>
    GiftCardSale,
    /// <summary>
    /// A hotel guest's bill at check-out: the nights and extras plus the restaurant bills charged to the room, on one tax invoice. Hidden from
    /// order queries like gift cards, because its food was already counted as sales when it was ordered and rooms aren't restaurant sales.
    /// </summary>
    StayBill
}
/// <summary>AwaitingPayment: paid by wallet or UPI and not confirmed yet; the kitchen doesn't see it until it's paid.</summary>
public enum OrderStatus { AwaitingPayment, New, Preparing, Ready, Served, Cancelled }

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
    public OrderKind Kind { get; set; }
    /// <summary>The table tab this order belongs to, for a round sent to the kitchen or the bill at the end.</summary>
    public int? TabId { get; set; }
    /// <summary>The table's name when the order was made, for kitchen tickets and receipts.</summary>
    public string? TableName { get; set; }
    /// <summary>Taken off the menu prices before tax is worked out: a head office offer plus any loyalty points redeemed.</summary>
    public decimal Discount { get; set; }
    /// <summary>What the discount was for, as printed on the receipt.</summary>
    public string? DiscountLabel { get; set; }
    public int? DiscountId { get; set; }
    public int? CustomerId { get; set; }
    public int PointsRedeemed { get; set; }
    /// <summary>Loyalty points given for this order once it was paid.</summary>
    public int PointsEarned { get; set; }
    /// <summary>Delivery app the order came through (its code), or null for orders taken at the outlet.</summary>
    public string? Channel { get; set; }
    /// <summary>The delivery app's own order number, to match its payout report.</summary>
    public string? ChannelOrderId { get; set; }
    /// <summary>What the delivery app keeps, before tax on it.</summary>
    public decimal Commission { get; set; }
    /// <summary>Own delivery: the delivery fee, on the menu-price basis, included in Subtotal, Tax and Total.</summary>
    public decimal DeliveryFee { get; set; }
    /// <summary>Website delivery orders: the tip for the rider. Not part of the bill (no tax), but paid with it, so payments are for Total + Tip.</summary>
    public decimal Tip { get; set; }
    /// <summary>The app collects and pays the tax on this order (India, GST section 9(5)), so the outlet doesn't.</summary>
    public bool TaxPaidByPlatform { get; set; }
    /// <summary>Set for orders customers placed on the website: the code in their tracking link.</summary>
    public string? TrackingCode { get; set; }
    /// <summary>Placed by the customer on the website (own-delivery orders from the till get a tracking code too).</summary>
    public bool Online { get; set; }
    /// <summary>When the kitchen started it and when it was ready, for the customer's tracking page.</summary>
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? ReadyAt { get; set; }
    /// <summary>Who placed a website order, so staff can call them about a pickup.</summary>
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    /// <summary>The website account it was placed with, or claimed into.</summary>
    public int? AccountId { get; set; }
    /// <summary>A note for the kitchen, such as an allergy, "no onion" or "mains after starters".</summary>
    public string? Note { get; set; }
    /// <summary>Charged to a hotel guest's room: the stay, and the room's name at the time. Paid with the room at check-out.</summary>
    public int? StayId { get; set; }
    public string? RoomName { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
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

public static class DeliveryCharge
{
    /// <summary>The line name for an own-delivery order's delivery fee on receipts and invoices.</summary>
    public const string Name = "Delivery charge";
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
    /// <summary>Fixed monthly pay. When set, the person is paid this each month and the hourly rate is ignored.</summary>
    public decimal? MonthlySalary { get; set; }
    /// <summary>The sign-in this person uses to clock in and see payslips on their own phone.</summary>
    public int? UserId { get; set; }
    /// <summary>Pays into the provident/social security fund set in the outlet's payroll terms.</summary>
    public bool InContributions { get; set; } = true;
    /// <summary>Their first and last day here, on the outlet's calendar. Null means always been here, and still here.</summary>
    public DateOnly? JoinedOn { get; set; }
    public DateOnly? LeftOn { get; set; }
    /// <summary>They work here on some day from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public bool WorksBetween(DateOnly from, DateOnly to) => (JoinedOn is null || JoinedOn <= to) && (LeftOn is null || LeftOn >= from);
    public bool WorksOn(DateOnly day) => WorksBetween(day, day);
    public List<Shift> Shifts { get; set; } = [];
}

public class Shift
{
    public int Id { get; set; }
    public int StaffId { get; set; }
    public DateTimeOffset ClockIn { get; set; }
    public DateTimeOffset? ClockOut { get; set; }
    /// <summary>"manager" (clocked by a manager), "phone" (the person's own phone) or "fixed" (added or corrected by a manager).</summary>
    public string Source { get; set; } = "manager";
    public double? InLat { get; set; }
    public double? InLng { get; set; }
    public double? OutLat { get; set; }
    public double? OutLng { get; set; }
    /// <summary>Why a manager changed or added this record.</summary>
    public string? EditNote { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
}

public enum PayRunStatus { Draft, Final }

/// <summary>One month's pay for an outlet. A draft is worked out again from clock-ins until it is made final.</summary>
public class PayRun
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    /// <summary>First day of the month, on the outlet's calendar.</summary>
    public DateOnly Month { get; set; }
    public PayRunStatus Status { get; set; }
    public required string Currency { get; set; }
    /// <summary>The overtime and contribution rules used, as JSON, so a final run never changes.</summary>
    public required string Terms { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FinalizedAt { get; set; }
    public int? FinalizedBy { get; set; }
    public List<PayLine> Lines { get; set; } = [];
}

/// <summary>One person's payslip in a pay run.</summary>
public class PayLine
{
    public int Id { get; set; }
    public int PayRunId { get; set; }
    public int StaffId { get; set; }
    public required string Name { get; set; }
    public required string Role { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal? MonthlySalary { get; set; }
    public int DaysWorked { get; set; }
    public decimal RegularHours { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal RegularPay { get; set; }
    public decimal OvertimePay { get; set; }
    /// <summary>Extra pay a manager adds (festival bonus such as Dashain/Diwali, allowances).</summary>
    public decimal Bonus { get; set; }
    /// <summary>Money already given in advance this month, taken off the pay.</summary>
    public decimal Advance { get; set; }
    public string? Note { get; set; }
    public decimal Gross { get; set; }
    /// <summary>Contributions as JSON: [{ "name": "PF", "employee": 0, "employer": 0 }].</summary>
    public string Contributions { get; set; } = "[]";
    public decimal EmployeeContributions { get; set; }
    public decimal EmployerContributions { get; set; }
    public decimal Net { get; set; }
    /// <summary>Clock-ins this month with no clock-out; they count for nothing until fixed.</summary>
    public int OpenClocks { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public string? PaidMethod { get; set; }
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
    /// <summary>Work mobile number. A rider's is shown to the customer they're delivering to.</summary>
    public string? Phone { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>Set when someone else chose the password; the user must pick their own before doing anything else.</summary>
    public bool MustChangePassword { get; set; }
    /// <summary>Changes whenever the password does, which signs out every device still holding an older token.</summary>
    public Guid SecurityStamp { get; set; } = Guid.NewGuid();
    /// <summary>Hash of a one-time reset code given out by a manager or head office.</summary>
    public string? ResetCodeHash { get; set; }
    public DateTimeOffset? ResetCodeExpires { get; set; }
    public int ResetAttempts { get; set; }
    /// <summary>Wrong passwords in a row; too many locks the account for a while.</summary>
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    /// <summary>Two-step sign-in: the authenticator app's key, encrypted (<see cref="Secrets"/>). It counts once <see cref="TwoStepAt"/> is set.</summary>
    public string? TwoStepKey { get; set; }
    public DateTimeOffset? TwoStepAt { get; set; }
    /// <summary>The last code used, so it can't be used twice.</summary>
    public long TwoStepLast { get; set; }
    /// <summary>Hashes of the unused recovery codes, separated by commas.</summary>
    public string? RecoveryHashes { get; set; }
    /// <summary>Set when this is another program, not a person: the hash of its key (<see cref="Auth.ProgramKeyAuth"/>).</summary>
    public string? KeyHash { get; set; }
    /// <summary>The last four characters of the key, to tell keys apart.</summary>
    public string? KeyHint { get; set; }
    public DateTimeOffset? KeyUsedAt { get; set; }
}

public enum PaymentStatus { Pending, Paid, Failed, Cancelled }

/// <summary>One attempt to pay for an order. A failed wallet payment can be followed by a cash one.</summary>
public class Payment
{
    public int Id { get; set; }
    /// <summary>Unguessable id used in links the customer opens, such as the eSewa checkout page.</summary>
    public Guid PublicId { get; set; } = Guid.NewGuid();
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int OutletId { get; set; }
    /// <summary>The payment method as the cashier chose it: Cash, Card, UPI, eSewa, Khalti, Fonepay.</summary>
    public required string Method { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public PaymentStatus Status { get; set; }
    /// <summary>The provider's id for this payment: Khalti pidx, Razorpay QR id, or our own id for eSewa and Fonepay.</summary>
    public string? ProviderReference { get; set; }
    /// <summary>The provider's transaction id once paid, or the card terminal's slip number.</summary>
    public string? TransactionId { get; set; }
    /// <summary>Link the customer opens (as a QR code) to pay.</summary>
    public string? CheckoutUrl { get; set; }
    /// <summary>Image of a ready-made QR code, for providers that give one (Razorpay UPI).</summary>
    public string? QrImageUrl { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
}

/// <summary>
/// A tax invoice for a paid order. Seller details are copied in when it is issued, so a later change to the
/// outlet never changes an invoice already given to a customer. Numbers are never reused, even when cancelled.
/// </summary>
public class Invoice
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int OrderId { get; set; }
    public InvoiceKind Kind { get; set; }
    public InvoiceStatus Status { get; set; }
    public required string Number { get; set; }
    public required string FiscalYear { get; set; }
    public int Sequence { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public int IssuedByUserId { get; set; }
    public required string SellerName { get; set; }
    public string? SellerAddress { get; set; }
    public required string SellerTaxId { get; set; }
    public string? PlaceOfSupply { get; set; }
    public string? BuyerName { get; set; }
    public string? BuyerAddress { get; set; }
    public string? BuyerTaxId { get; set; }
    public string? BuyerState { get; set; }
    public required string Currency { get; set; }
    public decimal Taxable { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    /// <summary>How many times it has been printed. The first print is the original; later ones are marked as copies.</summary>
    public int PrintCount { get; set; }
    public string? CancelReason { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    /// <summary>
    /// How much of the invoice cancelling it took back: all of it, less what its credit notes had taken back already. A new invoice for the same sale is for this much.
    /// Null on invoices cancelled before this was kept; those were taken back in full.
    /// </summary>
    public decimal? CancelledTotal { get; set; }
    public decimal? CancelledTax { get; set; }
    /// <summary>As they were when the bill was issued. The database refuses changes to an issued bill's figures and names.</summary>
    public string? IssuedByName { get; set; }
    public string? PaymentMethod { get; set; }
    public DateTimeOffset? LastPrintedAt { get; set; }
    public string? LastPrintedBy { get; set; }
    /// <summary>Set when the billing server in Nepal made this invoice: its id there. This row is then the app's own copy.</summary>
    public int? BillingId { get; set; }
    /// <summary>The printout and QR text the billing server gave for it just now. Not kept.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public string? BillText { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public string? BillQr { get; set; }
}

public enum TaxSyncKind { Bill, Return, Cancel }

/// <summary>One bill, sales return or cancelled bill sent (or waiting to be sent) to Nepal's central billing system.</summary>
public class TaxSync
{
    public long Id { get; set; }
    public int OutletId { get; set; }
    public TaxSyncKind Kind { get; set; }
    public int InvoiceId { get; set; }
    /// <summary>Set for a sales return.</summary>
    public int? RefundId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    /// <summary>Sent within minutes of being issued, not caught up later.</summary>
    public bool RealTime { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>The next invoice sequence number for an outlet in a fiscal year.</summary>
public class InvoiceSeries
{
    public int OutletId { get; set; }
    public required string FiscalYear { get; set; }
    public int Next { get; set; } = 1;
}

public enum RefundStatus { Pending, Processed, Failed }

/// <summary>
/// Money given back on a paid order, in full or in part. Wallet and UPI refunds go through the provider where it has
/// a refund API; cash, card and the rest are handed back by staff and recorded here. An invoiced order gets a credit note.
/// </summary>
public class Refund
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int OrderId { get; set; }
    public int PaymentId { get; set; }
    public required string Method { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public RefundStatus Status { get; set; }
    public required string Reason { get; set; }
    /// <summary>True when the provider sends the money back; false when staff hand it back.</summary>
    public bool ByProvider { get; set; }
    public string? ProviderRefundId { get; set; }
    public string? LastError { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>When it was entered in the books. Money staff send by hand may still be on its way: see <see cref="HandedBackAt"/>.</summary>
    public DateTimeOffset? ProcessedAt { get; set; }
    /// <summary>When staff confirmed they sent or handed over the money, for refunds the provider doesn't send. Until then the customer is told it's being returned.</summary>
    public DateTimeOffset? HandedBackAt { get; set; }
    public int? HandedBackByUserId { get; set; }
    public string? CreditNoteNumber { get; set; }
    public string? CreditNoteFor { get; set; }
    /// <summary>How much of the invoice this credit note takes back, tax included. Less than <see cref="Amount"/> when a tip was given back too. Null on credit notes from before this was kept.</summary>
    public decimal? CreditNoteTotal { get; set; }
    public decimal? CreditNoteTax { get; set; }
    /// <summary>When the credit note was made. A refund given before the tax invoice gets its credit note with the invoice. Null on credit notes from before this was kept.</summary>
    public DateTimeOffset? CreditNoteAt { get; set; }
}

/// <summary>
/// A planned shift on the outlet's rota, in the outlet's local time. An end time at or before the start means the shift
/// runs past midnight. Staff see a shift once the manager publishes the week.
/// </summary>
public class RotaShift
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int StaffId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public int BreakMinutes { get; set; }
    public string? Note { get; set; }
    public bool Published { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class DiningTable
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    public int Seats { get; set; }
    /// <summary>For example Inside, Terrace, Rooftop.</summary>
    public string? Area { get; set; }
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    /// <summary>The secret in the table's QR code. Guests who scan it can order onto the table's open bill and pay it.</summary>
    public string? QrToken { get; set; }
    /// <summary>A guest asked for staff ("waiter") or the bill ("bill") from the QR page. Cleared when staff see to it.</summary>
    public string? CallKind { get; set; }
    public DateTimeOffset? CallAt { get; set; }
}

public enum TabStatus { Open, Closed, Cancelled }

/// <summary>A table's running bill, from when guests sit down until everything is billed.</summary>
public class TableTab
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int TableId { get; set; }
    public int Covers { get; set; }
    public TabStatus Status { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public int OpenedByUserId { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    /// <summary>The known guest at the table, so staff see their allergies and the bill can credit their points.</summary>
    public int? CustomerId { get; set; }
    /// <summary>A name for a guest who isn't a member.</summary>
    public string? GuestName { get; set; }
}

public enum DiscountKind { Percent, Amount }

/// <summary>An offer set by head office, such as 10% off for staff or Rs 100 off over Rs 1,000.</summary>
public class Discount
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public DiscountKind Kind { get; set; }
    /// <summary>Percent (1 to 100) or an amount in the country's currency.</summary>
    public decimal Value { get; set; }
    /// <summary>Only for outlets in this country. Required for an amount off.</summary>
    public string? CountryCode { get; set; }
    /// <summary>Menu total the order must reach first.</summary>
    public decimal MinSpend { get; set; }
    /// <summary>The most a percent discount can take off one order. Zero for no limit.</summary>
    public decimal MaxAmount { get; set; }
    /// <summary>Only a manager can give it, for example a staff meal or a complaint.</summary>
    public bool ManagerOnly { get; set; }
    public bool Active { get; set; } = true;
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
}

/// <summary>A loyalty member, known by mobile number within one country.</summary>
public class Customer
{
    public int Id { get; set; }
    public required string CountryCode { get; set; }
    public required string Phone { get; set; }
    public string? Name { get; set; }
    public int Points { get; set; }
    public int Visits { get; set; }
    /// <summary>Postgres row version, so two tills can't spend the same points at once.</summary>
    public uint Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastVisitAt { get; set; }
    /// <summary>The member agreed to get offers by SMS. Off until they say yes at the till.</summary>
    public bool MarketingOptIn { get; set; }
    public DateTimeOffset? MarketingChangedAt { get; set; }
    /// <summary>Secret for the stop link in campaign texts.</summary>
    public string? StopToken { get; set; }
    /// <summary>Money in the member's Nepali Grains wallet. Closed loop: it can only be spent at the restaurants, never cashed out or sent on.</summary>
    public decimal WalletBalance { get; set; }
    /// <summary>A one-time code texted to the member to confirm a wallet payment at the till (stored hashed).</summary>
    public string? WalletCodeHash { get; set; }
    public DateTimeOffset? WalletCodeExpiresAt { get; set; }
    public int WalletCodeTries { get; set; }
    /// <summary>Front of house: what the guest must not eat (comma separated from <see cref="Allergens.All"/>), what they like, a VIP flag and a note for staff.</summary>
    public string? Allergies { get; set; }
    public string? Preferences { get; set; }
    public bool Vip { get; set; }
    public string? GuestNote { get; set; }
}

/// <summary>Every change to a member's points, so the balance can always be explained.</summary>
public class LoyaltyEntry
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public int? OrderId { get; set; }
    public int Points { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>What a franchised outlet pays head office. Rates are shares of net sales before tax.</summary>
public class FranchiseAgreement
{
    public int OutletId { get; set; }
    public required string FranchiseeName { get; set; }
    public decimal RoyaltyRate { get; set; }
    /// <summary>Contribution to the shared marketing fund.</summary>
    public decimal MarketingRate { get; set; }
    /// <summary>Fixed fee each month, in the outlet's currency (for example software and support).</summary>
    public decimal MonthlyFee { get; set; }
    /// <summary>Tax head office charges on these fees: GST in India, VAT in Nepal. Confirm the rate with an accountant.</summary>
    public decimal FeeTaxRate { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}

public enum StatementStatus { Draft, Issued, Paid }

/// <summary>One outlet's royalty bill for one calendar month on its local clock.</summary>
public class RoyaltyStatement
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    /// <summary>First day of the month.</summary>
    public DateOnly Month { get; set; }
    public required string Currency { get; set; }
    public int Orders { get; set; }
    /// <summary>Sales before tax, less refunds before tax.</summary>
    public decimal NetSales { get; set; }
    public decimal RoyaltyRate { get; set; }
    public decimal Royalty { get; set; }
    public decimal MarketingRate { get; set; }
    public decimal Marketing { get; set; }
    public decimal Fee { get; set; }
    public decimal FeeTaxRate { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public StatementStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? IssuedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public string? PaymentReference { get; set; }
}

/// <summary>One change someone made, or tried to make. Never edited or deleted.</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
    public string? User { get; set; }
    public string? Role { get; set; }
    public int? OutletId { get; set; }
    public required string Action { get; set; }
    public required string Method { get; set; }
    public required string Path { get; set; }
    /// <summary>HTTP status: 2xx done, 403 refused, 4xx invalid.</summary>
    public int Status { get; set; }
    public string? Note { get; set; }
    public string? Ip { get; set; }
}

/// <summary>A delivery app an outlet takes orders from. Commission rates are set per contract.</summary>
public class DeliveryChannel
{
    public int Id { get; set; }
    /// <summary>Short name used as the order's payment method, for example Zomato.</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string CountryCode { get; set; }
    /// <summary>Share of the order before tax the app keeps.</summary>
    public decimal CommissionRate { get; set; }
    /// <summary>Tax the app charges on its commission (18% GST in India, 13% VAT in Nepal).</summary>
    public decimal CommissionTaxRate { get; set; }
    /// <summary>The app pays the order's tax to the government itself (India's rule for food delivery apps).</summary>
    public bool CollectsTax { get; set; }
    public bool Active { get; set; } = true;
}

public enum BookingStatus { Booked, Seated, Cancelled, NoShow }

/// <summary>A table booked for a time, by the guest on the website or by staff on the phone.</summary>
public class Reservation
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    /// <summary>The secret in the guest's link to see or cancel the booking.</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    /// <summary>Ten digits, without the country code.</summary>
    public required string Phone { get; set; }
    public int PartySize { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>How long the table is held.</summary>
    public int Minutes { get; set; } = 90;
    public int? TableId { get; set; }
    public int? TabId { get; set; }
    public string? Note { get; set; }
    public BookingStatus Status { get; set; }
    /// <summary>"web" or "staff".</summary>
    public required string Source { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReminderSentAt { get; set; }
}

public enum WaitStatus { Waiting, Notified, Seated, Left }

/// <summary>A walk-in party waiting for a table. They get a text with a link to see their place, and another when the table is ready.</summary>
public class WaitEntry
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public int PartySize { get; set; }
    public int QuoteMinutes { get; set; }
    public WaitStatus Status { get; set; }
    public DateTimeOffset AddedAt { get; set; }
    public DateTimeOffset? NotifiedAt { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public int? TableId { get; set; }
    public int? TabId { get; set; }
}

public enum OpsKind { Daily, Audit, Onboarding }

/// <summary>A checklist head office writes once: opening, closing, a hygiene audit, or the steps to open a new outlet.</summary>
public class OpsTemplate
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public OpsKind Kind { get; set; }
    /// <summary>NP or IN, or null for every outlet.</summary>
    public string? CountryCode { get; set; }
    /// <summary>The items as JSON: [{ "text", "photo", "critical" }].</summary>
    public required string Items { get; set; }
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>One filling-in of a checklist at an outlet. Items are copied in, so later edits to the template don't change history.</summary>
public class OpsRun
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int TemplateId { get; set; }
    public required string Name { get; set; }
    public OpsKind Kind { get; set; }
    /// <summary>The outlet's local date (for daily checklists; the start date otherwise).</summary>
    public DateOnly Date { get; set; }
    /// <summary>The items and answers as JSON: [{ "text", "photo", "critical", "ok", "note", "photoFile", "by", "at" }].</summary>
    public required string Items { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public int StartedByUserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int? CompletedByUserId { get; set; }
    /// <summary>Share of items passed, 0 to 1, once complete.</summary>
    public decimal? Score { get; set; }
    public int CriticalFails { get; set; }
}

public enum OpsActionStatus { Open, Done }

/// <summary>Something a checklist or audit found wrong, for the outlet to put right by a date.</summary>
public class OpsAction
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int RunId { get; set; }
    public required string Text { get; set; }
    public string? Note { get; set; }
    public bool Critical { get; set; }
    public DateOnly Due { get; set; }
    public OpsActionStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public int? DoneByUserId { get; set; }
    public string? DoneNote { get; set; }
    public string? DonePhoto { get; set; }
}

public enum AccountType { Asset, Liability, Equity, Income, Expense }

/// <summary>One account in the chart of accounts, shared by every book (each outlet's and head office's).</summary>
public class LedgerAccount
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public AccountType Type { get; set; }
    /// <summary>Made by the app and used by automatic postings; can be renamed but not removed.</summary>
    public bool System { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>
/// A double-entry journal in one book: an outlet's (in its own currency) or head office's (OutletId null, in rupees).
/// Automatic ones come from sales, refunds, purchases, payroll, royalties and rider pay, one per source, keyed by SourceKey.
/// </summary>
public class Journal
{
    public long Id { get; set; }
    public int? OutletId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>sale, refund, purchase, payroll, salary-paid, royalty, royalty-paid, rider-pay, void, manual.</summary>
    public required string Source { get; set; }
    /// <summary>Unique for automatic postings, for example "sale:123"; null for manual journals.</summary>
    public string? SourceKey { get; set; }
    public required string Memo { get; set; }
    public required string Currency { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    /// <summary>For a manual journal that was reversed, the journal that reverses it.</summary>
    public long? ReversedById { get; set; }
    public List<JournalLine> Lines { get; set; } = [];
}

public class JournalLine
{
    public long Id { get; set; }
    public long JournalId { get; set; }
    public int AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Note { get; set; }
}

public enum GiftCardStatus { Active, Void }
public enum GiftCardEntryKind { Issued, Spent, Refunded, Voided }

/// <summary>A prepaid Nepali Grains gift card, sold at the till and spent on a later bill in the same country. Holds no cash value outside the restaurants.</summary>
public class GiftCard
{
    public int Id { get; set; }
    /// <summary>16 characters printed as four groups, for example NG7K-3QXP-9MDA-2WRT.</summary>
    public required string Code { get; set; }
    public required string CountryCode { get; set; }
    public required string Currency { get; set; }
    public decimal Value { get; set; }
    public decimal Balance { get; set; }
    public GiftCardStatus Status { get; set; }
    public int SoldAtOutletId { get; set; }
    public required string SoldBy { get; set; }
    public required string PaymentMethod { get; set; }
    public string? BuyerName { get; set; }
    public string? RecipientName { get; set; }
    public string? RecipientPhone { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    /// <summary>Postgres row version, so two tills can't spend the same balance at once.</summary>
    public uint Version { get; set; }
    public List<GiftCardEntry> Entries { get; set; } = [];
}

/// <summary>A gift card a customer is buying on the website: the details wait here until the payment arrives, then the card is issued.</summary>
public class GiftCardPurchase
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int OutletId { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public required string BuyerName { get; set; }
    public required string BuyerPhone { get; set; }
    public string? RecipientName { get; set; }
    public string? RecipientPhone { get; set; }
    public string? Message { get; set; }
    public int? GiftCardId { get; set; }
    public bool Texted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Every change to a gift card's balance. Amount is positive for money put on the card.</summary>
public class GiftCardEntry
{
    public long Id { get; set; }
    public int GiftCardId { get; set; }
    public GiftCardEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public int OutletId { get; set; }
    public int? OrderId { get; set; }
    public int? RefundId { get; set; }
    /// <summary>How money came in or went back out, for issued and voided cards.</summary>
    public string? Method { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
}

public enum CampaignStatus { Draft, Sending, Sent }

/// <summary>An SMS to loyalty members who agreed to offers, sent through each outlet's own SMS gateway phone. Can add bonus points.</summary>
public class Campaign
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>The text, with {name} and {points} filled in for each member. A stop link is added at the end.</summary>
    public required string Text { get; set; }
    public string? CountryCode { get; set; }
    public int? OutletId { get; set; }
    public int MinPoints { get; set; }
    /// <summary>Only members who haven't visited for at least this many days (win-back). Null for everyone.</summary>
    public int? AwayDays { get; set; }
    public int BonusPoints { get; set; }
    public CampaignStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Recipients { get; set; }
    public int Delivered { get; set; }
    public int Failed { get; set; }
}

/// <summary>One member's text from a campaign. Pending ones are sent by the background sweeper.</summary>
public class CampaignMessage
{
    public long Id { get; set; }
    public int CampaignId { get; set; }
    public int CustomerId { get; set; }
    /// <summary>The outlet whose SMS gateway sends it: where the member last ate.</summary>
    public int OutletId { get; set; }
    public required string Text { get; set; }
    public bool? Sent { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}

public enum WalletEntryKind { TopUp, Spent, Refund, Cashback, Adjustment, Goodwill }

/// <summary>Every change to a member's wallet, so the balance can always be explained. Amount is positive for money in.</summary>
public class WalletEntry
{
    public long Id { get; set; }
    public int CustomerId { get; set; }
    public WalletEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public required string Currency { get; set; }
    public int? OutletId { get; set; }
    public int? OrderId { get; set; }
    public int? RefundId { get; set; }
    /// <summary>How money came in, for top-ups (Cash, Card, eSewa...).</summary>
    public string? Method { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
}

/// <summary>A central kitchen that makes sauces, doughs and bases in batches and sends them to the outlets in its country.</summary>
public class Kitchen
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string City { get; set; }
    public required string CountryCode { get; set; }
    /// <summary>Short letters used in batch codes, such as KTM.</summary>
    public required string Prefix { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Raw ingredients held at a kitchen, at their average cost per unit (in the kitchen's currency).</summary>
public class KitchenStock
{
    public int KitchenId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
}

/// <summary>How a kitchen makes one prepared item: what one batch uses, how much it makes and how long it keeps.</summary>
public class PrepRecipe
{
    public int Id { get; set; }
    /// <summary>The prepared item, stocked by outlets like any ingredient.</summary>
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal BatchYield { get; set; }
    public int ShelfLifeDays { get; set; }
    public string? Method { get; set; }
    public List<PrepRecipeLine> Lines { get; set; } = [];
}

public class PrepRecipeLine
{
    public int Id { get; set; }
    public int PrepRecipeId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public decimal Quantity { get; set; }
}

public enum BatchStatus { Good, Discarded }

/// <summary>One production run, with its own code and use-by date, so anything sent out can be traced back to it.</summary>
public class KitchenBatch
{
    public int Id { get; set; }
    public int KitchenId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    public required string Code { get; set; }
    public decimal Quantity { get; set; }
    public decimal Remaining { get; set; }
    public decimal UnitCost { get; set; }
    public DateTimeOffset MadeAt { get; set; }
    public DateOnly UseBy { get; set; }
    public BatchStatus Status { get; set; }
    public int? MadeByUserId { get; set; }
    public string? Note { get; set; }
}

public enum KitchenDeliveryStatus { Sent, Received, Cancelled }

/// <summary>Goods sent from a kitchen to an outlet. The outlet's stock goes up when it's received; it then owes head office for it.</summary>
public class KitchenDelivery
{
    public int Id { get; set; }
    public int KitchenId { get; set; }
    public int OutletId { get; set; }
    public required string Currency { get; set; }
    public KitchenDeliveryStatus Status { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public int? SentByUserId { get; set; }
    public int? ReceivedByUserId { get; set; }
    public string? Note { get; set; }
    public List<KitchenDeliveryLine> Lines { get; set; } = [];
}

public class KitchenDeliveryLine
{
    public int Id { get; set; }
    public int KitchenDeliveryId { get; set; }
    public int IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }
    /// <summary>The batch it came from; null for raw stock passed on as it is.</summary>
    public int? BatchId { get; set; }
    public string? BatchCode { get; set; }
    public DateOnly? UseBy { get; set; }
    public decimal Quantity { get; set; }
    public decimal? ReceivedQuantity { get; set; }
    public decimal UnitCost { get; set; }
    /// <summary>The outlet's order from the central kitchen this line fills.</summary>
    public int? PurchaseOrderId { get; set; }
}

/// <summary>Raw ingredients bought in by a kitchen (from its suppliers), at what they cost.</summary>
public class KitchenGoodsIn
{
    public int Id { get; set; }
    public int KitchenId { get; set; }
    public int IngredientId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public string? Supplier { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
}

/// <summary>Where a prospective franchisee is on the road to opening an outlet. Lost can happen from any stage.</summary>
public enum LeadStage { New, Contacted, Qualified, Applied, Approved, Agreement, FitOut, Opened, Lost }
public enum LeadSource { Website, Referral, Event, WalkIn, Phone, Other }

/// <summary>A person or company who asked about opening a Nepali Grains franchise.</summary>
public class FranchiseLead
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Phone { get; set; }
    public string? Email { get; set; }
    public required string CountryCode { get; set; }
    /// <summary>Where they want to open.</summary>
    public required string City { get; set; }
    public string? Area { get; set; }
    /// <summary>What they say they can invest, in their own words (for example "50-70 lakh").</summary>
    public string? Investment { get; set; }
    public string? Experience { get; set; }
    public string? Message { get; set; }
    public LeadSource Source { get; set; }
    public LeadStage Stage { get; set; }
    public string? LostReason { get; set; }
    /// <summary>Head office user who looks after this lead.</summary>
    public int? OwnerUserId { get; set; }
    public string? NextStep { get; set; }
    public DateOnly? NextStepDue { get; set; }
    /// <summary>Company that will sign the agreement and run the outlet.</summary>
    public string? CompanyName { get; set; }
    /// <summary>One-time franchise fee before tax, in the country's currency.</summary>
    public decimal? FranchiseFee { get; set; }
    public DateTimeOffset? FeePaidAt { get; set; }
    /// <summary>Tax rate on the fee, fixed when the fee is recorded as paid.</summary>
    public decimal? FeeTaxRate { get; set; }
    public string? FeeReference { get; set; }
    /// <summary>Terms that go into the outlet's franchise agreement when it opens. Null means the starting values.</summary>
    public decimal? RoyaltyRate { get; set; }
    public decimal? MarketingRate { get; set; }
    public decimal? MonthlyFee { get; set; }
    public DateOnly? AgreementSignedOn { get; set; }
    public DateOnly? TargetOpenDate { get; set; }
    public int? OutletId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset StageChangedAt { get; set; }
    public List<FranchiseLeadEvent> Events { get; set; } = [];
}

/// <summary>A note, call or stage change on a lead, newest last.</summary>
public class FranchiseLeadEvent
{
    public int Id { get; set; }
    public int LeadId { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
    public required string Kind { get; set; }
    public required string Text { get; set; }
}

/// <summary>A short course staff take on their phone: a few lessons, then a quiz. Courses that need refreshing (food safety) expire.</summary>
public class TrainingCourse
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public string? Summary { get; set; }
    /// <summary>Comma-separated outlet roles who take it ("Cook,Cashier"). Empty means everyone at an outlet.</summary>
    public string Roles { get; set; } = "";
    /// <summary>Null means both countries.</summary>
    public string? CountryCode { get; set; }
    /// <summary>Counts towards the outlet's training compliance.</summary>
    public bool Required { get; set; }
    /// <summary>A pass lasts this many months, then the course must be taken again. Null means it never expires.</summary>
    public int? RefreshMonths { get; set; }
    public int PassPercent { get; set; } = 80;
    /// <summary>JSON list of lessons: title, text, optional video link.</summary>
    public string Lessons { get; set; } = "[]";
    /// <summary>JSON list of questions: text, options, index of the right option.</summary>
    public string Quiz { get; set; } = "[]";
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One try at a course's quiz. Every try is kept; the latest pass counts.</summary>
public class TrainingResult
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public int UserId { get; set; }
    public int? OutletId { get; set; }
    public DateTimeOffset At { get; set; }
    public int Score { get; set; }
    public bool Passed { get; set; }
    public string Answers { get; set; } = "[]";
}

public enum EquipmentStatus { Working, Broken, Retired }
public enum EquipmentJobKind { Breakdown, Service }
public enum EquipmentJobStatus { Open, Fixed }

/// <summary>A fridge, oven, fryer or other machine at an outlet, with its warranty and service schedule.</summary>
public class Equipment
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    public required string Kind { get; set; }
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? InstalledOn { get; set; }
    public DateOnly? WarrantyUntil { get; set; }
    /// <summary>Days between routine services. Null means no schedule.</summary>
    public int? ServiceEveryDays { get; set; }
    public DateOnly? LastServicedOn { get; set; }
    /// <summary>Who services or repairs it: a name and number.</summary>
    public string? ServiceContact { get; set; }
    public EquipmentStatus Status { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>The secret in the QR sticker on the machine. Scanning it opens a page that reports a breakdown.</summary>
    public string? QrToken { get; set; }
}

/// <summary>A breakdown reported by staff, or a routine service, and what it cost to put right.</summary>
public class EquipmentJob
{
    public int Id { get; set; }
    public int EquipmentId { get; set; }
    public int OutletId { get; set; }
    public EquipmentJobKind Kind { get; set; }
    public required string Description { get; set; }
    public bool Urgent { get; set; }
    public EquipmentJobStatus Status { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public int? ReportedByUserId { get; set; }
    public DateTimeOffset? FixedAt { get; set; }
    public int? FixedByUserId { get; set; }
    public string? FixNote { get; set; }
    public string? Vendor { get; set; }
    /// <summary>What the repair or service cost, in the outlet's currency. Booked to 6300 Repairs and maintenance.</summary>
    public decimal? Cost { get; set; }
    /// <summary>Cash, Bank or Owed (not paid yet, owed to the vendor).</summary>
    public string? PaidWith { get; set; }
    public required string Currency { get; set; }
}

public enum CateringStatus { Requested, Quoted, Accepted, Confirmed, Delivered, Closed, Cancelled }

/// <summary>A catering or bulk order for an event: requested on the website or by phone, quoted by the outlet, confirmed by a deposit.</summary>
public class CateringOrder
{
    public int Id { get; set; }
    /// <summary>Private code in the customer's quote link.</summary>
    public required string Code { get; set; }
    public int OutletId { get; set; }
    public required string Currency { get; set; }
    public required string CustomerName { get; set; }
    public required string Phone { get; set; }
    public string? Email { get; set; }
    public string? Company { get; set; }
    public DateOnly EventDate { get; set; }
    public TimeOnly? EventTime { get; set; }
    public int Guests { get; set; }
    /// <summary>Delivered to the address, or collected from the outlet.</summary>
    public bool Delivery { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
    public CateringStatus Status { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DeliveryFee { get; set; }
    /// <summary>Before tax (net of VAT in Nepal).</summary>
    public decimal Subtotal { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public decimal DepositDue { get; set; }
    public decimal Paid { get; set; }
    public string? CancelReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? QuotedAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public List<CateringLine> Lines { get; set; } = [];
    public List<CateringPayment> Payments { get; set; } = [];
}

public class CateringLine
{
    public int Id { get; set; }
    public int CateringOrderId { get; set; }
    public int MenuItemId { get; set; }
    public required string Name { get; set; }
    public int Quantity { get; set; }
    /// <summary>Menu price per portion when quoted (tax included in Nepal).</summary>
    public decimal UnitPrice { get; set; }
}

public class CateringPayment
{
    public int Id { get; set; }
    public int CateringOrderId { get; set; }
    public DateTimeOffset At { get; set; }
    public decimal Amount { get; set; }
    public required string Method { get; set; }
    public string? Reference { get; set; }
    public int? UserId { get; set; }
}

/// <summary>
/// A packaged Nepali Grains "Ready to Cook" product. It is stocked as an ingredient (unit "pack"), so outlets order it from the
/// central kitchen, which makes it in batches with use-by dates, and sold as a menu item (category "Ready to Cook") whose recipe is one pack.
/// This row holds what goes on the label.
/// </summary>
public class RtcProduct
{
    public int Id { get; set; }
    public required string Sku { get; set; }
    public int IngredientId { get; set; }
    public int MenuItemId { get; set; }
    /// <summary>As printed, for example "500 g".</summary>
    public required string NetQuantity { get; set; }
    public string? Description { get; set; }
    public required string IngredientsText { get; set; }
    public string? Allergens { get; set; }
    /// <summary>India's green (veg) or brown (non-veg) mark.</summary>
    public bool Veg { get; set; } = true;
    public string? Storage { get; set; }
    public string? CookingSteps { get; set; }
    public int? CookMinutes { get; set; }
    public int? Serves { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public enum ComplaintStatus { Open, InProgress, Resolved, Closed }

/// <summary>A customer complaint from the website, the till, a phone call or a low rating, worked to a fix within a target time.</summary>
public class Complaint
{
    public int Id { get; set; }
    /// <summary>Private link code for the customer's page.</summary>
    public required string Code { get; set; }
    public int OutletId { get; set; }
    public int? OrderId { get; set; }
    public int? CustomerId { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    /// <summary>Website, Till, Phone, Rating.</summary>
    public required string Channel { get; set; }
    public required string Category { get; set; }
    public required string Details { get; set; }
    /// <summary>Food safety and hygiene come first and get a shorter target.</summary>
    public bool Urgent { get; set; }
    public ComplaintStatus Status { get; set; }
    public int? AssignedToUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? FirstReplyAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public int? ResolvedByUserId { get; set; }
    public string? Resolution { get; set; }
    /// <summary>None, Apology, Replacement, Refund, WalletCredit, GiftCard.</summary>
    public string? Remedy { get; set; }
    public decimal? RemedyAmount { get; set; }
    public required string Currency { get; set; }
    public int? GiftCardId { get; set; }
    public long? WalletEntryId { get; set; }
    /// <summary>The customer's answer to "Are you happy with how we sorted it?"</summary>
    public bool? Satisfied { get; set; }
    public int Reopened { get; set; }
    public List<ComplaintNote> Notes { get; set; } = [];
}

/// <summary>A reply on a complaint: public ones are shown to (and texted to) the customer, internal ones only to staff.</summary>
public class ComplaintNote
{
    public int Id { get; set; }
    public int ComplaintId { get; set; }
    public bool Public { get; set; }
    public bool FromCustomer { get; set; }
    public string? Author { get; set; }
    public int? UserId { get; set; }
    public required string Text { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>A value head office set on the Settings page. Scope is "" for the whole franchise, or a country code. Missing rows use the catalogue's default.</summary>
public class Setting
{
    public required string Key { get; set; }
    public required string Scope { get; set; }
    public required string Value { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public int? UpdatedByUserId { get; set; }
}

/// <summary>
/// One opening of an outlet's cash drawer, from the float counted in at the start to the cash counted out at the end.
/// Only one can be open at a time per outlet.
/// </summary>
public class TillSession
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Currency { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public int OpenedByUserId { get; set; }
    /// <summary>Change put in the drawer at the start.</summary>
    public decimal OpeningFloat { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public int? ClosedByUserId { get; set; }
    /// <summary>At closing: float + cash sales - cash refunds + money put in - money taken out.</summary>
    public decimal? ExpectedCash { get; set; }
    /// <summary>What staff counted in the drawer at closing.</summary>
    public decimal? CountedCash { get; set; }
    public string? Note { get; set; }
    public List<TillMovement> Movements { get; set; } = [];
}

/// <summary>Cash put into or taken out of the drawer that isn't a sale or a refund: more change from the bank, or a small purchase paid from the till.</summary>
public class TillMovement
{
    public int Id { get; set; }
    public int TillSessionId { get; set; }
    /// <summary>True for money put in (from the bank), false for money taken out (an expense).</summary>
    public bool In { get; set; }
    public decimal Amount { get; set; }
    public required string Reason { get; set; }
    public int UserId { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>A message from head office to outlets: all of them, one country's, or one outlet. Managers mark it read.</summary>
public class Notice
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    /// <summary>Only outlets in this country; null for every country.</summary>
    public string? CountryCode { get; set; }
    /// <summary>Only this outlet; null for every outlet (in <see cref="CountryCode"/>).</summary>
    public int? OutletId { get; set; }
    public bool Urgent { get; set; }
    /// <summary>Last day it shows; null to show until removed.</summary>
    public DateOnly? ShowUntil { get; set; }
    public bool Removed { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class NoticeRead
{
    public int NoticeId { get; set; }
    public int UserId { get; set; }
    public DateTimeOffset ReadAt { get; set; }
}


public enum SwapStatus { Open, Taken, Approved, Declined, Withdrawn }

/// <summary>A staff member offering a published shift to a colleague. The manager approves before the rota changes.</summary>
public class ShiftSwap
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int RotaShiftId { get; set; }
    public int FromStaffId { get; set; }
    public int? TakenByStaffId { get; set; }
    public SwapStatus Status { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
}

/// <summary>A fridge, freezer or hot-holding unit whose temperature is watched, by a sensor that posts readings or by hand.</summary>
public class TempSensor
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    /// <summary>Fridge, Freezer, WalkIn or HotHold.</summary>
    public required string Kind { get; set; }
    public decimal MinC { get; set; }
    public decimal MaxC { get; set; }
    /// <summary>SHA-256 of the device key a sensor sends in X-Device-Key. Null when it is only logged by hand.</summary>
    public string? DeviceKeyHash { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset? LastAlarmAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class TempReading
{
    public long Id { get; set; }
    public int SensorId { get; set; }
    public int OutletId { get; set; }
    public DateTimeOffset At { get; set; }
    public decimal Celsius { get; set; }
    /// <summary>"device" or "manual".</summary>
    public required string Source { get; set; }
    public int? UserId { get; set; }
    /// <summary>What was done about it, required when a manual reading is out of range.</summary>
    public string? Note { get; set; }
    public bool OutOfRange { get; set; }
}

/// <summary>
/// A khata: what a regular customer, office or hotel owes the outlet for food taken on credit and paid for later.
/// Separate from loyalty membership, because the person on the khata has agreed with this outlet to pay.
/// </summary>
public class CreditAccount
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    /// <summary>Normalised mobile number, unique in the outlet.</summary>
    public required string Phone { get; set; }
    public string? Note { get; set; }
    /// <summary>The most they may owe.</summary>
    public decimal Limit { get; set; }
    public decimal Balance { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RemindedAt { get; set; }
    /// <summary>Postgres row version, so two tills can't go over the limit together.</summary>
    public uint Version { get; set; }
}

public enum CreditEntryKind { Opening, Bill, Payment, Refund, WrittenOff }

/// <summary>One line in a khata. Amounts add to (positive) or take from (negative) what's owed. Lines are never changed or deleted.</summary>
public class CreditEntry
{
    public long Id { get; set; }
    public int AccountId { get; set; }
    public int OutletId { get; set; }
    public CreditEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public required string Currency { get; set; }
    public int? OrderId { get; set; }
    public int? RefundId { get; set; }
    /// <summary>How a payment came in: Cash, Card, QR, Bank...</summary>
    public string? Method { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
}
