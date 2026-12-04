using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Npgsql;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services.Tenancy;

// Gives a church what it needs to start, and keeps the data of the single-church days attached to the default church.
public interface ITenantProvisioner
{
    /// <summary>Starting data for one church (the usual giving types). Safe to run again.</summary>
    Task ProvisionAsync(Guid tenantId, CancellationToken ct);

    /// <summary>
    /// Rows saved before churches existed have no church yet (an empty TenantId). They belong to the default church.
    /// Safe to run again: it only touches rows that still have no church.
    /// </summary>
    Task AdoptUnassignedDataAsync(Guid defaultTenantId, CancellationToken ct);
}

public class TenantProvisioner(IServiceScopeFactory scopes, ILogger<TenantProvisioner> logger) : ITenantProvisioner
{
    private static readonly string[] DefaultGivingTypes =
        ["Tithe", "Offering", "Thanksgiving", "Building Fund", "Missions", "Welfare"];

    public async Task ProvisionAsync(Guid tenantId, CancellationToken ct)
    {
        // Its own scope, so choosing a church here can never leak into whatever called us
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await EnsureRolesAsync(db, tenantId, ct);

        // Include archived rows so a deleted type is not silently re-created.
        var existing = await db.GivingTypes.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .Select(t => t.Name)
            .ToListAsync(ct);
        var missing = DefaultGivingTypes.Where(n => !existing.Contains(n)).ToList();
        if (missing.Count == 0) return;

        db.GivingTypes.AddRange(missing.Select(n => new GivingType { Name = n }));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Count} giving types for church {TenantId}", missing.Count, tenantId);
    }

    // The four roles every church starts with, and the role link of any account that has none yet. Safe to run again:
    // it never touches a role that exists, so a church's edits to them are kept.
    private async Task EnsureRolesAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var have = await db.ChurchRoles.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && !r.IsDeleted)
            .Select(r => r.Name).ToListAsync(ct);
        var added = false;
        foreach (var name in Roles.All.Where(n => !have.Contains(n)))
        {
            db.ChurchRoles.Add(new ChurchRole
            {
                TenantId = tenantId,
                Name = name,
                IsSystem = true,
                Description = SystemRoleDescriptions[name],
                Permissions = Permissions.Join(Permissions.DefaultsFor(name))
            });
            added = true;
        }
        if (added) await db.SaveChangesAsync(ct);

        // Accounts made before roles became editable: point each at the role of the same name
        var unlinked = await db.Users.Where(u => u.TenantId == tenantId && u.ChurchRoleId == null).ToListAsync(ct);
        if (unlinked.Count == 0) return;

        var byName = await db.ChurchRoles.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && !r.IsDeleted && r.IsSystem)
            .ToDictionaryAsync(r => r.Name, r => r.Id, ct);
        var ids = unlinked.Select(u => u.Id).ToList();
        var names = await (from ur in db.UserRoles
                           join r in db.Roles on ur.RoleId equals r.Id
                           where ids.Contains(ur.UserId)
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        foreach (var u in unlinked)
        {
            // An account holds one role; if it somehow has several, the most powerful one wins
            var roleName = Roles.All.FirstOrDefault(n => names.Any(x => x.UserId == u.Id && x.Name == n));
            if (roleName is not null && byName.TryGetValue(roleName, out var id)) u.ChurchRoleId = id;
        }
        await db.SaveChangesAsync(ct);
    }

    private static readonly Dictionary<string, string> SystemRoleDescriptions = new()
    {
        [Roles.Admin] = "Looks after the church's account: people, money, messages and who can do what.",
        [Roles.Pastor] = "Cares for the congregation: members, attendance, events, announcements and private notes.",
        [Roles.Treasurer] = "Records and confirms giving and sees the money reports.",
        [Roles.Member] = "A member of the church with a sign-in. Sees their own giving, events and announcements."
    };

    public async Task AdoptUnassignedDataAsync(Guid defaultTenantId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Table names come from the EF model (never from a request), so building the statement from them is safe.
        var tables = db.Model.GetEntityTypes()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType))
            .Select(t => (Schema: t.GetSchema() ?? "dbo", Table: t.GetTableName()!))
            .Distinct()
            .ToList();

        // Postgres copy: [bracket] identifiers and the SQL Server `UPDATE ... FROM ... JOIN` form don't
        // exist here. Table/schema names still come only from EF model metadata, never from a request, so
        // building the statement from them is as safe as it was on SQL Server.
        foreach (var (schema, table) in tables)
        {
            var changed = await db.Database.ExecuteSqlRawAsync(
                $"UPDATE \"{schema}\".\"{table}\" SET \"TenantId\" = @t WHERE \"TenantId\" = @none",
                [new NpgsqlParameter("@t", defaultTenantId), new NpgsqlParameter("@none", Guid.Empty)], ct);
            if (changed > 0) logger.LogInformation("Assigned {Count} existing {Table} row(s) to the default church", changed, table);
        }

        // Accounts: everyone without a church belongs to the default one, except the platform account
        var users = db.Model.FindEntityType(typeof(ApplicationUser))!;
        var userRoles = db.Model.FindEntityType(typeof(Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>))!;
        var roles = db.Model.FindEntityType(typeof(Microsoft.AspNetCore.Identity.IdentityRole<Guid>))!;
        var movedUsers = await db.Database.ExecuteSqlRawAsync(
            $"UPDATE \"{users.GetSchema() ?? "dbo"}\".\"{users.GetTableName()}\" u SET \"TenantId\" = @t " +
            $"WHERE u.\"TenantId\" IS NULL AND NOT EXISTS (" +
            $"SELECT 1 FROM \"{userRoles.GetSchema() ?? "dbo"}\".\"{userRoles.GetTableName()}\" ur " +
            $"JOIN \"{roles.GetSchema() ?? "dbo"}\".\"{roles.GetTableName()}\" r ON r.\"Id\" = ur.\"RoleId\" " +
            $"WHERE ur.\"UserId\" = u.\"Id\" AND r.\"Name\" = @super)",
            [new NpgsqlParameter("@t", defaultTenantId), new NpgsqlParameter("@super", Roles.SuperAdmin)], ct);
        if (movedUsers > 0) logger.LogInformation("Assigned {Count} existing account(s) to the default church", movedUsers);
    }
}
