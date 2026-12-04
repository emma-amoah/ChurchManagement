using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class SmsBroadcastConfiguration : IEntityTypeConfiguration<SmsBroadcast>
{
    public void Configure(EntityTypeBuilder<SmsBroadcast> b)
    {
        b.ToTable("SmsBroadcasts");
        b.Property(x => x.Message).IsRequired().HasMaxLength(1000);
        b.Property(x => x.AudienceLabel).IsRequired().HasMaxLength(200);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.SenderId).IsRequired().HasMaxLength(11);
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(x => x.CreatedAt);
    }
}

public class SmsRecipientConfiguration : IEntityTypeConfiguration<SmsRecipient>
{
    public void Configure(EntityTypeBuilder<SmsRecipient> b)
    {
        b.ToTable("SmsRecipients");
        b.Property(x => x.RecipientName).IsRequired().HasMaxLength(200);
        b.Property(x => x.Phone).IsRequired().HasMaxLength(20);
        b.Property(x => x.Content).IsRequired().HasMaxLength(1000);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ProviderMessageId).HasMaxLength(100);
        b.Property(x => x.Error).HasMaxLength(500);
        b.Property(x => x.Segments).HasDefaultValue(1); // rows from before this column count as one text each
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasOne(x => x.Broadcast).WithMany(x => x.Recipients).HasForeignKey(x => x.BroadcastId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.BroadcastId, x.Status });
    }
}

public class SmsCreditEntryConfiguration : IEntityTypeConfiguration<SmsCreditEntry>
{
    public void Configure(EntityTypeBuilder<SmsCreditEntry> b)
    {
        b.ToTable("SmsCreditEntries");
        b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(15);
        b.Property(e => e.Reference).HasMaxLength(100);
        b.Property(e => e.Note).HasMaxLength(200);
        b.Property(e => e.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(e => new { e.TenantId, e.CreatedAt });
        // The same payment or broadcast can never be recorded twice for a church
        b.HasIndex(e => new { e.TenantId, e.Reference }).IsUnique().HasFilter("\"Reference\" IS NOT NULL AND \"IsDeleted\" = false");
    }
}

public class SmsPurchaseConfiguration : IEntityTypeConfiguration<SmsPurchase>
{
    public void Configure(EntityTypeBuilder<SmsPurchase> b)
    {
        b.ToTable("SmsPurchases");
        b.Property(x => x.Reference).IsRequired().HasMaxLength(100);
        b.Property(x => x.PackId).IsRequired().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
        // Paystack's payment is matched back to the purchase by this reference
        b.HasIndex(x => x.Reference).IsUnique().HasFilter("\"IsDeleted\" = false");
    }
}
