using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Platform;

// Runs at start-up, after migrations. Safe to run every time: it only fills in what is missing.
public static class PlatformSeeder
{
    public static async Task SeedAsync(IServiceProvider sp, ILogger logger, CancellationToken ct)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        await SeedPlansAsync(db, logger, ct);
        await SeedDefaultTenantAsync(db, logger, ct);
        await SeedSuperAdminAsync(sp, logger, ct);
    }

    // Starting plans. Prices are left at 0 on purpose: set them in the back office.
    private static async Task SeedPlansAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        if (await db.Plans.AnyAsync(ct)) return;

        db.Plans.AddRange(
            new Plan { Code = "basic", Name = "Basic", Description = "Everything a church needs to run day to day.", MaxMembers = 300, MaxUsers = 5, AllowMessaging = true, AllowCustomBranding = false, AllowCustomSenderId = false, MonthlySmsLimit = 100, SortOrder = 1 },
            new Plan { Code = "premium", Name = "Premium", Description = "No limits, plus your own church name and logo.", MaxMembers = null, MaxUsers = null, AllowMessaging = true, AllowCustomBranding = true, AllowCustomSenderId = true, MonthlySmsLimit = 1000, SortOrder = 2 });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded the Basic and Premium plans");
    }

    // The church whose data is in this database today. It starts on Premium with no end date,
    // so nothing that works now stops working.
    private static async Task SeedDefaultTenantAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        if (await db.Tenants.AnyAsync(t => t.IsDefault, ct)) return;

        var premium = await db.Plans.FirstAsync(p => p.Code == "premium", ct);
        var profile = await db.ChurchProfiles.IgnoreQueryFilters().AsNoTracking().OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(ct);
        db.Tenants.Add(new Tenant
        {
            Name = string.IsNullOrWhiteSpace(profile?.Name) ? "My church" : profile!.Name!,
            Code = "default",
            PlanId = premium.Id,
            BillingCycle = BillingCycle.Yearly,
            Status = TenantStatus.Active,
            CurrentPeriodEnd = null,
            IsDefault = true
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded the default church");
    }

    private static async Task SeedSuperAdminAsync(IServiceProvider sp, ILogger logger, CancellationToken ct)
    {
        var seed = sp.GetRequiredService<IOptions<SeedOptions>>().Value;
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var time = sp.GetRequiredService<TimeProvider>();

        if (!await roles.RoleExistsAsync(Roles.SuperAdmin))
            await roles.CreateAsync(new IdentityRole<Guid>(Roles.SuperAdmin) { Id = Guid.CreateVersion7() });

        if (string.IsNullOrWhiteSpace(seed.SuperAdminEmail) || string.IsNullOrWhiteSpace(seed.SuperAdminPassword))
        {
            logger.LogWarning("Seed:SuperAdminEmail / Seed:SuperAdminPassword are not set - no back-office account was created.");
            return;
        }
        if ((await users.GetUsersInRoleAsync(Roles.SuperAdmin)).Count > 0) return;

        var email = seed.SuperAdminEmail.Trim();
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = seed.SuperAdminFullName,
            IsActive = true,
            CreatedAt = time.GetUtcNow().UtcDateTime
        };

        var create = await users.CreateAsync(user, seed.SuperAdminPassword);
        if (!create.Succeeded)
        {
            // Reasons only, never the password
            logger.LogError("Could not create the back-office account: {Errors}", string.Join("; ", create.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddToRoleAsync(user, Roles.SuperAdmin);
        logger.LogInformation("Created the back-office (super admin) account");
    }
}
