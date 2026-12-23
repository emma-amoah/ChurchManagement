using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Platform;
using Xunit;

namespace ChurchManagement.Tests;

public class PlanLineupTests
{
    [Fact]
    public void The_lineup_is_Starter_Standard_and_Premium_with_the_agreed_prices()
    {
        var plans = PlatformSeeder.Lineup();
        Assert.Equal(["starter", "standard", "premium"], plans.Select(p => p.Code));

        var starter = plans[0];
        Assert.Equal(150m, starter.IntroPrice);
        Assert.Equal(6, starter.IntroMonths);
        Assert.Equal(200m, starter.MonthlyPrice);
        Assert.Equal(350m, plans[1].MonthlyPrice);
        Assert.Equal(699m, plans[2].MonthlyPrice);
    }

    [Fact]
    public void Only_Starter_is_limited_to_the_built_in_roles_and_every_plan_can_be_sold()
    {
        var plans = PlatformSeeder.Lineup();
        Assert.False(plans[0].AllowCustomRoles);
        Assert.True(plans[1].AllowCustomRoles);
        Assert.True(plans[2].AllowCustomRoles);
        Assert.All(plans, p => Assert.True(SignupRules.IsForSale(p)));
    }

    [Fact]
    public void Each_bigger_plan_allows_more_of_everything()
    {
        var plans = PlatformSeeder.Lineup();
        Assert.True(plans[0].MaxMembers < plans[1].MaxMembers && plans[1].MaxMembers < plans[2].MaxMembers);
        Assert.True(plans[0].MaxUsers < plans[1].MaxUsers && plans[1].MaxUsers < plans[2].MaxUsers);
        Assert.True(plans[0].MonthlySmsLimit < plans[1].MonthlySmsLimit && plans[1].MonthlySmsLimit < plans[2].MonthlySmsLimit);
    }

    [Fact]
    public void The_intro_price_lasts_for_the_first_six_paid_months()
    {
        var starter = PlatformSeeder.Lineup()[0];
        Assert.All(Enumerable.Range(1, 6), m => Assert.Equal(150m, PlanPricing.PriceForPaidMonth(starter, m)));
        Assert.Equal(200m, PlanPricing.PriceForPaidMonth(starter, 7));
        Assert.Equal(200m, PlanPricing.PriceForPaidMonth(starter, 30));

        var standard = PlatformSeeder.Lineup()[1];
        Assert.Equal(350m, PlanPricing.PriceForPaidMonth(standard, 1));
        Assert.Equal(0, PlanPricing.IntroMonthsLeft(standard, 0));
    }

    [Fact]
    public void Paid_months_are_counted_from_monthly_payments_only()
    {
        var start = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        var payments = new[]
        {
            new TenantPayment { BillingCycle = BillingCycle.Monthly, PeriodStart = start, PeriodEnd = start.AddMonths(1) },
            new TenantPayment { BillingCycle = BillingCycle.Monthly, PeriodStart = start.AddMonths(1), PeriodEnd = start.AddMonths(4) },
            new TenantPayment { BillingCycle = BillingCycle.Yearly, PeriodStart = start, PeriodEnd = start.AddYears(1) }
        };
        var months = PlanPricing.MonthsPaid(payments);
        Assert.Equal(4, months);
        Assert.Equal(2, PlanPricing.IntroMonthsLeft(PlatformSeeder.Lineup()[0], months));
    }

    [Fact]
    public void The_Secretary_keeps_records_and_notices_but_not_money_accounts_or_pastoral_notes()
    {
        var secretary = Permissions.DefaultsFor(Roles.Secretary);
        Assert.Contains(Permissions.MembersEdit, secretary);
        Assert.Contains(Permissions.AttendanceManage, secretary);
        Assert.Contains(Permissions.AnnouncementsManage, secretary);
        Assert.DoesNotContain(Permissions.GivingManage, secretary);
        Assert.DoesNotContain(Permissions.ReportsView, secretary);
        Assert.DoesNotContain(Permissions.UsersManage, secretary);
        Assert.DoesNotContain(Permissions.RolesManage, secretary);
        Assert.DoesNotContain(Permissions.PastorNotesUse, secretary);
        Assert.Contains(Roles.Secretary, Roles.All);
    }
}

public class TrialReminderTests
{
    private static readonly DateTime End = new(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc);
    private static Tenant Trial(int sent = 0) => new() { Status = TenantStatus.Trial, TrialEndsAt = End, TrialRemindersSent = sent };

    [Fact]
    public void No_reminder_while_the_trial_has_plenty_of_time_left()
        => Assert.Equal(0, TrialReminderRules.Due(Trial(), End.AddDays(-20)));

    [Fact]
    public void The_first_reminder_is_due_a_week_before_and_the_second_two_days_before()
    {
        Assert.Equal(1, TrialReminderRules.Due(Trial(), End.AddDays(-6.5)));
        Assert.Equal(0, TrialReminderRules.Due(Trial(sent: 1), End.AddDays(-5)));
        Assert.Equal(2, TrialReminderRules.Due(Trial(sent: 1), End.AddDays(-1.5)));
        Assert.Equal(0, TrialReminderRules.Due(Trial(sent: 2), End.AddDays(-1)));
    }

    [Fact]
    public void A_missed_reminder_is_not_sent_late_and_nothing_goes_out_after_the_trial_or_for_other_churches()
    {
        Assert.Equal(2, TrialReminderRules.Due(Trial(), End.AddDays(-1)));              // only the latest one
        Assert.Equal(0, TrialReminderRules.Due(Trial(), End.AddHours(1)));              // already over
        Assert.Equal(0, TrialReminderRules.Due(new Tenant { Status = TenantStatus.Active, TrialEndsAt = End }, End.AddDays(-1)));
        Assert.Equal(0, TrialReminderRules.Due(new Tenant { Status = TenantStatus.Trial, TrialEndsAt = End, IsDefault = true }, End.AddDays(-1)));
    }

    [Fact]
    public void Starting_a_trial_resets_the_reminders()
    {
        var church = new Tenant { Status = TenantStatus.Unverified, TrialRemindersSent = 2 };
        SignupRules.StartTrial(church, new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(0, church.TrialRemindersSent);
    }
}
