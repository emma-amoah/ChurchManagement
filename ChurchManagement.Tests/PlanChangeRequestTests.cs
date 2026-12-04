using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Push;
using ChurchManagement.Api.Services.Sms;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ChurchManagement.Tests;

// A church asks for another plan; the platform administrator approves or declines.
public class PlanChangeRequestTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private sealed class FakeUser(Guid? id) : ICurrentUser
    {
        public Guid? UserId => id;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");

    private static string Short() => Guid.NewGuid().ToString("N")[..8];

    private sealed record World(Guid Church, Guid Admin, Plan Current, Plan Bigger, Plan Smaller);

    private async Task<World> ArrangeAsync(int members = 0)
    {
        var current = new Plan { Code = "cur" + Short(), Name = "Current", MonthlyPrice = 100, MaxMembers = 50, MonthlySmsLimit = 300 };
        var bigger = new Plan { Code = "big" + Short(), Name = "Bigger", MonthlyPrice = 400, MaxMembers = 500 };
        var smaller = new Plan { Code = "sml" + Short(), Name = "Smaller", MonthlyPrice = 50, MaxMembers = 1 };
        var church = new Tenant { Name = "Church " + Short(), Code = "c" + Short(), Plan = current, Status = TenantStatus.Active };
        var admin = new ApplicationUser { UserName = Short(), Email = Short() + "@test.local", FullName = "Ama Admin", IsActive = true };

        await using (var db = fx.Db(null))
        {
            db.Plans.AddRange(bigger, smaller);
            db.Tenants.Add(church);
            await db.SaveChangesAsync();
            admin.TenantId = church.Id;
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        await using (var db = fx.Db(church.Id))
        {
            for (var i = 0; i < members; i++) db.Members.Add(new Member { FirstName = "Member", LastName = i.ToString() });
            await db.SaveChangesAsync();
        }

        return new World(church.Id, admin.Id, current, bigger, smaller);
    }

    // The service as one church's request sees it, or (no church) as the back office sees it
    private PlanRequestService Service(Guid? church, Guid? user = null)
    {
        var tenant = new TenantContext();
        if (church is { } id) tenant.Use(id);
        var db = fx.Db(church);
        var entitlements = new EntitlementService(db, new MemoryCache(new MemoryCacheOptions()), TimeProvider.System, tenant);
        var sms = new SmsAllowanceService(db, Options.Create(new SmsOptions { SenderId = "OVERSEER" }), tenant, TimeProvider.System);
        var bell = new NotificationService(db, new FakeUser(user), TimeProvider.System, tenant, new PushQueue(), NullLogger<NotificationService>.Instance);
        return new PlanRequestService(db, tenant, new FakeUser(user), entitlements, sms, bell, TimeProvider.System);
    }

    private async Task<Guid> WaitingIdAsync(Guid church)
    {
        await using var db = fx.Db(null);
        return (await db.PlanChangeRequests.SingleAsync(r => r.TenantId == church && r.Status == PlanRequestStatus.Pending)).Id;
    }

    private async Task<Guid> PlanOfAsync(Guid church)
    {
        await using var db = fx.Db(null);
        return (await db.Tenants.SingleAsync(t => t.Id == church)).PlanId;
    }

    private async Task<List<Notification>> BellAsync(Guid user)
    {
        await using var db = fx.Db(null);
        return await db.Notifications.IgnoreQueryFilters().Where(n => n.UserId == user).ToListAsync();
    }

    [SkippableFact]
    public async Task A_request_waits_and_does_not_change_the_plan()
    {
        NeedDatabase();
        var w = await ArrangeAsync(members: 2);

        var overview = await Service(w.Church, w.Admin).RequestAsync(w.Bigger.Code, CancellationToken.None);

        Assert.Equal(w.Current.Code, overview.CurrentPlanCode);
        Assert.Equal(w.Bigger.Code, overview.Pending?.PlanCode);
        Assert.Equal(2, overview.Usage.Members);
        Assert.Equal(50, overview.Usage.MaxMembers);
        Assert.Equal(1, overview.Usage.Users);
        Assert.Equal(300, overview.Usage.MaxTextsPerMonth);
        Assert.Equal(w.Current.Id, await PlanOfAsync(w.Church));
    }

    [SkippableFact]
    public async Task Choosing_another_plan_replaces_the_waiting_request_and_it_can_be_cancelled()
    {
        NeedDatabase();
        var w = await ArrangeAsync();

        await Service(w.Church, w.Admin).RequestAsync(w.Bigger.Code, CancellationToken.None);
        var second = await Service(w.Church, w.Admin).RequestAsync(w.Smaller.Code, CancellationToken.None);
        Assert.Equal(w.Smaller.Code, second.Pending?.PlanCode);
        await WaitingIdAsync(w.Church); // exactly one

        var after = await Service(w.Church, w.Admin).CancelAsync(CancellationToken.None);
        Assert.Null(after.Pending);
        await Assert.ThrowsAsync<NotFoundException>(() => Service(w.Church, w.Admin).CancelAsync(CancellationToken.None));
    }

    [SkippableFact]
    public async Task The_current_plan_and_unknown_plans_cannot_be_asked_for()
    {
        NeedDatabase();
        var w = await ArrangeAsync();

        await Assert.ThrowsAsync<BadRequestException>(() => Service(w.Church, w.Admin).RequestAsync(w.Current.Code, CancellationToken.None));
        await Assert.ThrowsAsync<BadRequestException>(() => Service(w.Church, w.Admin).RequestAsync("no-such-plan", CancellationToken.None));
    }

    [SkippableFact]
    public async Task Approving_moves_the_church_and_tells_whoever_asked()
    {
        NeedDatabase();
        var w = await ArrangeAsync();
        await Service(w.Church, w.Admin).RequestAsync(w.Bigger.Code, CancellationToken.None);
        var id = await WaitingIdAsync(w.Church);

        await Service(null).ApproveAsync(id, CancellationToken.None);

        Assert.Equal(w.Bigger.Id, await PlanOfAsync(w.Church));
        var notice = Assert.Single(await BellAsync(w.Admin));
        Assert.Equal(NotificationType.Plan, notice.Type);
        Assert.Equal("Your church is now on the Bigger plan.", notice.Body);
        Assert.Equal(w.Church, notice.TenantId);
        await Assert.ThrowsAsync<ConflictException>(() => Service(null).ApproveAsync(id, CancellationToken.None));
    }

    [SkippableFact]
    public async Task Declining_keeps_the_plan_and_gives_the_reason()
    {
        NeedDatabase();
        var w = await ArrangeAsync();
        await Service(w.Church, w.Admin).RequestAsync(w.Bigger.Code, CancellationToken.None);

        await Service(null).DeclineAsync(await WaitingIdAsync(w.Church), "Payment first", CancellationToken.None);

        Assert.Equal(w.Current.Id, await PlanOfAsync(w.Church));
        var notice = Assert.Single(await BellAsync(w.Admin));
        Assert.Equal("Your request for plan change to Bigger was declined. Reason: Payment first", notice.Body);
    }

    [SkippableFact]
    public async Task The_back_office_is_warned_when_the_church_is_too_big_for_the_plan()
    {
        NeedDatabase();
        var w = await ArrangeAsync(members: 3);
        await Service(w.Church, w.Admin).RequestAsync(w.Smaller.Code, CancellationToken.None);

        var row = (await Service(null).ListAsync(true, CancellationToken.None)).Single(r => r.ChurchId == w.Church);

        Assert.Equal("Ama Admin", row.RequestedByName);
        Assert.Equal("3 members, but Smaller allows 1.", Assert.Single(row.Warnings));
    }
}
