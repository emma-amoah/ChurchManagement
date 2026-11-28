using System.Globalization;
using System.Text.RegularExpressions;

namespace ChurchManagement.Api.Helpers;

/// <summary>One word from a PDF page. Y grows downward (distance from the top of the page).</summary>
public record StatementWord(string Text, double Left, double Right, double Y);

/// <summary>A payment into the church wallet, read from a statement.</summary>
public record StatementLine(
    DateTime At,
    string FromNumber,
    string FromName,
    string Type,
    decimal Amount,
    string ToNumber,
    string TransactionId,
    string Note,
    bool IsInteroperability);

public record ParsedStatement(string? WalletNumber, int RowCount, IReadOnlyList<StatementLine> Incoming);

/// <summary>
/// Reads the "MOBILE MONEY TRANSACTION HISTORY" PDF that MTN emails to a wallet owner. The PDF has a table whose
/// cells wrap onto several lines, so rows are found by their date, and each word is given to the nearest column
/// by position. Works on words with coordinates, so it can be tested without a PDF library.
/// </summary>
public static partial class StatementParser
{
    private enum Col { Date, FromAcct, FromName, FromNo, Type, Amount, Fees, Elevy, BalBefore, BalAfter, ToNo, ToName, ToAcct, FId, Ref, Ova }

    private static readonly string[][] HeaderPhrases =
    [
        ["TRANSACTION", "DATE"], ["FROM", "ACCT"], ["FROM", "NAME"], ["FROM", "NO."], ["TRANS.", "TYPE"], ["AMOUNT"],
        ["FEES"], ["E-LEVY"], ["BAL", "BEFORE"], ["BAL", "AFTER"], ["TO", "NO."], ["TO", "NAME"], ["TO", "ACCT"],
        ["F_ID"], ["REF"], ["OVA"]
    ];

    private const double SameLine = 3;      // words whose Y differs by less than this are on one line
    private const double EdgeReach = 30;    // how far a wrapped cell can reach above the first row or below the last

    [GeneratedRegex(@"^\d{2}-[A-Za-z]{3}-\d{4}$")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\s*Powered by.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Footer();

    private record Header(double Y, double DateLeft, double[] Centers);

    /// <exception cref="FormatException">The pages do not look like an MTN MoMo statement.</exception>
    public static ParsedStatement Parse(IEnumerable<IReadOnlyList<StatementWord>> pages)
    {
        string? wallet = null;
        var rows = new List<Dictionary<Col, string>>();
        var sawHeader = false;

        foreach (var words in pages)
        {
            wallet ??= FindWallet(words);
            var header = FindHeader(words);
            if (header is null) continue;
            sawHeader = true;
            rows.AddRange(ReadRows(words, header));
        }

        if (!sawHeader) throw new FormatException("This does not look like an MTN MoMo transaction history.");
        if (wallet is null) throw new FormatException("The wallet number (MSISDN) was not found in the statement.");

        var incoming = new List<StatementLine>();
        foreach (var r in rows)
        {
            if (Digits(r[Col.ToNo]) != wallet) continue;
            if (!DateTime.TryParseExact(r[Col.Date], "dd-MMM-yyyy hh:mm:ss tt", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) continue;
            if (!decimal.TryParse(r[Col.Amount], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)) continue;

            var from = r[Col.FromName];
            incoming.Add(new StatementLine(
                at, Digits(r[Col.FromNo]), from, r[Col.Type], amount, wallet, Digits(r[Col.FId]),
                r[Col.Ref], from.Contains("INTEROPERABILITY", StringComparison.OrdinalIgnoreCase)));
        }
        return new ParsedStatement(wallet, rows.Count, incoming);
    }

    private static string? FindWallet(IReadOnlyList<StatementWord> words)
    {
        var label = words.FirstOrDefault(w => w.Text == "MSISDN:");
        if (label is null) return null;
        var value = words.Where(w => Math.Abs(w.Y - label.Y) < SameLine && w.Left > label.Right).OrderBy(w => w.Left).FirstOrDefault();
        var digits = value is null ? "" : Digits(value.Text);
        return digits.Length >= 9 ? digits : null;
    }

    private static Header? FindHeader(IReadOnlyList<StatementWord> words)
    {
        var first = words.FirstOrDefault(w => w.Text.Equals("TRANSACTION", StringComparison.OrdinalIgnoreCase) &&
                                              words.Any(v => v.Text.Equals("DATE", StringComparison.OrdinalIgnoreCase) && Math.Abs(v.Y - w.Y) < SameLine && v.Left > w.Left));
        if (first is null) return null;

        var line = words.Where(w => Math.Abs(w.Y - first.Y) < SameLine).OrderBy(w => w.Left).ToList();
        var centers = new List<double>();
        var i = 0;
        foreach (var phrase in HeaderPhrases)
        {
            if (i + phrase.Length > line.Count) return null;
            for (var k = 0; k < phrase.Length; k++)
                if (!line[i + k].Text.Equals(phrase[k], StringComparison.OrdinalIgnoreCase)) return null;
            centers.Add((line[i].Left + line[i + phrase.Length - 1].Right) / 2);
            i += phrase.Length;
        }
        return new Header(first.Y, line[0].Left, centers.ToArray());
    }

    private static List<Dictionary<Col, string>> ReadRows(IReadOnlyList<StatementWord> words, Header header)
    {
        // A row starts at its date; wrapped cells sit above and below that line
        var anchors = words
            .Where(w => w.Y > header.Y && DatePattern().IsMatch(w.Text) && Math.Abs(w.Left - header.DateLeft) < 40)
            .OrderBy(w => w.Y).Select(w => w.Y).ToList();
        if (anchors.Count == 0) return [];

        var bounds = new double[anchors.Count + 1];
        bounds[0] = anchors[0] - EdgeReach;
        for (var k = 1; k < anchors.Count; k++) bounds[k] = (anchors[k - 1] + anchors[k]) / 2;
        bounds[anchors.Count] = anchors[^1] + EdgeReach;

        var cells = anchors.Select(anchor => Enum.GetValues<Col>().ToDictionary(col => col, col => new List<StatementWord>())).ToList();
        foreach (var w in words)
        {
            if (w.Y <= header.Y + 2) continue;
            for (var k = 0; k < anchors.Count; k++)
            {
                if (w.Y < bounds[k] || w.Y >= bounds[k + 1]) continue;
                var centre = (w.Left + w.Right) / 2;
                var nearest = 0;
                for (var c = 1; c < header.Centers.Length; c++)
                    if (Math.Abs(header.Centers[c] - centre) < Math.Abs(header.Centers[nearest] - centre)) nearest = c;
                cells[k][(Col)nearest].Add(w);
                break;
            }
        }

        return cells.Select(row => row.ToDictionary(kv => kv.Key, kv => Footer().Replace(Join(kv.Value), "").Trim())).ToList();
    }

    // Reads a cell top to bottom, left to right. Words within SameLine of each other count as one line.
    private static string Join(List<StatementWord> words)
    {
        var parts = new List<string>();
        var lineY = double.NegativeInfinity;
        var line = new List<StatementWord>();
        foreach (var w in words.OrderBy(w => w.Y))
        {
            if (line.Count > 0 && w.Y - lineY > SameLine)
            {
                parts.AddRange(line.OrderBy(x => x.Left).Select(x => x.Text));
                line.Clear();
            }
            if (line.Count == 0) lineY = w.Y;
            line.Add(w);
        }
        parts.AddRange(line.OrderBy(x => x.Left).Select(x => x.Text));
        return string.Join(' ', parts);
    }

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());
}
