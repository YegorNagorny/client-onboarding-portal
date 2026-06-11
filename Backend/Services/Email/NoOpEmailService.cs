using Backend.Models;
using Microsoft.Extensions.Options;

namespace Backend.Services.Email;

/// <summary>
/// Email service that logs what it would have sent instead of touching the
/// network. Selected automatically when SMTP is not configured (i.e. dev) so
/// `npm run dev` and unit tests keep working without an SMTP server.
/// </summary>
public sealed class NoOpEmailService : IEmailService
{
    private readonly ILogger<NoOpEmailService> _logger;
    private readonly EmailNotificationOptions _notifications;

    public NoOpEmailService(
        ILogger<NoOpEmailService> logger,
        IOptions<EmailNotificationOptions> notifications)
    {
        _logger = logger;
        _notifications = notifications.Value;
    }

    public Task SendCustomerConfirmationAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, _, _) = EmailTemplates.Confirmation(customer, _notifications.PortalUrl);
        _logger.LogInformation(
            "[NoOpEmail] Customer confirmation would be sent. To={Email} Subject={Subject}",
            customer.Email, subject);
        return Task.CompletedTask;
    }

    public Task SendAdminNotificationAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, _, _) = EmailTemplates.AdminNotification(customer, _notifications.PortalUrl);
        _logger.LogInformation(
            "[NoOpEmail] Admin notification would be sent. To={Recipients} Subject={Subject}",
            string.Join(",", _notifications.AdminRecipients), subject);
        return Task.CompletedTask;
    }

    public Task SendApprovalAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, _, _) = EmailTemplates.Approval(customer, _notifications.PortalUrl);
        _logger.LogInformation(
            "[NoOpEmail] Approval email would be sent. To={Email} Subject={Subject}",
            customer.Email, subject);
        return Task.CompletedTask;
    }

    public Task SendRejectionAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, _, _) = EmailTemplates.Rejection(customer, _notifications.PortalUrl);
        _logger.LogInformation(
            "[NoOpEmail] Rejection email would be sent. To={Email} Subject={Subject}",
            customer.Email, subject);
        return Task.CompletedTask;
    }
}
