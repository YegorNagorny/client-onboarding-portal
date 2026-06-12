using System.Security.Cryptography;
using System.Text;

namespace Backend.Services.Webhooks;

/// <summary>
/// HMAC-SHA256 signing and verification for cross-system webhooks.
///
/// Signature format (compatible with the CRM side — same code lives in
/// Backend/Application/Webhooks/WebhookSignature.cs of okenergy-crm):
///
///   X-Webhook-Timestamp: 1717423200            (Unix epoch seconds)
///   X-Webhook-Signature: sha256=&lt;hex&gt;        (lower-case hex, no spaces)
///
///   message      = "{timestamp}\n{body}"
///   signature    = HMAC-SHA256(secret, message)
///
/// Replay protection: receivers reject any request whose timestamp is more
/// than <see cref="ReplayToleranceSeconds"/> seconds away from server clock.
///
/// The code is deliberately duplicated across CRM and Portal repos rather than
/// extracted to a shared NuGet package, per ADR-002 "loosely coupled by
/// contract, not by code". When the contract changes both sides update.
/// </summary>
public static class WebhookSignature
{
    /// <summary>Header carrying the signature.</summary>
    public const string SignatureHeader = "X-Webhook-Signature";

    /// <summary>Header carrying the message timestamp.</summary>
    public const string TimestampHeader = "X-Webhook-Timestamp";

    /// <summary>Maximum tolerated clock drift between sender and receiver, in seconds.</summary>
    public const int ReplayToleranceSeconds = 300;

    /// <summary>
    /// Computes the signature value (just the hex digest; the "sha256=" prefix
    /// is added by the caller when writing the header).
    /// </summary>
    public static string Sign(string secret, long unixTimestamp, string body)
    {
        if (string.IsNullOrEmpty(secret))
        {
            throw new ArgumentException("Secret must not be empty.", nameof(secret));
        }

        var message = $"{unixTimestamp}\n{body ?? string.Empty}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(message));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Verifies a signature against a secret and body. Performs replay-window
    /// and constant-time comparison checks.
    /// </summary>
    /// <param name="now">Reference clock for the replay-window check.</param>
    /// <param name="failureReason">Set when verification fails; safe to log.</param>
    public static bool TryVerify(
        string secret,
        string? timestampHeader,
        string? signatureHeader,
        string body,
        DateTimeOffset now,
        out string failureReason)
    {
        if (string.IsNullOrWhiteSpace(timestampHeader))
        {
            failureReason = "Missing X-Webhook-Timestamp header.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            failureReason = "Missing X-Webhook-Signature header.";
            return false;
        }

        if (!long.TryParse(timestampHeader, out var timestamp))
        {
            failureReason = "X-Webhook-Timestamp is not a Unix epoch integer.";
            return false;
        }

        var drift = Math.Abs(now.ToUnixTimeSeconds() - timestamp);
        if (drift > ReplayToleranceSeconds)
        {
            failureReason = $"Timestamp drift {drift}s exceeds replay tolerance ({ReplayToleranceSeconds}s).";
            return false;
        }

        const string expectedPrefix = "sha256=";
        if (!signatureHeader.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            failureReason = "X-Webhook-Signature missing 'sha256=' prefix.";
            return false;
        }

        var providedHex = signatureHeader[expectedPrefix.Length..].Trim();
        var expectedHex = Sign(secret, timestamp, body);

        // Constant-time comparison to prevent timing side-channels.
        var providedBytes = Encoding.ASCII.GetBytes(providedHex);
        var expectedBytes = Encoding.ASCII.GetBytes(expectedHex);
        if (providedBytes.Length != expectedBytes.Length)
        {
            failureReason = "Signature length mismatch.";
            return false;
        }
        if (!CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes))
        {
            failureReason = "Signature does not match.";
            return false;
        }

        failureReason = string.Empty;
        return true;
    }
}
