using System.Text.RegularExpressions;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Api.Services.Platform;

// Who is signing a church up, and what kind of church it is. The web app offers the same choices.
public static class SignupIdentity
{
    public const string Independent = "Independent";
    public const string Branch = "Branch";

    public static readonly IReadOnlyList<string> Roles =
    [
        "General Overseer / Head Pastor", "Branch Pastor", "Church Administrator", "Secretary", "Finance Officer"
    ];

    // Ghana numbers: 0 or +233 followed by nine digits starting 2, 3 or 5
    private static readonly Regex GhanaNumber = new(@"^(?:0|\+?233)([235][0-9]{8})$", RegexOptions.Compiled);

    // "+233 24 123 4567" -> "0241234567"
    public static string Phone(string? entered)
    {
        var compact = Regex.Replace(entered ?? string.Empty, @"[\s\-()]", string.Empty);
        var match = GhanaNumber.Match(compact);
        if (!match.Success) throw new BadRequestException("Enter a Ghana phone number, such as 024 123 4567 or +233 24 123 4567.");
        return "0" + match.Groups[1].Value;
    }

    public static string Role(string? entered) =>
        Roles.FirstOrDefault(r => string.Equals(r, entered?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new BadRequestException("Choose your role in the church.");

    // A branch names its denomination; an independent church has none, whatever was typed before switching
    public static (string Structure, string? Parent) Structure(string? structure, string? parent)
    {
        if (string.Equals(structure, Independent, StringComparison.OrdinalIgnoreCase)) return (Independent, null);
        if (!string.Equals(structure, Branch, StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("Choose whether this is an independent church or a branch of a denomination.");
        var name = parent?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length < 2)
            throw new BadRequestException("Enter the name of the denomination this branch belongs to.");
        return (Branch, name);
    }
}
