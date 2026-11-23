using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Sms;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace ChurchManagement.Tests;

// Which sender ID a church's texts go out under, and how much of the monthly limit is used.
public class SmsAllowanceTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private const string DefaultSender = "OVERSEER";

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private static string Short() => Guid.NewGuid().ToString("N")[..8];

    // A church on a plan with the given texting rules
    private async Task<Guid> NewChurchAsync(bool planAllowsOwnSender, int? limit, string? senderId = null, bool approved = false)
    {
        await using var platform = fx.Db(null);
        var plan = new Plan { Code = "p" + Short(), Name = "Test plan", AllowCustomSenderId = planAllowsOwnSender, MonthlySmsLimit = limit };
        var church = new Tenant { Name = "Church " + Short(), Code = "c" + Short(), Plan = plan, SmsSenderId = senderId, SmsSenderApproved = approved };
        platform.Tenants.Add(church);
        await platform.SaveChangesAsync();
        return church.Id;
    }

    private async Task<SmsAllowance> AllowanceAsync(Guid church)
    {
        var tenant = new TenantContext();
        tenant.Use(church);
        await using var db = fx.Db(church);
        var options = Options.Create(new SmsOptions { SenderId = DefaultSender });
        return await new SmsAllowanceService(db, options, tenant, TimeProvider.System).GetAsync(CancellationToken.None);
    }

    private async Task AddTextAsync(Guid church, int segments, SmsRecipientStatus status)
    {
        await using var db = fx.Db(church);
        var broadcast = new SmsBroadcast { Message = "Hello", AudienceLabel = "Test", SenderId = DefaultSender };
        broadcast.Recipients.Add(new SmsRecipient
        {
            RecipientName = "Test", Phone = "233241234567", Content = "Hello", Segments = segments, Status = status
        });
        db.SmsBroadcasts.Add(broadcast);
        await db.SaveChangesAsync();
    }

    [SkippableFact]
    public async Task A_church_without_its_own_sender_uses_the_default()
    {
        NeedDatabase();
        var church = await NewChurchAsync(planAllowsOwnSender: true, limit: null);

        var allowed = await AllowanceAsync(church);

        Assert.Equal(DefaultSender, allowed.SenderId);
        Assert.True(allowed.UsingDefaultSender);
    }

    [SkippableFact]
    public async Task An_approved_sender_on_a_plan_that_includes_it_is_used()
    {
        NeedDatabase();
        var sender = "G" + Short();
        var church = await NewChurchAsync(planAllowsOwnSender: true, limit: null, senderId: sender, approved: true);

        var allowed = await AllowanceAsync(church);

        Assert.Equal(sender, allowed.SenderId);
        Assert.False(allowed.UsingDefaultSender);
    }

    [SkippableFact]
    public async Task A_sender_that_is_not_approved_yet_falls_back_to_the_default()
    {
        NeedDatabase();
        var church = await NewChurchAsync(planAllowsOwnSender: true, limit: null, senderId: "H" + Short(), approved: false);

        var allowed = await AllowanceAsync(church);

        Assert.Equal(DefaultSender, allowed.SenderId);
        Assert.True(allowed.UsingDefaultSender);
    }

    [SkippableFact]
    public async Task A_plan_without_custom_sender_ignores_the_stored_sender()
    {
        NeedDatabase();
        var church = await NewChurchAsync(planAllowsOwnSender: false, limit: null, senderId: "J" + Short(), approved: true);

        var allowed = await AllowanceAsync(church);

        Assert.Equal(DefaultSender, allowed.SenderId);
        Assert.True(allowed.UsingDefaultSender);
    }

    [SkippableFact]
    public async Task Usage_counts_text_segments_but_not_failed_texts_or_other_churches()
    {
        NeedDatabase();
        var church = await NewChurchAsync(planAllowsOwnSender: false, limit: 10);
        var other = await NewChurchAsync(planAllowsOwnSender: false, limit: 10);

        await AddTextAsync(church, 2, SmsRecipientStatus.Sent);     // counts 2
        await AddTextAsync(church, 1, SmsRecipientStatus.Pending);  // counts 1
        await AddTextAsync(church, 5, SmsRecipientStatus.Failed);   // never delivered: not counted
        await AddTextAsync(other, 4, SmsRecipientStatus.Sent);      // someone else's

        var allowed = await AllowanceAsync(church);

        Assert.Equal(3, allowed.UsedThisMonth);
        Assert.Equal(10, allowed.MonthlyLimit);
        Assert.Equal(7, allowed.Remaining);
    }

    [SkippableFact]
    public async Task A_plan_with_no_limit_has_no_remaining_figure()
    {
        NeedDatabase();
        var church = await NewChurchAsync(planAllowsOwnSender: false, limit: null);

        var allowed = await AllowanceAsync(church);

        Assert.Null(allowed.MonthlyLimit);
        Assert.Null(allowed.Remaining);
    }

    [SkippableFact]
    public async Task Two_churches_cannot_have_the_same_sender_id()
    {
        NeedDatabase();
        var sender = "K" + Short();
        await NewChurchAsync(planAllowsOwnSender: true, limit: null, senderId: sender, approved: true);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            NewChurchAsync(planAllowsOwnSender: true, limit: null, senderId: sender.ToLowerInvariant(), approved: true));
    }
}
