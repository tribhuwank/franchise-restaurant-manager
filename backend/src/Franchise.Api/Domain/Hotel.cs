namespace Franchise.Api.Domain;

/// <summary>A kind of room the hotel sells, with its price for a night. Prices include VAT, like the menu's.</summary>
public class RoomType
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    /// <summary>The most adults and children who can sleep in one.</summary>
    public int Sleeps { get; set; }
    public decimal Rate { get; set; }
    public string? Note { get; set; }
    public bool Active { get; set; } = true;
}

public enum RoomState
{
    Clean,
    /// <summary>Needs cleaning. Set by itself when guests check out.</summary>
    Dirty,
    /// <summary>Can't be sold: a repair, painting...</summary>
    OutOfOrder
}

public class Room
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public int TypeId { get; set; }
    public required string Name { get; set; }
    public string? Floor { get; set; }
    public RoomState State { get; set; }
    public string? StateNote { get; set; }
    public DateTimeOffset? StateAt { get; set; }
    public bool Active { get; set; } = true;
}

public enum StayStatus { Booked, InHouse, CheckedOut, Cancelled, NoShow }

/// <summary>One room for one party: booked, then checked in, then checked out with one bill.</summary>
public class Stay
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    /// <summary>A bill for someone without a room, who booked a hall, a trip or a massage. It has no nights, and holds no room.</summary>
    public bool Visit { get; set; }
    /// <summary>What was booked, which sets the price. The room given can be of another type (an upgrade). Null only for a <see cref="Visit"/>.</summary>
    public int? TypeId { get; set; }
    public int? RoomId { get; set; }
    public StayStatus Status { get; set; }
    /// <summary>First night, and the morning they leave, in the hotel's own time.</summary>
    public DateOnly Arrive { get; set; }
    public DateOnly Depart { get; set; }
    public int Adults { get; set; }
    public int Children { get; set; }
    /// <summary>Who booked.</summary>
    public required string GuestName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    /// <summary>Walk-in, Phone, Booking.com...</summary>
    public required string Source { get; set; }
    /// <summary>The booking site's own number.</summary>
    public string? SourceRef { get; set; }
    /// <summary>Meals in the price: None, Breakfast, HalfBoard, FullBoard.</summary>
    public required string Meals { get; set; }
    /// <summary>For a night, VAT included. Copied from the room type when booked, so later price changes don't touch it.</summary>
    public decimal Rate { get; set; }
    public required string Currency { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTimeOffset? CheckedInAt { get; set; }
    public DateTimeOffset? CheckedOutAt { get; set; }
    /// <summary>When staff confirmed that each adult sharing the room has signed the consent form (notice of 26 Mangsir 2083).</summary>
    public DateTimeOffset? ConsentAt { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>The bill made at check-out (an order of kind StayBill), and the part of it that is rooms and extras, not food.</summary>
    public int? BillOrderId { get; set; }
    public decimal ChargesNet { get; set; }
    public decimal ChargesTax { get; set; }
    public List<StayGuest> Guests { get; set; } = [];
    public List<StayEntry> Entries { get; set; } = [];
}

/// <summary>One person in the guest register. Hotels in Nepal must record every guest, with an identity document.</summary>
public class StayGuest
{
    public int Id { get; set; }
    public int StayId { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    /// <summary>Two-letter country code.</summary>
    public required string Nationality { get; set; }
    public string? Gender { get; set; }
    public DateOnly? BirthDate { get; set; }
    /// <summary>Under 18.</summary>
    public bool Minor { get; set; }
    public required string IdType { get; set; }
    public required string IdNumber { get; set; }
    public string? VisaNumber { get; set; }
    public DateOnly? VisaExpires { get; set; }
    /// <summary>Permanent address, and where they are staying otherwise if it's different.</summary>
    public string? Address { get; set; }
    public string? TemporaryAddress { get; set; }
    public string? Phone { get; set; }
    public string? ComingFrom { get; set; }
    public string? GoingTo { get; set; }
    public string? Purpose { get; set; }
    /// <summary>For a guest under 18: who the adult is, and how staff can reach them.</summary>
    public string? GuardianName { get; set; }
    public string? GuardianRelation { get; set; }
    public string? GuardianPhone { get; set; }
    /// <summary>A child without an adult in the room: staff phoned the parent or guardian, who agreed.</summary>
    public bool GuardianAgreed { get; set; }
    /// <summary>When staff entered this foreign guest in the immigration department's system (FNMIS).</summary>
    public DateTimeOffset? FnmisAt { get; set; }
    public DateTimeOffset AddedAt { get; set; }
    public int? AddedByUserId { get; set; }
    public DateTimeOffset? ErasedAt { get; set; }
}

/// <summary>Somebody who visited a guest in their room.</summary>
public class StayVisitor
{
    public int Id { get; set; }
    public int StayId { get; set; }
    public int OutletId { get; set; }
    public required string Name { get; set; }
    public required string Phone { get; set; }
    public required string IdType { get; set; }
    public required string IdNumber { get; set; }
    public DateTimeOffset ArrivedAt { get; set; }
    public DateTimeOffset? LeftAt { get; set; }
}

public enum StayEntryKind
{
    /// <summary>The nights, added at check-out.</summary>
    Nights,
    /// <summary>Laundry, airport pickup, an extra bed...</summary>
    Extra,
    Discount,
    /// <summary>A restaurant bill charged to the room.</summary>
    Food,
    FoodRefund,
    CancelCharge,
    Payment,
    /// <summary>Money given back to the guest: an advance returned, or too much paid.</summary>
    PaidBack
}

/// <summary>One line on a guest's bill. Amounts add to (positive) or take from (negative) what's owed. Lines are never changed or deleted.</summary>
public class StayEntry
{
    public long Id { get; set; }
    public int StayId { get; set; }
    public int OutletId { get; set; }
    public StayEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public int Quantity { get; set; } = 1;
    public string? Note { get; set; }
    public int? OrderId { get; set; }
    public int? RefundId { get; set; }
    /// <summary>The line this one takes off again (an extra or discount entered by mistake).</summary>
    public long? VoidsId { get; set; }
    public string? Method { get; set; }
    public string? Reference { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
}

public enum ServiceKind
{
    /// <summary>A sightseeing tour or day trip. Selling one in Nepal needs a travel agency licence.</summary>
    Trip,
    /// <summary>A trek. Needs a trekking agency licence, and a licensed guide for foreign guests.</summary>
    Trek,
    /// <summary>A hall or garden for a wedding, party or meeting.</summary>
    Event,
    /// <summary>Airport pickup, a car with a driver...</summary>
    Transfer,
    /// <summary>Massage, spa, yoga...</summary>
    Wellness,
    Other
}

public enum ServicePer { Person, Booking, Hour }

/// <summary>Something the hotel books for guests besides rooms. Prices include VAT.</summary>
public class HotelService
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public ServiceKind Kind { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public ServicePer Per { get; set; }
    /// <summary>The most people at the same time. Null means no limit.</summary>
    public int? Capacity { get; set; }
    /// <summary>One booking at a time, like a hall or a single car.</summary>
    public bool Exclusive { get; set; }
    /// <summary>How long it takes. For a price by the hour, the guest says how many hours instead.</summary>
    public int Minutes { get; set; }
    /// <summary>When it starts, local time, as "06:00,14:00". Null means any time.</summary>
    public string? Times { get; set; }
    /// <summary>How many hours ahead guests must ask for it on the website.</summary>
    public int NoticeHours { get; set; }
    /// <summary>Shown on the website.</summary>
    public bool Online { get; set; }
    public bool Active { get; set; } = true;
    /// <summary>A licensed agency that runs it. The guest pays them, so it never goes on the hotel's bill.</summary>
    public string? Partner { get; set; }
    /// <summary>The travel or trekking licence it's sold under: the partner's, or the hotel's own.</summary>
    public string? LicenceNo { get; set; }
}

public enum HotelBookingStatus
{
    /// <summary>Asked for on the website. Holds nothing until the front desk confirms.</summary>
    Requested,
    Confirmed, Done, Declined, Cancelled, NoShow
}

/// <summary>One service booked for a guest, or a room asked for on the website (which becomes a <see cref="Stay"/> when confirmed).</summary>
public class HotelBooking
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    /// <summary>The private part of the guest's link.</summary>
    public required string Code { get; set; }
    /// <summary>What was booked: a service, or else a type of room for some nights.</summary>
    public int? ServiceId { get; set; }
    public int? TypeId { get; set; }
    public DateOnly? Arrive { get; set; }
    public DateOnly? Depart { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public HotelBookingStatus Status { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    /// <summary>Everyone, or the adults for a room.</summary>
    public int People { get; set; }
    public int Children { get; set; }
    /// <summary>For a service sold by the hour.</summary>
    public int? Hours { get; set; }
    /// <summary>For one person, booking, hour or night, VAT included. Copied when booked, so later price changes don't touch it.</summary>
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public string? Note { get; set; }
    /// <summary>Why it was declined or cancelled. The guest sees it.</summary>
    public string? Reason { get; set; }
    /// <summary>Came in through the website.</summary>
    public bool Web { get; set; }
    /// <summary>The room or bill it's charged to, and the line on that bill.</summary>
    public int? StayId { get; set; }
    public long? EntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
}
