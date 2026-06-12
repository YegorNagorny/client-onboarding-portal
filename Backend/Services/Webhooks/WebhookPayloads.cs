namespace Backend.Services.Webhooks;

// -- CRM -> Portal: deal won, prefill registration ---------------------------

/// <summary>
/// Payload posted by the CRM when a Deal transitions to "Won".
///
/// The CRM owns the sales master data (company name, billing email, USt-IdNr,
/// expected capacity); the portal uses the payload to pre-create a Customer
/// row in Pending state so the customer can complete the onboarding wizard
/// against an existing record instead of starting from scratch.
///
/// ExternalId is the unique identifier the receiver uses for idempotency —
/// the same Deal ID retried later returns 200 with action="duplicate" and
/// does not insert a second Customer.
/// </summary>
public sealed class CrmDealWonPayload
{
    /// <summary>CRM Deal ID — the idempotency key.</summary>
    public string DealId { get; set; } = string.Empty;

    /// <summary>CRM Customer ID — stored on the portal Customer row for cross-reference.</summary>
    public string CrmCustomerId { get; set; } = string.Empty;

    public string CompanyName { get; set; } = string.Empty;
    public string ContactPerson { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? VatId { get; set; }
    public string? TaxNumber { get; set; }
    public string? CommercialRegister { get; set; }

    /// <summary>Sales estimate; the real per-Standort capacity is captured later in the wizard.</summary>
    public double? ExpectedCapacityKw { get; set; }

    public DateTime WonAt { get; set; }
}

// -- Portal -> CRM: status echo ---------------------------------------------

/// <summary>
/// Payload posted by the portal back to the CRM whenever an admin approves or
/// rejects a registration. The CRM uses it to advance its own customer status
/// without polling.
/// </summary>
public sealed class OnboardingStatusPayload
{
    /// <summary>Portal Customer ID (registration ID).</summary>
    public Guid PortalRegistrationId { get; set; }

    /// <summary>CRM Customer ID, echoed back from the original CRM payload.</summary>
    public string? CrmCustomerId { get; set; }

    /// <summary>"Approved" or "Rejected".</summary>
    public string Status { get; set; } = string.Empty;

    public DateTime DecisionAt { get; set; }

    /// <summary>Free text from the admin when rejecting; empty/null on approve.</summary>
    public string? RejectionReason { get; set; }
}

// -- Portal -> Operations: customer onboarded (deferred) ---------------------

/// <summary>
/// Payload sent to Operations when a registration is Approved AND the customer
/// has uploaded all required documents. Not used in v1 — the operations
/// endpoint URL has not been provided. Kept here so the payload contract is
/// reviewable alongside the others.
/// </summary>
public sealed class OperationsOnboardedPayload
{
    public Guid PortalRegistrationId { get; set; }
    public string? CrmCustomerId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public DateTime ApprovedAt { get; set; }
    public int SupplyLocationCount { get; set; }
}
