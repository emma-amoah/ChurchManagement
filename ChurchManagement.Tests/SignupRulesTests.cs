using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Platform;
using Xunit;

namespace ChurchManagement.Tests;

public class SignupRulesTests
{
    [Theory]
    [InlineData("Christ Temple", "christ-temple")]
    [InlineData("  Christ  Temple, Accra!  ", "christ-temple-accra")]
    [InlineData("Église de Grâce", "eglise-de-grace")]
    [InlineData("House 4 Christ", "house-4-christ")]
    public void A_church_name_becomes_a_tidy_code(string name, string expected) => Assert.Equal(expected, SignupRules.Slug(name));

    [Fact]
    public void A_long_name_is_cut_to_the_code_limit_without_a_trailing_hyphen()
    {
        var code = SignupRules.Slug("The Royal Priesthood International Church of Christ Ministries");
        Assert.True(code.Length <= 30);
        Assert.False(code.EndsWith('-'));
        Assert.Null(SignupRules.CodeProblem(code));
    }

    [Theory]
    [InlineData("ab")]          // too short
    [InlineData("-church")]     // starts with a hyphen
    [InlineData("church-")]     // ends with one
    [InlineData("has space")]
    [InlineData("")]
    public void Codes_of_the_wrong_shape_are_refused(string code) => Assert.NotNull(SignupRules.CodeProblem(code));

    [Theory]
    [InlineData("admin")]
    [InlineData("platform")]
    [InlineData("Overseer")]
    public void Reserved_words_are_refused(string code) => Assert.NotNull(SignupRules.CodeProblem(code));

    [Fact]
    public void An_ordinary_code_is_accepted() => Assert.Null(SignupRules.CodeProblem("christ-temple"));

    [Fact]
    public void The_trial_starts_when_the_email_is_confirmed_and_runs_three_weeks()
    {
        var now = new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);
        var church = new Tenant { Status = TenantStatus.Unverified };

        Assert.Equal(SubscriptionRules.Unverified, SubscriptionRules.Effective(church, now));
        Assert.True(SubscriptionRules.IsReadOnly(SubscriptionRules.Unverified));

        SignupRules.StartTrial(church, now);
        Assert.Equal(TenantStatus.Trial, church.Status);
        Assert.Equal(now.AddDays(21), church.TrialEndsAt);
        Assert.Equal(SubscriptionRules.Trial, SubscriptionRules.Effective(church, now.AddDays(20)));
        Assert.Equal(SubscriptionRules.Expired, SubscriptionRules.Effective(church, now.AddDays(22)));
    }
}

public class PlansOnOfferTests
{
    private static Plan P(string code, decimal price, bool active = true) => new() { Code = code, Name = code, MonthlyPrice = price, IsActive = active };

    [Fact]
    public void Only_active_priced_plans_other_than_the_trial_are_shown()
    {
        Assert.True(SignupRules.IsForSale(P("starter", 150)));
        Assert.False(SignupRules.IsForSale(P("basic", 0)));          // not priced yet
        Assert.False(SignupRules.IsForSale(P("old", 100, active: false)));
        Assert.False(SignupRules.IsForSale(P("trial", 100)));        // the hidden trial plan
        Assert.False(SignupRules.IsForSale(P("TRIAL", 100)));
    }
}
