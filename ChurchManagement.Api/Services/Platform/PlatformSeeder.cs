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

    // Starting plans, then the plans offered by church size (prices there are a starting point: change them in the back office).
    private static async Task SeedPlansAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        if (!await db.Plans.IgnoreQueryFilters().AnyAsync(ct))
        {
            db.Plans.AddRange(
            new Plan { Code = "basic", Name = "Basic", Description = "Everything a church needs to run day to day.", MaxMembers = 300, MaxUsers = 5, AllowMessaging = true, AllowCustomBranding = false, AllowCustomSenderId = false, MonthlySmsLimit = 100, SortOrder = 1 },
            new Plan { Code = "premium", Name = "Premium", Description = "No limits, plus your own church name and logo.", MaxMembers = null, MaxUsers = null, AllowMessaging = true, AllowCustomBranding = true, AllowCustomSenderId = true, MonthlySmsLimit = 1000, SortOrder = 2 });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Seeded the Basic and Premium plans");
        }

        // The plans churches are offered by size. Added once, by code: after that the back office owns them, so edits stay.
        var offered = new[]
        {
            new Plan { Code = "starter", Name = "Starter", Description = "For small churches. GH₵150 a month for your first 6 months, then GH₵200 a month.", MonthlyPrice = 150, MaxMembers = 150, MaxUsers = 3, AllowMessaging = true, MonthlySmsLimit = 300, SortOrder = 10 },
            new Plan { Code = "standard", Name = "Standard", Description = "For growing churches with more people to look after.", MonthlyPrice = 400, MaxMembers = 600, MaxUsers = 10, AllowMessaging = true, MonthlySmsLimit = 1000, SortOrder = 11 },
            new Plan { Code = "pro", Name = "Pro", Description = "For large churches: your own church name, logo and text sender name.", MonthlyPrice = 750, MaxMembers = 2000, MaxUsers = null, AllowMessaging = true, AllowCustomBranding = true, AllowCustomSenderId = true, MonthlySmsLimit = 2000, SortOrder = 12 },
        };
        var existing = await db.Plans.IgnoreQueryFilters().Select(p => p.Code).ToListAsync(ct);
        var missing = offered.Where(p => !existing.Contains(p.Code)).ToList();
        if (missing.Count == 0) return;
        db.Plans.AddRange(missing);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded the plans {Codes}", string.Join(", ", missing.Select(p => p.Code)));
    }

    // The church whose data is in this database today. It starts on Premium with no end date,
    // so nothing that works now stops working.
    private static async Task SeedDefaultTenantAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        if (await db.Tenants.AnyAsync(t => t.IsDefault, ct)) return;

        // Premium may have been deleted in the back office: then the most complete plan there is
        var premium = await db.Plans.FirstOrDefaultAsync(p => p.Code == "premium", ct)
                      ?? await db.Plans.OrderByDescending(p => p.SortOrder).FirstAsync(ct);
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
