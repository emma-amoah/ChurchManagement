using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.Data.SqlClient;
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

        foreach (var (schema, table) in tables)
        {
            var changed = await db.Database.ExecuteSqlRawAsync(
                $"UPDATE [{schema}].[{table}] SET [TenantId] = @t WHERE [TenantId] = @none",
                [new SqlParameter("@t", defaultTenantId), new SqlParameter("@none", Guid.Empty)], ct);
            if (changed > 0) logger.LogInformation("Assigned {Count} existing {Table} row(s) to the default church", changed, table);
        }

        // Accounts: everyone without a church belongs to the default one, except the platform account
        var users = db.Model.FindEntityType(typeof(ApplicationUser))!;
        var userRoles = db.Model.FindEntityType(typeof(Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>))!;
        var roles = db.Model.FindEntityType(typeof(Microsoft.AspNetCore.Identity.IdentityRole<Guid>))!;
        var movedUsers = await db.Database.ExecuteSqlRawAsync(
            $"UPDATE u SET u.[TenantId] = @t FROM [{users.GetSchema() ?? "dbo"}].[{users.GetTableName()}] u " +
            $"WHERE u.[TenantId] IS NULL AND NOT EXISTS (" +
            $"SELECT 1 FROM [{userRoles.GetSchema() ?? "dbo"}].[{userRoles.GetTableName()}] ur " +
            $"JOIN [{roles.GetSchema() ?? "dbo"}].[{roles.GetTableName()}] r ON r.[Id] = ur.[RoleId] " +
            $"WHERE ur.[UserId] = u.[Id] AND r.[Name] = @super)",
            [new SqlParameter("@t", defaultTenantId), new SqlParameter("@super", Roles.SuperAdmin)], ct);
        if (movedUsers > 0) logger.LogInformation("Assigned {Count} existing account(s) to the default church", movedUsers);
    }
}
