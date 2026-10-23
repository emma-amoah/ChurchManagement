using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddValidatedOptions(builder.Configuration)
    .AddPersistence(builder.Configuration)
    .AddIdentityAndJwt()
    .AddApplicationServices()
    .AddApiBasics(builder.Configuration)
    .AddSwaggerDocs();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();   // GlobalExceptionHandler turns exceptions into ProblemDetails
app.UseStatusCodePages();    // 401 / 403 / 404 / 429 without a body also become ProblemDetails

if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseHttpsRedirection();

app.UseSwaggerDocs();

app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Liveness: is the process up? Readiness: can it reach the database?
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

app.Run();

public partial class Program;
