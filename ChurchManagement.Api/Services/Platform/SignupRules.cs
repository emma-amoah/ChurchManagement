using System.Text;
using System.Text.RegularExpressions;
using ChurchManagement.Api.Models.Entities;

namespace ChurchManagement.Api.Services.Platform;

// The rules of self sign-up that need no database
public static class SignupRules
{
    public const int TrialDays = 30;
    public const int TrialSmsAllowance = 20;
    public const string TrialPlanCode = "trial";

    // Plans a church is shown on the public sign-up page: switched on, priced, and not the hidden trial plan.
    // A plan left at price 0 is not for sale yet, so the older starter plans never show up there.
    public static bool IsForSale(Plan plan) =>
        plan.IsActive && !plan.IsDeleted && plan.MonthlyPrice > 0 &&
        !string.Equals(plan.Code, TrialPlanCode, StringComparison.OrdinalIgnoreCase);

    // Words that would be confusing or look official in a sign-in code
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "administrator", "api", "app", "platform", "overseer", "support", "help", "login", "signup", "register",
        "terms", "privacy", "refunds", "billing", "root", "system", "test", "demo", "www", "mail", "static", "assets"
    };

    private static readonly Regex Valid = new("^[a-z0-9](?:[a-z0-9-]{1,28})[a-z0-9]$", RegexOptions.Compiled);

    // "Christ Temple, Accra!" becomes "christ-temple-accra": lower case, accents dropped, anything else a single hyphen
    public static string Slug(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            var c = char.ToLowerInvariant(ch);
            sb.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-');
        }
        var slug = Regex.Replace(sb.ToString(), "-{2,}", "-").Trim('-');
        return slug.Length > 30 ? slug[..30].Trim('-') : slug;
    }

    // null = fine; otherwise a sentence for the person signing up
    public static string? CodeProblem(string code)
    {
        if (!Valid.IsMatch(code)) return "Use 3 to 30 letters, numbers or hyphens, starting and ending with a letter or number.";
        if (Reserved.Contains(code)) return "That code is reserved. Please choose another.";
        return null;
    }

    // A church that signed up but never confirmed its email is removed after this many days, so its code and the
    // administrator's email can be used again. (The confirmation link itself only lasts an hour; a new one can be sent.)
    public const int UnconfirmedKeepDays = 7;

    public static bool IsAbandoned(Tenant tenant, DateTime now) =>
        tenant.Status == TenantStatus.Unverified && !tenant.IsDefault && tenant.CreatedAt <= now.AddDays(-UnconfirmedKeepDays);

    // The trial starts when the email is confirmed, not when the form is sent
    public static void StartTrial(Tenant tenant, DateTime now)
    {
        tenant.Status = TenantStatus.Trial;
        tenant.TrialEndsAt = now.AddDays(TrialDays);
        tenant.TrialRemindersSent = 0;
        tenant.CurrentPeriodEnd = null;
    }
}
