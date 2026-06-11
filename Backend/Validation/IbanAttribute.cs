using System.ComponentModel.DataAnnotations;
using System.Numerics;

namespace Backend.Validation;

/// <summary>
/// Validates a German IBAN according to ISO 13616.
///
/// Rules enforced:
///   1. Begins with the country code "DE".
///   2. Length is exactly 22 characters (2 country + 2 check + 18 BBAN).
///   3. The BBAN part is numeric.
///   4. The MOD-97 check digit is correct (rearrange to "BBAN + 'DE' + check
///      digits", convert letters to digits via A=10 ... Z=35, mod 97 must == 1).
///
/// A null or empty value is treated as valid; combine with [Required] when the
/// field is mandatory. Whitespace is trimmed; lowercase letters are normalised.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class IbanAttribute : ValidationAttribute
{
    public IbanAttribute() : base("Invalid German IBAN.")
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

        var iban = raw.Replace(" ", string.Empty).ToUpperInvariant();

        // Format gate: DE + 20 digits = 22 chars total.
        if (iban.Length != 22)
        {
            return false;
        }

        if (iban[0] != 'D' || iban[1] != 'E')
        {
            return false;
        }

        for (int i = 2; i < 22; i++)
        {
            if (!char.IsDigit(iban[i]))
            {
                return false;
            }
        }

        // MOD-97 check: move first 4 chars to the end, convert letters.
        var rearranged = iban[4..] + iban[..4];
        var numeric = new System.Text.StringBuilder(rearranged.Length * 2);
        foreach (var c in rearranged)
        {
            if (char.IsDigit(c))
            {
                numeric.Append(c);
            }
            else if (c is >= 'A' and <= 'Z')
            {
                numeric.Append(c - 'A' + 10);
            }
            else
            {
                return false;
            }
        }

        if (!BigInteger.TryParse(numeric.ToString(), out var asInt))
        {
            return false;
        }

        return asInt % 97 == 1;
    }
}
