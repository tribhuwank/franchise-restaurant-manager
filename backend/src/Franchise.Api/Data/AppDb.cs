using Franchise.Api.Modules;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Outlet> Outlets => Set<Outlet>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<MenuPrice> MenuPrices => Set<MenuPrice>();
    public DbSet<OutletMenuExclusion> MenuExclusions => Set<OutletMenuExclusion>();
    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<RecipeLine> RecipeLines => Set<RecipeLine>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<PayRun> PayRuns => Set<PayRun>();
    public DbSet<PayLine> PayLines => Set<PayLine>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceSeries> InvoiceSeries => Set<InvoiceSeries>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<TaxSync> TaxSyncs => Set<TaxSync>();
    public DbSet<CreditAccount> CreditAccounts => Set<CreditAccount>();
    public DbSet<CreditEntry> CreditEntries => Set<CreditEntry>();
    public DbSet<RoomType> RoomTypes => Set<RoomType>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Stay> Stays => Set<Stay>();
    public DbSet<StayGuest> StayGuests => Set<StayGuest>();
    public DbSet<StayVisitor> StayVisitors => Set<StayVisitor>();
    public DbSet<StayEntry> StayEntries => Set<StayEntry>();
    public DbSet<HotelService> HotelServices => Set<HotelService>();
    public DbSet<HotelBooking> HotelBookings => Set<HotelBooking>();
    public DbSet<RotaShift> RotaShifts => Set<RotaShift>();
    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<TableTab> Tabs => Set<TableTab>();
    public DbSet<SupplierPriceChange> PriceChanges => Set<SupplierPriceChange>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<WaitEntry> WaitList => Set<WaitEntry>();
    public DbSet<OpsTemplate> OpsTemplates => Set<OpsTemplate>();
    public DbSet<OpsRun> OpsRuns => Set<OpsRun>();
    public DbSet<OpsAction> OpsActions => Set<OpsAction>();
    public DbSet<LedgerAccount> Accounts => Set<LedgerAccount>();
    public DbSet<Journal> Journals => Set<Journal>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Discount> Discounts => Set<Discount>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<GiftCard> GiftCards => Set<GiftCard>();
    public DbSet<Kitchen> Kitchens => Set<Kitchen>();
    public DbSet<KitchenStock> KitchenStock => Set<KitchenStock>();
    public DbSet<PrepRecipe> PrepRecipes => Set<PrepRecipe>();
    public DbSet<KitchenBatch> KitchenBatches => Set<KitchenBatch>();
    public DbSet<KitchenDelivery> KitchenDeliveries => Set<KitchenDelivery>();
    public DbSet<KitchenGoodsIn> KitchenGoodsIn => Set<KitchenGoodsIn>();
    public DbSet<FranchiseLead> FranchiseLeads => Set<FranchiseLead>();
    public DbSet<FranchiseLeadEvent> FranchiseLeadEvents => Set<FranchiseLeadEvent>();
    public DbSet<TrainingCourse> TrainingCourses => Set<TrainingCourse>();
    public DbSet<TrainingResult> TrainingResults => Set<TrainingResult>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<EquipmentJob> EquipmentJobs => Set<EquipmentJob>();
    public DbSet<ShiftSwap> ShiftSwaps => Set<ShiftSwap>();
    public DbSet<TempSensor> TempSensors => Set<TempSensor>();
    public DbSet<TempReading> TempReadings => Set<TempReading>();
    public DbSet<CateringOrder> CateringOrders => Set<CateringOrder>();
    public DbSet<CateringPayment> CateringPayments => Set<CateringPayment>();
    public DbSet<RtcProduct> RtcProducts => Set<RtcProduct>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ComplaintNote> ComplaintNotes => Set<ComplaintNote>();
    public DbSet<GiftCardPurchase> GiftCardPurchases => Set<GiftCardPurchase>();
    public DbSet<WalletEntry> WalletEntries => Set<WalletEntry>();
    public DbSet<GiftCardEntry> GiftCardEntries => Set<GiftCardEntry>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<CampaignMessage> CampaignMessages => Set<CampaignMessage>();
    public DbSet<LoyaltyEntry> LoyaltyEntries => Set<LoyaltyEntry>();
    public DbSet<FranchiseAgreement> Agreements => Set<FranchiseAgreement>();
    public DbSet<RoyaltyStatement> RoyaltyStatements => Set<RoyaltyStatement>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<DeliveryChannel> Channels => Set<DeliveryChannel>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<SupplierPrice> SupplierPrices => Set<SupplierPrice>();
    public DbSet<WasteEntry> Waste => Set<WasteEntry>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<DeliveryZone> DeliveryZones => Set<DeliveryZone>();
    public DbSet<DeliveryJob> DeliveryJobs => Set<DeliveryJob>();
    public DbSet<RiderPosition> RiderPositions => Set<RiderPosition>();
    public DbSet<RiderDuty> RiderDuties => Set<RiderDuty>();
    public DbSet<Notice> Notices => Set<Notice>();
    public DbSet<NoticeRead> NoticeReads => Set<NoticeRead>();
    public DbSet<TillSession> TillSessions => Set<TillSession>();
    public DbSet<TillMovement> TillMovements => Set<TillMovement>();
    public DbSet<PhoneCode> PhoneCodes => Set<PhoneCode>();
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<SavedAddress> SavedAddresses => Set<SavedAddress>();
    public DbSet<CustomerSession> CustomerSessions => Set<CustomerSession>();
    public DbSet<OrderRating> OrderRatings => Set<OrderRating>();
    public DbSet<RiderPayout> RiderPayouts => Set<RiderPayout>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<WebPushSubscription> WebPushSubscriptions => Set<WebPushSubscription>();
    public DbSet<AiUse> AiUses => Set<AiUse>();
    public DbSet<AlertLog> AlertLogs => Set<AlertLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Outlet>(e =>
        {
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.DailyTarget).HasPrecision(12, 2);
        });
        b.Entity<MenuItem>(e => { e.Property(x => x.FoodCostInr).HasPrecision(12, 2); e.Property(x => x.ArModel).HasMaxLength(80); e.Property(x => x.Photo).HasMaxLength(80);
            e.Property(x => x.Aroma).HasMaxLength(200); e.Property(x => x.Taste).HasMaxLength(200); e.Property(x => x.Portion).HasMaxLength(80); });
        b.Entity<MenuPrice>(e =>
        {
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Price).HasPrecision(12, 2);
            e.HasIndex(x => new { x.MenuItemId, x.CountryCode }).IsUnique();
        });
        b.Entity<OutletMenuExclusion>().HasKey(x => new { x.OutletId, x.MenuItemId });
        b.Entity<RecipeLine>().Property(x => x.Quantity).HasPrecision(10, 3);
        b.Entity<StockLevel>(e =>
        {
            e.HasKey(x => new { x.OutletId, x.IngredientId });
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.Property(x => x.ParLevel).HasPrecision(12, 3);
            e.Property(x => x.ReorderAt).HasPrecision(12, 3);
            e.Ignore(x => x.IsLow);
            e.Ignore(x => x.ReorderPoint);
        });
        b.Entity<PurchaseOrder>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.UnitPrice).HasPrecision(12, 2);
            e.HasIndex(x => new { x.OutletId, x.Status });
        });
        b.Entity<RiderPosition>(e => { e.HasKey(x => x.UserId); e.HasIndex(x => x.OutletId); });
        b.Entity<CustomerAccount>(e =>
        {
            e.HasIndex(x => new { x.CountryCode, x.Phone }).IsUnique();
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(80);
            e.HasMany(x => x.Addresses).WithOne().HasForeignKey(a => a.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PhoneCode>(e => { e.HasIndex(x => new { x.CountryCode, x.Phone }); e.HasIndex(x => x.SentAt); e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Phone).HasMaxLength(20); e.Property(x => x.CodeHash).HasMaxLength(64); });
        b.Entity<SavedAddress>(e => { e.Property(x => x.Label).HasMaxLength(30); e.Property(x => x.Address).HasMaxLength(200); e.Property(x => x.Note).HasMaxLength(200); });
        b.Entity<CustomerSession>(e => { e.HasIndex(x => x.TokenHash).IsUnique(); e.Property(x => x.TokenHash).HasMaxLength(64); e.HasIndex(x => x.AccountId); });
        b.Entity<OrderRating>(e => { e.HasKey(x => x.OrderId); e.HasIndex(x => new { x.OutletId, x.At }); e.HasIndex(x => x.RiderId); e.Property(x => x.Comment).HasMaxLength(500); });
        b.Entity<Order>().HasIndex(x => x.AccountId);
        b.Entity<DiningTable>(e => { e.HasIndex(x => x.QrToken).IsUnique(); e.Property(x => x.QrToken).HasMaxLength(24); e.Property(x => x.CallKind).HasMaxLength(10); });
        b.Entity<Reservation>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.OutletId, x.At }); e.Property(x => x.Code).HasMaxLength(24);
            e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Phone).HasMaxLength(15); e.Property(x => x.Note).HasMaxLength(300); e.Property(x => x.Source).HasMaxLength(10);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<WaitEntry>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.OutletId, x.Status }); e.Property(x => x.Code).HasMaxLength(24);
            e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Phone).HasMaxLength(15);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Outlet>().Property(x => x.BookingHours).HasMaxLength(20);
        b.Entity<Outlet>().Property(x => x.OrderHours).HasMaxLength(20);
        b.Entity<LedgerAccount>(e => { e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(10); e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10); });
        b.Entity<Journal>(e => { e.HasIndex(x => x.SourceKey).IsUnique(); e.HasIndex(x => new { x.OutletId, x.Date }); e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.SourceKey).HasMaxLength(40); e.Property(x => x.Memo).HasMaxLength(200); e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.JournalId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<JournalLine>(e => { e.Property(x => x.Debit).HasPrecision(14, 2); e.Property(x => x.Credit).HasPrecision(14, 2); e.Property(x => x.Note).HasMaxLength(200);
            e.HasIndex(x => x.AccountId); e.HasOne<LedgerAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<OpsTemplate>(e => { e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.CountryCode).HasMaxLength(2); e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12); });
        b.Entity<OpsRun>(e => { e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12); e.Property(x => x.Score).HasPrecision(5, 3);
            e.HasIndex(x => new { x.OutletId, x.Date }); e.HasIndex(x => new { x.OutletId, x.TemplateId, x.Date });
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<OpsAction>(e => { e.Property(x => x.Text).HasMaxLength(200); e.Property(x => x.Note).HasMaxLength(300); e.Property(x => x.DoneNote).HasMaxLength(300);
            e.Property(x => x.DonePhoto).HasMaxLength(60); e.Property(x => x.Status).HasConversion<string>().HasMaxLength(8); e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Notice>(e => { e.Property(x => x.Title).HasMaxLength(120); e.Property(x => x.Body).HasMaxLength(2000); e.Property(x => x.CountryCode).HasMaxLength(2);
            e.HasIndex(x => new { x.Removed, x.CreatedAt }); });
        b.Entity<NoticeRead>(e => { e.HasKey(x => new { x.NoticeId, x.UserId }); e.HasOne<Notice>().WithMany().HasForeignKey(x => x.NoticeId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<TillSession>(e => { e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.Note).HasMaxLength(300);
            e.Property(x => x.OpeningFloat).HasPrecision(12, 2); e.Property(x => x.ExpectedCash).HasPrecision(12, 2); e.Property(x => x.CountedCash).HasPrecision(12, 2);
            e.HasIndex(x => x.OutletId).IsUnique().HasFilter("\"ClosedAt\" IS NULL").HasDatabaseName("IX_TillSessions_OneOpen");
            e.HasIndex(x => new { x.OutletId, x.OpenedAt });
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Movements).WithOne().HasForeignKey(x => x.TillSessionId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<TillMovement>(e => { e.Property(x => x.Amount).HasPrecision(12, 2); e.Property(x => x.Reason).HasMaxLength(200); });
        b.Entity<RiderDuty>(e => { e.HasKey(x => x.UserId); e.HasIndex(x => new { x.OutletId, x.OnDuty }); });
        b.Entity<DeliveryJob>(e => { e.Property(x => x.DeclinedBy).HasMaxLength(200); e.Property(x => x.RiderPay).HasPrecision(12, 2); e.Property(x => x.Tip).HasPrecision(12, 2);
            e.HasIndex(x => new { x.OutletId, x.RiderId, x.PayoutId }); });
        b.Entity<RiderPayout>(e => { e.HasIndex(x => new { x.OutletId, x.RiderId, x.PaidAt }); e.Property(x => x.RiderName).HasMaxLength(80);
            e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.Method).HasMaxLength(20); e.Property(x => x.Note).HasMaxLength(200);
            foreach (var p in new[] { "Pay", "Tips", "Total" }) e.Property(p).HasPrecision(12, 2); });
        b.Entity<Order>().Property(x => x.Tip).HasPrecision(12, 2);
        b.Entity<PushDevice>(e => { e.HasIndex(x => x.Token).IsUnique(); e.HasIndex(x => x.UserId); e.Property(x => x.Token).HasMaxLength(200); e.Property(x => x.Platform).HasMaxLength(20); });
        b.Entity<WebPushSubscription>(e => { e.HasIndex(x => new { x.OrderId, x.Endpoint }).IsUnique(); e.Property(x => x.Endpoint).HasMaxLength(1000);
            e.Property(x => x.P256dh).HasMaxLength(200); e.Property(x => x.Auth).HasMaxLength(100); });
        b.Entity<AiUse>(e => { e.HasIndex(x => new { x.Day, x.Feature }).IsUnique(); e.Property(x => x.Feature).HasMaxLength(20); });
        b.Entity<AlertLog>(e => { e.HasIndex(x => new { x.OutletId, x.At }); e.Property(x => x.Channel).HasMaxLength(10); e.Property(x => x.To).HasMaxLength(200);
            e.Property(x => x.Text).HasMaxLength(500); e.Property(x => x.Error).HasMaxLength(300); });
        b.Entity<Outlet>(e => { e.Property(x => x.SmsGatewayUrl).HasMaxLength(300); e.Property(x => x.SmsGatewayUser).HasMaxLength(100); e.Property(x => x.SmsGatewayPassword).HasMaxLength(200); });
        b.Entity<DeliveryZone>(e => { e.Property(x => x.FeePerKm).HasPrecision(12, 2); e.Property(x => x.Shape).HasMaxLength(4000); });
        b.Entity<Outlet>(e => { e.Property(x => x.RiderBasePay).HasPrecision(12, 2); e.Property(x => x.RiderPerKm).HasPrecision(12, 2); });
        b.Entity<Order>(e =>
        {
            // Gift cards bought online ride on an order for the payment providers' sake, and hotel bills for the tax invoice's, but they're never food or sales.
            e.HasQueryFilter(x => x.Kind != OrderKind.GiftCardSale && x.Kind != OrderKind.StayBill);
            e.HasIndex(x => x.StayId).HasFilter("\"StayId\" IS NOT NULL");
            e.Property(x => x.RoomName).HasMaxLength(20);
            e.HasIndex(x => new { x.OutletId, x.Number }).IsUnique();
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasIndex(x => new { x.OutletId, x.CreatedAt });
            e.HasIndex(x => new { x.OutletId, x.ClientOrderId }).IsUnique().HasFilter("\"ClientOrderId\" IS NOT NULL");
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12);
            e.HasIndex(x => x.TabId);
            e.Property(x => x.TableName).HasMaxLength(20);
            e.HasOne<TableTab>().WithMany().HasForeignKey(x => x.TabId).OnDelete(DeleteBehavior.Restrict);
            foreach (var p in new[] { "Subtotal", "Tax", "Total", "Discount", "Commission" }) e.Property(p).HasPrecision(12, 2);
            e.Property(x => x.Channel).HasMaxLength(20);
            e.Property(x => x.ChannelOrderId).HasMaxLength(40);
            e.HasIndex(x => new { x.OutletId, x.Channel, x.ChannelOrderId }).IsUnique().HasFilter("\"ChannelOrderId\" IS NOT NULL");
            e.Property(x => x.DiscountLabel).HasMaxLength(80);
            e.Property(x => x.DeliveryFee).HasPrecision(12, 2);
            e.Property(x => x.TrackingCode).HasMaxLength(16);
            e.HasIndex(x => x.TrackingCode).IsUnique().HasFilter("\"TrackingCode\" IS NOT NULL");
            e.Property(x => x.ContactName).HasMaxLength(80);
            e.Property(x => x.ContactPhone).HasMaxLength(20);
            e.HasIndex(x => new { x.ContactPhone, x.CreatedAt }).HasFilter("\"Online\"");
            e.HasIndex(x => x.CustomerId);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Discount>().WithMany().HasForeignKey(x => x.DiscountId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DiningTable>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Name }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(20);
            e.Property(x => x.Area).HasMaxLength(30);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Supplier>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Contact).HasMaxLength(80);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(120);
            e.HasIndex(x => new { x.CountryCode, x.Name }).IsUnique();
        });
        b.Entity<SupplierPrice>(e =>
        {
            e.HasKey(x => new { x.SupplierId, x.IngredientId });
            e.Property(x => x.UnitPrice).HasPrecision(12, 2);
        });
        b.Entity<DeliveryZone>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Fee).HasPrecision(12, 2);
            e.Property(x => x.MinOrder).HasPrecision(12, 2);
            e.HasIndex(x => new { x.OutletId, x.Name }).IsUnique();
        });
        b.Entity<DeliveryJob>(e =>
        {
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasIndex(x => new { x.OutletId, x.CreatedAt });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.ZoneName).HasMaxLength(40);
            e.Property(x => x.CustomerName).HasMaxLength(80);
            e.Property(x => x.Phone).HasMaxLength(15);
            e.Property(x => x.Address).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.RiderName).HasMaxLength(100);
            e.Property(x => x.FailReason).HasMaxLength(200);
            e.Property(x => x.AwayReason).HasMaxLength(200);
            e.Property(x => x.CashToCollect).HasPrecision(12, 2);
            e.Property(x => x.CashCollected).HasPrecision(12, 2);
        });
        b.Entity<WasteEntry>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.At });
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.Property(x => x.UnitCost).HasPrecision(12, 2);
            e.Property(x => x.Reason).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.LoggedBy).HasMaxLength(100);
        });
        b.Entity<StockCount>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.At });
            e.Property(x => x.OldQuantity).HasPrecision(12, 3);
            e.Property(x => x.NewQuantity).HasPrecision(12, 3);
            e.Property(x => x.UnitCost).HasPrecision(12, 2);
            e.Property(x => x.Reason).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.CountedBy).HasMaxLength(100);
        });
        b.Entity<DeliveryChannel>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.CommissionRate).HasPrecision(6, 4);
            e.Property(x => x.CommissionTaxRate).HasPrecision(6, 4);
        });
        b.Entity<AuditEntry>(e =>
        {
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.OutletId, x.Id });
            e.HasIndex(x => new { x.UserId, x.Id });
            e.Property(x => x.User).HasMaxLength(100);
            e.Property(x => x.Role).HasMaxLength(20);
            e.Property(x => x.Action).HasMaxLength(200);
            e.Property(x => x.Method).HasMaxLength(10);
            e.Property(x => x.Path).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(300);
            e.Property(x => x.Ip).HasMaxLength(45);
        });
        b.Entity<FranchiseAgreement>(e =>
        {
            e.HasKey(x => x.OutletId);
            e.HasOne<Outlet>().WithOne().HasForeignKey<FranchiseAgreement>(x => x.OutletId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.FranchiseeName).HasMaxLength(120);
            foreach (var p in new[] { "RoyaltyRate", "MarketingRate", "FeeTaxRate" }) e.Property(p).HasPrecision(6, 4);
            e.Property(x => x.MonthlyFee).HasPrecision(12, 2);
        });
        b.Entity<RoyaltyStatement>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Month }).IsUnique();
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.PaymentReference).HasMaxLength(80);
            foreach (var p in new[] { "RoyaltyRate", "MarketingRate", "FeeTaxRate" }) e.Property(p).HasPrecision(6, 4);
            foreach (var p in new[] { "NetSales", "Royalty", "Marketing", "Fee", "Tax", "Total" }) e.Property(p).HasPrecision(14, 2);
        });
        b.Entity<Discount>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            foreach (var p in new[] { "Value", "MinSpend", "MaxAmount" }) e.Property(p).HasPrecision(12, 2);
        });
        b.Entity<Kitchen>(e => { e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.City).HasMaxLength(60); e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Prefix).HasMaxLength(4); });
        b.Entity<KitchenStock>(e => { e.HasKey(x => new { x.KitchenId, x.IngredientId }); e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.UnitCost).HasPrecision(12, 4);
            e.HasOne<Kitchen>().WithMany().HasForeignKey(x => x.KitchenId); });
        b.Entity<PrepRecipe>(e => { e.HasIndex(x => x.IngredientId).IsUnique(); e.Property(x => x.BatchYield).HasPrecision(12, 3); e.Property(x => x.Method).HasMaxLength(1000); });
        b.Entity<PrepRecipeLine>(e => { e.Property(x => x.Quantity).HasPrecision(12, 3); });
        b.Entity<KitchenBatch>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.KitchenId, x.IngredientId, x.Status }); e.Property(x => x.Code).HasMaxLength(24);
            e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.Remaining).HasPrecision(12, 3); e.Property(x => x.UnitCost).HasPrecision(12, 4);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10); e.Property(x => x.Note).HasMaxLength(200);
            e.HasOne<Kitchen>().WithMany().HasForeignKey(x => x.KitchenId); });
        b.Entity<KitchenDelivery>(e => { e.HasIndex(x => new { x.OutletId, x.Status }); e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10); e.Property(x => x.Note).HasMaxLength(200);
            e.HasOne<Kitchen>().WithMany().HasForeignKey(x => x.KitchenId); e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<KitchenDeliveryLine>(e => { e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.ReceivedQuantity).HasPrecision(12, 3);
            e.Property(x => x.UnitCost).HasPrecision(12, 4); e.Property(x => x.BatchCode).HasMaxLength(24); e.HasIndex(x => x.BatchId); });
        b.Entity<KitchenGoodsIn>(e => { e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.UnitCost).HasPrecision(12, 4); e.Property(x => x.Supplier).HasMaxLength(80);
            e.HasOne<Kitchen>().WithMany().HasForeignKey(x => x.KitchenId); });
        b.Entity<GiftCardPurchase>(e =>
        {
            e.HasIndex(x => x.OrderId).IsUnique();
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.BuyerName).HasMaxLength(80);
            e.Property(x => x.BuyerPhone).HasMaxLength(15);
            e.Property(x => x.RecipientName).HasMaxLength(80);
            e.Property(x => x.RecipientPhone).HasMaxLength(15);
            e.Property(x => x.Message).HasMaxLength(200);
        });
        b.Entity<Customer>(e =>
        {
            e.HasIndex(x => new { x.CountryCode, x.Phone }).IsUnique();
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Phone).HasMaxLength(15);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<LoyaltyEntry>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(60);
            e.HasIndex(x => x.CustomerId);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TableTab>(e =>
        {
            // One open tab per table.
            e.HasIndex(x => x.TableId).IsUnique().HasFilter("\"Status\" = 'Open'");
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.HasOne<DiningTable>().WithMany().HasForeignKey(x => x.TableId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AppUser>(e =>
        {
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(64);
            e.HasIndex(x => x.KeyHash).IsUnique().HasFilter("\"KeyHash\" IS NOT NULL");
            e.Property(x => x.KeyHash).HasMaxLength(64);
            e.Property(x => x.KeyHint).HasMaxLength(4);
            e.Property(x => x.Role).HasMaxLength(20);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Payment>(e =>
        {
            e.HasIndex(x => x.PublicId).IsUnique();
            e.HasIndex(x => x.ProviderReference);
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Method).HasMaxLength(20);
        });
        b.Entity<Invoice>(e =>
        {
            // The billing server counts for itself, so its numbers may start again next to this app's own.
            e.HasIndex(x => new { x.OutletId, x.FiscalYear, x.Sequence }).IsUnique().HasFilter("\"BillingId\" IS NULL");
            e.HasIndex(x => new { x.OutletId, x.BillingId }).IsUnique().HasFilter("\"BillingId\" IS NOT NULL");
            e.HasIndex(x => new { x.OutletId, x.Number }).IsUnique();
            // One live invoice per order; a cancelled one can be replaced by a new number.
            e.HasIndex(x => x.OrderId).IsUnique().HasFilter("\"Status\" = 'Issued'");
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Number).HasMaxLength(24);
            e.Property(x => x.IssuedByName).HasMaxLength(80);
            e.Property(x => x.LastPrintedBy).HasMaxLength(80);
            e.Property(x => x.PaymentMethod).HasMaxLength(20);
            e.Property(x => x.FiscalYear).HasMaxLength(10);
            e.Property(x => x.Currency).HasMaxLength(3);
            foreach (var p in new[] { "Taxable", "Tax", "Total", "CancelledTotal", "CancelledTax" }) e.Property(p).HasPrecision(12, 2);
        });
        b.Entity<TaxSync>(e =>
        {
            // Each bill, return and cancellation is queued once.
            e.HasIndex(x => new { x.InvoiceId, x.Kind }).IsUnique().HasFilter("\"RefundId\" IS NULL");
            e.HasIndex(x => x.RefundId).IsUnique();
            e.HasIndex(x => x.NextAt).HasFilter("\"SentAt\" IS NULL");
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.LastError).HasMaxLength(300);
        });
        b.Entity<CreditAccount>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Phone }).IsUnique();
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Phone).HasMaxLength(15);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Limit).HasPrecision(12, 2);
            e.Property(x => x.Balance).HasPrecision(12, 2);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<CreditEntry>(e =>
        {
            e.HasIndex(x => new { x.AccountId, x.Id });
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => new { x.OutletId, x.At });
            e.HasOne<CreditAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Method).HasMaxLength(20);
            e.Property(x => x.Reference).HasMaxLength(40);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.BalanceAfter).HasPrecision(12, 2);
        });
        b.Entity<Outlet>(e => { e.Property(x => x.FoodLicence).HasMaxLength(60); e.Property(x => x.HotelCheckIn).HasMaxLength(5); e.Property(x => x.HotelCheckOut).HasMaxLength(5); e.Property(x => x.HotelConsent).HasDefaultValue(true); e.Property(x => x.HotelTerms).HasMaxLength(1000); });
        b.Entity<HotelService>(e => { e.HasIndex(x => new { x.OutletId, x.Name }).IsUnique(); e.Property(x => x.Name).HasMaxLength(60); e.Property(x => x.Description).HasMaxLength(600);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10); e.Property(x => x.Per).HasConversion<string>().HasMaxLength(10); e.Property(x => x.Price).HasPrecision(12, 2);
            e.Property(x => x.Times).HasMaxLength(100); e.Property(x => x.Partner).HasMaxLength(80); e.Property(x => x.LicenceNo).HasMaxLength(40);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<HotelBooking>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.OutletId, x.Status, x.StartAt });
            e.HasOne<HotelService>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<RoomType>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Stay>().WithMany().HasForeignKey(x => x.StayId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StayEntry>().WithMany().HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10); e.Property(x => x.Code).HasMaxLength(16);
            e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Phone).HasMaxLength(20); e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.Note).HasMaxLength(300); e.Property(x => x.Reason).HasMaxLength(200);
            e.Property(x => x.UnitPrice).HasPrecision(12, 2); e.Property(x => x.Amount).HasPrecision(12, 2);
        });
        b.Entity<RoomType>(e => { e.HasIndex(x => new { x.OutletId, x.Name }).IsUnique(); e.Property(x => x.Name).HasMaxLength(40); e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Rate).HasPrecision(12, 2); e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Room>(e => { e.HasIndex(x => new { x.OutletId, x.Name }).IsUnique(); e.Property(x => x.Name).HasMaxLength(12); e.Property(x => x.Floor).HasMaxLength(20);
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(10); e.Property(x => x.StateNote).HasMaxLength(200);
            e.HasOne<RoomType>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Stay>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Status, x.Arrive });
            e.HasIndex(x => new { x.OutletId, x.Depart });
            // Two desks can't put two parties in one room.
            e.HasIndex(x => x.RoomId).IsUnique().HasFilter("\"Status\" = 'InHouse'").HasDatabaseName("IX_Stays_OnePartyInRoom");
            e.HasOne<RoomType>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.GuestName).HasMaxLength(80); e.Property(x => x.Phone).HasMaxLength(20); e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.Source).HasMaxLength(20); e.Property(x => x.SourceRef).HasMaxLength(40); e.Property(x => x.Meals).HasMaxLength(10);
            e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.Note).HasMaxLength(300); e.Property(x => x.CancelReason).HasMaxLength(200);
            foreach (var p in new[] { "Rate", "ChargesNet", "ChargesTax" }) e.Property(p).HasPrecision(12, 2);
            e.HasMany(x => x.Guests).WithOne().HasForeignKey(x => x.StayId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.StayId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StayGuest>(e =>
        {
            e.HasIndex(x => x.OutletId);
            e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Nationality).HasMaxLength(2); e.Property(x => x.Gender).HasMaxLength(10);
            e.Property(x => x.IdType).HasMaxLength(20); e.Property(x => x.IdNumber).HasMaxLength(40); e.Property(x => x.VisaNumber).HasMaxLength(40);
            e.Property(x => x.Address).HasMaxLength(200); e.Property(x => x.TemporaryAddress).HasMaxLength(200); e.Property(x => x.Phone).HasMaxLength(20);
            foreach (var p in new[] { "ComingFrom", "GoingTo", "Purpose", "GuardianName" }) e.Property(p).HasMaxLength(80);
            e.Property(x => x.GuardianRelation).HasMaxLength(40); e.Property(x => x.GuardianPhone).HasMaxLength(20);
        });
        b.Entity<StayVisitor>(e => { e.HasIndex(x => new { x.OutletId, x.ArrivedAt }); e.HasIndex(x => x.StayId); e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.IdType).HasMaxLength(20); e.Property(x => x.IdNumber).HasMaxLength(40);
            e.HasOne<Stay>().WithMany().HasForeignKey(x => x.StayId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<StayEntry>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.At });
            e.HasIndex(x => x.VoidsId).IsUnique().HasFilter("\"VoidsId\" IS NOT NULL");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Method).HasMaxLength(20); e.Property(x => x.Reference).HasMaxLength(40); e.Property(x => x.Note).HasMaxLength(200);
        });
        b.Entity<Refund>(e =>
        {
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.ProviderRefundId);
            e.HasIndex(x => new { x.OutletId, x.CreditNoteNumber }).IsUnique().HasFilter("\"CreditNoteNumber\" IS NOT NULL");
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Method).HasMaxLength(20);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.CreditNoteNumber).HasMaxLength(24);
            e.Property(x => x.CreditNoteFor).HasMaxLength(24);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.CreditNoteTotal).HasPrecision(12, 2);
            e.Property(x => x.CreditNoteTax).HasPrecision(12, 2);
        });
        b.Entity<RotaShift>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Date });
            e.HasIndex(x => new { x.StaffId, x.Date });
            e.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Note).HasMaxLength(120);
        });
        b.Entity<InvoiceSeries>(e =>
        {
            e.HasKey(x => new { x.OutletId, x.FiscalYear });
            e.Property(x => x.FiscalYear).HasMaxLength(10);
        });
        b.Entity<OrderLine>().Property(x => x.UnitPrice).HasPrecision(12, 2);
        b.Entity<Staff>(e =>
        {
            e.Property(x => x.Role).HasConversion<string>();
            e.Property(x => x.HourlyRate).HasPrecision(10, 2);
            e.Property(x => x.MonthlySalary).HasPrecision(12, 2);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Shift>(e =>
        {
            e.Property(x => x.Source).HasMaxLength(10);
            e.Property(x => x.EditNote).HasMaxLength(200);
        });
        b.Entity<PayRun>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Month }).IsUnique();
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PayRunId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PayLine>(e =>
        {
            e.HasIndex(x => new { x.PayRunId, x.StaffId }).IsUnique();
            e.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId).OnDelete(DeleteBehavior.Restrict);
            foreach (var n in new[] { nameof(PayLine.HourlyRate), nameof(PayLine.RegularPay), nameof(PayLine.OvertimePay), nameof(PayLine.Bonus),
                nameof(PayLine.Advance), nameof(PayLine.Gross), nameof(PayLine.EmployeeContributions), nameof(PayLine.EmployerContributions), nameof(PayLine.Net),
                nameof(PayLine.MonthlySalary) })
                e.Property(n).HasPrecision(12, 2);
            e.Property(x => x.RegularHours).HasPrecision(8, 2);
            e.Property(x => x.OvertimeHours).HasPrecision(8, 2);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.PaidMethod).HasMaxLength(20);
        });
        b.Entity<Customer>().Property(x => x.WalletBalance).HasPrecision(12, 2);
        b.Entity<Customer>().Property(x => x.WalletCodeHash).HasMaxLength(64);
        b.Entity<WalletEntry>(e =>
        {
            e.HasIndex(x => x.CustomerId);
            e.HasIndex(x => x.OrderId);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.BalanceAfter).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Method).HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(200);
        });
        b.Entity<Customer>().HasIndex(x => x.StopToken).IsUnique();
        b.Entity<Customer>().Property(x => x.StopToken).HasMaxLength(32);
        b.Entity<GiftCard>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(19);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.SoldBy).HasMaxLength(80);
            e.Property(x => x.PaymentMethod).HasMaxLength(20);
            e.Property(x => x.BuyerName).HasMaxLength(80);
            e.Property(x => x.RecipientName).HasMaxLength(80);
            e.Property(x => x.RecipientPhone).HasMaxLength(15);
            e.Property(x => x.Message).HasMaxLength(200);
            e.Property(x => x.Value).HasPrecision(12, 2);
            e.Property(x => x.Balance).HasPrecision(12, 2);
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.GiftCardId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<GiftCardEntry>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Method).HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(200);
            e.HasIndex(x => x.OrderId);
        });
        b.Entity<Campaign>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Text).HasMaxLength(320);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        });
        b.Entity<CampaignMessage>(e =>
        {
            e.HasIndex(x => new { x.CampaignId, x.CustomerId }).IsUnique();
            e.HasIndex(x => x.Sent);
            e.Property(x => x.Text).HasMaxLength(900);
            e.Property(x => x.Error).HasMaxLength(300);
        });
        b.Entity<FranchiseLead>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.City).HasMaxLength(60);
            e.Property(x => x.Area).HasMaxLength(80);
            e.Property(x => x.Investment).HasMaxLength(60);
            e.Property(x => x.Experience).HasMaxLength(500);
            e.Property(x => x.Message).HasMaxLength(1000);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Stage).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.LostReason).HasMaxLength(200);
            e.Property(x => x.NextStep).HasMaxLength(200);
            e.Property(x => x.CompanyName).HasMaxLength(120);
            e.Property(x => x.FeeReference).HasMaxLength(80);
            e.Property(x => x.FranchiseFee).HasPrecision(12, 2);
            e.Property(x => x.RoyaltyRate).HasPrecision(5, 4);
            e.Property(x => x.MarketingRate).HasPrecision(5, 4);
            e.Property(x => x.MonthlyFee).HasPrecision(12, 2);
            e.HasIndex(x => x.Stage);
            e.HasIndex(x => x.OutletId).IsUnique();
            e.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FranchiseLeadEvent>(e => { e.Property(x => x.Kind).HasMaxLength(10); e.Property(x => x.Text).HasMaxLength(1000); });
        b.Entity<TrainingCourse>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(100);
            e.Property(x => x.Summary).HasMaxLength(300);
            e.Property(x => x.Roles).HasMaxLength(60);
            e.Property(x => x.CountryCode).HasMaxLength(2);
        });
        b.Entity<TrainingResult>(e => { e.HasIndex(x => new { x.UserId, x.CourseId }); e.HasIndex(x => x.OutletId); });
        b.Entity<Equipment>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Kind).HasMaxLength(30);
            e.Property(x => x.Make).HasMaxLength(60);
            e.Property(x => x.Model).HasMaxLength(60);
            e.Property(x => x.SerialNumber).HasMaxLength(60);
            e.Property(x => x.ServiceContact).HasMaxLength(120);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.QrToken).HasMaxLength(40);
            e.HasIndex(x => x.OutletId);
            e.HasIndex(x => x.QrToken).IsUnique();
        });
        b.Entity<ShiftSwap>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Note).HasMaxLength(200);
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasIndex(x => x.RotaShiftId);
            e.HasOne<RotaShift>().WithMany().HasForeignKey(x => x.RotaShiftId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TempSensor>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Kind).HasMaxLength(10);
            e.Property(x => x.MinC).HasPrecision(5, 1);
            e.Property(x => x.MaxC).HasPrecision(5, 1);
            e.Property(x => x.DeviceKeyHash).HasMaxLength(64);
            e.HasIndex(x => x.OutletId);
            e.HasIndex(x => x.DeviceKeyHash).IsUnique();
        });
        b.Entity<TempReading>(e =>
        {
            e.Property(x => x.Celsius).HasPrecision(5, 1);
            e.Property(x => x.Source).HasMaxLength(6);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.SensorId, x.At });
            e.HasIndex(x => new { x.OutletId, x.At });
            e.HasOne<TempSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<EquipmentJob>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.FixNote).HasMaxLength(500);
            e.Property(x => x.Vendor).HasMaxLength(80);
            e.Property(x => x.PaidWith).HasMaxLength(10);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Cost).HasPrecision(12, 2);
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasIndex(x => x.EquipmentId);
        });
        b.Entity<CateringOrder>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.OutletId, x.EventDate });
            e.Property(x => x.Code).HasMaxLength(12);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.CustomerName).HasMaxLength(80);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.Company).HasMaxLength(120);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.CancelReason).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            foreach (var p in new[] { "DiscountPercent", "DeliveryFee", "Subtotal", "Tax", "Total", "DepositDue", "Paid" }) e.Property(p).HasPrecision(12, 2);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CateringOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.CateringOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CateringLine>(e => { e.Property(x => x.Name).HasMaxLength(100); e.Property(x => x.UnitPrice).HasPrecision(12, 2); });
        b.Entity<CateringPayment>(e => { e.Property(x => x.Amount).HasPrecision(12, 2); e.Property(x => x.Method).HasMaxLength(20); e.Property(x => x.Reference).HasMaxLength(80); });
        b.Entity<Setting>(e => { e.HasKey(x => new { x.Key, x.Scope }); e.Property(x => x.Key).HasMaxLength(60); e.Property(x => x.Scope).HasMaxLength(2);
            e.Property(x => x.Value).HasMaxLength(500); });
        b.Entity<Complaint>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasIndex(x => x.OrderId);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Code).HasMaxLength(16); e.Property(x => x.Name).HasMaxLength(80); e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Channel).HasMaxLength(10); e.Property(x => x.Category).HasMaxLength(30); e.Property(x => x.Details).HasMaxLength(2000);
            e.Property(x => x.Resolution).HasMaxLength(1000); e.Property(x => x.Remedy).HasMaxLength(15); e.Property(x => x.RemedyAmount).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Notes).WithOne().HasForeignKey(x => x.ComplaintId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ComplaintNote>(e => { e.Property(x => x.Text).HasMaxLength(1000); e.Property(x => x.Author).HasMaxLength(80); });
        b.Entity<RtcProduct>(e =>
        {
            e.HasIndex(x => x.Sku).IsUnique();
            e.HasIndex(x => x.IngredientId).IsUnique();
            e.HasIndex(x => x.MenuItemId).IsUnique();
            e.Property(x => x.Sku).HasMaxLength(20);
            e.Property(x => x.NetQuantity).HasMaxLength(30);
            e.Property(x => x.Description).HasMaxLength(300);
            e.Property(x => x.IngredientsText).HasMaxLength(1000);
            e.Property(x => x.Allergens).HasMaxLength(200);
            e.Property(x => x.Storage).HasMaxLength(200);
            e.Property(x => x.CookingSteps).HasMaxLength(2000);
        });
    
        // Each module's tables live in its own schema (selling.Orders, menu.MenuItems, ...). See Modules/ModuleMap.cs.
        foreach (var et in b.Model.GetEntityTypes())
            if (!et.IsOwned() && ModuleMap.Owner.TryGetValue(et.ClrType.Name, out var module))
                et.SetSchema(ModuleMap.Schemas[module]);
    }
}
