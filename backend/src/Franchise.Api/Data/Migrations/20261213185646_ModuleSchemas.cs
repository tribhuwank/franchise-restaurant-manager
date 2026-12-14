using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModuleSchemas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "finance");

            migrationBuilder.EnsureSchema(
                name: "platform");

            migrationBuilder.EnsureSchema(
                name: "growth");

            migrationBuilder.EnsureSchema(
                name: "selling");

            migrationBuilder.EnsureSchema(
                name: "workforce");

            migrationBuilder.EnsureSchema(
                name: "menu");

            migrationBuilder.RenameTable(
                name: "WebPushSubscriptions",
                newName: "WebPushSubscriptions",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "Waste",
                newName: "Waste",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "WalletEntries",
                newName: "WalletEntries",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "WaitList",
                newName: "WaitList",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Users",
                newName: "Users",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "TrainingResults",
                newName: "TrainingResults",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "TrainingCourses",
                newName: "TrainingCourses",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Tabs",
                newName: "Tabs",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Tables",
                newName: "Tables",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Suppliers",
                newName: "Suppliers",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "SupplierPrices",
                newName: "SupplierPrices",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "StockLevels",
                newName: "StockLevels",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "Staff",
                newName: "Staff",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Shifts",
                newName: "Shifts",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Settings",
                newName: "Settings",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "SavedAddresses",
                newName: "SavedAddresses",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "RtcProducts",
                newName: "RtcProducts",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "RoyaltyStatements",
                newName: "RoyaltyStatements",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "RotaShifts",
                newName: "RotaShifts",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "RiderPositions",
                newName: "RiderPositions",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "RiderPayouts",
                newName: "RiderPayouts",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "RiderDuties",
                newName: "RiderDuties",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Reservations",
                newName: "Reservations",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Refunds",
                newName: "Refunds",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "RecipeLines",
                newName: "RecipeLines",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "PushDevices",
                newName: "PushDevices",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "PurchaseOrders",
                newName: "PurchaseOrders",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "PrepRecipes",
                newName: "PrepRecipes",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "PrepRecipeLine",
                newName: "PrepRecipeLine",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "PayRuns",
                newName: "PayRuns",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Payments",
                newName: "Payments",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "PayLines",
                newName: "PayLines",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Outlets",
                newName: "Outlets",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "Orders",
                newName: "Orders",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "OrderRatings",
                newName: "OrderRatings",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "OrderLines",
                newName: "OrderLines",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "OpsTemplates",
                newName: "OpsTemplates",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "OpsRuns",
                newName: "OpsRuns",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "OpsActions",
                newName: "OpsActions",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "MenuPrices",
                newName: "MenuPrices",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "MenuItems",
                newName: "MenuItems",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "MenuExclusions",
                newName: "MenuExclusions",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "LoyaltyEntries",
                newName: "LoyaltyEntries",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "KitchenStock",
                newName: "KitchenStock",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "Kitchens",
                newName: "Kitchens",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "KitchenGoodsIn",
                newName: "KitchenGoodsIn",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "KitchenDeliveryLine",
                newName: "KitchenDeliveryLine",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "KitchenDeliveries",
                newName: "KitchenDeliveries",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "KitchenBatches",
                newName: "KitchenBatches",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "Journals",
                newName: "Journals",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "JournalLines",
                newName: "JournalLines",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "InvoiceSeries",
                newName: "InvoiceSeries",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Invoices",
                newName: "Invoices",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Ingredients",
                newName: "Ingredients",
                newSchema: "menu");

            migrationBuilder.RenameTable(
                name: "GiftCards",
                newName: "GiftCards",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "GiftCardPurchases",
                newName: "GiftCardPurchases",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "GiftCardEntries",
                newName: "GiftCardEntries",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "FranchiseLeads",
                newName: "FranchiseLeads",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "FranchiseLeadEvents",
                newName: "FranchiseLeadEvents",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "EquipmentJobs",
                newName: "EquipmentJobs",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Equipment",
                newName: "Equipment",
                newSchema: "workforce");

            migrationBuilder.RenameTable(
                name: "Discounts",
                newName: "Discounts",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "DeliveryZones",
                newName: "DeliveryZones",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "DeliveryJobs",
                newName: "DeliveryJobs",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "CustomerSessions",
                newName: "CustomerSessions",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Customers",
                newName: "Customers",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "CustomerAccounts",
                newName: "CustomerAccounts",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Complaints",
                newName: "Complaints",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "ComplaintNotes",
                newName: "ComplaintNotes",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "Channels",
                newName: "Channels",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "CateringPayments",
                newName: "CateringPayments",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "CateringOrders",
                newName: "CateringOrders",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "CateringLine",
                newName: "CateringLine",
                newSchema: "selling");

            migrationBuilder.RenameTable(
                name: "Campaigns",
                newName: "Campaigns",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "CampaignMessages",
                newName: "CampaignMessages",
                newSchema: "growth");

            migrationBuilder.RenameTable(
                name: "AuditEntries",
                newName: "AuditEntries",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "AlertLogs",
                newName: "AlertLogs",
                newSchema: "platform");

            migrationBuilder.RenameTable(
                name: "Agreements",
                newName: "Agreements",
                newSchema: "finance");

            migrationBuilder.RenameTable(
                name: "Accounts",
                newName: "Accounts",
                newSchema: "finance");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "WebPushSubscriptions",
                schema: "platform",
                newName: "WebPushSubscriptions");

            migrationBuilder.RenameTable(
                name: "Waste",
                schema: "menu",
                newName: "Waste");

            migrationBuilder.RenameTable(
                name: "WalletEntries",
                schema: "finance",
                newName: "WalletEntries");

            migrationBuilder.RenameTable(
                name: "WaitList",
                schema: "selling",
                newName: "WaitList");

            migrationBuilder.RenameTable(
                name: "Users",
                schema: "platform",
                newName: "Users");

            migrationBuilder.RenameTable(
                name: "TrainingResults",
                schema: "workforce",
                newName: "TrainingResults");

            migrationBuilder.RenameTable(
                name: "TrainingCourses",
                schema: "workforce",
                newName: "TrainingCourses");

            migrationBuilder.RenameTable(
                name: "Tabs",
                schema: "selling",
                newName: "Tabs");

            migrationBuilder.RenameTable(
                name: "Tables",
                schema: "selling",
                newName: "Tables");

            migrationBuilder.RenameTable(
                name: "Suppliers",
                schema: "menu",
                newName: "Suppliers");

            migrationBuilder.RenameTable(
                name: "SupplierPrices",
                schema: "menu",
                newName: "SupplierPrices");

            migrationBuilder.RenameTable(
                name: "StockLevels",
                schema: "menu",
                newName: "StockLevels");

            migrationBuilder.RenameTable(
                name: "Staff",
                schema: "workforce",
                newName: "Staff");

            migrationBuilder.RenameTable(
                name: "Shifts",
                schema: "workforce",
                newName: "Shifts");

            migrationBuilder.RenameTable(
                name: "Settings",
                schema: "platform",
                newName: "Settings");

            migrationBuilder.RenameTable(
                name: "SavedAddresses",
                schema: "selling",
                newName: "SavedAddresses");

            migrationBuilder.RenameTable(
                name: "RtcProducts",
                schema: "menu",
                newName: "RtcProducts");

            migrationBuilder.RenameTable(
                name: "RoyaltyStatements",
                schema: "finance",
                newName: "RoyaltyStatements");

            migrationBuilder.RenameTable(
                name: "RotaShifts",
                schema: "workforce",
                newName: "RotaShifts");

            migrationBuilder.RenameTable(
                name: "RiderPositions",
                schema: "selling",
                newName: "RiderPositions");

            migrationBuilder.RenameTable(
                name: "RiderPayouts",
                schema: "selling",
                newName: "RiderPayouts");

            migrationBuilder.RenameTable(
                name: "RiderDuties",
                schema: "selling",
                newName: "RiderDuties");

            migrationBuilder.RenameTable(
                name: "Reservations",
                schema: "selling",
                newName: "Reservations");

            migrationBuilder.RenameTable(
                name: "Refunds",
                schema: "selling",
                newName: "Refunds");

            migrationBuilder.RenameTable(
                name: "RecipeLines",
                schema: "menu",
                newName: "RecipeLines");

            migrationBuilder.RenameTable(
                name: "PushDevices",
                schema: "platform",
                newName: "PushDevices");

            migrationBuilder.RenameTable(
                name: "PurchaseOrders",
                schema: "menu",
                newName: "PurchaseOrders");

            migrationBuilder.RenameTable(
                name: "PrepRecipes",
                schema: "menu",
                newName: "PrepRecipes");

            migrationBuilder.RenameTable(
                name: "PrepRecipeLine",
                schema: "menu",
                newName: "PrepRecipeLine");

            migrationBuilder.RenameTable(
                name: "PayRuns",
                schema: "workforce",
                newName: "PayRuns");

            migrationBuilder.RenameTable(
                name: "Payments",
                schema: "selling",
                newName: "Payments");

            migrationBuilder.RenameTable(
                name: "PayLines",
                schema: "workforce",
                newName: "PayLines");

            migrationBuilder.RenameTable(
                name: "Outlets",
                schema: "platform",
                newName: "Outlets");

            migrationBuilder.RenameTable(
                name: "Orders",
                schema: "selling",
                newName: "Orders");

            migrationBuilder.RenameTable(
                name: "OrderRatings",
                schema: "selling",
                newName: "OrderRatings");

            migrationBuilder.RenameTable(
                name: "OrderLines",
                schema: "selling",
                newName: "OrderLines");

            migrationBuilder.RenameTable(
                name: "OpsTemplates",
                schema: "workforce",
                newName: "OpsTemplates");

            migrationBuilder.RenameTable(
                name: "OpsRuns",
                schema: "workforce",
                newName: "OpsRuns");

            migrationBuilder.RenameTable(
                name: "OpsActions",
                schema: "workforce",
                newName: "OpsActions");

            migrationBuilder.RenameTable(
                name: "MenuPrices",
                schema: "menu",
                newName: "MenuPrices");

            migrationBuilder.RenameTable(
                name: "MenuItems",
                schema: "menu",
                newName: "MenuItems");

            migrationBuilder.RenameTable(
                name: "MenuExclusions",
                schema: "menu",
                newName: "MenuExclusions");

            migrationBuilder.RenameTable(
                name: "LoyaltyEntries",
                schema: "growth",
                newName: "LoyaltyEntries");

            migrationBuilder.RenameTable(
                name: "KitchenStock",
                schema: "menu",
                newName: "KitchenStock");

            migrationBuilder.RenameTable(
                name: "Kitchens",
                schema: "menu",
                newName: "Kitchens");

            migrationBuilder.RenameTable(
                name: "KitchenGoodsIn",
                schema: "menu",
                newName: "KitchenGoodsIn");

            migrationBuilder.RenameTable(
                name: "KitchenDeliveryLine",
                schema: "menu",
                newName: "KitchenDeliveryLine");

            migrationBuilder.RenameTable(
                name: "KitchenDeliveries",
                schema: "menu",
                newName: "KitchenDeliveries");

            migrationBuilder.RenameTable(
                name: "KitchenBatches",
                schema: "menu",
                newName: "KitchenBatches");

            migrationBuilder.RenameTable(
                name: "Journals",
                schema: "finance",
                newName: "Journals");

            migrationBuilder.RenameTable(
                name: "JournalLines",
                schema: "finance",
                newName: "JournalLines");

            migrationBuilder.RenameTable(
                name: "InvoiceSeries",
                schema: "selling",
                newName: "InvoiceSeries");

            migrationBuilder.RenameTable(
                name: "Invoices",
                schema: "selling",
                newName: "Invoices");

            migrationBuilder.RenameTable(
                name: "Ingredients",
                schema: "menu",
                newName: "Ingredients");

            migrationBuilder.RenameTable(
                name: "GiftCards",
                schema: "finance",
                newName: "GiftCards");

            migrationBuilder.RenameTable(
                name: "GiftCardPurchases",
                schema: "finance",
                newName: "GiftCardPurchases");

            migrationBuilder.RenameTable(
                name: "GiftCardEntries",
                schema: "finance",
                newName: "GiftCardEntries");

            migrationBuilder.RenameTable(
                name: "FranchiseLeads",
                schema: "growth",
                newName: "FranchiseLeads");

            migrationBuilder.RenameTable(
                name: "FranchiseLeadEvents",
                schema: "growth",
                newName: "FranchiseLeadEvents");

            migrationBuilder.RenameTable(
                name: "EquipmentJobs",
                schema: "workforce",
                newName: "EquipmentJobs");

            migrationBuilder.RenameTable(
                name: "Equipment",
                schema: "workforce",
                newName: "Equipment");

            migrationBuilder.RenameTable(
                name: "Discounts",
                schema: "growth",
                newName: "Discounts");

            migrationBuilder.RenameTable(
                name: "DeliveryZones",
                schema: "selling",
                newName: "DeliveryZones");

            migrationBuilder.RenameTable(
                name: "DeliveryJobs",
                schema: "selling",
                newName: "DeliveryJobs");

            migrationBuilder.RenameTable(
                name: "CustomerSessions",
                schema: "selling",
                newName: "CustomerSessions");

            migrationBuilder.RenameTable(
                name: "Customers",
                schema: "selling",
                newName: "Customers");

            migrationBuilder.RenameTable(
                name: "CustomerAccounts",
                schema: "selling",
                newName: "CustomerAccounts");

            migrationBuilder.RenameTable(
                name: "Complaints",
                schema: "growth",
                newName: "Complaints");

            migrationBuilder.RenameTable(
                name: "ComplaintNotes",
                schema: "growth",
                newName: "ComplaintNotes");

            migrationBuilder.RenameTable(
                name: "Channels",
                schema: "selling",
                newName: "Channels");

            migrationBuilder.RenameTable(
                name: "CateringPayments",
                schema: "selling",
                newName: "CateringPayments");

            migrationBuilder.RenameTable(
                name: "CateringOrders",
                schema: "selling",
                newName: "CateringOrders");

            migrationBuilder.RenameTable(
                name: "CateringLine",
                schema: "selling",
                newName: "CateringLine");

            migrationBuilder.RenameTable(
                name: "Campaigns",
                schema: "growth",
                newName: "Campaigns");

            migrationBuilder.RenameTable(
                name: "CampaignMessages",
                schema: "growth",
                newName: "CampaignMessages");

            migrationBuilder.RenameTable(
                name: "AuditEntries",
                schema: "platform",
                newName: "AuditEntries");

            migrationBuilder.RenameTable(
                name: "AlertLogs",
                schema: "platform",
                newName: "AlertLogs");

            migrationBuilder.RenameTable(
                name: "Agreements",
                schema: "finance",
                newName: "Agreements");

            migrationBuilder.RenameTable(
                name: "Accounts",
                schema: "finance",
                newName: "Accounts");
        }
    }
}
