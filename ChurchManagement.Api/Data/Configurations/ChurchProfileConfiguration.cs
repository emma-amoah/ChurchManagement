using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class ChurchProfileConfiguration : IEntityTypeConfiguration<ChurchProfile>
{
    public void Configure(EntityTypeBuilder<ChurchProfile> b)
    {
        b.ToTable("ChurchProfiles");
        b.Property(p => p.Name).HasMaxLength(80);
        b.Property(p => p.MomoNumber).HasMaxLength(15);
        b.Property(p => p.MomoAccountName).HasMaxLength(80);
        b.Property(p => p.Logo).HasColumnType("bytea");
        b.Property(p => p.DarkLogo).HasColumnType("bytea");
        b.Property(p => p.LogoContentType).HasMaxLength(30);
        b.Property(p => p.DarkLogoContentType).HasMaxLength(30);
        b.Property(p => p.RowVersion).IsConcurrencyToken(); // Postgres: bumped manually in AppDbContext.BumpRowVersions()
    }
}
