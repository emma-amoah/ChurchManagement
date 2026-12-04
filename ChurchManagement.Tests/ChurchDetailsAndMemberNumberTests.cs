using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ChurchManagement.Tests;

public class ChurchDetailRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    [Theory]
    [InlineData("Christ Temple", "CT")]
    [InlineData("The Church of Pentecost", "CP")]
    [InlineData("International Central Gospel Church Accra", "ICGC")]
    [InlineData("Bethel", "BE")]
    [InlineData("St. Peter's Chapel", "SPC")]
    [InlineData("123", "CH")]
    public void Initials_come_from_the_church_name(string name, string expected) =>
        Assert.Equal(expected, ChurchDetailRules.SuggestPrefix(name));

    [Fact]
    public void A_church_may_choose_its_own_initials_but_only_letters()
    {
        Assert.Equal("CTA", ChurchDetailRules.Prefix(" cta ", "Christ Temple"));
        Assert.Equal("CT", ChurchDetailRules.Prefix(null, "Christ Temple"));
        foreach (var bad in new[] { "C", "ABCDE", "C1", "C T" })
            Assert.Throws<BadRequestException>(() => ChurchDetailRules.Prefix(bad, "Christ Temple"));
    }

    [Fact]
    public void Location_and_date_are_checked()
    {
        var church = new Tenant();
        ChurchDetailRules.Apply(church, new DateOnly(1999, 5, 1), "greater accra", " Madina ", " ", true, Today);
        Assert.Equal("Greater Accra", church.Region);
        Assert.Equal("Madina", church.Town);
        Assert.Null(church.Area);

        Assert.Throws<BadRequestException>(() => ChurchDetailRules.Apply(church, null, "Ashanti", "Kumasi", null, true, Today));
        Assert.Throws<BadRequestException>(() => ChurchDetailRules.Apply(church, Today.AddDays(1), "Ashanti", "Kumasi", null, true, Today));
        Assert.Throws<BadRequestException>(() => ChurchDetailRules.Apply(church, Today, "Lagos", "Ikeja", null, true, Today));
        ChurchDetailRules.Apply(church, null, null, null, null, false, Today);   // the back office may leave them out
        Assert.Null(church.Region);
    }
}

public class MemberNumberTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static Member M(string first) => new() { FirstName = first, LastName = "Mensah", Gender = ChurchManagement.Api.Models.Gender.Female };

    [SkippableFact]
    public async Task Members_without_a_number_get_one_each_and_keep_it()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        await using (var setup = fx.Db(fx.ChurchA))
        {
            var archived = M("Esi");
            setup.Members.AddRange(M("Ama"), M("Akua"), archived);
            await setup.SaveChangesAsync();

            // Archived the way the app does it: loaded afresh, without its history
            await using var later = fx.Db(fx.ChurchA);
            later.Members.Remove(await later.Members.SingleAsync(m => m.Id == archived.Id));
            await later.SaveChangesAsync();
        }

        await using var db = fx.Db(null);
        Assert.Equal(3, await MemberNumbers.BackfillAsync(db, fx.ChurchA, CancellationToken.None));
        var first = await db.Members.IgnoreQueryFilters().AsNoTracking().Where(m => m.TenantId == fx.ChurchA && m.MemberNumber != "ZZ 1234567")
            .OrderBy(m => m.Id).Select(m => m.MemberNumber).ToListAsync();

        Assert.All(first, n => Assert.Matches("^GC [0-9]{7}$", n));   // "Grace Chapel"
        Assert.Equal(3, first.Distinct().Count());
        Assert.Equal(0, await MemberNumbers.BackfillAsync(db, fx.ChurchA, CancellationToken.None));
        Assert.Equal(first, await db.Members.IgnoreQueryFilters().AsNoTracking().Where(m => m.TenantId == fx.ChurchA && m.MemberNumber != "ZZ 1234567")
            .OrderBy(m => m.Id).Select(m => m.MemberNumber).ToListAsync());
    }

    [SkippableFact]
    public async Task The_database_refuses_the_same_number_twice_in_one_church_but_not_in_two()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        async Task Add(Guid church, string name)
        {
            await using var db = fx.Db(church);
            var m = M(name);
            m.MemberNumber = "ZZ 1234567";
            db.Members.Add(m);
            await db.SaveChangesAsync();
        }

        await Add(fx.ChurchB, "Abena");
        await Add(fx.ChurchA, "Adwoa");
        await Assert.ThrowsAsync<DbUpdateException>(() => Add(fx.ChurchB, "Yaa"));
    }
}
