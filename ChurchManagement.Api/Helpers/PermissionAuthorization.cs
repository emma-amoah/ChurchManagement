using System.Security.Claims;
using ChurchManagement.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Helpers;

// What a signed-in person may do is decided by the abilities of their role (see Permissions), carried in the token.
public static class PermissionCheck
{
    public const string Prefix = "perm:";

    public static bool Has(ClaimsPrincipal user, string permission)
    {
        // Tokens made before roles became editable carry no abilities (no "pv" marker): use the standard abilities of the built-in role,
        // so nobody is locked out in the minutes between a deployment and their next token refresh.
        if (user.FindFirst("pv") is null)
            return Roles.All.Any(r => user.IsInRole(r) && Permissions.DefaultsFor(r).Contains(permission));
        return user.HasClaim("perm", permission);
    }

    public static bool HasAny(ClaimsPrincipal user, IEnumerable<string> permissions) => permissions.Any(p => Has(user, p));

    // All abilities held by the caller, matching Has() for older tokens without a "pv" marker.
    public static IReadOnlyList<string> AllFor(ClaimsPrincipal user)
    {
        if (user.FindFirst("pv") is null)
            return Roles.All.Where(user.IsInRole).SelectMany(Permissions.DefaultsFor).Distinct(StringComparer.Ordinal).ToList();
        return user.FindAll("perm").Select(c => c.Value).ToList();
    }
}

// [RequirePermission(Permissions.MembersEdit)]: the signed-in person's role must allow it.
// With several abilities, any one of them is enough.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public RequirePermissionAttribute(params string[] anyOf)
    {
        if (anyOf.Length == 0 || anyOf.Any(k => !Permissions.Keys.Contains(k)))
            throw new ArgumentException("Unknown ability.", nameof(anyOf));
        Policy = PermissionCheck.Prefix + string.Join('|', anyOf);
    }
}

public sealed class PermissionRequirement(IReadOnlyList<string> anyOf) : IAuthorizationRequirement
{
    public IReadOnlyList<string> AnyOf { get; } = anyOf;
}

public sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (PermissionCheck.HasAny(context.User, requirement.AnyOf)) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

// Builds the "perm:a|b" policies on demand, so there is no policy to register per ability or combination
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(PermissionCheck.Prefix, StringComparison.Ordinal))
            return base.GetPolicyAsync(policyName);

        var keys = policyName[PermissionCheck.Prefix.Length..].Split('|');
        var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(keys)).Build();
        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}
