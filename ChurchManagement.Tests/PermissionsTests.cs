using ChurchManagement.Api.Models;
using Xunit;

namespace ChurchManagement.Tests;

public class PermissionsTests
{
    [Fact]
    public void Every_default_permission_exists_in_the_catalogue()
    {
        foreach (var role in Roles.All)
            Assert.All(Permissions.DefaultsFor(role), k => Assert.Contains(k, Permissions.Keys));
    }

    [Fact]
    public void The_catalogue_has_no_duplicate_keys_and_each_has_a_label()
    {
        Assert.Equal(Permissions.Catalogue.Count, Permissions.Keys.Count);
        Assert.All(Permissions.Catalogue, p => Assert.False(string.IsNullOrWhiteSpace(p.Label)));
    }

    [Fact]
    public void Admin_can_do_everything_except_keep_pastoral_notes_and_a_pastor_can()
    {
        var admin = Permissions.DefaultsFor(Roles.Admin);
        Assert.DoesNotContain(Permissions.PastorNotesUse, admin);
        Assert.Equal(Permissions.Catalogue.Count - 1, admin.Count);
        Assert.Contains(Permissions.RolesManage, admin);
        Assert.Contains(Permissions.PastorNotesUse, Permissions.DefaultsFor(Roles.Pastor));
        Assert.Empty(Permissions.DefaultsFor(Roles.Member));
    }

    [Fact]
    public void Joining_keeps_only_known_keys_once_in_catalogue_order()
    {
        var stored = Permissions.Join([Permissions.GivingManage, "nonsense", Permissions.MembersView, Permissions.GivingManage]);
        Assert.Equal($"{Permissions.MembersView},{Permissions.GivingManage}", stored);
        Assert.Equal([Permissions.MembersView, Permissions.GivingManage], Permissions.Split(stored));
        Assert.Empty(Permissions.Split(null));
    }
}
