using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using Xunit;

namespace ChurchManagement.Tests;

// A ministry is open to see; a special group only to its current members and to Admin and Pastor.
public class SpecialGroupTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private sealed class NoNames : IUserNameLookup
    {
        public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }

    private sealed class FakeUser(Guid? id, params string[] roles) : ICurrentUser
    {
        public Guid? UserId => id;
        public string? IpAddress => null;
        public bool IsInRole(string role) => roles.Contains(role);
    }

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    private sealed class Recorder : INotificationPublisher
    {
        public List<(Guid User, NotificationType Type, string? Link)> Sent { get; } = [];

        public Task NotifyUserAsync(Guid userId, NotificationType type, string title, string body, string? link, CancellationToken ct)
        {
            Sent.Add((userId, type, link));
            return Task.CompletedTask;
        }

        public Task NotifyEveryoneAsync(NotificationType type, string title, string body, string? link, Guid? exceptUserId, CancellationToken ct) =>
            Task.CompletedTask;
    }

    private MinistryService Service(ICurrentUser who, Recorder? bell = null) =>
        new(fx.Db(fx.ChurchA), TimeProvider.System, new NoNames(), who, bell ?? new Recorder());

    private sealed record Setup(Guid UserId, Guid MemberId, Guid MyGroup, Guid OtherGroup, Guid Ministry);

    // A signed-in member who is in one special group, plus another group they are not in, and an ordinary ministry
    private async Task<Setup> ArrangeAsync()
    {
        var tag = Tag();
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), UserName = $"g-{tag}@example.test", Email = $"g-{tag}@example.test",
            FullName = "Group Tester", IsActive = true, TenantId = fx.ChurchA
        };
        await using (var platform = fx.Db(null)) { platform.Users.Add(user); await platform.SaveChangesAsync(); }

        await using var db = fx.Db(fx.ChurchA);
        var member = new Member { FirstName = "Grace", LastName = "Tester" + tag, Gender = Gender.Female, UserId = user.Id, MembershipStatus = MembershipStatus.Active };
        var mine = new Ministry { Name = "Building team " + tag, Kind = MinistryKind.SpecialGroup };
        var other = new Ministry { Name = "Harvest team " + tag, Kind = MinistryKind.SpecialGroup };
        var choir = new Ministry { Name = "Choir " + tag, Kind = MinistryKind.Ministry };
        db.Members.Add(member);
        db.Ministries.AddRange(mine, other, choir);
        await db.SaveChangesAsync();
        db.MinistryMembers.Add(new MinistryMember { MinistryId = mine.Id, MemberId = member.Id, Role = MinistryRole.Volunteer, JoinedOn = DateOnly.FromDateTime(DateTime.UtcNow) });
        await db.SaveChangesAsync();
        return new Setup(user.Id, member.Id, mine.Id, other.Id, choir.Id);
    }

    [SkippableFact]
    public async Task Adding_someone_to_a_special_group_tells_them_but_adding_to_a_ministry_does_not()
    {
        NeedDatabase();
        var s = await ArrangeAsync();
        var bell = new Recorder();
        var staff = Service(new FakeUser(Guid.NewGuid(), Roles.Pastor), bell);

        await staff.AddMemberAsync(s.OtherGroup, new AddMinistryMemberRequest { MemberId = s.MemberId, Role = MinistryRole.Volunteer }, callerIsStaff: true, CancellationToken.None);
        await staff.AddMemberAsync(s.Ministry, new AddMinistryMemberRequest { MemberId = s.MemberId, Role = MinistryRole.Volunteer }, callerIsStaff: true, CancellationToken.None);

        var sent = Assert.Single(bell.Sent);
        Assert.Equal(s.UserId, sent.User);
        Assert.Equal(NotificationType.Group, sent.Type);
        Assert.Equal($"/ministries/{s.OtherGroup}", sent.Link);
    }

    [SkippableFact]
    public async Task A_member_sees_ministries_and_only_their_own_groups()
    {
        NeedDatabase();
        var s = await ArrangeAsync();

        var list = await Service(new FakeUser(s.UserId, Roles.Member))
            .ListAsync(new MinistryListQuery { PageSize = 100 }, CancellationToken.None);

        Assert.Contains(list.Items, m => m.Id == s.Ministry);
        Assert.Contains(list.Items, m => m.Id == s.MyGroup);
        Assert.DoesNotContain(list.Items, m => m.Id == s.OtherGroup);
    }

    [SkippableFact]
    public async Task A_group_the_member_is_not_in_cannot_be_opened_or_its_roster_read()
    {
        NeedDatabase();
        var s = await ArrangeAsync();
        var svc = Service(new FakeUser(s.UserId, Roles.Member));

        await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(s.OtherGroup, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => svc.ListMembersAsync(s.OtherGroup, new MinistryRosterQuery(), CancellationToken.None));
        Assert.NotNull(await svc.GetAsync(s.MyGroup, CancellationToken.None));
    }

    [SkippableFact]
    public async Task Admin_and_Pastor_see_every_group()
    {
        NeedDatabase();
        var s = await ArrangeAsync();

        foreach (var role in new[] { Roles.Admin, Roles.Pastor })
        {
            var list = await Service(new FakeUser(Guid.NewGuid(), role))
                .ListAsync(new MinistryListQuery { PageSize = 100, Kind = MinistryKind.SpecialGroup }, CancellationToken.None);
            Assert.Contains(list.Items, m => m.Id == s.MyGroup);
            Assert.Contains(list.Items, m => m.Id == s.OtherGroup);
            Assert.DoesNotContain(list.Items, m => m.Id == s.Ministry);
        }
    }

    [SkippableFact]
    public async Task Someone_who_left_the_group_no_longer_sees_it()
    {
        NeedDatabase();
        var s = await ArrangeAsync();
        await using (var db = fx.Db(fx.ChurchA))
        {
            var row = db.MinistryMembers.Single(x => x.MinistryId == s.MyGroup && x.MemberId == s.MemberId);
            row.LeftOn = DateOnly.FromDateTime(DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        var list = await Service(new FakeUser(s.UserId, Roles.Member)).ListAsync(new MinistryListQuery { PageSize = 100 }, CancellationToken.None);

        Assert.DoesNotContain(list.Items, m => m.Id == s.MyGroup);
    }

    [SkippableFact]
    public async Task An_end_date_is_kept_for_a_group_and_dropped_for_a_ministry()
    {
        NeedDatabase();
        var svc = Service(new FakeUser(Guid.NewGuid(), Roles.Pastor));
        var end = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);

        var group = await svc.CreateAsync(new CreateMinistryRequest { Name = "Camp " + Tag(), Kind = MinistryKind.SpecialGroup, EndsOn = end }, CancellationToken.None);
        var ministry = await svc.CreateAsync(new CreateMinistryRequest { Name = "Ushers " + Tag(), Kind = MinistryKind.Ministry, EndsOn = end }, CancellationToken.None);

        Assert.Equal(end, group.EndsOn);
        Assert.Null(ministry.EndsOn);
        Assert.Equal(MinistryKind.SpecialGroup, group.Kind);
    }
}
