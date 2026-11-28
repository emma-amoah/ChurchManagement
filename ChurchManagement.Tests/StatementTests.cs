using ChurchManagement.Api.Helpers;
using Xunit;

namespace ChurchManagement.Tests;

public class StatementParserTests
{
    // Header word positions copied from the layout of a real MTN statement. Every name, number and amount below is made up.
    private static readonly (string Text, double Left, double Right)[][] HeaderSpans =
    [
        [("TRANSACTION", 89, 163), ("DATE", 166, 192)], [("FROM", 216, 245), ("ACCT", 248, 274)], [("FROM", 300, 330), ("NAME", 333, 363)],
        [("FROM", 395, 425), ("NO.", 428, 447)], [("TRANS.", 472, 509), ("TYPE", 512, 538)], [("AMOUNT", 550, 594)], [("FEES", 612, 637)],
        [("E-LEVY", 652, 688)], [("BAL", 701, 720), ("BEFORE", 723, 763)], [("BAL", 789, 809), ("AFTER", 812, 844)],
        [("TO", 898, 912), ("NO.", 915, 933)], [("TO", 982, 996), ("NAME", 999, 1028)], [("TO", 1055, 1069), ("ACCT", 1072, 1098)],
        [("F_ID", 1137, 1161)], [("REF", 1211, 1230)], [("OVA", 1298, 1319)]
    ];

    private static readonly double[] Centres = HeaderSpans.Select(p => (p[0].Left + p[^1].Right) / 2).ToArray();

    private static StatementWord W(string text, double centre, double y) => new(text, centre - text.Length * 3, centre + text.Length * 3, y);

    private static List<StatementWord> HeaderWords(double y) =>
        HeaderSpans.SelectMany(p => p).Select(w => new StatementWord(w.Text, w.Left, w.Right, y)).ToList();

    private static List<StatementWord> Top(string wallet) =>
    [
        new("MOBILE", 528, 580, 85), new("TRANSACTION", 636, 732, 85), new("HISTORY", 736, 797, 85),
        new("MSISDN:", 463, 508, 133), new(wallet, 528, 593, 133)
    ];

    // One table row: date on the anchor line, other cells given as lines that may sit above or below it
    private static IEnumerable<StatementWord> Row(double y, string date, string time, string ampm, string fromNo, string fromName,
        string type, string amount, string toNo, string fid, string refText)
    {
        yield return new StatementWord(date, 94, 140, y);
        yield return new StatementWord(time, 142, 174, y);
        yield return new StatementWord(ampm, 176, 187, y);
        yield return W(fromNo, Centres[3], y);
        var nameLines = fromName.Split('/');
        for (var i = 0; i < nameLines.Length; i++)
            yield return W(nameLines[i], Centres[2], y + (i - (nameLines.Length - 1) / 2.0) * 10);
        yield return W(type, Centres[4], y);
        yield return W(amount, Centres[5], y);
        yield return W(toNo, Centres[10], y);
        yield return W(fid, Centres[13], y);
        var refLines = refText.Split('/');
        for (var i = 0; i < refLines.Length; i++)
            yield return W(refLines[i], Centres[14], y + (i - (refLines.Length - 1) / 2.0) * 10);
        yield return W("Internal", Centres[15], y);
    }

    private static IReadOnlyList<StatementWord> Page1()
    {
        const string wallet = "233200000001";
        var words = Top(wallet);
        words.AddRange(HeaderWords(187));
        words.AddRange(Row(209, "26-Nov-2026", "02:56:56", "PM", "233240000002", "ABENA/MENSAH", "TRANSFER", "200", wallet, "94000000001", "tithe"));
        words.AddRange(Row(234, "26-Nov-2026", "03:14:15", "PM", wallet, "TEST OWNER", "DEBIT", "10", "233240000009", "94000000002", "Electricity/Company/of Ghana"));
        words.AddRange(Row(259, "25-Nov-2026", "04:57:13", "PM", "233240000003", "INTEROPERABILITY/PULL", "TRANSFER", "405", wallet, "94000000003", "KOFI MENSAH/233240000004/from OTHER"));
        words.Add(new StatementWord("Powered", 1290, 1320, 271));
        words.Add(new StatementWord("by", 1322, 1332, 271));
        words.Add(new StatementWord("MTNGH", 1334, 1360, 271));
        return words;
    }

    [Fact]
    public void Reads_incoming_payments_and_ignores_the_rest()
    {
        var parsed = StatementParser.Parse([Page1()]);

        Assert.Equal("233200000001", parsed.WalletNumber);
        Assert.Equal(3, parsed.RowCount);
        Assert.Equal(2, parsed.Incoming.Count);

        var first = parsed.Incoming[0];
        Assert.Equal(new DateTime(2026, 11, 26, 14, 56, 56), first.At);
        Assert.Equal("233240000002", first.FromNumber);
        Assert.Equal("ABENA MENSAH", first.FromName);
        Assert.Equal(200m, first.Amount);
        Assert.Equal("94000000001", first.TransactionId);
        Assert.Equal("tithe", first.Note);
        Assert.False(first.IsInteroperability);
    }

