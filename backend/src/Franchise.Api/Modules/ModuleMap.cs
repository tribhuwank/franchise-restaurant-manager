namespace Franchise.Api.Modules;

/// <summary>
/// How the server is split. Each module owns its tables, kept in its own PostgreSQL schema, and its code lives in Modules/&lt;name&gt;.
/// A module may use another module's tables only through the doors listed in <see cref="Doors"/>; ModuleRulesTests fails when code
/// reaches into a table that isn't listed. The list should only shrink: prefer calling the owning module's public methods.
/// Reporting owns no tables and may read every module's tables.
/// </summary>
public static class ModuleMap
{
    public const string Reporting = "Reporting";

    /// <summary>Module name to its database schema.</summary>
    public static readonly IReadOnlyDictionary<string, string> Schemas = new Dictionary<string, string>
    {
        ["Platform"] = "platform",
        ["Selling"] = "selling",
        ["MenuSupply"] = "menu",
        ["Finance"] = "finance",
        ["Workforce"] = "workforce",
        ["Growth"] = "growth",
        ["Hotel"] = "hotel",
        ["Assistant"] = "assistant",
    };

    /// <summary>Which module owns each table, by entity type name.</summary>
    public static readonly IReadOnlyDictionary<string, string> Owner = new Dictionary<string, string>
    {
        ["Outlet"] = "Platform", ["AppUser"] = "Platform", ["Setting"] = "Platform", ["AuditEntry"] = "Platform", ["PushDevice"] = "Platform", ["WebPushSubscription"] = "Platform",
        ["AlertLog"] = "Platform", ["Notice"] = "Platform", ["NoticeRead"] = "Platform",
        ["Order"] = "Selling", ["OrderLine"] = "Selling", ["Payment"] = "Selling", ["Invoice"] = "Selling", ["InvoiceSeries"] = "Selling", ["Refund"] = "Selling",
        ["DiningTable"] = "Selling", ["TableTab"] = "Selling", ["Reservation"] = "Selling", ["WaitEntry"] = "Selling", ["DeliveryChannel"] = "Selling", ["DeliveryZone"] = "Selling",
        ["DeliveryJob"] = "Selling", ["RiderPosition"] = "Selling", ["RiderDuty"] = "Selling", ["RiderPayout"] = "Selling", ["OrderRating"] = "Selling", ["CateringOrder"] = "Selling",
        ["CateringPayment"] = "Selling", ["CateringLine"] = "Selling", ["Customer"] = "Selling", ["CustomerAccount"] = "Selling", ["SavedAddress"] = "Selling", ["CustomerSession"] = "Selling", ["PhoneCode"] = "Selling",
        ["TaxSync"] = "Selling", ["TillSession"] = "Selling", ["TillMovement"] = "Selling",
        ["MenuItem"] = "MenuSupply", ["MenuPrice"] = "MenuSupply", ["OutletMenuExclusion"] = "MenuSupply", ["Ingredient"] = "MenuSupply", ["RecipeLine"] = "MenuSupply", ["StockLevel"] = "MenuSupply",
        ["PurchaseOrder"] = "MenuSupply", ["Supplier"] = "MenuSupply", ["SupplierPrice"] = "MenuSupply", ["WasteEntry"] = "MenuSupply", ["StockCount"] = "MenuSupply", ["Kitchen"] = "MenuSupply", ["KitchenStock"] = "MenuSupply",
        ["PrepRecipe"] = "MenuSupply", ["KitchenBatch"] = "MenuSupply", ["KitchenDelivery"] = "MenuSupply", ["KitchenGoodsIn"] = "MenuSupply", ["RtcProduct"] = "MenuSupply", ["KitchenDeliveryLine"] = "MenuSupply", ["PrepRecipeLine"] = "MenuSupply", ["SupplierPriceChange"] = "MenuSupply",
        ["LedgerAccount"] = "Finance", ["Journal"] = "Finance", ["JournalLine"] = "Finance", ["FranchiseAgreement"] = "Finance", ["RoyaltyStatement"] = "Finance", ["GiftCard"] = "Finance",
        ["GiftCardPurchase"] = "Finance", ["GiftCardEntry"] = "Finance", ["WalletEntry"] = "Finance", ["CreditAccount"] = "Finance", ["CreditEntry"] = "Finance",
        ["Staff"] = "Workforce", ["Shift"] = "Workforce", ["PayRun"] = "Workforce", ["PayLine"] = "Workforce", ["RotaShift"] = "Workforce", ["OpsTemplate"] = "Workforce",
        ["OpsRun"] = "Workforce", ["OpsAction"] = "Workforce", ["TrainingCourse"] = "Workforce", ["TrainingResult"] = "Workforce", ["Equipment"] = "Workforce", ["EquipmentJob"] = "Workforce",
        ["ShiftSwap"] = "Workforce", ["TempSensor"] = "Workforce", ["TempReading"] = "Workforce",
        ["Discount"] = "Growth", ["Campaign"] = "Growth", ["CampaignMessage"] = "Growth", ["LoyaltyEntry"] = "Growth", ["Complaint"] = "Growth", ["ComplaintNote"] = "Growth",
        ["FranchiseLead"] = "Growth", ["FranchiseLeadEvent"] = "Growth",
        ["RoomType"] = "Hotel", ["Room"] = "Hotel", ["Stay"] = "Hotel", ["StayGuest"] = "Hotel", ["StayVisitor"] = "Hotel", ["StayEntry"] = "Hotel",
        ["HotelService"] = "Hotel", ["HotelBooking"] = "Hotel",
        ["AiUse"] = "Assistant",
    };

    /// <summary>Other modules' tables (AppDb set names) each module still uses directly. Shrink this over time.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Doors = new Dictionary<string, string[]>
    {
        ["Platform"] = ["Agreements", "DeliveryJobs", "DeliveryZones", "Orders"],
        ["Selling"] = ["AlertLogs", "CampaignMessages", "Complaints", "CreditAccounts", "CreditEntries", "GiftCardPurchases", "GiftCards", "LoyaltyEntries", "MenuExclusions", "MenuItems", "Outlets", "PushDevices", "RecipeLines", "StockLevels", "Users", "WalletEntries"],
        ["MenuSupply"] = ["AlertLogs", "OrderLines", "Orders", "Outlets", "PushDevices", "Users"],
        ["Finance"] = ["CateringOrders", "CateringPayments", "Channels", "CustomerAccounts", "Customers", "EquipmentJobs", "FranchiseLeads", "Ingredients", "KitchenDeliveries", "KitchenGoodsIn", "Kitchens", "Orders", "Outlets", "PayLines", "PayRuns", "Payments", "PurchaseOrders", "Refunds", "RiderPayouts", "TillMovements", "TillSessions", "Users"],
        ["Workforce"] = ["Orders", "Outlets", "Users"],
        ["Growth"] = ["Agreements", "Customers", "DeliveryZones", "GiftCards", "OpsRuns", "OpsTemplates", "Orders", "Outlets", "StockLevels", "Tables", "Users"],
        ["Hotel"] = ["Invoices", "Journals", "Orders", "Outlets", "Refunds", "Users"],
        ["Assistant"] = ["Outlets"],
    };
}
