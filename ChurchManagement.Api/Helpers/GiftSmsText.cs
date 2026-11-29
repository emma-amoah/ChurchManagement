using System.Globalization;

namespace ChurchManagement.Api.Helpers;

// The text a member gets when the treasurer confirms or rejects the gift they reported.
// Plain ASCII where possible so it stays one SMS part. The church name is always in it, because a shared sender ID does not say whose message it is.
public static class GiftSmsText
{
    private const int MaxChurchName = 40;

    public static string Confirmed(string firstName, string givingType, decimal amount, string churchName) =>
        $"Hello {Name(firstName)}, we have received your {givingType.Trim()} gift of GHS {Money(amount)}. God bless you. {Church(churchName)}";

    public static string Rejected(string firstName, decimal amount, string transactionId, string churchName) =>
        $"Hello {Name(firstName)}, we could not confirm your GHS {Money(amount)} gift (ID {transactionId}). " +
        $"Please check the ID and send it again, or see the treasurer. {Church(churchName)}";

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Name(string firstName) => string.IsNullOrWhiteSpace(firstName) ? "friend" : firstName.Trim();

    private static string Church(string name)
    {
        var n = name.Trim();
        if (n.Length == 0) return string.Empty;
        return "- " + (n.Length <= MaxChurchName ? n : n[..MaxChurchName].TrimEnd());
    }
}
