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
}
