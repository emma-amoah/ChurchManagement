using ChurchManagement.Api.Services.Activity;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Middleware;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Email;
using ChurchManagement.Api.Services.Push;
using ChurchManagement.Api.Services.Payments;
using ChurchManagement.Api.Services.Sms;
using ChurchManagement.Api.Services.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace ChurchManagement.Api.Extensions;

public static class ServiceCollectionExtensions
{
    // Strongly typed options that are validated when the app starts: a bad config stops the app immediately
    public static IServiceCollection AddValidatedOptions(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<EmailOptions>().Bind(config.GetSection(EmailOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<PinOptions>().Bind(config.GetSection(PinOptions.SectionName)).ValidateDataAnnotations();
        services.AddOptions<SeedOptions>().Bind(config.GetSection(SeedOptions.SectionName));
        services.AddOptions<PushOptions>().Bind(config.GetSection(PushOptions.SectionName));
        services.AddOptions<BrevoOptions>().Bind(config.GetSection(BrevoOptions.SectionName));
        services.AddOptions<SmsOptions>().Bind(config.GetSection(SmsOptions.SectionName));
        services.AddOptions<PaystackOptions>().Bind(config.GetSection(PaystackOptions.SectionName));
        services.AddOptions<StorageOptions>().Bind(config.GetSection(StorageOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        return services;
    }

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not set. Use user-secrets or an environment variable (see README).");

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddSingleton(TimeProvider.System);

        services.AddOptions<ActivityLogOptions>().Bind(config.GetSection(ActivityLogOptions.SectionName));
        services.AddSingleton<ActivityLogChannel>();
        services.AddSingleton<IActivityLog>(sp => sp.GetRequiredService<ActivityLogChannel>());
        services.AddSingleton<ActivityAuditInterceptor>();
        services.AddHostedService<ActivityLogWriter>();

        services.AddDbContext<AppDbContext>((sp, o) => o
            // Neon free-tier computes suspend after 5 minutes idle; the first query after that wakes it up
            // (a few seconds). EnableRetryOnFailure absorbs that instead of surfacing a transient connection error.
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
            .AddInterceptors(sp.GetRequiredService<ActivityAuditInterceptor>()));
        services.AddHostedService<DatabaseInitializer>();
        return services;
    }

    public static IServiceCollection AddIdentityAndJwt(this IServiceCollection services)
    {
        services.AddIdentityCore<ApplicationUser>(o =>
        {
            o.User.RequireUniqueEmail = true;

            o.Password.RequiredLength = 10;
            o.Password.RequireDigit = true;
            o.Password.RequireLowercase = true;
            o.Password.RequireUppercase = true;
            o.Password.RequireNonAlphanumeric = true;

            o.Lockout.AllowedForNewUsers = true;
            o.Lockout.MaxFailedAccessAttempts = 5;
            o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured from the already-validated JwtOptions, so the key never lives in code.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false; // keep "sub" and "role" as written
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "name",
                    RoleClaimType = "role"
                };

                // A valid signature is not enough: the account must still be active (see AccountStatus)
                bearer.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var status = context.HttpContext.RequestServices.GetRequiredService<IAccountStatus>();
                        var valid = Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId)
                                    && await status.IsActiveAsync(userId, context.HttpContext.RequestAborted);
                        if (!valid) context.Fail("The account is not active.");
                    }
                };
            });

