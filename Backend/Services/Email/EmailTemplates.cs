using System.Net;
using System.Text;
using Backend.Models;

namespace Backend.Services.Email;

/// <summary>
/// Inline HTML email templates. Plain string interpolation deliberately — Razor
/// would be overkill here and these strings need to be reviewable in one place.
///
/// All dynamic values are HTML-encoded to prevent injection from rich
/// company-name or rejection-reason fields.
/// </summary>
internal static class EmailTemplates
{
    private const string Wrapper = """
        <!DOCTYPE html>
        <html><body style="font-family: Arial, Helvetica, sans-serif; color: #1f2937; max-width: 600px; margin: auto; padding: 24px;">
        {0}
        <hr style="margin: 32px 0; border: none; border-top: 1px solid #e5e7eb;">
        <p style="color: #6b7280; font-size: 12px;">
          This message was sent automatically by the OK Energy Group onboarding portal. Please do not reply directly.
        </p>
        </body></html>
        """;

    public static (string subject, string html, string text) Confirmation(Customer c, string portalUrl)
    {
        var subject = $"OK Energy: Registration received — {c.CompanyName}";

        var bodyHtml = $"""
            <h2 style="color: #111827;">Vielen Dank für Ihre Registrierung</h2>
            <p>Hallo {WebUtility.HtmlEncode(c.ContactPerson)},</p>
            <p>wir haben Ihre Registrierung für <strong>{WebUtility.HtmlEncode(c.CompanyName)}</strong> erhalten und prüfen sie nun. Sie erhalten eine weitere E-Mail, sobald die Prüfung abgeschlossen ist.</p>
            <p><strong>Ihre Vorgangsnummer:</strong> {c.Id}</p>
            <p>Bei Rückfragen können Sie diese Vorgangsnummer angeben.</p>
            <p>Mit freundlichen Grüßen,<br>OK Energy Group GmbH</p>
            """;

        var bodyText = $"""
            Vielen Dank für Ihre Registrierung

            Hallo {c.ContactPerson},

            wir haben Ihre Registrierung für {c.CompanyName} erhalten und prüfen sie nun.
            Sie erhalten eine weitere E-Mail, sobald die Prüfung abgeschlossen ist.

            Ihre Vorgangsnummer: {c.Id}

            Mit freundlichen Grüßen,
            OK Energy Group GmbH
            """;

        return (subject, string.Format(Wrapper, bodyHtml), bodyText);
    }

    public static (string subject, string html, string text) AdminNotification(Customer c, string portalUrl)
    {
        var subject = $"[Portal] New registration: {c.CompanyName}";

        var locations = c.SupplyLocations.Count;
        var detailLink = $"{portalUrl}/admin#/registrations/{c.Id}";

        var bodyHtml = $"""
            <h2 style="color: #111827;">New registration submitted</h2>
            <p>A new B2B customer registration has just been submitted in the onboarding portal:</p>
            <table style="border-collapse: collapse; width: 100%;">
              <tr><td style="padding: 4px 8px; color: #6b7280;">Company</td><td style="padding: 4px 8px;"><strong>{WebUtility.HtmlEncode(c.CompanyName)}</strong></td></tr>
              <tr><td style="padding: 4px 8px; color: #6b7280;">Contact</td><td style="padding: 4px 8px;">{WebUtility.HtmlEncode(c.ContactPerson)} &lt;{WebUtility.HtmlEncode(c.Email)}&gt;</td></tr>
              <tr><td style="padding: 4px 8px; color: #6b7280;">VAT ID</td><td style="padding: 4px 8px;">{WebUtility.HtmlEncode(c.VatId)}</td></tr>
              <tr><td style="padding: 4px 8px; color: #6b7280;">Supply locations</td><td style="padding: 4px 8px;">{locations}</td></tr>
              <tr><td style="padding: 4px 8px; color: #6b7280;">Registration ID</td><td style="padding: 4px 8px; font-family: monospace;">{c.Id}</td></tr>
            </table>
            <p style="margin-top: 24px;">
              <a href="{WebUtility.HtmlEncode(detailLink)}" style="background: #2563eb; color: #fff; padding: 10px 18px; border-radius: 6px; text-decoration: none;">Open in admin dashboard</a>
            </p>
            """;

        var bodyText = $"""
            New registration submitted

            Company:           {c.CompanyName}
            Contact:           {c.ContactPerson} <{c.Email}>
            VAT ID:            {c.VatId}
            Supply locations:  {locations}
            Registration ID:   {c.Id}

            Open the admin dashboard: {detailLink}
            """;

        return (subject, string.Format(Wrapper, bodyHtml), bodyText);
    }

