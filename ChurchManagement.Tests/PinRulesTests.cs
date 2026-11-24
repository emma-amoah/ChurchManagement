using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using Xunit;

namespace ChurchManagement.Tests;

public class PinRulesTests
{
    [Theory]
    [InlineData("4829")]
    [InlineData("1357")]
    [InlineData("0709")]
    public void Ordinary_pins_are_accepted(string pin) => Assert.Null(PinRules.Validate(pin));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    [InlineData("12 4")]
    public void Wrong_length_or_non_digits_are_rejected(string? pin) => Assert.NotNull(PinRules.Validate(pin));

    [Theory]
    [InlineData("1111")]
    [InlineData("0000")]
    [InlineData("1234")]
    [InlineData("4321")]
    [InlineData("6789")]
    public void Trivial_pins_are_rejected(string pin) => Assert.NotNull(PinRules.Validate(pin));

    [Fact]
    public void Admin_pastor_and_treasurer_must_have_a_pin_but_members_need_not()
    {
        Assert.True(PinRules.MustSetPin([Roles.Admin]));
        Assert.True(PinRules.MustSetPin([Roles.Pastor]));
        Assert.True(PinRules.MustSetPin([Roles.Treasurer]));
        Assert.False(PinRules.MustSetPin([Roles.Member]));
        Assert.False(PinRules.MustSetPin([]));
    }

    private static readonly DateTime T = new(2026, 11, 24, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void No_pin_set_never_asks()
        => Assert.False(PinRules.IsPinRequired(false, true, T, T.AddDays(3), 30, 15));

    [Fact]
    public void Short_gap_does_not_ask_but_long_gap_does()
    {
        Assert.False(PinRules.IsPinRequired(true, false, T, T.AddMinutes(44), 30, 15 + 0));
        Assert.True(PinRules.IsPinRequired(true, false, T, T.AddMinutes(46), 30, 15));
    }

    [Fact]
    public void A_locked_token_always_asks_even_right_after()
        => Assert.True(PinRules.IsPinRequired(true, true, T, T.AddMinutes(1), 30, 15));
}
