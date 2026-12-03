using System.Globalization;
using System.Text;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;

namespace ChurchManagement.Api.Services.Platform;

// Where a church is, when it was founded, and the initials that start its membership numbers
public static class ChurchDetailRules
{
    public const int EarliestYear = 1800;

    // Ghana's 16 regions. The web app has the same list.
    public static readonly IReadOnlyList<string> Regions =
    [
        "Ahafo", "Ashanti", "Bono", "Bono East", "Central", "Eastern", "Greater Accra", "North East",
        "Northern", "Oti", "Savannah", "Upper East", "Upper West", "Volta", "Western", "Western North"
    ];

    private static readonly HashSet<string> SkippedWords = new(StringComparer.OrdinalIgnoreCase) { "the", "of", "and", "in", "for" };

    // "Christ Temple" -> "CT". Two to four capital letters, always.
    public static string SuggestPrefix(string? churchName)
    {
        var plain = new string((churchName ?? string.Empty).Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsAsciiLetter(c) ? char.ToUpperInvariant(c) : c == '\'' ? '\0' : ' ')
            .Where(c => c != '\0')
            .ToArray());
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var meaningful = words.Where(w => !SkippedWords.Contains(w)).ToList();
        if (meaningful.Count >= 2) return new string(meaningful.Take(4).Select(w => w[0]).ToArray());

        var one = meaningful.FirstOrDefault() ?? words.FirstOrDefault() ?? string.Empty;
        return one.Length >= 2 ? one[..2] : "CH";
    }

    // The church's own choice when given, otherwise taken from its name
    public static string Prefix(string? chosen, string churchName)
    {
        if (string.IsNullOrWhiteSpace(chosen)) return SuggestPrefix(churchName);
        var clean = chosen.Trim().ToUpperInvariant();
        if (clean.Length is < 2 or > 4 || !clean.All(char.IsAsciiLetterUpper))
            throw new BadRequestException("Membership ID initials must be 2 to 4 letters.");
        return clean;
    }

    // Checks and stores the details on the church. With required = false (the back office) anything may be left out.
    public static void Apply(Tenant church, DateOnly? foundedOn, string? region, string? town, string? area, bool required, DateOnly today)
    {
        var cleanRegion = Clean(region);
        var cleanTown = Clean(town);

        if (required && (foundedOn is null || cleanRegion is null || cleanTown is null))
            throw new BadRequestException("Enter the date the church was founded, its region and its town or city.");
        if (foundedOn is { } date && (date > today || date.Year < EarliestYear))
            throw new BadRequestException($"The date founded must be between {EarliestYear} and today.");
        if (cleanRegion is not null)
        {
            cleanRegion = Regions.FirstOrDefault(r => string.Equals(r, cleanRegion, StringComparison.OrdinalIgnoreCase))
                          ?? throw new BadRequestException("Choose one of Ghana's regions.");
        }

        church.FoundedOn = foundedOn;
        church.Region = cleanRegion;
        church.Town = cleanTown;
        church.Area = Clean(area);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
