using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Platform;

namespace ChurchManagement.Api.Middleware;

// When a church's subscription has ended (expired, suspended or cancelled) the app becomes read-only:
// people can still sign in and look at everything, but cannot add, change or delete.
// Runs after authentication. A PlanLimitException thrown here becomes a 402 through the normal exception handler.
public class SubscriptionGuardMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IEntitlementService entitlements)
    {
        if (IsWrite(context.Request.Method) &&
            context.User.Identity?.IsAuthenticated == true &&
            !context.User.IsInRole(Roles.SuperAdmin) &&
            !IsExempt(context.Request.Path))
        {
            var e = await entitlements.GetAsync(context.RequestAborted);
            if (e.ReadOnly)
                throw new PlanLimitException(e.Status == SubscriptionRules.Expired
                    ? "Your subscription has ended, so Overseer is read-only. Contact Overseer to renew."
                    : "This church's subscription is not active, so Overseer is read-only. Contact Overseer for help.");
        }

        await next(context);
    }

    private static bool IsWrite(string method) =>
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));

    // Signing out, changing a password and refreshing a session must keep working,
    // and so must asking for another plan (often the way out of an ended subscription).
    // StartsWithSegments matches whole segments, so "/api/v1/plan" does not cover "/api/v1/platform".
    private static bool IsExempt(PathString path) =>
        path.StartsWithSegments("/api/v1/auth") || path.StartsWithSegments("/api/v1/plan");
}
