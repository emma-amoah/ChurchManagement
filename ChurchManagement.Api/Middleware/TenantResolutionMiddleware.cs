using ChurchManagement.Api.Services.Tenancy;

namespace ChurchManagement.Api.Middleware;

// Decides which church a request is for, before anything touches the data.
//  - Signed in: the church inside the access token (claim "tid"). A client cannot choose another one.
//  - Not signed in (sign-in page, public branding): the church code in the "code" query string or the
//    X-Church-Code header; with no code, the default church (the one that existed before there were several).
//  - Signed in without a church (the OVERSEER platform account): none, so no church data is visible.
// Runs right after authentication.
public class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, ITenantDirectory directory)
    {
        var claim = context.User.FindFirst("tid")?.Value;
        if (Guid.TryParse(claim, out var tokenTenant))
        {
            tenant.Use(tokenTenant);
        }
        else if (context.User.Identity?.IsAuthenticated != true)
        {
            string? code = context.Request.Headers["X-Church-Code"];
            if (string.IsNullOrWhiteSpace(code)) code = context.Request.Query["code"];

            var info = string.IsNullOrWhiteSpace(code)
                ? await directory.GetDefaultAsync(context.RequestAborted)
                : await directory.FindByCodeAsync(code, context.RequestAborted);
            if (info is not null) tenant.Use(info.Id);
        }

        await next(context);
    }
}
