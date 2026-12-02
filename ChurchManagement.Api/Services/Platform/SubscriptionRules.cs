using ChurchManagement.Api.Models.Entities;

namespace ChurchManagement.Api.Services.Platform;

// The one place that decides what a church's subscription means right now.
public static class SubscriptionRules
{
    // After the paid period ends the church keeps full access for this many days, with a warning
    public const int GraceDays = 7;

    public const string Trial = "Trial";
    public const string Active = "Active";
    public const string PastDue = "PastDue";     // period ended, still inside the grace days
    public const string Expired = "Expired";     // grace over: read-only
    public const string Suspended = "Suspended";
    public const string Cancelled = "Cancelled";
    public const string Unverified = "Unverified";   // self sign-up waiting for the email link

    public static string Effective(Tenant t, DateTime now) => t.Status switch
    {
        TenantStatus.Suspended => Suspended,
        TenantStatus.Cancelled => Cancelled,
        TenantStatus.Unverified => Unverified,
        TenantStatus.Trial => t.TrialEndsAt is null || now <= t.TrialEndsAt ? Trial : Expired,
        _ => t.CurrentPeriodEnd is null || now <= t.CurrentPeriodEnd ? Active
            : now <= t.CurrentPeriodEnd.Value.AddDays(GraceDays) ? PastDue
            : Expired
    };

    // Read-only means people can look at everything but cannot add, change or delete.
    public static bool IsReadOnly(string effective) => effective is Expired or Suspended or Cancelled or Unverified;

    public static DateTime AddPeriods(DateTime from, BillingCycle cycle, int periods) =>
        cycle == BillingCycle.Yearly ? from.AddYears(periods) : from.AddMonths(periods);

    // Used for the monthly income figure on the back-office dashboard
    public static decimal MonthlyEquivalent(Plan plan, BillingCycle cycle) =>
        cycle == BillingCycle.Yearly ? Math.Round(plan.YearlyPrice / 12m, 2) : plan.MonthlyPrice;
}
