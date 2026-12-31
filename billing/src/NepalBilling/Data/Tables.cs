namespace NepalBilling.Data;

/// <summary>The taxpayer this database belongs to. One row: every company has a database of its own.</summary>
public class Company
{
    public int Id { get; set; } = 1;
    public required string Code { get; set; }
    public required string LegalName { get; set; }
    public string? Address { get; set; }
    public required string Pan { get; set; }
    /// <summary>Set while bills are sent to the tax department's billing system (CBMS): bills issued from then on are sent.</summary>
    public DateTimeOffset? CbmsFrom { get; set; }
    public string? CbmsUser { get; set; }
    /// <summary>Encrypted (<see cref="Secrets"/>).</summary>
    public string? CbmsPassword { get; set; }
}

/// <summary>A place that bills. Its code starts its bill numbers, and each branch counts for itself.</summary>
public class Branch
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }
    public bool Active { get; set; } = true;
}

public static class Role
{
    /// <summary>Everything, including people, keys and the tax department's sign-in.</summary>
    public const string Admin = "Admin";
    /// <summary>Makes and prints bills.</summary>
    public const string Biller = "Biller";
    /// <summary>Reads bills and books.</summary>
    public const string Accountant = "Accountant";
    /// <summary>Another program with a key.</summary>
    public const string Software = "Software";
    public static readonly string[] People = [Admin, Biller, Accountant];
}

public class User
{
    public int Id { get; set; }
    public required string Username { get; set; }
    public required string Name { get; set; }
    public required string PasswordHash { get; set; }
    public required string Role { get; set; }
    public bool Active { get; set; } = true;
    /// <summary>Someone else set the password, so it has to be changed first.</summary>
    public bool MustChange { get; set; }
    public int Failed { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}

/// <summary>A signed-in browser. Only a hash of its secret is kept.</summary>
public class Session
{
    public required string Hash { get; set; }
    public int UserId { get; set; }
    public DateTimeOffset Expires { get; set; }
}

/// <summary>Lets another program make bills. Only a hash is kept, so the key is shown once.</summary>
public class ApiKey
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Hash { get; set; }
    /// <summary>The branch it may bill for; null means all.</summary>
    public int? BranchId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public enum BillKind { TaxInvoice, AbbreviatedTaxInvoice }
public enum BillStatus { Issued, Cancelled }

/// <summary>A tax invoice. The database refuses to change or delete it; it can only be cancelled, or have another print counted.</summary>
public class Bill
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BillKind Kind { get; set; }
    public BillStatus Status { get; set; }
    public required string Number { get; set; }
    public required string FiscalYear { get; set; }
    public int Sequence { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    /// <summary>The other program's own number for the sale. A sale has one live bill, so asking twice never bills twice.</summary>
    public required string SaleRef { get; set; }
    /// <summary>A fingerprint of what was asked for, to tell the same request sent twice from a different one.</summary>
    public required string Request { get; set; }
    public required string SellerName { get; set; }
    public string? SellerAddress { get; set; }
    public required string SellerPan { get; set; }
    public string? BuyerName { get; set; }
    public string? BuyerAddress { get; set; }
    public string? BuyerPan { get; set; }
    /// <summary>Off the lines, VAT included.</summary>
    public decimal Discount { get; set; }
    public string? DiscountLabel { get; set; }
    /// <summary>The whole sale after the discount, VAT included. More than <see cref="Total"/> when an earlier, cancelled bill for it had credit notes.</summary>
    public decimal SaleTotal { get; set; }
    public decimal SaleVat { get; set; }
    public decimal Vat { get; set; }
    public decimal Total { get; set; }
    public string? PaymentMethod { get; set; }
    public string? TransactionId { get; set; }
    public required string IssuedBy { get; set; }
    /// <summary>The program or person's sign-in that made it.</summary>
    public required string Source { get; set; }
    public int PrintCount { get; set; } = 1;
    public DateTimeOffset? LastPrintedAt { get; set; }
    public string? LastPrintedBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>What cancelling took back: the bill less its credit notes.</summary>
    public decimal? CancelledTotal { get; set; }
    public decimal? CancelledVat { get; set; }
    public List<BillLine> Lines { get; set; } = [];
    public List<CreditNote> CreditNotes { get; set; } = [];
}

public class BillLine
{
    public int Id { get; set; }
    public int BillId { get; set; }
    public required string Name { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>VAT included, like the menu.</summary>
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
}

public class CreditNote
{
    public int Id { get; set; }
    public int BillId { get; set; }
    public int BranchId { get; set; }
    public required string Number { get; set; }
    public required string FiscalYear { get; set; }
    public int Sequence { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    /// <summary>The other program's own number for the refund, so asking twice never credits twice.</summary>
    public required string RefundRef { get; set; }
    /// <summary>The money given back. Can be more than <see cref="Total"/> when some of it wasn't on the bill, such as a tip.</summary>
    public decimal Refunded { get; set; }
    public decimal Total { get; set; }
    public decimal Vat { get; set; }
    public required string Reason { get; set; }
    public required string IssuedBy { get; set; }
}

/// <summary>The next number of a series: "B" for bills, "C" for credit notes.</summary>
public class Series
{
    public int BranchId { get; set; }
    public required string Kind { get; set; }
    public required string FiscalYear { get; set; }
    public int Next { get; set; } = 1;
}

public enum SendKind { Bill, Return, Cancel }

/// <summary>A bill, sales return or cancelled bill on its way to the tax department.</summary>
public class Sending
{
    public long Id { get; set; }
    public SendKind Kind { get; set; }
    public int BillId { get; set; }
    public int? CreditNoteId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public bool RealTime { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Who did what. Lines are only ever added.</summary>
public class LogEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Who { get; set; }
    public required string What { get; set; }
    public string? Address { get; set; }
}
