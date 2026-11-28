using ChurchManagement.Api.Helpers;
using Xunit;

namespace ChurchManagement.Tests;

public class MomoRulesTests
{
    [Theory]
    [InlineData("mp261112ab", "MP261112AB")]
    [InlineData(" 12345 67890 ", "1234567890")]
    [InlineData("MP-2611-12AB", "MP261112AB")]
    public void Transaction_ids_are_cleaned_up(string raw, string expected)
    {
        Assert.True(MomoRules.TryNormalizeTransactionId(raw, out var id));
        Assert.Equal(expected, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("ABC#12345")]
    [InlineData("123456789012345678901234567890123")]
    public void Bad_transaction_ids_are_refused(string? raw) =>
        Assert.False(MomoRules.TryNormalizeTransactionId(raw, out _));

    [Fact]
    public void Member_reference_is_stable_and_short()
    {
        var id = Guid.Parse("0192f1c2-aaaa-7bbb-8ccc-00112233445f");
        Assert.Equal("G33445F", MomoRules.MemberReference(id));
        Assert.Equal(MomoRules.MemberReference(id), MomoRules.MemberReference(id));
    }

    [Theory]
    [InlineData("10", true)]
    [InlineData("10.5", true)]
    [InlineData("10.55", true)]
    [InlineData("10.555", false)]
    public void Amounts_have_at_most_two_decimals(string value, bool ok) =>
        Assert.Equal(ok, MomoRules.HasAtMostTwoDecimals(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("mtn", "MTN")]
    [InlineData(" Telecel ", "Telecel")]
    [InlineData("airteltigo", "AirtelTigo")]
    [InlineData(null, null)]
    [InlineData("", null)]
    public void Networks_are_matched_ignoring_case(string? raw, string? expected)
    {
        Assert.True(MomoRules.TryNormalizeNetwork(raw, out var network));
        Assert.Equal(expected, network);
    }

    [Fact]
    public void Unknown_network_is_refused() =>
        Assert.False(MomoRules.TryNormalizeNetwork("Vodafone Cash", out _));

    [Fact]
    public void Monthly_batch_is_the_first_of_the_month_with_a_stable_name()
    {
        var (date, description) = MomoRules.MonthlyBatch(new DateOnly(2026, 11, 28));
        Assert.Equal(new DateOnly(2026, 11, 1), date);
        Assert.Equal("Mobile money Nov 2026", description);
    }
}
