namespace Backend.Services.Webhooks;

/// <summary>
/// Configuration for the portal's webhook integration with the CRM.
/// Bound from the "Webhooks" section of IConfiguration.
///
/// Secrets MUST come from environment variables (or AWS Secrets Manager in prod
/// per ADR-002) — never the committed appsettings.json.
/// </summary>
public sealed class WebhookOptions
{
    public const string SectionName = "Webhooks";

    /// <summary>Inbound webhook configuration (CRM -&gt; Portal).</summary>
    public InboundCrmOptions Inbound { get; set; } = new();

    /// <summary>Outbound webhook configuration (Portal -&gt; CRM status echo).</summary>
    public OutboundCrmOptions OutboundToCrm { get; set; } = new();

    /// <summary>
    /// Outbound webhook configuration (Portal -&gt; Operations on Approved). Empty
    /// in v1 because the operations endpoint URL has not yet been provided.
    /// When operations comes online, set BaseUrl + Secret and the emitter
    /// activates automatically.
    /// </summary>
    public OutboundOperationsOptions OutboundToOperations { get; set; } = new();
}

public sealed class InboundCrmOptions
{
    /// <summary>Shared secret used to verify HMAC signatures from the CRM.</summary>
    public string Secret { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Secret);
}

public sealed class OutboundCrmOptions
{
    /// <summary>Base URL of the CRM's webhook intake (e.g. https://crm.ok-energygroup.de).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Path on the CRM that handles status echoes. Defaults to /api/webhooks/portal-status-update.</summary>
    public string Path { get; set; } = "/api/webhooks/portal-status-update";

    /// <summary>Shared secret used to sign HMAC for outbound calls.</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>HTTP timeout for a single attempt, in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>Maximum retry attempts on transient failure.</summary>
    public int MaxAttempts { get; set; } = 3;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Secret);
}

public sealed class OutboundOperationsOptions
{
    public string BaseUrl { get; set; } = string.Empty;
    public string Path { get; set; } = "/integrations/portal/customer-onboarded";
    public string Secret { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;
    public int MaxAttempts { get; set; } = 3;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Secret);
}
