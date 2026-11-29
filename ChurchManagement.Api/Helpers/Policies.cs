using ChurchManagement.Api.Models;
using Microsoft.AspNetCore.Authorization;

namespace ChurchManagement.Api.Helpers;

public static class Policies
{
    public const string AdminOnly = "AdminOnly";
    public const string PastoralStaff = "PastoralStaff";   // Admin, Pastor
    public const string FinanceStaff = "FinanceStaff";     // Admin, Treasurer
    public const string MinistryManager = "MinistryManager"; // resource-based: pass the ministry id
    public const string PastorOnly = "PastorOnly";         // Pastor, and deliberately NOT Admin: a pastor's private notes
    public const string PlatformAdmin = "PlatformAdmin";
    public const string DirectoryReaders = "DirectoryReaders"; // Admin, Pastor, Treasurer (member lookup, giving types, dashboard and aggregate reports)

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(PlatformAdmin, p => p.RequireRole(Roles.SuperAdmin));
        options.AddPolicy(PastorOnly, p => p.RequireRole(Roles.Pastor));
        options.AddPolicy(AdminOnly, p => p.RequireRole(Roles.Admin));
        options.AddPolicy(PastoralStaff, p => p.RequireRole(Roles.Admin, Roles.Pastor));
        options.AddPolicy(DirectoryReaders, p => p.RequireRole(Roles.Admin, Roles.Pastor, Roles.Treasurer));
        options.AddPolicy(MinistryManager, p => p.AddRequirements(new MinistryManagerRequirement()));
        options.AddPolicy(FinanceStaff, p => p.RequireRole(Roles.Admin, Roles.Treasurer));

        // Secure by default: any endpoint without [AllowAnonymous] needs a valid token.
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }
}
