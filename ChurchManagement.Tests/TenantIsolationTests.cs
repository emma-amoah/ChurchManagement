using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ChurchManagement.Tests;

// The promise of the platform: one church never sees or changes another church's data.
public class TenantIsolationTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private static string Unique(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private static Member NewMember(string first) => new() { FirstName = first, LastName = "Tester", Gender = Gender.Male };

    [SkippableFact]
    public async Task A_church_only_sees_its_own_rows()
    {
        NeedDatabase();
        var mine = Unique("Choir");
        var theirs = Unique("Ushers");

        await using (var a = fx.Db(fx.ChurchA)) { a.Ministries.Add(new Ministry { Name = mine }); await a.SaveChangesAsync(); }
        await using (var b = fx.Db(fx.ChurchB)) { b.Ministries.Add(new Ministry { Name = theirs }); await b.SaveChangesAsync(); }

        await using var seesA = fx.Db(fx.ChurchA);
        Assert.Contains(await seesA.Ministries.Select(m => m.Name).ToListAsync(), n => n == mine);
        Assert.DoesNotContain(await seesA.Ministries.Select(m => m.Name).ToListAsync(), n => n == theirs);

        await using var seesB = fx.Db(fx.ChurchB);
        Assert.Contains(await seesB.Ministries.Select(m => m.Name).ToListAsync(), n => n == theirs);
        Assert.DoesNotContain(await seesB.Ministries.Select(m => m.Name).ToListAsync(), n => n == mine);
    }

    [SkippableFact]
    public async Task With_no_church_selected_nothing_is_visible()
    {
        NeedDatabase();
        await using (var a = fx.Db(fx.ChurchA)) { a.Households.Add(new Household { Name = Unique("Home") }); await a.SaveChangesAsync(); }

        await using var nobody = fx.Db(null);
        Assert.Empty(await nobody.Households.ToListAsync());
        Assert.Empty(await nobody.Members.ToListAsync());
    }

    [SkippableFact]
    public async Task Another_churchs_record_cannot_be_found_by_its_id()
    {
        NeedDatabase();
        var member = NewMember(Unique("Ama"));
        await using (var a = fx.Db(fx.ChurchA)) { a.Members.Add(member); await a.SaveChangesAsync(); }

        await using var b = fx.Db(fx.ChurchB);
        Assert.Null(await b.Members.FirstOrDefaultAsync(m => m.Id == member.Id));
        Assert.Null(await b.Members.Include(m => m.Household).SingleOrDefaultAsync(m => m.Id == member.Id));
        Assert.Equal(0, await b.Members.CountAsync(m => m.Id == member.Id));

        await using var a2 = fx.Db(fx.ChurchA);
        Assert.NotNull(await a2.Members.FirstOrDefaultAsync(m => m.Id == member.Id));
    }

    [SkippableFact]
    public async Task New_rows_are_stamped_with_the_current_church()
    {
        NeedDatabase();
        var household = new Household { Name = Unique("Mensah") };
        await using var a = fx.Db(fx.ChurchA);
        a.Households.Add(household);
        await a.SaveChangesAsync();

        Assert.Equal(fx.ChurchA, household.TenantId);
    }

    [SkippableFact]
    public async Task Status_history_lines_are_stamped_too()
    {
        NeedDatabase();
        await using (var a = fx.Db(fx.ChurchA)) { a.Members.Add(NewMember(Unique("Kofi"))); await a.SaveChangesAsync(); }

        await using var check = fx.Db(null);
        Assert.True(await check.MembershipStatusHistory.IgnoreQueryFilters().AnyAsync(h => h.TenantId == fx.ChurchA));
        // and none of them is left without a real church
        Assert.False(await check.MembershipStatusHistory.IgnoreQueryFilters().AnyAsync(h => h.TenantId == Guid.Empty));
    }

    [SkippableFact]
    public async Task Writing_with_no_church_selected_is_refused()
    {
        NeedDatabase();
        await using var nobody = fx.Db(null);
        nobody.Households.Add(new Household { Name = Unique("Orphan") });

        await Assert.ThrowsAsync<InvalidOperationException>(() => nobody.SaveChangesAsync());
    }

    [SkippableFact]
    public async Task A_row_cannot_be_saved_to_a_different_church_than_the_one_in_use()
    {
        NeedDatabase();
        await using var a = fx.Db(fx.ChurchA);
        a.Households.Add(new Household { Name = Unique("Sneaky"), TenantId = fx.ChurchB });

        await Assert.ThrowsAsync<InvalidOperationException>(() => a.SaveChangesAsync());
    }

    [SkippableFact]
    public async Task The_database_refuses_a_church_that_does_not_exist()
    {
        NeedDatabase();
        await using var platform = fx.Db(null); // start-up/platform work may name the church itself
        platform.Households.Add(new Household { Name = Unique("Ghost"), TenantId = Guid.NewGuid() });

        await Assert.ThrowsAsync<DbUpdateException>(() => platform.SaveChangesAsync());
    }

    [SkippableFact]
    public async Task The_church_of_an_existing_row_cannot_be_changed()
    {
        NeedDatabase();
        var member = NewMember(Unique("Yaw"));
        await using (var a = fx.Db(fx.ChurchA)) { a.Members.Add(member); await a.SaveChangesAsync(); }

        await using (var a = fx.Db(fx.ChurchA))
        {
            var loaded = await a.Members.SingleAsync(m => m.Id == member.Id);
            loaded.TenantId = fx.ChurchB;       // an attempt to move it
            loaded.LastName = "Changed";
            await a.SaveChangesAsync();
        }

        await using var asA = fx.Db(fx.ChurchA);
        var stillMine = await asA.Members.SingleAsync(m => m.Id == member.Id);
        Assert.Equal(fx.ChurchA, stillMine.TenantId);
        Assert.Equal("Changed", stillMine.LastName); // the legitimate part of the edit went through

        await using var asB = fx.Db(fx.ChurchB);
        Assert.Null(await asB.Members.FirstOrDefaultAsync(m => m.Id == member.Id));
    }

    [SkippableFact]
    public async Task Deleted_rows_are_hidden_but_kept()
    {
        NeedDatabase();
        var household = new Household { Name = Unique("Gone") };
        await using (var a = fx.Db(fx.ChurchA)) { a.Households.Add(household); await a.SaveChangesAsync(); }

        await using (var a = fx.Db(fx.ChurchA))
        {
            a.Households.Remove(await a.Households.SingleAsync(h => h.Id == household.Id));
            await a.SaveChangesAsync();
        }

        await using var check = fx.Db(fx.ChurchA);
        Assert.Null(await check.Households.FirstOrDefaultAsync(h => h.Id == household.Id));
        var kept = await check.Households.IgnoreQueryFilters().SingleAsync(h => h.Id == household.Id);
        Assert.True(kept.IsDeleted);
    }

    [SkippableFact]
    public async Task Two_churches_can_use_the_same_name_but_one_church_cannot_repeat_it()
    {
        NeedDatabase();
        var name = Unique("Youth");
        await using (var a = fx.Db(fx.ChurchA)) { a.Ministries.Add(new Ministry { Name = name }); await a.SaveChangesAsync(); }
        await using (var b = fx.Db(fx.ChurchB)) { b.Ministries.Add(new Ministry { Name = name }); await b.SaveChangesAsync(); }

        await using var again = fx.Db(fx.ChurchA);
        again.Ministries.Add(new Ministry { Name = name });
        await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync());
    }
}
