using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Sms;
using ChurchManagement.Api.Services.Tenancy;
using Xunit;

namespace ChurchManagement.Tests;

public class SmsAllowanceMathTests
{
    private static SmsAllowance Plan(int? limit, int used, int wallet) => new("S", true, limit, used, wallet);

    [Fact]
    public void The_plans_texts_go_first_and_the_wallet_covers_only_the_rest()
    {
        var a = Plan(limit: 100, used: 90, wallet: 20); // 10 left on the plan
        Assert.True(a.Covers(10));
        Assert.Equal(0, a.FromWallet(10));
        Assert.True(a.Covers(30)); // 10 from the plan + 20 from the wallet
        Assert.Equal(20, a.FromWallet(30));
        Assert.False(a.Covers(31));
    }

    [Fact]
    public void With_the_plan_limit_used_up_everything_comes_from_the_wallet()
    {
        var a = Plan(limit: 100, used: 100, wallet: 5);
        Assert.True(a.Covers(5));
        Assert.Equal(5, a.FromWallet(5));
        Assert.False(a.Covers(6));
        Assert.False(Plan(100, 100, 0).Covers(1));
    }

    [Fact]
    public void A_plan_without_a_limit_never_touches_the_wallet()
    {
        var a = Plan(limit: null, used: 5000, wallet: 0);
        Assert.True(a.Covers(100_000));
        Assert.Equal(0, a.FromWallet(100_000));
    }
}

public class SmsWalletTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private (AppDbContext Db, SmsWalletService Wallet) ForChurch(Guid church)
    {
        var tenant = new TenantContext();
        tenant.Use(church);
        var db = fx.Db(church);
        return (db, new SmsWalletService(db, tenant));
    }

    private SmsWalletService Platform() => new(fx.Db(null), new TenantContext());

    private static SmsBroadcast Broadcast(params (int Segments, SmsRecipientStatus Status)[] recipients)
    {
        var b = new SmsBroadcast { Message = "m", AudienceLabel = "x", SenderId = "S" };
        foreach (var (segments, status) in recipients)
            b.Recipients.Add(new SmsRecipient { RecipientName = "A", Phone = "233241234567", Content = "m", Segments = segments, Status = status });
        return b;
    }

    [Fact]
    public async Task Credit_is_added_spent_refunded_and_never_goes_below_zero()
    {
        var ct = CancellationToken.None;

        // The platform owner adds credit
        var added = await Platform().AdjustAsync(fx.ChurchA, 100, "Welcome credit", ct);
        Assert.Equal(100, added.Credits);
        Assert.Single(added.Entries);
        Assert.Equal("Adjustment", added.Entries[0].Kind);

        // A broadcast takes 5 parts; 2 of them then fail
        var (db, wallet) = ForChurch(fx.ChurchA);
        var first = Broadcast((3, SmsRecipientStatus.Sent), (2, SmsRecipientStatus.Failed));
        db.SmsBroadcasts.Add(first);
        await wallet.TakeAsync(5, first.Id, ct);
        await db.SaveChangesAsync(ct);
        Assert.Equal(95, (await ForChurch(fx.ChurchA).Wallet.GetAsync(ct)).Credits);

        // The failed parts are given back, once
        await ForChurch(fx.ChurchA).Wallet.RefundFailedAsync(first.Id, ct);
        await ForChurch(fx.ChurchA).Wallet.RefundFailedAsync(first.Id, ct);
        var afterFirst = await ForChurch(fx.ChurchA).Wallet.GetAsync(ct);
        Assert.Equal(97, afterFirst.Credits);
        Assert.Equal(1, afterFirst.Entries.Count(e => e.Kind == "Refund"));

        // Only 1 part came from the wallet (the plan covered the rest), so at most 1 can come back even though 4 failed
        var (db2, wallet2) = ForChurch(fx.ChurchA);
        var second = Broadcast((4, SmsRecipientStatus.Failed));
        db2.SmsBroadcasts.Add(second);
        await wallet2.TakeAsync(1, second.Id, ct);
        await db2.SaveChangesAsync(ct);
        await ForChurch(fx.ChurchA).Wallet.RefundFailedAsync(second.Id, ct);
        Assert.Equal(97, (await ForChurch(fx.ChurchA).Wallet.GetAsync(ct)).Credits);

        // Nothing taken from the wallet, nothing to give back
        var (db3, wallet3) = ForChurch(fx.ChurchA);
        var third = Broadcast((2, SmsRecipientStatus.Failed));
        db3.SmsBroadcasts.Add(third);
        await db3.SaveChangesAsync(ct);
        await wallet3.RefundFailedAsync(third.Id, ct);
        Assert.Equal(97, (await ForChurch(fx.ChurchA).Wallet.GetAsync(ct)).Credits);

        // More than the church has is refused
        var (_, wallet4) = ForChurch(fx.ChurchA);
        await Assert.ThrowsAsync<BadRequestException>(() => wallet4.TakeAsync(1000, Guid.NewGuid(), ct));

        // The owner cannot take away more than there is, or adjust by nothing
        await Assert.ThrowsAsync<BadRequestException>(() => Platform().AdjustAsync(fx.ChurchA, -5000, null, ct));
        await Assert.ThrowsAsync<BadRequestException>(() => Platform().AdjustAsync(fx.ChurchA, 0, null, ct));
        var taken = await Platform().AdjustAsync(fx.ChurchA, -7, "Correction", ct);
        Assert.Equal(90, taken.Credits);

        // Another church sees none of it
        var other = await ForChurch(fx.ChurchB).Wallet.GetAsync(ct);
        Assert.Equal(0, other.Credits);
        Assert.Empty(other.Entries);
    }
}
