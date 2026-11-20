using System.Linq.Expressions;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Data;

public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentUser currentUser,
    TimeProvider time)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Household> Households => Set<Household>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<MembershipStatusChange> MembershipStatusHistory => Set<MembershipStatusChange>();
    public DbSet<Ministry> Ministries => Set<Ministry>();
    public DbSet<MinistryMember> MinistryMembers => Set<MinistryMember>();
    public DbSet<Gathering> Gatherings => Set<Gathering>();
    public DbSet<ChurchEvent> Events => Set<ChurchEvent>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<GivingType> GivingTypes => Set<GivingType>();
    public DbSet<GivingBatch> GivingBatches => Set<GivingBatch>();
    public DbSet<GivingRecord> GivingRecords => Set<GivingRecord>();
    public DbSet<SmsBroadcast> SmsBroadcasts => Set<SmsBroadcast>();
    public DbSet<SmsRecipient> SmsRecipients => Set<SmsRecipient>();
    public DbSet<ChurchProfile> ChurchProfiles => Set<ChurchProfile>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantPayment> TenantPayments => Set<TenantPayment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ApplySoftDeleteFilters(builder);
    }

    // Every ISoftDeletable entity automatically hides rows where IsDeleted = 1
    private static void ApplySoftDeleteFilters(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes()
                     .Where(t => typeof(ISoftDeletable).IsAssignableFrom(t.ClrType)))
        {
            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var isDeleted = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            var body = Expression.Equal(isDeleted, Expression.Constant(false));
            builder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(body, parameter));
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // Audit + soft delete are enforced here so no controller can forget them
    // and no client can spoof them.
    private void ApplyAuditRules()
    {
        var now = time.GetUtcNow().UtcDateTime;
        var userId = currentUser.UserId;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>().ToList())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.CreatedBy = userId;
                    break;

                case EntityState.Modified:
                    entry.Property(e => e.CreatedAt).IsModified = false;
                    entry.Property(e => e.CreatedBy).IsModified = false;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = userId;
                    break;

                case EntityState.Deleted:
                    // Never hard delete: flip to a soft delete instead.
                    entry.State = EntityState.Modified;
                    entry.Entity.IsDeleted = true;
                    entry.Entity.DeletedAt = now;
                    entry.Entity.DeletedBy = userId;
                    break;
            }
        }
        RecordMembershipStatusChanges(now, userId);
    }

    // Keeps the member status history without any service having to remember it (same idea as the audit fields).
    // A new member gets a first line (from nothing to its status); an existing member gets a line only when its status really changes.
    private void RecordMembershipStatusChanges(DateTime now, Guid? userId)
    {
        foreach (var entry in ChangeTracker.Entries<Member>().ToList())
        {
            if (entry.State == EntityState.Added)
            {
                MembershipStatusHistory.Add(new MembershipStatusChange
                {
                    Member = entry.Entity,
                    FromStatus = null,
                    ToStatus = entry.Entity.MembershipStatus,
                    ChangedAt = now,
                    ChangedBy = userId
                });
            }
            else if (entry.State == EntityState.Modified)
            {
                var status = entry.Property(m => m.MembershipStatus);
                if (!status.IsModified || status.OriginalValue == status.CurrentValue) continue;

                MembershipStatusHistory.Add(new MembershipStatusChange
                {
                    MemberId = entry.Entity.Id,
                    FromStatus = status.OriginalValue,
                    ToStatus = status.CurrentValue,
                    ChangedAt = now,
                    ChangedBy = userId
                });
            }
        }
    }

}
