using System.Text.RegularExpressions;

namespace ChurchManagement.Api.Helpers;

// Small pure rules for mobile money gifts, kept apart from the service so they can be tested without a database.
public static partial class MomoRules
{
    [GeneratedRegex("^[A-Z0-9]{6,30}$")]
    private static partial Regex TransactionIdPattern();

    /// <summary>Upper-cases and removes spaces and dashes ("mp 2611-ab12" becomes "MP2611AB12"). False when it still doesn't look like an ID.</summary>
    public static bool TryNormalizeTransactionId(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var cleaned = new string(raw.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();
        if (!TransactionIdPattern().IsMatch(cleaned)) return false;
        normalized = cleaned;
        return true;
    }

    /// <summary>The short code a member puts in the payment note so the treasurer can spot the gift. Derived from the member id, never stored.</summary>
    public static string MemberReference(Guid memberId) => "G" + memberId.ToString("N")[^6..].ToUpperInvariant();

    public static readonly string[] Networks = ["MTN", "Telecel", "AirtelTigo", "Other"];

    /// <summary>Matches a network name ignoring case and returns the canonical spelling. Empty input is allowed (no network).</summary>
    public static bool TryNormalizeNetwork(string? raw, out string? network)
    {
        network = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        network = Networks.FirstOrDefault(n => string.Equals(n, raw.Trim(), StringComparison.OrdinalIgnoreCase));
        return network is not null;
    }

    public static bool HasAtMostTwoDecimals(decimal value) => decimal.Round(value, 2) == value;

    /// <summary>One batch per calendar month collects the confirmed mobile money gifts, so the month-end banking has one thing to tick.</summary>
    public static (DateOnly Date, string Description) MonthlyBatch(DateOnly sentOn) =>
        (new DateOnly(sentOn.Year, sentOn.Month, 1), $"Mobile money {sentOn.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}");
}
