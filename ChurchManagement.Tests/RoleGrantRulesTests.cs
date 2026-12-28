using System.Security.Claims;
using Xunit;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Tests;

public class RoleGrantRulesTests
{
    [Fact]
    public void An_admin_can_give_any_role_including_admin()
    {
        Assert.True(RoleGrantRules.CanGrant(true, [], Roles.Admin, [Permissions.UsersManage]));
        Assert.True(RoleGrantRules.CanGrant(true, [], Roles.Member, [Permissions.GivingManage]));
    }

    [Fact]
    public void Someone_who_is_not_an_admin_can_never_give_the_admin_role()
    {
        string[] mine = [Permissions.UsersManage, Permissions.RolesManage, Permissions.GivingManage];
        Assert.False(RoleGrantRules.CanGrant(false, mine, Roles.Admin, []));
    }

    [Fact]
    public void A_role_with_an_ability_the_giver_lacks_is_refused()
    {
        string[] mine = [Permissions.UsersManage];
        Assert.False(RoleGrantRules.CanGrant(false, mine, Roles.Member, [Permissions.UsersManage, Permissions.GivingManage]));
    }

    [Fact]
    public void A_role_made_only_of_abilities_the_giver_holds_is_allowed()
    {
        string[] mine = [Permissions.UsersManage, Permissions.MembersView, Permissions.MembersEdit];
        Assert.True(RoleGrantRules.CanGrant(false, mine, Roles.Member, [Permissions.MembersView, Permissions.MembersEdit]));
        Assert.True(RoleGrantRules.CanGrant(false, mine, Roles.Member, []));
    }

    [Fact]
    public void An_admin_can_manage_any_role_including_admin()
    {
        Assert.True(RoleGrantRules.CanManageRole(true, [], true, Roles.Admin, [Permissions.UsersManage], [Permissions.RolesManage]));
        Assert.True(RoleGrantRules.CanManageRole(true, [], false, "Custom", [Permissions.GivingManage], [Permissions.SmsSend]));
    }

    [Fact]
    public void A_non_admin_can_never_edit_the_admin_system_role()
    {
        string[] mine = Permissions.Catalogue.Select(p => p.Key).ToArray();
        Assert.False(RoleGrantRules.CanManageRole(false, mine, true, Roles.Admin, [Permissions.UsersManage], [Permissions.UsersManage]));
    }

    [Fact]
    public void A_non_admin_cannot_add_or_remove_abilities_on_a_role_stronger_than_their_own()
    {
        string[] mine = [Permissions.RolesManage, Permissions.MembersView];
        Assert.False(RoleGrantRules.CanManageRole(false, mine, false, "Media", [], [Permissions.MembersView, Permissions.GivingManage]));
        Assert.False(RoleGrantRules.CanManageRole(false, mine, false, "Finance", [Permissions.GivingManage], [Permissions.MembersView]));
        Assert.False(RoleGrantRules.CanManageRole(false, mine, false, "Finance", [Permissions.GivingManage], []));
    }

    [Fact]
    public void A_non_admin_can_manage_a_non_admin_role_within_their_own_abilities()
    {
        string[] mine = [Permissions.RolesManage, Permissions.MembersView, Permissions.EventsManage];
        Assert.True(RoleGrantRules.CanManageRole(false, mine, false, "Ushers", [], [Permissions.MembersView]));
        Assert.True(RoleGrantRules.CanManageRole(false, mine, false, "Ushers", [Permissions.MembersView], [Permissions.EventsManage]));
        Assert.True(RoleGrantRules.CanManageRole(false, mine, false, "Ushers", [Permissions.MembersView], []));
    }

    [Fact]
    public void Only_an_admin_can_act_on_an_admin_account()
    {
        Assert.True(RoleGrantRules.CanActOnUser(true, true));
        Assert.True(RoleGrantRules.CanActOnUser(true, false));
        Assert.False(RoleGrantRules.CanActOnUser(false, true));
        Assert.True(RoleGrantRules.CanActOnUser(false, false));
    }

    [Fact]
    public void AllFor_uses_role_defaults_when_pv_is_missing_and_perm_claims_when_present()
    {
        var legacy = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, Roles.Treasurer)], "test"));
        Assert.Equal(Permissions.DefaultsFor(Roles.Treasurer), PermissionCheck.AllFor(legacy));

        var current = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, Roles.Treasurer), new Claim("pv", "1"), new Claim("perm", Permissions.MembersView)],
            "test"));
        Assert.Equal([Permissions.MembersView], PermissionCheck.AllFor(current));

        var currentEmpty = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, Roles.Treasurer), new Claim("pv", "1")],
            "test"));
        Assert.Empty(PermissionCheck.AllFor(currentEmpty));
    }
}
