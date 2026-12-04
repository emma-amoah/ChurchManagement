using System.Linq.Expressions;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Data;

public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentUser currentUser,
    ITenantContext tenant,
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
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PastorNote> PastorNotes => Set<PastorNote>();
    public DbSet<WebPushSubscription> WebPushSubscriptions => Set<WebPushSubscription>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<GivingType> GivingTypes => Set<GivingType>();
    public DbSet<GivingBatch> GivingBatches => Set<GivingBatch>();
    public DbSet<GivingRecord> GivingRecords => Set<GivingRecord>();
    public DbSet<GiftClaim> GiftClaims => Set<GiftClaim>();
    public DbSet<SmsBroadcast> SmsBroadcasts => Set<SmsBroadcast>();
    public DbSet<SmsRecipient> SmsRecipients => Set<SmsRecipient>();
    public DbSet<SmsCreditEntry> SmsCreditEntries => Set<SmsCreditEntry>();
    public DbSet<SmsPurchase> SmsPurchases => Set<SmsPurchase>();
    public DbSet<ChurchRole> ChurchRoles => Set<ChurchRole>();
    public DbSet<ChurchProfile> ChurchProfiles => Set<ChurchProfile>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanChangeRequest> PlanChangeRequests => Set<PlanChangeRequest>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantPayment> TenantPayments => Set<TenantPayment>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ApplyQueryFilters(builder);
    }

    // Read by the query filters below. EF re-reads it for every context, so each request sees its own church.
    public Guid CurrentTenantId => tenant.TenantId;

    // One filter per entity, built from the rules that apply to it:
    //  - ISoftDeletable: rows with IsDeleted = 1 are hidden.
    //  - ITenantOwned:   rows of other churches are hidden. With no church selected nothing is visible.
    private void ApplyQueryFilters(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes().ToList())
        {
            var clr = entityType.ClrType;
            var softDeletable = typeof(ISoftDeletable).IsAssignableFrom(clr);
            var tenantOwned = typeof(ITenantOwned).IsAssignableFrom(clr);
            if (!softDeletable && !tenantOwned) continue;

            var parameter = Expression.Parameter(clr, "e");
            Expression? body = null;

            if (softDeletable)
            {
                var isDeleted = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
                body = Expression.Equal(isDeleted, Expression.Constant(false));
            }

            if (tenantOwned)
            {
                var rowTenant = Expression.Property(parameter, nameof(ITenantOwned.TenantId));
                var currentTenant = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
                var sameChurch = Expression.Equal(rowTenant, currentTenant);
                body = body is null ? sameChurch : Expression.AndAlso(body, sameChurch);
                // Every row must belong to a real church: the database itself refuses a TenantId that is not in Tenants.
                // Restrict: a church can never be removed out from under its data (churches are soft deleted anyway).
                builder.Entity(clr).HasIndex(nameof(ITenantOwned.TenantId));
                builder.Entity(clr).HasOne(typeof(Tenant)).WithMany()
                    .HasForeignKey(nameof(ITenantOwned.TenantId)).OnDelete(DeleteBehavior.Restrict);
            }

            builder.Entity(clr).HasQueryFilter(Expression.Lambda(body!, parameter));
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
        StampTenant();
        BumpRowVersions();
    }

    // SQL Server's `rowversion` column type updates itself on every write; Postgres has no equivalent column
    // type, so on this provider RowVersion is configured as a plain IsConcurrencyToken() byte[] and WE bump it
    // here on every insert/update. EF still compares OriginalValue to what's stored and throws DbUpdateConcurrencyException
    // (-> 409, same as before) if someone else saved first. The wire format (base64 byte[]) is unchanged, so
    // ConcurrencyExtensions and every DTO/web call stay exactly as they are.
    private void BumpRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Entity.RowVersion = Guid.NewGuid().ToByteArray();
        }

        foreach (var entry in ChangeTracker.Entries<RefreshToken>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Entity.RowVersion = Guid.NewGuid().ToByteArray();
        }
    }

    // Every new row of a church gets that church's id, and the id can never be changed afterwards.
    // Runs last, so the status-history lines created just above are stamped too.
    private void StampTenant()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>().ToList())
        {
            if (entry.State == EntityState.Added)
            {
                // Start-up and platform work (no church selected) may set the church on the row itself; otherwise it is the request's church
                if (entry.Entity.TenantId == Guid.Empty)
                    entry.Entity.TenantId = tenant.Require();
                // With a church selected, a row can only be written to that church, whatever the code tried to set
                else if (tenant.HasTenant && entry.Entity.TenantId != tenant.TenantId)
                    throw new InvalidOperationException("A row cannot be saved to a church other than the one in use.");
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(e => e.TenantId).IsModified = false;
            }
        }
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
