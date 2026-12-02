using System.Security.Claims;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Xunit;

namespace ChurchManagement.Tests;

public class PermissionAuthorizationTests
{
    private static ClaimsPrincipal Token(string[] roles, string[]? perms)
    {
        var claims = roles.Select(r => new Claim("role", r)).ToList();
        if (perms is not null)
        {
            claims.Add(new Claim("pv", "1"));
            claims.AddRange(perms.Select(p => new Claim("perm", p)));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test", "name", "role"));
    }

    [Fact]
    public void A_token_with_abilities_allows_exactly_those()
    {
        var u = Token([Roles.Member], [Permissions.GivingManage]);
        Assert.True(PermissionCheck.Has(u, Permissions.GivingManage));
        Assert.False(PermissionCheck.Has(u, Permissions.MembersEdit));
        Assert.True(PermissionCheck.HasAny(u, [Permissions.MembersEdit, Permissions.GivingManage]));
    }

    [Fact]
    public void A_role_edited_down_to_nothing_is_not_mistaken_for_an_older_token()
    {
        // A Pastor whose church removed every ability: the token says so ("pv" present, no abilities)
        var u = Token([Roles.Pastor], []);
        Assert.False(PermissionCheck.Has(u, Permissions.MembersView));
    }

    [Fact]
    public void An_older_token_without_abilities_falls_back_to_the_built_in_role_defaults()
    {
        var treasurer = Token([Roles.Treasurer], null);
        Assert.True(PermissionCheck.Has(treasurer, Permissions.GivingManage));
        Assert.False(PermissionCheck.Has(treasurer, Permissions.MembersEdit));
        Assert.False(PermissionCheck.Has(Token([Roles.Member], null), Permissions.MembersView));
    }

    [Fact]
    public async Task The_policy_provider_builds_ability_policies_and_leaves_other_names_alone()
    {
        var provider = new PermissionPolicyProvider(Options.Create(new AuthorizationOptions()));
        var policy = await provider.GetPolicyAsync(new RequirePermissionAttribute(Permissions.MembersLookup, Permissions.GivingManage).Policy!);
        var req = Assert.IsType<PermissionRequirement>(Assert.Single(policy!.Requirements.OfType<PermissionRequirement>()));
        Assert.Equal([Permissions.MembersLookup, Permissions.GivingManage], req.AnyOf);
        Assert.Null(await provider.GetPolicyAsync("SomethingElse"));
    }

    [Fact]
    public void An_unknown_ability_is_refused_when_the_attribute_is_created()
    {
        Assert.Throws<ArgumentException>(() => new RequirePermissionAttribute("fly.planes"));
    }

    [Fact]
    public void A_pin_is_compulsory_for_any_role_holding_a_sensitive_ability()
    {
        Assert.True(PinRules.MustSetPin([Roles.Member], [Permissions.GivingManage]));
        Assert.False(PinRules.MustSetPin([Roles.Member], [Permissions.EventsManage, Permissions.MembersLookup]));
        Assert.True(PinRules.MustSetPin([Roles.Treasurer]));
        Assert.False(PinRules.MustSetPin([Roles.Member]));
    }
}