    public static (string subject, string html, string text) Approval(Customer c, string portalUrl)
    {
        var subject = $"OK Energy: Registration approved — {c.CompanyName}";

        var bodyHtml = $"""
            <h2 style="color: #047857;">Ihre Registrierung wurde freigegeben</h2>
            <p>Hallo {WebUtility.HtmlEncode(c.ContactPerson)},</p>
            <p>Ihre Registrierung für <strong>{WebUtility.HtmlEncode(c.CompanyName)}</strong> wurde geprüft und freigegeben. Wir werden uns in den kommenden Werktagen mit den nächsten Schritten bei Ihnen melden.</p>
            <p><strong>Ihre Vorgangsnummer:</strong> {c.Id}</p>
            <p>Mit freundlichen Grüßen,<br>OK Energy Group GmbH</p>
            """;

        var bodyText = $"""
            Ihre Registrierung wurde freigegeben

            Hallo {c.ContactPerson},

            Ihre Registrierung für {c.CompanyName} wurde geprüft und freigegeben.
            Wir werden uns in den kommenden Werktagen mit den nächsten Schritten bei Ihnen melden.

            Ihre Vorgangsnummer: {c.Id}

            Mit freundlichen Grüßen,
            OK Energy Group GmbH
            """;

        return (subject, string.Format(Wrapper, bodyHtml), bodyText);
    }

    public static (string subject, string html, string text) Rejection(Customer c, string portalUrl)
    {
        var subject = $"OK Energy: Registration not approved — {c.CompanyName}";
        var reasonHtml = string.IsNullOrWhiteSpace(c.RejectionReason)
            ? "<p>Bitte kontaktieren Sie uns für weitere Informationen.</p>"
            : $"<p><strong>Begründung:</strong><br>{WebUtility.HtmlEncode(c.RejectionReason).Replace("\n", "<br>")}</p>";
        var reasonText = string.IsNullOrWhiteSpace(c.RejectionReason)
            ? "Bitte kontaktieren Sie uns für weitere Informationen."
            : $"Begründung:\n{c.RejectionReason}";

        var bodyHtml = $"""
            <h2 style="color: #b91c1c;">Ihre Registrierung wurde nicht freigegeben</h2>
            <p>Hallo {WebUtility.HtmlEncode(c.ContactPerson)},</p>
            <p>nach Prüfung Ihrer Registrierung für <strong>{WebUtility.HtmlEncode(c.CompanyName)}</strong> können wir den Antrag in der vorliegenden Form leider nicht freigeben.</p>
            {reasonHtml}
            <p><strong>Ihre Vorgangsnummer:</strong> {c.Id}</p>
            <p>Mit freundlichen Grüßen,<br>OK Energy Group GmbH</p>
            """;

        var bodyText = $"""
            Ihre Registrierung wurde nicht freigegeben

            Hallo {c.ContactPerson},

            nach Prüfung Ihrer Registrierung für {c.CompanyName} können wir den Antrag
            in der vorliegenden Form leider nicht freigeben.

            {reasonText}

            Ihre Vorgangsnummer: {c.Id}

            Mit freundlichen Grüßen,
            OK Energy Group GmbH
            """;

        return (subject, string.Format(Wrapper, bodyHtml), bodyText);
    }
}
