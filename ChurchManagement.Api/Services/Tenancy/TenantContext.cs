namespace ChurchManagement.Api.Services.Tenancy;

// Which church the current request (or background job) is working for.
// AppDbContext reads this to hide every other church's rows. Empty means "no church":
// then tenant data is simply not visible and nothing can be written to it (it fails closed).
public interface ITenantContext
{
    Guid TenantId { get; }
    bool HasTenant { get; }

    /// <summary>Choose the church. Used by the request middleware, and by start-up and background work.</summary>
    void Use(Guid tenantId);

    /// <summary>The church, or an error when there is none (so a write can never land in nobody's slice).</summary>
    Guid Require();
}

public class TenantContext : ITenantContext
{
    public Guid TenantId { get; private set; }
    public bool HasTenant => TenantId != Guid.Empty;

    public void Use(Guid tenantId) => TenantId = tenantId;

    public Guid Require() =>
        HasTenant ? TenantId : throw new InvalidOperationException("No church is selected for this operation.");
}
