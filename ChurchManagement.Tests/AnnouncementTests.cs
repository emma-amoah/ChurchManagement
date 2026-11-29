using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Xunit;

namespace ChurchManagement.Tests;

// Who sees which announcements: members only the current ones, Admin and Pastor also the expired.
public class AnnouncementTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private sealed class NoNames : IUserNameLookup
    {
        public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }

    private sealed class Quiet : INotificationPublisher
    {
        public Task NotifyUserAsync(Guid userId, NotificationType type, string title, string body, string? link, CancellationToken ct) => Task.CompletedTask;
        public Task NotifyEveryoneAsync(NotificationType type, string title, string body, string? link, Guid? exceptUserId, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Nobody : ICurrentUser
    {
        public Guid? UserId => null;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private AnnouncementService Service(Guid church) => new(fx.Db(church), new NoNames(), TimeProvider.System, new Quiet(), new Nobody());

    private static CreateAnnouncementRequest Notice(string title, bool pinned = false, DateOnly? expires = null) =>
        new() { Title = title, Body = "Details for " + title, IsPinned = pinned, ExpiresOn = expires };

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    [SkippableFact]
    public async Task A_member_sees_current_notices_but_not_expired_ones()
    {
        NeedDatabase();
        var tag = Tag();
        var svc = Service(fx.ChurchA);
        var open = await svc.CreateAsync(Notice("Open " + tag), CancellationToken.None);
        var until = await svc.CreateAsync(Notice("Until today " + tag, expires: Today), CancellationToken.None);

        var list = await svc.ListAsync(new AnnouncementListQuery { PageSize = 100 }, canManage: false, CancellationToken.None);

        Assert.Contains(list.Items, a => a.Id == open.Id);
        Assert.Contains(list.Items, a => a.Id == until.Id); // the last day still counts
        Assert.All(list.Items, a => Assert.False(a.IsExpired));
    }

    [SkippableFact]
    public async Task A_notice_that_has_expired_is_hidden_from_members_but_staff_can_ask_for_it()
    {
        NeedDatabase();
        var tag = Tag();
        var svc = Service(fx.ChurchA);
        var created = await svc.CreateAsync(Notice("Soon gone " + tag, expires: Today), CancellationToken.None);

        // Move its last day into the past directly: the API refuses to save a past date
        await using (var db = fx.Db(fx.ChurchA))
        {
            var row = db.Announcements.Single(a => a.Id == created.Id);
            row.ExpiresOn = Today.AddDays(-1);
            await db.SaveChangesAsync();
        }

        var member = await svc.ListAsync(new AnnouncementListQuery { PageSize = 100, IncludeExpired = true }, canManage: false, CancellationToken.None);
        var staff = await svc.ListAsync(new AnnouncementListQuery { PageSize = 100, IncludeExpired = true }, canManage: true, CancellationToken.None);

        Assert.DoesNotContain(member.Items, a => a.Id == created.Id); // includeExpired is ignored for a member
        Assert.Contains(staff.Items, a => a.Id == created.Id && a.IsExpired);
        await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(created.Id, canManage: false, CancellationToken.None));
        Assert.NotNull(await svc.GetAsync(created.Id, canManage: true, CancellationToken.None));
    }

    [SkippableFact]
    public async Task Pinned_notices_come_first()
    {
        NeedDatabase();
        var tag = Tag();
        var svc = Service(fx.ChurchA);
        var plain = await svc.CreateAsync(Notice("Plain " + tag), CancellationToken.None);
        var pinned = await svc.CreateAsync(Notice("Pinned " + tag, pinned: true), CancellationToken.None);
        var newer = await svc.CreateAsync(Notice("Newer plain " + tag), CancellationToken.None);

        var ids = (await svc.ListAsync(new AnnouncementListQuery { PageSize = 100 }, canManage: false, CancellationToken.None))
            .Items.Select(a => a.Id).ToList();

        Assert.True(ids.IndexOf(pinned.Id) < ids.IndexOf(newer.Id));
        Assert.True(ids.IndexOf(newer.Id) < ids.IndexOf(plain.Id)); // newest first among the unpinned
    }

    [SkippableFact]
    public async Task A_last_day_in_the_past_is_refused()
    {
        NeedDatabase();
        var svc = Service(fx.ChurchA);
        await Assert.ThrowsAsync<BadRequestException>(() =>
            svc.CreateAsync(Notice("Too late " + Tag(), expires: Today.AddDays(-1)), CancellationToken.None));
    }

    [SkippableFact]
    public async Task Another_church_does_not_see_the_notice()
    {
        NeedDatabase();
        var created = await Service(fx.ChurchA).CreateAsync(Notice("Ours " + Tag()), CancellationToken.None);

        var other = await Service(fx.ChurchB).ListAsync(new AnnouncementListQuery { PageSize = 100 }, canManage: true, CancellationToken.None);

        Assert.DoesNotContain(other.Items, a => a.Id == created.Id);
    }
}
