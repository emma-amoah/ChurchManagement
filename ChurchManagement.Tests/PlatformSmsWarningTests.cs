using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Sms;
using Microsoft.Extensions.Options;
using Xunit;

namespace ChurchManagement.Tests;

public class PlatformSmsWarningTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private sealed class FixedBalance(decimal balance) : ISmsBalanceReader
    {
        public Task<SmsBalance> GetAsync(CancellationToken ct) => Task.FromResult(new SmsBalance(balance, 12, null));
    }

    private static readonly SmsOptions Configured = new()
    {
        Enabled = true, ApiKey = "key", SenderId = "Overseer", LowBalanceWarning = 200
    };

    private PlatformSmsService Service(decimal balance) =>
        new(fx.Db(null), new FixedBalance(balance), Options.Create(Configured), TimeProvider.System);

    [Fact]
    public async Task The_owner_can_choose_set_and_reset_their_own_warning_level()
    {
        // Nothing chosen yet: the configured default applies
        var start = await Service(150).GetAsync(CancellationToken.None);
        Assert.Equal(200, start.LowBalanceWarning);
        Assert.Equal(200, start.DefaultLowBalanceWarning);
        Assert.False(start.WarningIsCustom);
        Assert.True(start.IsLow);

        // A lower own level: 150 is no longer low
        var lower = await Service(150).SetWarningAsync(100, CancellationToken.None);
        Assert.Equal(100, lower.LowBalanceWarning);
        Assert.True(lower.WarningIsCustom);
        Assert.False(lower.IsLow);

        // It is remembered by a fresh request, and a higher level warns again
        var again = await Service(150).SetWarningAsync(500, CancellationToken.None);
        Assert.Equal(500, again.LowBalanceWarning);
        Assert.True(again.IsLow);
        Assert.Equal(500, (await Service(150).GetAsync(CancellationToken.None)).LowBalanceWarning);

        // Zero is allowed (warn only when it is all gone)
        var zero = await Service(0).SetWarningAsync(0, CancellationToken.None);
        Assert.Equal(0, zero.LowBalanceWarning);
        Assert.True(zero.WarningIsCustom);
        Assert.True(zero.IsLow);

        // null goes back to the default
        var reset = await Service(150).SetWarningAsync(null, CancellationToken.None);
        Assert.Equal(200, reset.LowBalanceWarning);
        Assert.False(reset.WarningIsCustom);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1_000_001)]
    public async Task A_warning_level_out_of_range_is_refused(int level) =>
        await Assert.ThrowsAsync<BadRequestException>(() => Service(150).SetWarningAsync(level, CancellationToken.None));
}
