using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Data;

// Runs once when the host starts (so it does NOT run during `dotnet ef` design-time).
// Development: applies pending migrations. Every environment: seeds roles and the first admin.
// In production migrations are applied from the generated SQL script instead.
public class DatabaseInitializer(
    IServiceProvider services,
    IHostEnvironment environment,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (configuration.GetValue("Database:ApplyMigrations", environment.IsDevelopment()))
        {
            logger.LogInformation("Applying pending migrations");
            await db.Database.MigrateAsync(ct);
        }

        if (configuration.GetValue("Database:InstallProcedures", false))
        {
            try
            {
                await ProcedureInstaller.InstallAsync(db, logger, ct);
            }
            catch (Exception ex) when (!environment.IsDevelopment())
            {
                // Do not take the whole app down over the reports: log loudly and carry on. In Development it still fails fast.
                logger.LogError(ex,
                    "Could not install the stored procedures. Reports will fail until they are installed. " +
                    "Give the app's database login permission to create procedures, or run sql/procedures/*.sql once and set Database:InstallProcedures=false.");
            }
        }

        await SeedRolesAsync(scope.ServiceProvider, ct);
        await SeedAdminAsync(scope.ServiceProvider, ct);
        await PlatformSeeder.SeedAsync(scope.ServiceProvider, logger, ct);
        await SeedGivingTypesAsync(db, ct);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    private async Task SeedRolesAsync(IServiceProvider sp, CancellationToken ct)
    {
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in Roles.All)
        {
            ct.ThrowIfCancellationRequested();
            if (await roleManager.RoleExistsAsync(role)) continue;

            var result = await roleManager.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() });
            if (!result.Succeeded)
                throw new InvalidOperationException($"Could not seed role {role}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            logger.LogInformation("Seeded role {Role}", role);
        }
    }

    private static readonly string[] DefaultGivingTypes =
        ["Tithe", "Offering", "Thanksgiving", "Building Fund", "Missions", "Welfare"];

    private async Task SeedGivingTypesAsync(AppDbContext db, CancellationToken ct)
    {
        // Include archived rows so a deleted type is not silently re-created.
        var existing = await db.GivingTypes.IgnoreQueryFilters().Select(t => t.Name).ToListAsync(ct);
        var missing = DefaultGivingTypes.Where(n => !existing.Contains(n)).ToList();
        if (missing.Count == 0) return;

        db.GivingTypes.AddRange(missing.Select(n => new GivingType { Name = n }));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Count} giving types", missing.Count);
    }

    private async Task SeedAdminAsync(IServiceProvider sp, CancellationToken ct)
    {
        var seed = sp.GetRequiredService<IOptions<SeedOptions>>().Value;
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var time = sp.GetRequiredService<TimeProvider>();

        if (string.IsNullOrWhiteSpace(seed.AdminEmail) || string.IsNullOrWhiteSpace(seed.AdminPassword))
        {
            logger.LogWarning("Seed:AdminEmail / Seed:AdminPassword are not set - no admin account was seeded. " +
                              "Set them with user-secrets (see README).");
            return;
        }

        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;

        var admin = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = seed.AdminEmail.Trim(),
            Email = seed.AdminEmail.Trim(),
            EmailConfirmed = true,
            FullName = seed.AdminFullName,
            IsActive = true,
            CreatedAt = time.GetUtcNow().UtcDateTime
        };

        var create = await users.CreateAsync(admin, seed.AdminPassword);
        if (!create.Succeeded)
        {
            // Log the reasons only - never the password.
            logger.LogError("Could not seed the admin user: {Errors}", string.Join("; ", create.Errors.Select(e => e.Description)));
            return;
        }

        await users.AddToRoleAsync(admin, Roles.Admin);
        logger.LogInformation("Seeded the first admin account");
    }
}