using ChurchManagement.Api.Services.Sms;
using Xunit;

namespace ChurchManagement.Tests;

public class SmsBalanceTests
{
    [Fact]
    public void Reads_balance_and_bonus()
    {
        var r = BmsBalanceReader.Parse("""{"status":"success","balance":4000,"bonus":70}""");
        Assert.Equal(4000m, r.Balance);
        Assert.Equal(70m, r.Bonus);
        Assert.Null(r.Error);
    }

    [Fact]
    public void Accepts_numbers_sent_as_text()
    {
        var r = BmsBalanceReader.Parse("""{"balance":"1234.5"}""");
        Assert.Equal(1234.5m, r.Balance);
        Assert.Null(r.Bonus);
    }

    [Theory]
    [InlineData("""{"status":"error","message":"bad key"}""")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void A_reply_without_a_balance_is_an_error_not_an_exception(string body)
    {
        var r = BmsBalanceReader.Parse(body);
        Assert.Null(r.Balance);
        Assert.False(string.IsNullOrEmpty(r.Error));
    }
}