        services.AddAuthorization(Policies.Register);
        return services;
    }

    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IChurchRoleService, ChurchRoleService>();
        services.AddScoped<IAccountStatus, AccountStatus>();
        services.AddScoped<FileEmailSender>();
        services.AddHttpClient<BrevoEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<IEmailSender>(sp =>
            string.Equals(sp.GetRequiredService<IOptions<EmailOptions>>().Value.Provider, "Brevo", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<BrevoEmailSender>()
                : sp.GetRequiredService<FileEmailSender>());
        services.AddScoped<IUserNameLookup, UserNameLookup>();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddScoped<IMemberService, MemberService>();
        services.AddScoped<IHouseholdService, HouseholdService>();
        services.AddScoped<IMinistryService, MinistryService>();
        services.AddScoped<IGatheringService, GatheringService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IAnnouncementService, AnnouncementService>();
        services.AddScoped<IPastorNoteService, PastorNoteService>();
        services.AddSingleton<IPushQueue, PushQueue>();
        services.AddScoped<IPushSubscriptionService, PushSubscriptionService>();
        services.AddScoped<PushSender>();
        services.AddHostedService<PushDispatcher>();
        services.AddScoped<NotificationService>();
        services.AddScoped<INotificationService>(sp => sp.GetRequiredService<NotificationService>());
        services.AddScoped<INotificationPublisher>(sp => sp.GetRequiredService<NotificationService>());
        services.AddScoped<IChurchNotifier>(sp => sp.GetRequiredService<NotificationService>());
        services.AddScoped<IGivingService, GivingService>();
        services.AddScoped<IGiftClaimService, GiftClaimService>();
        services.AddScoped<ITreasurerDeskService, TreasurerDeskService>();
        services.AddScoped<IGiftSmsNotifier, GiftSmsNotifier>();
        services.AddScoped<IStatementImportService, StatementImportService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IAuthorizationHandler, MinistryManagerHandler>();
        services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddHttpClient<ISmsSender, BmsSmsSender>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<ISmsBalanceReader, BmsBalanceReader>(c => c.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IPlatformSmsService, PlatformSmsService>();
        services.AddSingleton<ISmsQueue, SmsQueue>();
        services.AddScoped<ISmsAllowanceService, SmsAllowanceService>();
        services.AddScoped<ISmsWalletService, SmsWalletService>();
        services.AddHttpClient<IPaystackClient, PaystackClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<ISmsPurchaseService, SmsPurchaseService>();
        services.AddScoped<ISmsService, SmsService>();
        services.AddScoped<SmsBroadcastProcessor>();
        services.AddHostedService<SmsDispatcher>();
        services.AddScoped<IUnverifiedChurchCleaner, UnverifiedChurchCleaner>();
        services.AddHostedService<UnverifiedChurchCleanupWorker>();
        services.AddScoped<IChurchProfileService, ChurchProfileService>();
        services.AddMemoryCache();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<ITenantDirectory, TenantDirectory>();
        services.AddScoped<ITenantProvisioner, TenantProvisioner>();
        services.AddScoped<IEntitlementService, EntitlementService>();
        services.AddScoped<IPlatformService, PlatformService>();
        services.AddScoped<IPlanRequestService, PlanRequestService>();
        services.AddScoped<ISignupService, SignupService>();
        services.AddScoped<IActivityLogService, ActivityLogService>();
        return services;
    }

    public static IServiceCollection AddApiBasics(this IServiceCollection services, IConfiguration config)
    {
        // Enums travel as readable strings ("Male"), not numbers.
        services.AddControllers()
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
        {
            ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
            if (ctx.HttpContext.Items[CorrelationIdMiddleware.HeaderName] is string correlationId)
                ctx.ProblemDetails.Extensions["correlationId"] = correlationId;
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddApiVersioning(o =>
        {
            o.DefaultApiVersion = new ApiVersion(1, 0);
            o.AssumeDefaultVersionWhenUnspecified = true;
            o.ReportApiVersions = true;
            o.ApiVersionReader = new UrlSegmentApiVersionReader();
        })
            .AddMvc()
            .AddApiExplorer(o =>
            {
                o.GroupNameFormat = "'v'VVV";
                o.SubstituteApiVersionInUrl = true;
            });

        // Behind Azure App Service (or any reverse proxy) every request arrives from the proxy. Without this the API sees
        // the proxy's address as the client (so the sign-in rate limit would be shared by ALL users) and sees plain http
        // (so HTTPS redirection can loop). The app is only reachable through the platform's proxy, so any proxy is trusted.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
            o.ForwardLimit = 1;
        });

        // CORS: only the origins listed in configuration. Never AllowAnyOrigin.
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(o => o.AddPolicy("Frontend", p =>
        {
            if (origins.Length > 0)
                p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
        }));

        // Brute-force protection on the auth endpoints.
        var permits = config.GetValue("RateLimiting:AuthPermitPerMinute", 10);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permits,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            // Public pages that only read harmless data, such as the plan list
            o.AddPolicy("public-read", http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);
        return services;
    }
}
