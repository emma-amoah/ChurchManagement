using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace ChurchManagement.Tests;

public class ChurchRoleTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private ChurchRoleService For(Guid church)
    {
        var tenant = new TenantContext();
        tenant.Use(church);
        return new ChurchRoleService(fx.Db(church), tenant, new HttpContextAccessor());
    }

    private async Task SeedBuiltInAsync(Guid church)
    {
        var db = fx.Db(church);
        foreach (var name in Roles.All)
            db.ChurchRoles.Add(new ChurchRole { TenantId = church, Name = name, IsSystem = true, Permissions = Permissions.Join(Permissions.DefaultsFor(name)) });
        await db.SaveChangesAsync();
    }

    private static SaveRoleRequest Req(string name, params string[] permissions) => new() { Name = name, Permissions = [.. permissions] };

    [Fact]
    public async Task A_church_can_make_edit_and_delete_its_own_role_but_not_use_a_name_twice()
    {
        var ct = CancellationToken.None;
        await SeedBuiltInAsync(fx.ChurchA);

        var made = await For(fx.ChurchA).CreateAsync(Req("Media team", Permissions.AnnouncementsManage, Permissions.EventsManage, Permissions.EventsManage), ct);
        Assert.False(made.IsSystem);
        Assert.Equal([Permissions.EventsManage, Permissions.AnnouncementsManage], made.Permissions); // once each, catalogue order

        await Assert.ThrowsAsync<ConflictException>(() => For(fx.ChurchA).CreateAsync(Req("Media team"), ct));
        await Assert.ThrowsAsync<ConflictException>(() => For(fx.ChurchA).CreateAsync(Req("Admin"), ct));
        await Assert.ThrowsAsync<BadRequestException>(() => For(fx.ChurchA).CreateAsync(Req("Bad", "fly.planes"), ct));

        var updated = await For(fx.ChurchA).UpdateAsync(made.Id, Req("Media & tech", Permissions.EventsManage), ct);
        Assert.Equal("Media & tech", updated.Name);
        Assert.Equal([Permissions.EventsManage], updated.Permissions);

        await For(fx.ChurchA).DeleteAsync(made.Id, ct);
        Assert.DoesNotContain(await For(fx.ChurchA).ListAsync(ct), r => r.Id == made.Id);
    }

    [Fact]
    public async Task Built_in_roles_keep_their_name_and_cannot_be_deleted_and_admin_keeps_account_and_role_management()
    {
        var ct = CancellationToken.None;
        await SeedBuiltInAsync(fx.ChurchB);
        var list = await For(fx.ChurchB).ListAsync(ct);
        Assert.Equal(Roles.All, list.Where(r => r.IsSystem).Select(r => r.Name).ToArray()); // usual order

        var treasurer = list.Single(r => r.Name == Roles.Treasurer);
        await Assert.ThrowsAsync<BadRequestException>(() => For(fx.ChurchB).UpdateAsync(treasurer.Id, Req("Money", Permissions.GivingManage), ct));
        var edited = await For(fx.ChurchB).UpdateAsync(treasurer.Id, Req(Roles.Treasurer, Permissions.GivingManage), ct);
        Assert.Equal([Permissions.GivingManage], edited.Permissions);
        await Assert.ThrowsAsync<BadRequestException>(() => For(fx.ChurchB).DeleteAsync(treasurer.Id, ct));

        var admin = list.Single(r => r.Name == Roles.Admin);
        await Assert.ThrowsAsync<BadRequestException>(() => For(fx.ChurchB).UpdateAsync(admin.Id, Req(Roles.Admin, Permissions.MembersView), ct));
    }

    [Fact]
    public async Task A_role_with_people_in_it_cannot_be_deleted_and_roles_are_private_to_their_church()
    {
        var ct = CancellationToken.None;
        var made = await For(fx.ChurchB).CreateAsync(Req("Ushers", Permissions.AttendanceManage), ct);

        var db = fx.Db(fx.ChurchB);
        db.Users.Add(new ApplicationUser { Id = Guid.CreateVersion7(), UserName = "usher@test.local", Email = "usher@test.local", FullName = "U", TenantId = fx.ChurchB, ChurchRoleId = made.Id });
        await db.SaveChangesAsync(ct);

        await Assert.ThrowsAsync<ConflictException>(() => For(fx.ChurchB).DeleteAsync(made.Id, ct));
        Assert.Equal(1, (await For(fx.ChurchB).ListAsync(ct)).Single(r => r.Id == made.Id).UserCount);

        // Another church neither sees it nor can change it
        Assert.DoesNotContain(await For(fx.ChurchA).ListAsync(ct), r => r.Id == made.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => For(fx.ChurchA).UpdateAsync(made.Id, Req("Mine now"), ct));
    }

    [Fact]
    public async Task What_an_account_may_do_comes_from_its_role_or_the_built_in_default_when_unlinked()
    {
        var ct = CancellationToken.None;
        var db = fx.Db(fx.ChurchA);

        var unlinked = new ApplicationUser { Id = Guid.CreateVersion7(), TenantId = fx.ChurchA };
        var (name, perms) = await ChurchRoleService.ForUserAsync(db, unlinked, [Roles.Treasurer], ct);
        Assert.Equal(Roles.Treasurer, name);
        Assert.Equal(Permissions.DefaultsFor(Roles.Treasurer), perms);

        var none = await ChurchRoleService.ForUserAsync(db, unlinked, [], ct);
        Assert.Null(none.Name);
        Assert.Empty(none.Permissions);

        var role = await For(fx.ChurchA).CreateAsync(Req("Greeters", Permissions.MembersLookup), ct);
        var linked = new ApplicationUser { Id = Guid.CreateVersion7(), TenantId = fx.ChurchA, ChurchRoleId = role.Id };
        var got = await ChurchRoleService.ForUserAsync(db, linked, [Roles.Member], ct);
        Assert.Equal("Greeters", got.Name);
        Assert.Equal([Permissions.MembersLookup], got.Permissions);
    }
}
