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

    // The plans on offer. Added once, by code: after that the back office owns them, so its edits stay.
    // Starter has the built-in roles only; Standard and Premium also let a church make its own roles.
    public static List<Plan> Lineup() =>
    [
        new Plan
        {
            Code = "starter", Name = "Starter", SortOrder = 10,
            Description = "For small churches. After your free first month: GH₵150 a month for 6 months, then GH₵200 a month.",
            MonthlyPrice = 200, IntroPrice = 150, IntroMonths = 6,
            MaxMembers = 150, MaxUsers = 4, AllowMessaging = true, MonthlySmsLimit = 200
        },
        new Plan
        {
            Code = "standard", Name = "Standard", SortOrder = 11,
            Description = "For growing churches: your own roles for ministry leaders and more people to look after.",
            MonthlyPrice = 350, MaxMembers = 600, MaxUsers = 12, AllowMessaging = true, AllowCustomRoles = true, MonthlySmsLimit = 600
        },
        new Plan
        {
            Code = "premium", Name = "Premium", SortOrder = 12,
            Description = "For large churches: room to grow, plus your own church name, logo and text sender name.",
            MonthlyPrice = 699, MaxMembers = 2000, MaxUsers = 40, AllowMessaging = true, AllowCustomRoles = true,
            AllowCustomBranding = true, AllowCustomSenderId = true, MonthlySmsLimit = 1500
        }
    ];

    private static async Task SeedPlansAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        var all = await db.Plans.IgnoreQueryFilters().ToListAsync(ct);
        var lineup = Lineup();

        // The middle plan was first called Basic (code "basic", sort order 11) and is now Standard. Rename it once, keeping its
        // churches, and give Starter its new wording. The old hidden plan from the first version is "legacy-basic", so it is not touched.
        var renamed = all.FirstOrDefault(p => p.Code == "basic" && !p.IsDeleted && p.SortOrder == 11);
        if (renamed is not null && !all.Any(p => p.Code == "standard" && !p.IsDeleted))
        {
            renamed.Code = "standard";
            if (renamed.Name == "Basic") renamed.Name = "Standard";
            var starter = all.FirstOrDefault(p => p.Code == "starter" && !p.IsDeleted);
            if (starter is not null && starter.Description is not null && starter.Description.Contains("first 6 months"))
                starter.Description = Lineup()[0].Description;
            await db.SaveChangesAsync(ct);
            all = await db.Plans.IgnoreQueryFilters().ToListAsync(ct);
            logger.LogInformation("Renamed the Basic plan to Standard");
        }

        var existing = all.Select(p => p.Code).ToHashSet();
        var missing = lineup.Where(p => !existing.Contains(p.Code)).ToList();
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
