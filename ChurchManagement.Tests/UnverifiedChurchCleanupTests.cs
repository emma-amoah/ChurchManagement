using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ChurchManagement.Tests;

public class AbandonedChurchRuleTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    private static Tenant T(TenantStatus status, int ageDays, bool isDefault = false) =>
        new() { Status = status, CreatedAt = Now.AddDays(-ageDays), IsDefault = isDefault };

    [Fact]
    public void Only_old_unconfirmed_churches_count_as_abandoned()
    {
        Assert.True(SignupRules.IsAbandoned(T(TenantStatus.Unverified, 8), Now));
        Assert.True(SignupRules.IsAbandoned(T(TenantStatus.Unverified, SignupRules.UnconfirmedKeepDays), Now));
        Assert.False(SignupRules.IsAbandoned(T(TenantStatus.Unverified, 2), Now));   // still has time to confirm
        Assert.False(SignupRules.IsAbandoned(T(TenantStatus.Trial, 30), Now));        // confirmed: never touched
        Assert.False(SignupRules.IsAbandoned(T(TenantStatus.Active, 400), Now));
        Assert.False(SignupRules.IsAbandoned(T(TenantStatus.Unverified, 30, isDefault: true), Now));
    }
}

public class UnverifiedChurchCleanupTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private async Task<(Guid Church, Guid User)> SignedUpAsync(string code, TenantStatus status, int ageDays, bool confirmed)
    {
        await using var db = fx.Db(null);
        var plan = await db.Plans.FirstAsync(p => p.Code == "test");
        var tenant = new Tenant { Name = code, Code = code, PlanId = plan.Id, Status = status };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var user = new ApplicationUser
        {
            UserName = $"{code}@example.org", NormalizedUserName = $"{code}@EXAMPLE.ORG", Email = $"{code}@example.org",
            NormalizedEmail = $"{code}@EXAMPLE.ORG", FullName = "Admin", TenantId = tenant.Id, EmailConfirmed = confirmed
        };
        db.Users.Add(user);
        db.ChurchRoles.Add(new ChurchRole { TenantId = tenant.Id, Name = "Admin", IsSystem = true, Permissions = "users.manage" });
        await db.SaveChangesAsync();
        await db.Tenants.Where(t => t.Id == tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedAt, DateTime.UtcNow.AddDays(-ageDays)));
        return (tenant.Id, user.Id);
    }

    private Task<int> CleanAsync() =>
        new UnverifiedChurchCleaner(fx.Db(null), TimeProvider.System, NullLogger<UnverifiedChurchCleaner>.Instance).CleanAsync(CancellationToken.None);

    [SkippableFact]
    public async Task An_old_unconfirmed_church_is_removed_with_its_account_and_the_code_is_free_again()
    {
        NeedDatabase();
        var (church, user) = await SignedUpAsync("never-confirmed", TenantStatus.Unverified, ageDays: 10, confirmed: false);

        Assert.True(await CleanAsync() >= 1);

        await using var db = fx.Db(null);
        Assert.False(await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == church));
        Assert.False(await db.Users.AnyAsync(u => u.Id == user));
        Assert.False(await db.ChurchRoles.IgnoreQueryFilters().AnyAsync(r => r.TenantId == church));
    }

    [SkippableFact]
    public async Task A_church_with_a_recorded_payment_is_left_completely_intact()
    {
        NeedDatabase();
        var (church, user) = await SignedUpAsync("paid-by-hand", TenantStatus.Unverified, ageDays: 10, confirmed: false);
        await using (var setup = fx.Db(null))
        {
            setup.TenantPayments.Add(new TenantPayment
            {
                TenantId = church, Amount = 150, Method = TenantPaymentMethod.Cash, PaidAt = DateTime.UtcNow,
                BillingCycle = BillingCycle.Monthly, PeriodStart = DateTime.UtcNow, PeriodEnd = DateTime.UtcNow.AddMonths(1)
            });
            await setup.SaveChangesAsync();
        }

        await CleanAsync();

        await using var db = fx.Db(null);
        Assert.True(await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == church));
        Assert.True(await db.Users.AnyAsync(u => u.Id == user));
        Assert.True(await db.ChurchRoles.IgnoreQueryFilters().AnyAsync(r => r.TenantId == church));
    }

    [SkippableFact]
    public async Task Recent_confirmed_and_used_churches_are_left_alone()
    {
        NeedDatabase();
        var recent = await SignedUpAsync("just-signed-up", TenantStatus.Unverified, ageDays: 1, confirmed: false);
        var confirmedTrial = await SignedUpAsync("on-trial", TenantStatus.Trial, ageDays: 30, confirmed: true);
        var oddOne = await SignedUpAsync("odd-one", TenantStatus.Unverified, ageDays: 30, confirmed: true); // confirmed account: not for a machine to delete

        await CleanAsync();

        await using var db = fx.Db(null);
        Assert.True(await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == recent.Church));
        Assert.True(await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == confirmedTrial.Church));
        Assert.True(await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == oddOne.Church));
        Assert.True(await db.Users.AnyAsync(u => u.Id == oddOne.User));
    }
}
