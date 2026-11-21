using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Middleware;
using ChurchManagement.Api.Helpers;

var builder = WebApplication.CreateBuilder(args);

DotEnv.Load(Path.Combine(builder.Environment.ContentRootPath, ".env"));
builder.Configuration.AddEnvironmentVariables();

builder.Services
    .AddValidatedOptions(builder.Configuration)
    .AddPersistence(builder.Configuration)
    .AddIdentityAndJwt()
    .AddApplicationServices()
    .AddApiBasics(builder.Configuration)
    .AddSwaggerDocs();

var app = builder.Build();

// Must be first: everything after it (rate limiter, HTTPS redirect, activity log) needs the real client address and scheme
app.UseForwardedHeaders();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ActivityLoggingMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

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
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();
app.UseMiddleware<SubscriptionGuardMiddleware>();

app.MapControllers();

app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

app.Run();

public partial class Program;
