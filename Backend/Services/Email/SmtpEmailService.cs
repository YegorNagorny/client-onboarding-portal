using Backend.Models;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Backend.Services.Email;

/// <summary>
/// MailKit-backed SMTP email service. Selected at startup when SmtpOptions.IsConfigured
/// is true. STARTTLS by default; falls back to SSL-on-connect when UseStartTls is false
/// and the port is 465.
/// </summary>
public sealed class SmtpEmailService : IEmailService
{
    private readonly ILogger<SmtpEmailService> _logger;
    private readonly SmtpOptions _smtp;
    private readonly EmailNotificationOptions _notifications;

    public SmtpEmailService(
        ILogger<SmtpEmailService> logger,
        IOptions<SmtpOptions> smtp,
        IOptions<EmailNotificationOptions> notifications)
    {
        _logger = logger;
        _smtp = smtp.Value;
        _notifications = notifications.Value;
    }

    public Task SendCustomerConfirmationAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, html, text) = EmailTemplates.Confirmation(customer, _notifications.PortalUrl);
        return SendAsync(new[] { customer.Email }, subject, html, text, cancellationToken);
    }

    public Task SendAdminNotificationAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        if (_notifications.AdminRecipients.Count == 0)
        {
            _logger.LogWarning(
                "No EmailNotifications:AdminRecipients configured — admin notification for {CustomerId} dropped.",
                customer.Id);
            return Task.CompletedTask;
        }

        var (subject, html, text) = EmailTemplates.AdminNotification(customer, _notifications.PortalUrl);
        return SendAsync(_notifications.AdminRecipients, subject, html, text, cancellationToken);
    }

    public Task SendApprovalAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, html, text) = EmailTemplates.Approval(customer, _notifications.PortalUrl);
        return SendAsync(new[] { customer.Email }, subject, html, text, cancellationToken);
    }

    public Task SendRejectionAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var (subject, html, text) = EmailTemplates.Rejection(customer, _notifications.PortalUrl);
        return SendAsync(new[] { customer.Email }, subject, html, text, cancellationToken);
    }

    private async Task SendAsync(
        IEnumerable<string> recipients,
        string subject,
        string htmlBody,
        string textBody,
        CancellationToken cancellationToken)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_smtp.FromName, _smtp.FromAddress));
        foreach (var recipient in recipients)
        {
            if (string.IsNullOrWhiteSpace(recipient))
            {
                continue;
            }
            message.To.Add(MailboxAddress.Parse(recipient));
        }

        if (message.To.Count == 0)
        {
            _logger.LogWarning("Email send aborted: no valid recipients. Subject={Subject}", subject);
            return;
        }

        message.Subject = subject;

        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = htmlBody,
            TextBody = textBody
        };
        message.Body = bodyBuilder.ToMessageBody();

        using var client = new SmtpClient();

        var socketOptions = _smtp.UseStartTls
            ? SecureSocketOptions.StartTls
            : (_smtp.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.Auto);

        await client.ConnectAsync(_smtp.Host!, _smtp.Port, socketOptions, cancellationToken);

        if (!string.IsNullOrEmpty(_smtp.Username))
        {
            await client.AuthenticateAsync(_smtp.Username, _smtp.Password, cancellationToken);
        }

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);

        _logger.LogInformation(
            "Email sent. To={To} Subject={Subject}",
            string.Join(",", message.To.Select(a => a.ToString())),
            subject);
    }
}
