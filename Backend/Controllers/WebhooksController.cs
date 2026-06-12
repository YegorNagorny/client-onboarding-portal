using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Backend.Data;
using Backend.Models;
using Backend.Services.Webhooks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Controllers;

/// <summary>
/// Inbound webhook handlers (CRM -&gt; Portal).
/// Outbound webhooks (Portal -&gt; CRM, Portal -&gt; Operations) live in
/// <see cref="Services.Webhooks.WebhookEmitter"/>.
///
/// Per ADR-002 the receiver is **idempotent on ExternalId**: replaying the
/// same Deal ID returns 200 with action="duplicate" and does not mutate
/// existing data. HMAC verification happens before the body is parsed so a
/// malformed-but-unsigned payload is rejected without touching the DB.
/// </summary>
[ApiController]
[Route("api/webhooks")]
public class WebhooksController : ControllerBase
{
    private const string SourceCrm = "crm";

    private readonly AppDbContext _db;
    private readonly WebhookOptions _options;
    private readonly ILogger<WebhooksController> _logger;
    private readonly TimeProvider _clock;

    public WebhooksController(
        AppDbContext db,
        IOptions<WebhookOptions> options,
        ILogger<WebhooksController> logger,
        TimeProvider clock)
    {
        _db = db;
        _options = options.Value;
        _logger = logger;
        _clock = clock;
    }

    [HttpPost("crm-deal-won")]
    public async Task<IActionResult> CrmDealWon(CancellationToken cancellationToken)
    {
        if (!_options.Inbound.IsConfigured)
        {
            _logger.LogWarning("Inbound webhook hit while Webhooks:Inbound:Secret is not configured. Rejecting.");
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Webhook receiver not configured",
                detail: "The portal does not have an inbound webhook secret configured. " +
                        "Set Webhooks__Inbound__Secret on the host.");
        }

        // Read the full body BEFORE binding so HMAC verification covers the
        // exact bytes we will hash. Reading once and rewinding is more robust
        // than using [FromBody] for signed payloads.
        Request.EnableBuffering();
        Request.Body.Position = 0;
        string body;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }

        // Verify signature & timestamp.
        var timestampHeader = Request.Headers[WebhookSignature.TimestampHeader].ToString();
        var signatureHeader = Request.Headers[WebhookSignature.SignatureHeader].ToString();
        if (!WebhookSignature.TryVerify(
                _options.Inbound.Secret,
                timestampHeader,
                signatureHeader,
                body,
                _clock.GetUtcNow(),
                out var reason))
        {
            _logger.LogWarning("Webhook rejected — signature verification failed. Reason={Reason}", reason);
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Webhook signature invalid",
                detail: reason);
        }

        // Parse payload.
        CrmDealWonPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<CrmDealWonPayload>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            });
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Webhook rejected — body is not valid JSON.");
            return BadRequest(new { error = "invalid_json", detail = ex.Message });
        }

        if (payload is null
            || string.IsNullOrWhiteSpace(payload.DealId)
            || string.IsNullOrWhiteSpace(payload.CrmCustomerId)
            || string.IsNullOrWhiteSpace(payload.Email))
        {
            return BadRequest(new
            {
                error = "missing_required_fields",
                detail = "DealId, CrmCustomerId, and Email are required.",
            });
        }

        // Idempotency: lookup by ExternalId (the CRM deal ID).
        var existing = await _db.WebhookDeliveries
            .FirstOrDefaultAsync(w => w.Source == SourceCrm && w.ExternalId == payload.DealId, cancellationToken);
        if (existing is not null)
        {
            _logger.LogInformation(
                "Webhook duplicate. DealId={DealId} PreviouslyProcessedAt={ProcessedAt}",
                payload.DealId, existing.ProcessedAt);
            return Ok(new
            {
                action = "duplicate",
                previouslyProcessedAt = existing.ProcessedAt,
                portalRegistrationId = existing.Notes,
            });
        }

        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

        // Upsert Customer by CrmCustomerId.
        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CrmCustomerId == payload.CrmCustomerId, cancellationToken);

        string action;
        if (customer is null)
        {
            customer = new Customer
            {
                CompanyName = payload.CompanyName.Trim(),
                CommercialRegister = payload.CommercialRegister?.Trim() ?? string.Empty,
                VatId = (payload.VatId ?? string.Empty).Trim().ToUpperInvariant(),
                ContactPerson = payload.ContactPerson?.Trim() ?? string.Empty,
                Email = payload.Email.Trim().ToLowerInvariant(),
                Phone = payload.Phone?.Trim() ?? string.Empty,
                TaxNumber = payload.TaxNumber?.Trim() ?? string.Empty,
                Country = "Deutschland",
                Status = RegistrationStatus.Pending,
                CrmCustomerId = payload.CrmCustomerId,
                CrmDealId = payload.DealId,
                CreatedAt = DateTime.UtcNow,
            };
            _db.Customers.Add(customer);
            action = "inserted";
        }
        else
        {
            // Update the sales-owned fields. The portal-owned fields (Iban,
            // supply locations, contract PDF) are intentionally not touched —
            // the customer fills those in via the wizard.
            customer.CompanyName = payload.CompanyName.Trim();
            customer.CommercialRegister = payload.CommercialRegister?.Trim() ?? customer.CommercialRegister;
            customer.VatId = (payload.VatId ?? customer.VatId).Trim().ToUpperInvariant();
            customer.ContactPerson = payload.ContactPerson?.Trim() ?? customer.ContactPerson;
            customer.Email = payload.Email.Trim().ToLowerInvariant();
            customer.Phone = payload.Phone?.Trim() ?? customer.Phone;
            customer.TaxNumber = payload.TaxNumber?.Trim() ?? customer.TaxNumber;
            customer.CrmDealId = payload.DealId;
            action = "updated";
        }

        _db.WebhookDeliveries.Add(new WebhookDelivery
        {
            Source = SourceCrm,
            ExternalId = payload.DealId,
            PayloadHash = payloadHash,
            ProcessedAt = DateTime.UtcNow,
            Action = action,
            Notes = customer.Id.ToString(),
        });

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Webhook processed. DealId={DealId} CrmCustomerId={CrmCustomerId} PortalCustomerId={PortalId} Action={Action}",
            payload.DealId, payload.CrmCustomerId, customer.Id, action);

        return Ok(new
        {
            action,
            portalRegistrationId = customer.Id,
            status = customer.Status.ToString(),
        });
    }
}
