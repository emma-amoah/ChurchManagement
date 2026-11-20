using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Activity;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Middleware;

// Records one line per API request once it has finished: who, which church, what, the outcome and how long it took.
// Runs OnCompleted, so the final status (after the exception handler, rate limiter, subscription guard...) is known.
// Request bodies and query strings are never stored: they can hold passwords and personal details.
public class ActivityLoggingMiddleware(RequestDelegate next, IActivityLog activity, IOptions<ActivityLogOptions> options, TimeProvider time)
{
    public const string ExceptionKey = "ov.exception";

    public async Task InvokeAsync(HttpContext context)
    {
        var settings = options.Value;
        if (!settings.Enabled || !context.Request.Path.StartsWithSegments("/api") || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        var started = time.GetTimestamp();
        context.Response.OnCompleted(() =>
        {
            try { Record(context, settings, time.GetElapsedTime(started)); }
            catch { /* logging must never break a request */ }
            return Task.CompletedTask;
        });

        await next(context);
    }

    private void Record(HttpContext context, ActivityLogOptions settings, TimeSpan elapsed)
    {
        var status = context.Response.StatusCode;
        var method = context.Request.Method;
        var isRead = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
        var slow = elapsed.TotalMilliseconds >= settings.SlowRequestMs;

        // Keep: every change, every failure, slow requests, and reads only when asked for
        if (isRead && status < 400 && !slow && !settings.LogReads) return;

        var user = context.User;
        var userId = Guid.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : (Guid?)null;
        var tenant = context.RequestServices.GetService<ITenantContext>();
        // A signed-in account's church comes from its token; anonymous requests (sign-in) from the church code
        Guid? tenantId = Guid.TryParse(user.FindFirst("tid")?.Value, out var tid) ? tid
            : tenant is { HasTenant: true } && userId is null ? tenant.TenantId : null;

        var exception = context.Items[ExceptionKey] as Exception;
        var level = status >= 500 ? ActivityLevel.Error : status >= 400 ? ActivityLevel.Warning : ActivityLevel.Info;
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;

        var summary = status >= 400
            ? $"{method} {Shorten(route ?? context.Request.Path)} failed with {status}"
            : slow && isRead ? $"Slow request: {method} {Shorten(route ?? context.Request.Path)}"
            : $"{method} {Shorten(route ?? context.Request.Path)}";

        activity.Write(new ActivityLog
        {
            At = time.GetUtcNow().UtcDateTime,
            TenantId = tenantId,
            UserId = userId,
            UserName = user.FindFirst("name")?.Value,
            Category = ActivityCategory.Request,
            Level = level,
            Summary = summary,
            Method = method,
            Path = context.Request.Path.Value,
            Route = route,
            StatusCode = status,
            DurationMs = (int)elapsed.TotalMilliseconds,
            // Same value as the "Support code" users see on an error screen (ProblemDetails traceId)
            TraceId = context.TraceIdentifier,
            IpAddress = context.Connection.RemoteIpAddress?.ToString(),
            UserAgent = context.Request.Headers.UserAgent.ToString(),
            Details = exception is null ? null : Describe(exception)
        });
    }

    // "api/v{version:apiVersion}/members/{id:guid}" -> "/members/{id}"
    private static string Shorten(string route)
    {
        var s = route.TrimStart('/');
        if (s.StartsWith("api/v{version:apiVersion}/", StringComparison.OrdinalIgnoreCase)) s = s["api/v{version:apiVersion}/".Length..];
        else if (s.StartsWith("api/", StringComparison.OrdinalIgnoreCase)) s = s[4..];
        return "/" + System.Text.RegularExpressions.Regex.Replace(s, @"\{(\w+):[^}]+\}", "{$1}");
    }

    public static string Describe(Exception ex)
    {
        var text = $"{ex.GetType().Name}: {ex.Message}";
        if (ex.InnerException is { } inner) text += $"\n--> {inner.GetType().Name}: {inner.Message}";
        // Expected failures (validation, not found...) need no stack; unexpected ones do
        if (ex is not AppException && ex.StackTrace is { } stack) text += "\n" + stack;
        return text;
    }
}
