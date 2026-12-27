namespace ChurchManagement.Api.Helpers;

// Who may give an account which role. Without this, anyone allowed to manage accounts could create an Admin
// (or any role stronger than their own) and so give themselves more than they were trusted with.
public static class RoleGrantRules
{
    // - An Admin may give any role.
    // - Everyone else may never give the Admin role, and may only give a role whose abilities they all hold themselves.
    public static bool CanGrant(bool callerIsAdmin, IEnumerable<string> callerPermissions, string identityRole, IEnumerable<string> rolePermissions)
    {
        if (callerIsAdmin) return true;
        if (identityRole == Models.Roles.Admin) return false;
        var held = new HashSet<string>(callerPermissions);
        return rolePermissions.All(held.Contains);
    }
}
