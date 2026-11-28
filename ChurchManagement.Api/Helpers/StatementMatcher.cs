namespace ChurchManagement.Api.Helpers;

public enum StatementMatchLevel
{
    /// <summary>The transaction ID is the same.</summary>
    TransactionId = 0,
    /// <summary>Same sender phone (last 9 digits) and amount, within a few days.</summary>
    Phone = 1,
    /// <summary>Same amount and date window, and the name or the number in the note fits. A person must decide.</summary>
    Possible = 2
}

public record StatementClaim(Guid Id, string? Phone, string MemberName, decimal Amount, DateOnly SentOn, string TransactionId);

public record StatementMatch(Guid ClaimId, int LineIndex, StatementMatchLevel Level, bool AmountDiffers);

/// <summary>
/// Suggests which statement line pays which pending claim. Never decides: the treasurer confirms. Each line
/// and each claim is used at most once, strongest evidence first.
/// </summary>
public static class StatementMatcher
{
    public const int DayWindow = 3;

    public static List<StatementMatch> Match(IReadOnlyList<StatementLine> lines, IReadOnlyList<StatementClaim> claims)
    {
        var candidates = new List<(StatementMatch Match, int Days)>();

        foreach (var claim in claims)
        {
            var claimId = Clean(claim.TransactionId);
            var claimPhone = Last9(claim.Phone);

            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var days = Math.Abs(DateOnly.FromDateTime(line.At).DayNumber - claim.SentOn.DayNumber);
                var sameAmount = line.Amount == claim.Amount;

                if (claimId.Length > 0 && Clean(line.TransactionId) == claimId)
                {
                    candidates.Add((new StatementMatch(claim.Id, i, StatementMatchLevel.TransactionId, !sameAmount), days));
                    continue;
                }
                if (!sameAmount || days > DayWindow) continue;

                if (claimPhone is not null && Last9(line.FromNumber) == claimPhone)
                    candidates.Add((new StatementMatch(claim.Id, i, StatementMatchLevel.Phone, false), days));
                else if (NamesOverlap(line.FromName, claim.MemberName) || (claimPhone is not null && Digits(line.Note).Contains(claimPhone)))
                    candidates.Add((new StatementMatch(claim.Id, i, StatementMatchLevel.Possible, false), days));
            }
        }

        var usedClaims = new HashSet<Guid>();
        var usedLines = new HashSet<int>();
        var result = new List<StatementMatch>();
        foreach (var (match, _) in candidates.OrderBy(c => c.Match.AmountDiffers).ThenBy(c => c.Match.Level).ThenBy(c => c.Days))
        {
            if (usedClaims.Contains(match.ClaimId) || usedLines.Contains(match.LineIndex)) continue;
            usedClaims.Add(match.ClaimId);
            usedLines.Add(match.LineIndex);
            result.Add(match);
        }
        return result;
    }

    /// <summary>Two names fit when they share at least two words of three letters or more.</summary>
    public static bool NamesOverlap(string a, string b)
    {
        var shared = Tokens(a).Intersect(Tokens(b)).Count();
        return shared >= 2;
    }

    private static HashSet<string> Tokens(string name) =>
        name.ToUpperInvariant().Split(' ', '-', ',', '.', '\'', '_').Where(t => t.Length >= 3 && t.All(char.IsLetter)).ToHashSet();

    private static string Clean(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    private static string? Last9(string? phone)
    {
        var d = phone is null ? "" : Digits(phone);
        return d.Length >= 9 ? d[^9..] : null;
    }
}
