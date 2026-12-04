using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.Property(u => u.FullName).IsRequired().HasMaxLength(150);
        b.Property(u => u.PinHash).HasMaxLength(256);
        b.HasIndex(u => u.TenantId);
        // null for platform accounts (the SuperAdmin); otherwise a real church
        b.HasOne<Tenant>().WithMany().HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(u => u.ChurchRoleId);
        b.HasOne<ChurchRole>().WithMany().HasForeignKey(u => u.ChurchRoleId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChurchRoleConfiguration : IEntityTypeConfiguration<ChurchRole>
{
    public void Configure(EntityTypeBuilder<ChurchRole> b)
    {
        b.ToTable("ChurchRoles");
        b.Property(r => r.Name).IsRequired().HasMaxLength(60);
        b.Property(r => r.Description).HasMaxLength(200);
        b.Property(r => r.Permissions).IsRequired().HasMaxLength(1000);
        b.Property(r => r.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        // Two roles in one church cannot share a name
        b.HasIndex(r => new { r.TenantId, r.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
    }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.HasKey(t => t.Id);

        b.Property(t => t.TokenHash).IsRequired().HasMaxLength(64).IsUnicode(false);
        b.Property(t => t.ReplacedByTokenHash).HasMaxLength(64).IsUnicode(false);
        b.Property(t => t.CreatedByIp).HasMaxLength(45).IsUnicode(false);
        b.Property(t => t.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()

        b.HasIndex(t => t.TokenHash).IsUnique();
        b.HasIndex(t => new { t.UserId, t.RevokedAt });

        b.HasOne(t => t.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
