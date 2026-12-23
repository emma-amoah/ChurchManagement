using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Platform;

// Churches are reminded by email before their free trial ends: once a week before, and again two days before.
public static class TrialReminderRules
{
    public static readonly int[] DaysBefore = [7, 2];

    // Which reminder (1 or 2) is due now, or 0 for none. If one was missed (the app was down), only the latest is sent.
    public static int Due(Tenant t, DateTime now)
    {
        if (t.IsDefault || t.Status != TenantStatus.Trial || t.TrialEndsAt is not { } end || now > end) return 0;
        var daysLeft = (end - now).TotalDays;
        var due = 0;
        for (var i = 0; i < DaysBefore.Length; i++)
            if (daysLeft <= DaysBefore[i]) due = i + 1;
        return due > t.TrialRemindersSent ? due : 0;
    }

    public static string Body(Tenant t, DateTime now, string frontendBaseUrl)
    {
        var days = Math.Max(1, (int)Math.Ceiling((t.TrialEndsAt!.Value - now).TotalDays));
        var when = days == 1 ? "tomorrow" : $"in {days} days";
        var name = string.IsNullOrWhiteSpace(t.ContactName) ? "there" : t.ContactName;
        return $"Hello {name},{Environment.NewLine}{Environment.NewLine}" +
               $"The free trial for {t.Name} on Overseer ends {when}.{Environment.NewLine}{Environment.NewLine}" +
               $"To carry on without a break, sign in and choose a plan under Settings, or reply to this email and we will help you:{Environment.NewLine}" +
               $"{frontendBaseUrl.TrimEnd('/')}{Environment.NewLine}{Environment.NewLine}" +
               "Your members and records stay safe. After the trial ends your church can still look at everything, but cannot add or change anything until a plan is active.";
    }
}

public interface ITrialReminderService
{
    // Returns how many reminders were sent. Safe to run any time and any number of times.
    Task<int> SendDueAsync(CancellationToken ct);
}

public class TrialReminderService(
    AppDbContext db,
    IEmailSender email,
    IOptions<EmailOptions> emailOptions,
    TimeProvider time,
    ILogger<TrialReminderService> log) : ITrialReminderService
{
    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var soon = now.AddDays(TrialReminderRules.DaysBefore.Max());
        var churches = await db.Tenants
            .Where(t => t.Status == TenantStatus.Trial && !t.IsDefault && t.TrialEndsAt != null && t.TrialEndsAt >= now && t.TrialEndsAt <= soon && t.ContactEmail != null)
            .ToListAsync(ct);

        var sent = 0;
        foreach (var church in churches)
        {
            var due = TrialReminderRules.Due(church, now);
            if (due == 0) continue;
            try
            {
                var subject = due == 2 ? "Your Overseer free trial ends in a couple of days" : "Your Overseer free trial ends soon";
                await email.SendAsync(church.ContactEmail!, subject, TrialReminderRules.Body(church, now, emailOptions.Value.FrontendBaseUrl), ct);
                church.TrialRemindersSent = due;
                await db.SaveChangesAsync(ct);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Tried again on the next run; one failing address must not stop the others
                log.LogWarning(ex, "Could not send the trial reminder for church {Code}", church.Code);
            }
        }
        if (sent > 0) log.LogInformation("Sent {Count} trial reminder(s)", sent);
        return sent;
    }
}

// Checks every few hours, starting a few minutes after the app starts.
public sealed class TrialReminderWorker(IServiceScopeFactory scopes, ILogger<TrialReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(7), ct);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<ITrialReminderService>().SendDueAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "Sending trial reminders failed; it will try again later");
                }
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}