    [Fact]
    public void Keeps_the_note_of_a_payment_from_another_network_and_marks_it()
    {
        var line = StatementParser.Parse([Page1()]).Incoming[1];
        Assert.True(line.IsInteroperability);
        Assert.Equal(405m, line.Amount);
        Assert.Contains("233240000004", line.Note);
        Assert.DoesNotContain("Powered", line.Note);
    }

    [Fact]
    public void Reads_rows_from_every_page()
    {
        var page2 = new List<StatementWord>(Top("233200000001"));
        page2.AddRange(HeaderWords(187));
        page2.AddRange(Row(209, "20-Nov-2026", "01:43:22", "PM", "233240000005", "AMA OSEI", "CASH_IN", "50", "233200000001", "94000000005", "gift"));

        var parsed = StatementParser.Parse([Page1(), page2]);
        Assert.Equal(4, parsed.RowCount);
        Assert.Equal(3, parsed.Incoming.Count);
    }

    [Fact]
    public void Something_that_is_not_a_statement_is_refused()
    {
        IReadOnlyList<StatementWord> page = [new("Hello", 10, 40, 10), new("world", 50, 80, 10)];
        Assert.Throws<FormatException>(() => StatementParser.Parse([page]));
    }
}

public class StatementMatcherTests
{
    private static StatementLine Line(string from, string name, decimal amount, string id, DateTime at, string note = "") =>
        new(at, from, name, "TRANSFER", amount, "233200000001", id, note, false);

    private static StatementClaim Claim(string? phone, string name, decimal amount, string id, DateOnly on) =>
        new(Guid.NewGuid(), phone, name, amount, on, id);

    private static readonly DateTime Nov26 = new(2026, 11, 26, 14, 0, 0);

    [Fact]
    public void The_same_transaction_id_is_the_strongest_match()
    {
        var claim = Claim("233240000002", "Abena Mensah", 200m, "94000000001", new DateOnly(2026, 11, 26));
        var result = StatementMatcher.Match([Line("233240000002", "ABENA MENSAH", 200m, "94000000001", Nov26)], [claim]);

        var m = Assert.Single(result);
        Assert.Equal(StatementMatchLevel.TransactionId, m.Level);
        Assert.False(m.AmountDiffers);
    }

    [Fact]
    public void The_same_id_with_another_amount_is_flagged()
    {
        var claim = Claim(null, "Abena Mensah", 200m, "94000000001", new DateOnly(2026, 11, 26));
        var m = Assert.Single(StatementMatcher.Match([Line("233240000002", "X", 20m, "94000000001", Nov26)], [claim]));
        Assert.True(m.AmountDiffers);
    }

    [Fact]
    public void Phone_and_amount_match_when_the_id_differs()
    {
        var claim = Claim("233240000002", "Abena Mensah", 200m, "DIFFERENT1", new DateOnly(2026, 11, 25));
        var m = Assert.Single(StatementMatcher.Match([Line("233240000002", "ABENA MENSAH", 200m, "94000000001", Nov26)], [claim]));
        Assert.Equal(StatementMatchLevel.Phone, m.Level);
    }

    [Fact]
    public void A_payment_from_another_network_matches_by_the_number_in_its_note()
    {
        var claim = Claim("233240000004", "Kofi Mensah", 405m, "XYZ12345", new DateOnly(2026, 11, 26));
        var line = new StatementLine(Nov26, "233240000003", "INTEROPERABILITY PULL", "TRANSFER", 405m, "233200000001", "94000000003", "KOFI MENSAH 233240000004 from OTHER", true);
        var m = Assert.Single(StatementMatcher.Match([line], [claim]));
        Assert.Equal(StatementMatchLevel.Possible, m.Level);
    }

    [Fact]
    public void Same_amount_alone_is_not_enough()
    {
        var claim = Claim("233240000002", "Abena Mensah", 200m, "AAA111", new DateOnly(2026, 11, 26));
        Assert.Empty(StatementMatcher.Match([Line("233249999999", "KWAME BOATENG", 200m, "94000000009", Nov26)], [claim]));
    }

    [Fact]
    public void A_payment_outside_the_date_window_is_not_matched()
    {
        var claim = Claim("233240000002", "Abena Mensah", 200m, "AAA111", new DateOnly(2026, 11, 10));
        Assert.Empty(StatementMatcher.Match([Line("233240000002", "ABENA MENSAH", 200m, "94000000001", Nov26)], [claim]));
    }

    [Fact]
    public void One_line_pays_only_one_claim()
    {
        var a = Claim("233240000002", "Abena Mensah", 200m, "AAA111", new DateOnly(2026, 11, 26));
        var b = Claim("233240000002", "Abena Mensah", 200m, "BBB222", new DateOnly(2026, 11, 26));
        Assert.Single(StatementMatcher.Match([Line("233240000002", "ABENA MENSAH", 200m, "94000000001", Nov26)], [a, b]));
    }

    [Theory]
    [InlineData("ABENA MENSAH", "Abena Mensah", true)]
    [InlineData("MENSAH ABENA OWUSU", "abena mensah", true)]
    [InlineData("ABENA", "Abena Mensah", false)]
    [InlineData("KWAME BOATENG", "Abena Mensah", false)]
    public void Names_need_two_words_in_common(string a, string b, bool expected) =>
        Assert.Equal(expected, StatementMatcher.NamesOverlap(a, b));
}
