using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChurchManagement.Api.Data.Configurations;

public class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> b)
    {
        b.ToTable("Plans");
        b.Property(p => p.Code).HasMaxLength(30).IsRequired();
        b.Property(p => p.Name).HasMaxLength(60).IsRequired();
        b.Property(p => p.Description).HasMaxLength(300);
        b.Property(p => p.Currency).HasMaxLength(3).IsRequired();
        b.Property(p => p.MonthlyPrice).HasPrecision(18, 2);
        b.Property(p => p.YearlyPrice).HasPrecision(18, 2);
        b.Property(p => p.IntroPrice).HasPrecision(18, 2);
        b.HasIndex(p => p.Code).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

public class PlanChangeRequestConfiguration : IEntityTypeConfiguration<PlanChangeRequest>
{
    public void Configure(EntityTypeBuilder<PlanChangeRequest> b)
    {
        b.ToTable("PlanChangeRequests");
        b.Property(r => r.FromPlanName).HasMaxLength(60).IsRequired();
        b.Property(r => r.PlanName).HasMaxLength(60).IsRequired();
        b.Property(r => r.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(r => r.DecisionNote).HasMaxLength(300);
        // A church has one waiting request at most
        b.HasIndex(r => r.TenantId).IsUnique().HasFilter("[Status] = 'Pending' AND [IsDeleted] = 0");
        b.HasIndex(r => new { r.Status, r.CreatedAt });
        b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Plan>().WithMany().HasForeignKey(r => r.PlanId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PlatformSettingConfiguration : IEntityTypeConfiguration<PlatformSetting>
{
    public void Configure(EntityTypeBuilder<PlatformSetting> b)
    {
        b.ToTable("PlatformSettings");
    }
}

public class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("Tenants");
        b.Property(t => t.Name).HasMaxLength(120).IsRequired();
        b.Property(t => t.Code).HasMaxLength(30).IsRequired();
        b.Property(t => t.ContactName).HasMaxLength(120);
        b.Property(t => t.ContactEmail).HasMaxLength(256);
        b.Property(t => t.ContactPhone).HasMaxLength(30);
        b.Property(t => t.Notes).HasMaxLength(1000);
        b.Property(t => t.SuspendedReason).HasMaxLength(300);
        b.Property(t => t.Region).HasMaxLength(40);
        b.Property(t => t.Town).HasMaxLength(80);
        b.Property(t => t.Area).HasMaxLength(120);
        b.Property(t => t.MemberIdPrefix).HasMaxLength(4);
        b.Property(t => t.Structure).HasMaxLength(20);
        b.Property(t => t.ParentDenomination).HasMaxLength(120);
        b.Property(t => t.ContactRole).HasMaxLength(60);
        b.Property(t => t.SmsSenderId).HasMaxLength(11);
        b.Property(t => t.BillingCycle).HasConversion<string>().HasMaxLength(10);
        b.Property(t => t.Status).HasConversion<string>().HasMaxLength(15);
        b.HasIndex(t => t.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        // Two churches can never send under the same name (SQL Server compares text without regard to case)
        b.HasIndex(t => t.SmsSenderId).IsUnique().HasFilter("[SmsSenderId] IS NOT NULL AND [IsDeleted] = 0");
        b.HasOne(t => t.Plan).WithMany().HasForeignKey(t => t.PlanId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(t => t.Payments).WithOne(p => p.Tenant).HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TenantPaymentConfiguration : IEntityTypeConfiguration<TenantPayment>
{
    public void Configure(EntityTypeBuilder<TenantPayment> b)
    {
        b.ToTable("TenantPayments");
        b.Property(p => p.Amount).HasPrecision(18, 2);
        b.Property(p => p.Currency).HasMaxLength(3).IsRequired();
        b.Property(p => p.Method).HasConversion<string>().HasMaxLength(15);
        b.Property(p => p.BillingCycle).HasConversion<string>().HasMaxLength(10);
        b.Property(p => p.Reference).HasMaxLength(100);
        b.Property(p => p.Note).HasMaxLength(300);
        b.HasIndex(p => new { p.TenantId, p.PaidAt });
    }
}
