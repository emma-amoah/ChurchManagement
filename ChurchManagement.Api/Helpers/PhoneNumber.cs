namespace ChurchManagement.Api.Helpers;

// Turns the many ways people write a phone number into the digits an SMS provider wants:
// international format without the plus sign (233241234567).
public static class PhoneNumber
{
    public static bool TryNormalize(string? raw, string defaultCountryCode, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var text = raw.Trim();
        var international = text.StartsWith('+');

        var digits = new string(text.Where(char.IsDigit).ToArray());
        if (digits.Length == 0) return false;

        // 00233... is the same as +233...
        if (!international && digits.StartsWith("00"))
        {
            international = true;
            digits = digits[2..];
        }

        if (international)
        {
            // Already international: only check it is a plausible length
            if (digits.Length is < 8 or > 15) return false;
            normalized = digits;
            return true;
        }

        var cc = defaultCountryCode.Trim().TrimStart('+');

        // Local format with the leading zero: 0241234567 -> 233241234567
        if (digits.StartsWith('0') && digits.Length == 10)
        {
            normalized = cc + digits[1..];
            return true;
        }

        // Country code typed without the plus: 233241234567
        if (digits.StartsWith(cc) && digits.Length == cc.Length + 9)
        {
            normalized = digits;
            return true;
        }

        // Nine digits, leading zero left off: 241234567
        if (digits.Length == 9 && !digits.StartsWith('0'))
        {
            normalized = cc + digits;
            return true;
        }

        return false;
    }

    // The local way of writing a number, which is what some providers expect: 233241234567 -> 0241234567.
    // Numbers from other countries are returned unchanged.
    public static string ToLocal(string normalized, string defaultCountryCode)
    {
        var cc = defaultCountryCode.Trim().TrimStart('+');
        return normalized.StartsWith(cc) && normalized.Length == cc.Length + 9
            ? "0" + normalized[cc.Length..]
            : normalized;
    }
}
