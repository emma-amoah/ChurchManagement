using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class ActivityLogConfiguration : IEntityTypeConfiguration<ActivityLog>
{
    public void Configure(EntityTypeBuilder<ActivityLog> b)
    {
        b.ToTable("ActivityLogs");
        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();
        b.Property(a => a.UserName).HasMaxLength(120);
        b.Property(a => a.Category).HasConversion<string>().HasMaxLength(10);
        b.Property(a => a.Level).HasConversion<string>().HasMaxLength(10);
        b.Property(a => a.Summary).HasMaxLength(300).IsRequired();
        b.Property(a => a.Method).HasMaxLength(10);
        b.Property(a => a.Path).HasMaxLength(300);
        b.Property(a => a.Route).HasMaxLength(300);
        b.Property(a => a.TraceId).HasMaxLength(64);
        b.Property(a => a.IpAddress).HasMaxLength(45);
        b.Property(a => a.UserAgent).HasMaxLength(200);
        b.Property(a => a.Details).HasMaxLength(4000);

        // The back office always filters by church and/or time, newest first
        b.HasIndex(a => new { a.TenantId, a.At });
        b.HasIndex(a => a.At);   // retention clean-up
        b.HasIndex(a => a.TraceId);
    }
}
