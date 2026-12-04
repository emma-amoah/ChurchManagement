using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class MinistryConfiguration : IEntityTypeConfiguration<Ministry>
{
    public void Configure(EntityTypeBuilder<Ministry> b)
    {
        b.ToTable("Ministries");
        b.Property(m => m.Name).IsRequired().HasMaxLength(100);
        b.Property(m => m.Description).HasMaxLength(500);
        b.Property(m => m.Kind).HasConversion<string>().HasMaxLength(15).HasDefaultValue(MinistryKind.Ministry);
        b.Property(m => m.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()
        b.HasIndex(m => new { m.TenantId, m.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
    }
}

public class MinistryMemberConfiguration : IEntityTypeConfiguration<MinistryMember>
{
    public void Configure(EntityTypeBuilder<MinistryMember> b)
    {
        b.ToTable("MinistryMembers");
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(15);
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasOne(x => x.Ministry).WithMany(m => m.Members).HasForeignKey(x => x.MinistryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);

        // A member can be in a ministry only once at a time (past memberships are allowed).
        b.HasIndex(x => new { x.MinistryId, x.MemberId }).IsUnique().HasFilter("\"LeftOn\" IS NULL AND \"IsDeleted\" = false");
        b.HasIndex(x => x.MemberId);
    }
}

public class GatheringConfiguration : IEntityTypeConfiguration<Gathering>
{
    public void Configure(EntityTypeBuilder<Gathering> b)
    {
        b.ToTable("Gatherings");
        b.Property(g => g.Title).IsRequired().HasMaxLength(150);
        b.Property(g => g.Location).HasMaxLength(150);
        b.Property(g => g.Notes).HasMaxLength(500);
        b.Property(g => g.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(g => new { g.TenantId, g.Date, g.Type, g.Title }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasIndex(g => g.Date);
    }
}

public class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> b)
    {
        b.ToTable("AttendanceRecords");
        b.Property(a => a.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasOne(a => a.Gathering).WithMany(g => g.Attendance).HasForeignKey(a => a.GatheringId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(a => a.Member).WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(a => new { a.GatheringId, a.MemberId }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasIndex(a => a.MemberId);
    }
}

public class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> b)
    {
        b.ToTable("Announcements");
        b.Property(a => a.Title).IsRequired().HasMaxLength(150);
        b.Property(a => a.Body).IsRequired().HasMaxLength(4000);
        b.Property(a => a.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(a => a.ExpiresOn);
    }
}

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.Property(n => n.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(n => n.Title).IsRequired().HasMaxLength(150);
        b.Property(n => n.Body).IsRequired().HasMaxLength(500);
        b.Property(n => n.Link).HasMaxLength(200);
        b.Property(n => n.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        // "my unread, newest first" is the only way they are read
        b.HasIndex(n => new { n.UserId, n.ReadAt, n.CreatedAt });
    }
}

public class PastorNoteConfiguration : IEntityTypeConfiguration<PastorNote>
{
    public void Configure(EntityTypeBuilder<PastorNote> b)
    {
        b.ToTable("PastorNotes");
        b.Property(n => n.Title).IsRequired().HasMaxLength(200);
        b.Property(n => n.Body).IsRequired(); // nvarchar(max)
        b.Property(n => n.PlainText).IsRequired();
        b.Property(n => n.Tags).IsRequired().HasMaxLength(400);
        b.Property(n => n.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        // "my notes, pinned first, newest first" is the only way they are read
        b.HasIndex(n => new { n.OwnerUserId, n.IsPinned, n.UpdatedAt });
    }
}

public class WebPushSubscriptionConfiguration : IEntityTypeConfiguration<WebPushSubscription>
{
    public void Configure(EntityTypeBuilder<WebPushSubscription> b)
    {
        b.ToTable("WebPushSubscriptions");
        b.Property(s => s.Endpoint).IsRequired().HasMaxLength(1000);
        b.Property(s => s.EndpointHash).IsRequired().HasMaxLength(44);
        b.Property(s => s.P256dh).IsRequired().HasMaxLength(200);
        b.Property(s => s.Auth).IsRequired().HasMaxLength(100);
        b.Property(s => s.UserAgent).HasMaxLength(200);
        b.Property(s => s.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(s => s.UserId);
        b.HasIndex(s => s.EndpointHash); // a device is found by its (hashed) address; the address itself is too long to index
    }
}

public class ChurchEventConfiguration : IEntityTypeConfiguration<ChurchEvent>
{
    public void Configure(EntityTypeBuilder<ChurchEvent> b)
    {
        b.ToTable("Events");
        b.Property(e => e.Title).IsRequired().HasMaxLength(150);
        b.Property(e => e.Description).HasMaxLength(2000);
        b.Property(e => e.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(e => e.Date);
    }
}