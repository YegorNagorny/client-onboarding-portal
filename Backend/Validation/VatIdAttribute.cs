using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Backend.Validation;

/// <summary>
/// Validates an EU VAT identification number (USt-IdNr).
///
/// The portal targets German B2B customers but the wizard exposes Austria,
/// Switzerland (UID), the UK (GB VAT) and a couple of others, so the check is
/// intentionally permissive on prefix and strict on per-country length / format.
/// Anything outside the supported list passes the basic shape check (uppercase
/// alphanumerics, 8–14 chars) without per-country validation.
///
/// A null or empty value is treated as valid; combine with [Required] when the
/// field is mandatory.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed partial class VatIdAttribute : ValidationAttribute
{
    [GeneratedRegex("^[A-Z0-9]{8,14}$", RegexOptions.CultureInvariant)]
    private static partial Regex BasicShape();

    private static readonly Dictionary<string, Regex> CountrySpecific = new()
    {
        // DE + 9 digits (e.g. DE123456789)
        ["DE"] = new Regex("^DE\\d{9}$", RegexOptions.CultureInvariant),
        // AT + U + 8 digits (e.g. ATU12345678)
        ["AT"] = new Regex("^ATU\\d{8}$", RegexOptions.CultureInvariant),
        // CH UID: CHE + 9 digits + MWST/TVA/IVA suffix is sometimes attached; accept the digits part only
        ["CH"] = new Regex("^CHE\\d{9}(MWST|TVA|IVA)?$", RegexOptions.CultureInvariant),
        // GB legacy: GB + 9 or 12 digits (we accept both 9 and 12 since the portal does not need to distinguish branches)
        ["GB"] = new Regex("^GB\\d{9}(\\d{3})?$", RegexOptions.CultureInvariant),
    };

    public VatIdAttribute() : base("Invalid VAT ID (USt-IdNr).")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not string raw || string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var vatId = raw.Replace(" ", string.Empty).ToUpperInvariant();

        if (!BasicShape().IsMatch(vatId))
        {
            return false;
        }

        var prefix = vatId.Length >= 2 ? vatId[..2] : string.Empty;
        if (CountrySpecific.TryGetValue(prefix, out var specific))
        {
            return specific.IsMatch(vatId);
        }

        // Unknown country prefix passes the shape check.
        return true;
    }
}
