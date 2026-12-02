using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Helpers;

// The pure rules of the quick-unlock PIN, kept free of the database so they can be unit tested.
public static class PinRules
{
    public const int Length = 4;

    // Roles that see money or sensitive pastoral records must have a PIN; for everyone else it is optional.
    // SuperAdmin is not listed on purpose: add Roles.SuperAdmin here if the platform account should be forced too.
    private static readonly string[] RequiredRoles = [Roles.Admin, Roles.Pastor, Roles.Treasurer];

    // Abilities that open up money, people records or messaging. Holding any of them makes the PIN compulsory, whatever the role is called.
    private static readonly string[] SensitivePermissions =
    [
        Permissions.MembersView, Permissions.MembersEdit, Permissions.MembersAdmin, Permissions.GivingManage, Permissions.GivingReopen,
        Permissions.ReportsView, Permissions.SmsSend, Permissions.UsersManage, Permissions.RolesManage, Permissions.PastorNotesUse
    ];

    public static bool MustSetPin(IEnumerable<string> roles, IEnumerable<string>? permissions = null) =>
        roles.Any(r => RequiredRoles.Contains(r)) || (permissions?.Any(SensitivePermissions.Contains) ?? false);

    // Returns an error message, or null when the PIN is acceptable.
    public static string? Validate(string? pin)
    {
        if (pin is null || pin.Length != Length || !pin.All(char.IsAsciiDigit))
            return $"The PIN must be exactly {Length} digits.";

        if (pin.Distinct().Count() == 1)
            return "Choose a PIN that is not all the same digit.";

        var steps = pin.Zip(pin.Skip(1), (a, b) => b - a).ToArray();
        if (steps.All(d => d == 1) || steps.All(d => d == -1))
            return "Choose a PIN that is not a simple run of numbers such as 1234.";

        return null;
    }

    // True when the refresh endpoint must ask for the PIN instead of handing out new tokens.
    // The token is created at sign-in or at the last refresh, so an active person refreshes about every
    // access-token lifetime. A gap bigger than idle + access lifetime means they were away.
    public static bool IsPinRequired(bool userHasPin, bool tokenRequiresPin, DateTime tokenCreatedAt, DateTime now,
        int idleMinutes, int accessTokenMinutes)
    {
        if (!userHasPin) return false;
        if (tokenRequiresPin) return true;
        return now - tokenCreatedAt > TimeSpan.FromMinutes(idleMinutes + accessTokenMinutes);
    }
}
