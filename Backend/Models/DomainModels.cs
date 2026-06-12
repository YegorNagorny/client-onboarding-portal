namespace Backend.Models;

public enum RegistrationStatus
{
    Pending,
    UnderReview,
    Approved,
    Rejected
}

public enum ConsumptionType
{
    Office,
    Industry,
    Logistics,
    Retail,
    Other
}

public class Customer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CompanyName { get; set; } = string.Empty;
    public string CommercialRegister { get; set; } = string.Empty;
    public string VatId { get; set; } = string.Empty;
    public string ContactPerson { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Iban { get; set; } = string.Empty;
    public string Country { get; set; } = "Deutschland";
    public string TaxNumber { get; set; } = string.Empty;
    public string? ContractualNotes { get; set; }
    public string? ContractPdfPath { get; set; }

    public RegistrationStatus Status { get; set; } = RegistrationStatus.Pending;
    public string? RejectionReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Cross-reference into the CRM. Populated when this Customer was pre-created
    // from a CRM-deal-won webhook (ADR-002 Scenario A); null when the customer
    // arrived via the self-service wizard directly.
    public string? CrmCustomerId { get; set; }
    public string? CrmDealId { get; set; }

    // Navigation property
    public List<SupplyLocation> SupplyLocations { get; set; } = new();
}

/// <summary>
/// Webhook idempotency record. One row per (Source, ExternalId) pair; the
/// receiver consults this table before processing a payload and short-circuits
/// with action="duplicate" if the same External ID has already been delivered.
///
/// Source values: "crm" (incoming from the CRM); reserved for future
/// "operations" if we ever accept inbound webhooks from operations.
/// </summary>
public class WebhookDelivery
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Source { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;
    public string PayloadHash { get; set; } = string.Empty;
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = string.Empty;     // "inserted" | "updated" | "duplicate"
    public string? Notes { get; set; }
}

public class SupplyLocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    
    public string LocationName { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string HouseNumber { get; set; } = string.Empty;
    public string ZipCode { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Notes { get; set; }
    public string MaloId { get; set; } = string.Empty; // 11 digits
    
    public ConsumptionType ConsumptionType { get; set; }
    public int AnnualConsumptionKwh { get; set; }
    public string MeterNumber { get; set; } = string.Empty;

    // Navigation property
    public Customer? Customer { get; set; }
}
