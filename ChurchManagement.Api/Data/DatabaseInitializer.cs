using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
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

        // On by default everywhere: the scripts are CREATE OR ALTER (safe to repeat) and keep the procedures in step with the code
        // on every deploy. Set Database:InstallProcedures=false only if the database login may not create procedures.
        if (configuration.GetValue("Database:InstallProcedures", true))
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

        // Plans, the default church and the platform account first: everything after needs a church to belong to.
        await PlatformSeeder.SeedAsync(scope.ServiceProvider, logger, ct);

        var provisioner = scope.ServiceProvider.GetRequiredService<ITenantProvisioner>();
        var defaultTenant = await db.Tenants.AsNoTracking().Where(t => t.IsDefault).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        if (defaultTenant is { } defaultId)
        {
            await provisioner.AdoptUnassignedDataAsync(defaultId, ct); // data from the single-church days
            await SeedAdminAsync(scope.ServiceProvider, defaultId, ct);
        }

        // Every church gets its starting data (giving types)
        foreach (var id in await db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct))
            await provisioner.ProvisionAsync(id, ct);

        // Members from before membership numbers get theirs (nothing to do after the first time)
        foreach (var id in await db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct))
        {
            var numbered = await MemberNumbers.BackfillAsync(db, id, ct);
            if (numbered > 0) logger.LogInformation("Gave {Count} member(s) a membership number in church {TenantId}", numbered, id);
        }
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

    private async Task SeedAdminAsync(IServiceProvider sp, Guid tenantId, CancellationToken ct)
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

        // The first administrator belongs to the default church. Other churches get theirs from the back office.
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;

        var admin = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = seed.AdminEmail.Trim(),
            Email = seed.AdminEmail.Trim(),
            EmailConfirmed = true,
            FullName = seed.AdminFullName,
            IsActive = true,
            CreatedAt = time.GetUtcNow().UtcDateTime,
            TenantId = tenantId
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