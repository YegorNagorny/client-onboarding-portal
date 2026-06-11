namespace Backend.Services.Email;

/// <summary>
/// Configuration for outbound SMTP. Bound from the "Smtp" section of
/// IConfiguration. Secrets (Username, Password) MUST come from environment
/// variables in Production, never the committed appsettings.json.
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@ok-energygroup.de";
    public string FromName { get; set; } = "OK Energy Group Onboarding";
    public bool UseStartTls { get; set; } = true;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) && Port > 0;
}

/// <summary>
/// Configuration for non-SMTP email behaviour (allow-list of admin recipients,
/// the public portal URL used in email bodies, etc.). Bound from
/// "EmailNotifications".
/// </summary>
public sealed class EmailNotificationOptions
{
    public const string SectionName = "EmailNotifications";

    /// <summary>
    /// Email addresses that receive the admin notification when a new
    /// registration arrives.
    /// </summary>
    public List<string> AdminRecipients { get; set; } = new();

    /// <summary>
    /// Public URL of the portal, used inside email bodies. No trailing slash.
    /// </summary>
    public string PortalUrl { get; set; } = "https://portal.ok-energygroup.de";
}
