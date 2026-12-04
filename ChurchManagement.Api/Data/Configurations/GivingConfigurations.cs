using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class GivingTypeConfiguration : IEntityTypeConfiguration<GivingType>
{
    public void Configure(EntityTypeBuilder<GivingType> b)
    {
        b.ToTable("GivingTypes");
        b.Property(t => t.Name).IsRequired().HasMaxLength(80);
        b.Property(t => t.Description).HasMaxLength(300);
        b.Property(t => t.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()
        b.HasIndex(t => new { t.TenantId, t.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
    }
}

public class GivingBatchConfiguration : IEntityTypeConfiguration<GivingBatch>
{
    public void Configure(EntityTypeBuilder<GivingBatch> b)
    {
        b.ToTable("GivingBatches");
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.DeclaredTotal).HasColumnType("numeric(18,2)");
        b.Property(x => x.BankedReference).HasMaxLength(60);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasOne(x => x.Gathering).WithMany().HasForeignKey(x => x.GatheringId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.Status, x.Date });
        b.HasIndex(x => x.GatheringId);
    }
}

public class GivingRecordConfiguration : IEntityTypeConfiguration<GivingRecord>
{
    public void Configure(EntityTypeBuilder<GivingRecord> b)
    {
        b.ToTable("GivingRecords");
        b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(15);
        b.Property(x => x.Reference).HasMaxLength(60);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.Property(x => x.VoidReason).HasMaxLength(300);
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.ToTable(t => t.HasCheckConstraint("CK_GivingRecords_Amount_Positive", "[Amount] > 0"));

        b.HasOne(x => x.Batch).WithMany(batch => batch.Records).HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.GivingType).WithMany().HasForeignKey(x => x.GivingTypeId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => x.BatchId);
        b.HasIndex(x => new { x.MemberId, x.GivenOn });
        b.HasIndex(x => new { x.GivingTypeId, x.GivenOn });
    }
}

public class GiftClaimConfiguration : IEntityTypeConfiguration<GiftClaim>
{
    public void Configure(EntityTypeBuilder<GiftClaim> b)
    {
        b.ToTable("GiftClaims");
        b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
        b.Property(x => x.TransactionId).IsRequired().HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(200);
        b.Property(x => x.Network).HasMaxLength(12);
        b.Property(x => x.RejectReason).HasMaxLength(300);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.ToTable(t => t.HasCheckConstraint("CK_GiftClaims_Amount_Positive", "[Amount] > 0"));

        b.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.GivingType).WithMany().HasForeignKey(x => x.GivingTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.GivingRecord).WithMany().HasForeignKey(x => x.GivingRecordId).OnDelete(DeleteBehavior.Restrict);

        // The same provider transaction can only be claimed once per church
        b.HasIndex(x => new { x.TenantId, x.TransactionId }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.MemberId, x.CreatedAt });
        b.HasIndex(x => x.GivingTypeId);
        b.HasIndex(x => x.GivingRecordId);
    }
}
