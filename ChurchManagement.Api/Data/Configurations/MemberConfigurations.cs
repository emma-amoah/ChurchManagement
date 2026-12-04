using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class HouseholdConfiguration : IEntityTypeConfiguration<Household>
{
    public void Configure(EntityTypeBuilder<Household> b)
    {
        b.ToTable("Households");
        b.Property(h => h.Name).IsRequired().HasMaxLength(150);
        b.Property(h => h.Address).HasMaxLength(300);
        b.Property(h => h.Phone).HasMaxLength(20);
        b.Property(h => h.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        // Unique among live rows only, so an archived household's name can be reused.
        b.HasIndex(h => new { h.TenantId, h.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
    }
}

public class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> b)
    {
        b.ToTable("Members");
        b.Property(m => m.MemberNumber).HasMaxLength(12);
        // Unique within a church, archived members included
        b.HasIndex(m => new { m.TenantId, m.MemberNumber }).IsUnique().HasFilter("\"MemberNumber\" IS NOT NULL");
        b.Property(m => m.FirstName).IsRequired().HasMaxLength(80);
        b.Property(m => m.OtherNames).HasMaxLength(80);
        b.Property(m => m.LastName).IsRequired().HasMaxLength(80);
        b.Property(m => m.Phone).HasMaxLength(20);
        b.Property(m => m.Email).HasMaxLength(256);
        b.Property(m => m.Address).HasMaxLength(300);
        b.Property(m => m.PhotoFileName).HasMaxLength(64).IsUnicode(false);
        b.Property(m => m.PhotoContentType).HasMaxLength(50).IsUnicode(false);
        b.Property(m => m.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.Property(m => m.Gender).HasConversion<string>().HasMaxLength(10);
        b.Property(m => m.MaritalStatus).HasConversion<string>().HasMaxLength(10);
        b.Property(m => m.MembershipStatus).HasConversion<string>().HasMaxLength(15);
        b.Property(m => m.HouseholdRole).HasConversion<string>().HasMaxLength(10);

        b.Ignore(m => m.FullName);

        b.HasOne(m => m.Household)
            .WithMany(h => h.Members)
            .HasForeignKey(m => m.HouseholdId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(m => new { m.TenantId, m.Email }).IsUnique().HasFilter("\"Email\" IS NOT NULL AND \"IsDeleted\" = false");
        b.HasIndex(m => m.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL AND \"IsDeleted\" = false");
        b.HasIndex(m => new { m.LastName, m.FirstName });
        b.HasIndex(m => m.HouseholdId);
        b.HasIndex(m => m.MembershipStatus);
    }
}

public class MembershipStatusChangeConfiguration : IEntityTypeConfiguration<MembershipStatusChange>
{
    public void Configure(EntityTypeBuilder<MembershipStatusChange> b)
    {
        // Table name matches usp_GetMonthlyTrends
        b.ToTable("MembershipStatusHistory");
        b.Property(c => c.FromStatus).HasConversion<string>().HasMaxLength(15);
        b.Property(c => c.ToStatus).HasConversion<string>().HasMaxLength(15);

        b.HasOne(c => c.Member)
            .WithMany()
            .HasForeignKey(c => c.MemberId)
            .OnDelete(DeleteBehavior.Restrict);

        // Members are only ever soft-deleted; the history of an archived member is hidden from EF queries like the member itself
        b.HasQueryFilter(c => !c.Member.IsDeleted);

        b.HasIndex(c => new { c.MemberId, c.ChangedAt });
    }
}