using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using Xunit;

namespace ChurchManagement.Tests;

public class BankingRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly DateOnly BatchDate = new(2026, 11, 1);

    [Fact]
    public void A_closed_batch_can_be_banked_today() =>
        Assert.Null(BankingRules.CheckBanking(GivingBatchStatus.Closed, false, Today, BatchDate, Today));

    [Fact]
    public void An_open_batch_cannot_be_banked() =>
        Assert.NotNull(BankingRules.CheckBanking(GivingBatchStatus.Open, false, Today, BatchDate, Today));

    [Fact]
    public void A_batch_cannot_be_banked_twice() =>
        Assert.NotNull(BankingRules.CheckBanking(GivingBatchStatus.Closed, true, Today, BatchDate, Today));

    [Fact]
    public void The_date_cannot_be_in_the_future() =>
        Assert.NotNull(BankingRules.CheckBanking(GivingBatchStatus.Closed, false, Today.AddDays(1), BatchDate, Today));

    [Fact]
    public void The_date_cannot_be_before_the_batch() =>
        Assert.NotNull(BankingRules.CheckBanking(GivingBatchStatus.Closed, false, BatchDate.AddDays(-1), BatchDate, Today));
}
