using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Helpers;

// Who may manage a ministry's roster: anyone allowed to manage ministries, or an active Leader of that ministry
public class MinistryManagerRequirement : IAuthorizationRequirement;

// Resource-based authorization. The resource is the ministry id, so the same user can be allowed
// for the ministry they lead and refused for every other one.
public class MinistryManagerHandler(AppDbContext db, ICurrentUser currentUser)
    : AuthorizationHandler<MinistryManagerRequirement, Guid>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, MinistryManagerRequirement requirement, Guid ministryId)
    {
        if (PermissionCheck.Has(context.User, Permissions.MinistriesManage))
        {
            context.Succeed(requirement);
            return;
        }

        if (currentUser.UserId is not { } userId) return;

        var isLeader = await db.MinistryMembers.AnyAsync(mm =>
            mm.MinistryId == ministryId &&
            mm.Role == MinistryRole.Leader &&
            mm.LeftOn == null &&
            mm.Member.UserId == userId);

        if (isLeader) context.Succeed(requirement);
    }
}
