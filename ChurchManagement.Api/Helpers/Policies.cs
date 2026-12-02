using ChurchManagement.Api.Models;
using Microsoft.AspNetCore.Authorization;

namespace ChurchManagement.Api.Helpers;

// What people may do is decided by [RequirePermission] (see PermissionAuthorization). Only these two stay as named policies.
public static class Policies
{
    public const string MinistryManager = "MinistryManager"; // resource-based: pass the ministry id
    public const string PlatformAdmin = "PlatformAdmin";

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(PlatformAdmin, p => p.RequireRole(Roles.SuperAdmin));
        options.AddPolicy(MinistryManager, p => p.AddRequirements(new MinistryManagerRequirement()));

        // Secure by default: any endpoint without [AllowAnonymous] needs a valid token.
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }
}
