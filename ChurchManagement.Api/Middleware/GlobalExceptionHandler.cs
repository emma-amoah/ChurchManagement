using ChurchManagement.Api.Helpers;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Middleware;

// One place that turns exceptions into RFC 7807 ProblemDetails.
// Unexpected errors are logged in full but the client only gets a generic message.
public class GlobalExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = Map(exception);

        if (status >= 500)
            logger.LogError(exception, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
        else
            logger.LogWarning("Request failed with {Status}: {Message}", status, exception.Message);

        // Lets the activity log keep the exception together with the request line
        context.Items[ActivityLoggingMiddleware.ExceptionKey] = exception;

        context.Response.StatusCode = status;

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };
        if (exception is AppException { Code: { } code })
            problem.Extensions["code"] = code;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = problem
        });
    }

    private static (int Status, string Title, string Detail) Map(Exception ex) => ex switch
    {
        AppException app => (app.StatusCode, app.Title, app.Message),

        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Conflict",
            "This record was changed by someone else. Reload it and try again."),

        // 23505 = unique_violation in Postgres (was SQL Server error 2601/2627 before this copy)
        DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505" } } =>
            (StatusCodes.Status409Conflict, "Conflict", "A record with the same unique value already exists."),

        BadHttpRequestException => (StatusCodes.Status400BadRequest, "Bad request", "The request body could not be read."),

        _ => (StatusCodes.Status500InternalServerError, "Server error",
            "An unexpected error occurred. Quote the traceId when reporting this.")
    };
}
