using Backend.Models;

namespace Backend.Services.Webhooks;

/// <summary>
/// Outbound webhook emitter. Fire-and-forget from the controller's perspective;
/// the emitter handles retries and surfaces failures via the structured log
/// stream (the same convention we use for the email service).
///
/// Per ADR-002 the portal sends two outbound webhooks:
///  - status echo back to the CRM whenever an admin approves or rejects;
///  - customer-onboarded notification to operations (deferred in v1).
/// </summary>
public interface IWebhookEmitter
{
    /// <summary>
    /// Send a status echo to the CRM. Silently no-ops if Webhooks:OutboundToCrm
    /// is not configured (e.g. local dev without a CRM running).
    /// </summary>
    Task SendCrmStatusEchoAsync(Customer customer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Send the customer-onboarded notification to operations. Currently no-ops
    /// in every environment because the operations endpoint URL has not yet
    /// been provided by the platform team (ADR-002 Q4 still open).
    /// </summary>
    Task SendOperationsOnboardedAsync(Customer customer, CancellationToken cancellationToken = default);
}
