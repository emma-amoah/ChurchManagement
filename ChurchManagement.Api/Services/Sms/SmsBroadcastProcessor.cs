using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

// Sends every pending message of one broadcast and records the outcome of each.
// Safe to run again on the same broadcast: only Pending recipients are sent.
public class SmsBroadcastProcessor(AppDbContext db, ISmsSender sender, IOptions<SmsOptions> options, TimeProvider time, ISmsWalletService wallet)
{
    private const int BatchSize = 50;

    public async Task ProcessAsync(Guid broadcastId, CancellationToken ct)
    {
        var broadcast = await db.SmsBroadcasts.FirstOrDefaultAsync(b => b.Id == broadcastId, ct);
        if (broadcast is null || broadcast.Status == SmsBroadcastStatus.Completed) return;

        broadcast.Status = SmsBroadcastStatus.Sending;
        await db.SaveChangesAsync(ct);

        var concurrency = Math.Clamp(options.Value.MaxConcurrency, 1, 20);

        // The sender ID was fixed when the broadcast was created (broadcasts from before that column existed use the default)
        var senderId = string.IsNullOrWhiteSpace(broadcast.SenderId) ? (options.Value.SenderId ?? string.Empty).Trim() : broadcast.SenderId;

        while (true)
        {
            var batch = await db.SmsRecipients
                .Where(r => r.BroadcastId == broadcastId && r.Status == SmsRecipientStatus.Pending)
                .OrderBy(r => r.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0) break;

            // Send a few at a time; the database is only touched after the whole batch is done
            using var gate = new SemaphoreSlim(concurrency);
            var results = await Task.WhenAll(batch.Select(async r =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    return await sender.SendAsync(r.Phone, r.Content, senderId, ct);
                }
                finally
                {
                    gate.Release();
                }
            }));

            var now = time.GetUtcNow().UtcDateTime;
            for (var i = 0; i < batch.Count; i++)
            {
                var recipient = batch[i];
                var result = results[i];
                if (result.Success)
                {
                    recipient.Status = SmsRecipientStatus.Sent;
                    recipient.ProviderMessageId = result.MessageId;
                    recipient.SentAt = now;
                    recipient.Error = null;
                }
                else
                {
                    recipient.Status = SmsRecipientStatus.Failed;
                    recipient.Error = Truncate(result.Error ?? "Unknown error", 500);
                }
            }
            await db.SaveChangesAsync(ct);
        }

        // Texts that could not be delivered should not cost prepaid credit. Done before completing, so a restart retries it.
        await wallet.RefundFailedAsync(broadcastId, ct);

        broadcast.Status = SmsBroadcastStatus.Completed;
        await db.SaveChangesAsync(ct);
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];
}
