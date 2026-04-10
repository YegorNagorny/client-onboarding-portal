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

    // Navigation property
    public List<SupplyLocation> SupplyLocations { get; set; } = new();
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
