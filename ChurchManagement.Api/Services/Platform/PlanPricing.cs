using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services.Platform;

// What a church pays each month. Some plans start cheaper: for example GH₵150 for the first 6 paid months, then GH₵200.
public static class PlanPricing
{
    public static bool HasIntro(Plan plan) => plan.IntroPrice is > 0 && plan.IntroMonths is > 0;

    // paidMonth counts the church's paid months from 1. The free trial is not a paid month.
    public static decimal PriceForPaidMonth(Plan plan, int paidMonth) =>
        HasIntro(plan) && paidMonth <= plan.IntroMonths!.Value ? plan.IntroPrice!.Value : plan.MonthlyPrice;

    // Months covered by the church's monthly payments (yearly payments do not count towards an intro price)
    public static int MonthsPaid(IEnumerable<TenantPayment> payments) =>
        payments.Where(p => p.BillingCycle == BillingCycle.Monthly)
            .Sum(p => Math.Max(1, (p.PeriodEnd.Year - p.PeriodStart.Year) * 12 + p.PeriodEnd.Month - p.PeriodStart.Month));

    // How many months at the intro price are still to come (0 when the plan has none or they are used up)
    public static int IntroMonthsLeft(Plan plan, int monthsPaid) =>
        HasIntro(plan) ? Math.Max(0, plan.IntroMonths!.Value - monthsPaid) : 0;
}

// Staff accounts: everyone who can sign in except plain Member accounts (people who only sign in to give, see events and
// read announcements). Only staff accounts count towards a plan's account limit; members are limited by the member limit.
public static class StaffAccounts
{
    public static IQueryable<ApplicationUser> Query(AppDbContext db, Guid churchId)
    {
        var memberRoleIds = db.ChurchRoles.IgnoreQueryFilters()
            .Where(r => r.TenantId == churchId && r.IsSystem && r.Name == Roles.Member)
            .Select(r => r.Id);
        return db.Users.Where(u => u.TenantId == churchId && !(u.ChurchRoleId != null && memberRoleIds.Contains(u.ChurchRoleId.Value)));
    }

    public static Task<int> CountAsync(AppDbContext db, Guid churchId, CancellationToken ct) => Query(db, churchId).CountAsync(ct);
}
