using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Push;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ChurchManagement.Tests;

// The bell: each account sees, counts and clears only its own notifications.
public class NotificationTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private sealed class FakeUser(Guid? id) : ICurrentUser
    {
        public Guid? UserId => id;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }

    private sealed class NoNames : IUserNameLookup
    {
        public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");

    private NotificationService As(Guid church, Guid? user, IPushQueue? pushQueue = null)
    {
        var tenant = new TenantContext();
        tenant.Use(church);
        return new NotificationService(fx.Db(church), new FakeUser(user), TimeProvider.System, tenant, pushQueue ?? new PushQueue(), NullLogger<NotificationService>.Instance);
    }

    private async Task<Guid> AddUserAsync(Guid church, bool active = true)
    {
        var tag = Guid.NewGuid().ToString("N")[..10];
        var user = new ApplicationUser { UserName = tag, Email = tag + "@test.local", FullName = "User " + tag, TenantId = church, IsActive = active };
        await using var db = fx.Db(null);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static readonly NotificationListQuery All = new() { PageSize = 100 };

    [SkippableFact]
    public async Task Each_person_only_sees_their_own_notifications()
    {
        NeedDatabase();
        var ann = await AddUserAsync(fx.ChurchA);
        var ben = await AddUserAsync(fx.ChurchA);

        await As(fx.ChurchA, null).NotifyUserAsync(ann, NotificationType.GiftConfirmed, "For Ann", "Thanks", "/me", CancellationToken.None);

        var annList = await As(fx.ChurchA, ann).ListAsync(All, CancellationToken.None);
        var benList = await As(fx.ChurchA, ben).ListAsync(All, CancellationToken.None);

        Assert.Single(annList.Items);
        Assert.Equal("For Ann", annList.Items[0].Title);
        Assert.Empty(benList.Items);
        Assert.Equal(1, await As(fx.ChurchA, ann).UnreadCountAsync(CancellationToken.None));
        Assert.Equal(0, await As(fx.ChurchA, ben).UnreadCountAsync(CancellationToken.None));
    }

    [SkippableFact]
    public async Task Reading_one_lowers_the_count_and_read_all_clears_it()
    {
        NeedDatabase();
        var ann = await AddUserAsync(fx.ChurchA);
        var pub = As(fx.ChurchA, null);
        for (var i = 1; i <= 3; i++)
            await pub.NotifyUserAsync(ann, NotificationType.General, "Note " + i, "Body", null, CancellationToken.None);

        var me = As(fx.ChurchA, ann);
        var first = (await me.ListAsync(All, CancellationToken.None)).Items[0];
        await me.MarkReadAsync(first.Id, CancellationToken.None);
        Assert.Equal(2, await me.UnreadCountAsync(CancellationToken.None));

        var unread = await me.ListAsync(new NotificationListQuery { PageSize = 100, UnreadOnly = true }, CancellationToken.None);
        Assert.Equal(2, unread.TotalCount);

        await me.MarkAllReadAsync(CancellationToken.None);
        Assert.Equal(0, await me.UnreadCountAsync(CancellationToken.None));
        Assert.Equal(3, (await me.ListAsync(All, CancellationToken.None)).TotalCount); // still listed, just read
    }

    [SkippableFact]
    public async Task Nobody_can_mark_someone_elses_notification_as_read()
    {
        NeedDatabase();
        var ann = await AddUserAsync(fx.ChurchA);
        var ben = await AddUserAsync(fx.ChurchA);
        await As(fx.ChurchA, null).NotifyUserAsync(ann, NotificationType.General, "Private", "Body", null, CancellationToken.None);
        var id = (await As(fx.ChurchA, ann).ListAsync(All, CancellationToken.None)).Items[0].Id;

        await Assert.ThrowsAsync<NotFoundException>(() => As(fx.ChurchA, ben).MarkReadAsync(id, CancellationToken.None));
        Assert.Equal(1, await As(fx.ChurchA, ann).UnreadCountAsync(CancellationToken.None));
    }

    [SkippableFact]
    public async Task An_announcement_reaches_active_accounts_of_that_church_except_the_author()
    {
        NeedDatabase();
        var author = await AddUserAsync(fx.ChurchA);
        var member = await AddUserAsync(fx.ChurchA);
        var gone = await AddUserAsync(fx.ChurchA, active: false);
        var otherChurch = await AddUserAsync(fx.ChurchB);

        await As(fx.ChurchA, author).NotifyEveryoneAsync(NotificationType.Announcement, "Harvest Sunday", "Bring a gift", "/", author, CancellationToken.None);

        Assert.Equal(1, await As(fx.ChurchA, member).UnreadCountAsync(CancellationToken.None));
        Assert.Equal(0, await As(fx.ChurchA, author).UnreadCountAsync(CancellationToken.None));
        Assert.Equal(0, await As(fx.ChurchA, gone).UnreadCountAsync(CancellationToken.None));
        Assert.Equal(0, await As(fx.ChurchB, otherChurch).UnreadCountAsync(CancellationToken.None));
    }

    [SkippableFact]
    public async Task A_very_long_message_is_clipped_not_refused()
    {
        NeedDatabase();
        var ann = await AddUserAsync(fx.ChurchA);
        await As(fx.ChurchA, null).NotifyUserAsync(ann, NotificationType.Announcement, new string('T', 400), new string('B', 2000), null, CancellationToken.None);

        var row = (await As(fx.ChurchA, ann).ListAsync(All, CancellationToken.None)).Items.Single();
        Assert.Equal(150, row.Title.Length);
        Assert.Equal(500, row.Body.Length);
    }
}

public class PushHandOffTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private sealed class Recording : IPushQueue
    {
        public List<PushJob> Jobs { get; } = [];
        public void Enqueue(PushJob job) => Jobs.Add(job);
        public IAsyncEnumerable<PushJob> ReadAllAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class NobodyUser : ICurrentUser
    {
        public Guid? UserId => null;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }

    private NotificationService Service(Recording queue)
    {
        var tenant = new TenantContext();
        tenant.Use(fx.ChurchA);
        return new NotificationService(fx.Db(fx.ChurchA), new NobodyUser(), TimeProvider.System, tenant, queue, NullLogger<NotificationService>.Instance);
    }

    [SkippableFact]
    public async Task A_notification_also_queues_a_push_alert_and_money_details_stay_off_the_lock_screen()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        var queue = new Recording();
        var user = Guid.NewGuid();

        await Service(queue).NotifyUserAsync(user, NotificationType.GiftConfirmed, "Gift confirmed", "Your GHS 500.00 gift to Tithe was confirmed.", "/me", CancellationToken.None);
        await Service(queue).NotifyUserAsync(user, NotificationType.Group, "Added to a group", "You have been added to Building team.", "/ministries/1", CancellationToken.None);

        Assert.Equal(2, queue.Jobs.Count);
        Assert.DoesNotContain("500", queue.Jobs[0].Body);
        Assert.Equal("Open Overseer to see the details.", queue.Jobs[0].Body);
        Assert.Equal("You have been added to Building team.", queue.Jobs[1].Body);
        Assert.Equal(new[] { user }, queue.Jobs[1].UserIds.ToArray());
        Assert.Equal(fx.ChurchA, queue.Jobs[1].TenantId);
    }
}
