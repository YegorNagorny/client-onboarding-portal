using System.Net;
using System.Text;
using System.Text.Json;
using Backend.Models;
using Microsoft.Extensions.Options;

namespace Backend.Services.Webhooks;

/// <summary>
/// HTTP-based webhook emitter. Uses HttpClient (injected as IHttpClientFactory)
/// with explicit retries for transient failures (5xx / network errors).
/// </summary>
public sealed class WebhookEmitter : IWebhookEmitter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly WebhookOptions _options;
    private readonly ILogger<WebhookEmitter> _logger;
    private readonly TimeProvider _clock;

    public WebhookEmitter(
        IHttpClientFactory httpClientFactory,
        IOptions<WebhookOptions> options,
        ILogger<WebhookEmitter> logger,
        TimeProvider clock)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
        _clock = clock;
    }

    public async Task SendCrmStatusEchoAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        if (!_options.OutboundToCrm.IsConfigured)
        {
            _logger.LogInformation(
                "Skipping CRM status echo — Webhooks:OutboundToCrm not configured. PortalRegistrationId={Id}",
                customer.Id);
            return;
        }

        var payload = new OnboardingStatusPayload
        {
            PortalRegistrationId = customer.Id,
            CrmCustomerId = customer.CrmCustomerId,
            Status = customer.Status.ToString(),
            DecisionAt = DateTime.UtcNow,
            RejectionReason = customer.Status == RegistrationStatus.Rejected ? customer.RejectionReason : null,
        };

        await PostAsync(
            opts: _options.OutboundToCrm.IsConfigured ? FromCrmOptions(_options.OutboundToCrm) : null,
            payload: payload,
            label: "CRM status echo",
            externalReference: customer.Id.ToString(),
            cancellationToken: cancellationToken);
    }

    public async Task SendOperationsOnboardedAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        if (!_options.OutboundToOperations.IsConfigured)
        {
            _logger.LogInformation(
                "Skipping operations onboarded notification — Webhooks:OutboundToOperations not configured. PortalRegistrationId={Id}",
                customer.Id);
            return;
        }

        var payload = new OperationsOnboardedPayload
        {
            PortalRegistrationId = customer.Id,
            CrmCustomerId = customer.CrmCustomerId,
            CompanyName = customer.CompanyName,
            Email = customer.Email,
            ApprovedAt = DateTime.UtcNow,
            SupplyLocationCount = customer.SupplyLocations.Count,
        };

        await PostAsync(
            opts: FromOperationsOptions(_options.OutboundToOperations),
            payload: payload,
            label: "Operations onboarded",
            externalReference: customer.Id.ToString(),
            cancellationToken: cancellationToken);
    }

    private async Task PostAsync<T>(
        EmitterEndpoint? opts,
        T payload,
        string label,
        string externalReference,
        CancellationToken cancellationToken)
    {
        if (opts is null) return;

        var body = JsonSerializer.Serialize(payload, JsonOptions);
        var timestamp = _clock.GetUtcNow().ToUnixTimeSeconds();
        var signature = WebhookSignature.Sign(opts.Secret, timestamp, body);

        var client = _httpClientFactory.CreateClient(nameof(WebhookEmitter));
        client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);

        for (var attempt = 1; attempt <= opts.MaxAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, opts.Url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation(WebhookSignature.TimestampHeader, timestamp.ToString());
            request.Headers.TryAddWithoutValidation(WebhookSignature.SignatureHeader, $"sha256={signature}");

            try
            {
                using var response = await client.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation(
                        "{Label} delivered. Reference={Ref} Attempt={Attempt} Status={Status}",
                        label, externalReference, attempt, (int)response.StatusCode);
                    return;
                }

                // 4xx other than 429: do not retry — the receiver is telling us
                // the request is malformed. Log loudly and stop.
                if (response.StatusCode != (HttpStatusCode)429 &&
                    (int)response.StatusCode >= 400 && (int)response.StatusCode < 500)
                {
                    var body4xx = await response.Content.ReadAsStringAsync(cancellationToken);
                    _logger.LogError(
                        "{Label} rejected by receiver (4xx). Reference={Ref} Status={Status} Body={Body}",
                        label, externalReference, (int)response.StatusCode, body4xx);
                    return;
                }

                _logger.LogWarning(
                    "{Label} attempt {Attempt}/{Max} failed. Reference={Ref} Status={Status}",
                    label, attempt, opts.MaxAttempts, externalReference, (int)response.StatusCode);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogWarning(ex,
                    "{Label} attempt {Attempt}/{Max} transport failure. Reference={Ref}",
                    label, attempt, opts.MaxAttempts, externalReference);
            }

            if (attempt < opts.MaxAttempts)
            {
                // Exponential backoff: 1s, 2s, 4s ...
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));
                await Task.Delay(delay, cancellationToken);
            }
        }

        _logger.LogError(
            "{Label} exhausted retries ({Max}). Reference={Ref} — webhook NOT delivered.",
            label, opts.MaxAttempts, externalReference);
    }

    private static EmitterEndpoint FromCrmOptions(OutboundCrmOptions o) => new(
        Url: CombineUrl(o.BaseUrl, o.Path),
        Secret: o.Secret,
        TimeoutSeconds: o.TimeoutSeconds,
        MaxAttempts: o.MaxAttempts);

    private static EmitterEndpoint FromOperationsOptions(OutboundOperationsOptions o) => new(
        Url: CombineUrl(o.BaseUrl, o.Path),
        Secret: o.Secret,
        TimeoutSeconds: o.TimeoutSeconds,
        MaxAttempts: o.MaxAttempts);

    private static string CombineUrl(string baseUrl, string path)
    {
        var trimmedBase = baseUrl.TrimEnd('/');
        var trimmedPath = path.StartsWith('/') ? path : "/" + path;
        return trimmedBase + trimmedPath;
    }

    private sealed record EmitterEndpoint(string Url, string Secret, int TimeoutSeconds, int MaxAttempts);
}
