using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

public interface IGiftSmsNotifier
{
    // Tells the member their gift was confirmed or rejected. Best effort: never throws, and a gift is never held up by a text.
    Task NotifyReviewedAsync(Guid claimId, CancellationToken ct);
}

// Sends through the same path as broadcasts (one broadcast with one recipient), so the church's sender ID,
// plan allowance and monthly limit all apply, and every text shows up in the sent history.
public class GiftSmsNotifier(
    AppDbContext db,
    IOptions<SmsOptions> options,
    ISmsAllowanceService allowance,
    ISmsWalletService wallet,
    IEntitlementService entitlements,
    ISmsQueue queue,
    ITenantContext tenant,
    ILogger<GiftSmsNotifier> logger) : IGiftSmsNotifier
{
    public async Task NotifyReviewedAsync(Guid claimId, CancellationToken ct)
    {
        try
        {
            var profile = await db.ChurchProfiles.AsNoTracking().OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(ct);
            if (profile is not { SmsOnGiftReview: true } || !options.Value.IsConfigured) return;

            var plan = await entitlements.GetAsync(ct);
            if (!plan.AllowMessaging || plan.ReadOnly) return;

            var claim = await db.GiftClaims.AsNoTracking().Include(c => c.GivingType).FirstOrDefaultAsync(c => c.Id == claimId, ct);
            if (claim is null || claim.Status == GiftClaimStatus.Pending) return;

            var member = await db.Members.AsNoTracking()
                .Where(m => m.Id == claim.MemberId)
                .Select(m => new { m.Id, m.FirstName, m.OtherNames, m.LastName, m.Phone })
                .FirstOrDefaultAsync(ct);
            if (member is null || string.IsNullOrWhiteSpace(member.Phone)) return;
            if (!PhoneNumber.TryNormalize(member.Phone, options.Value.DefaultCountryCode, out var phone)) return;

            var church = string.IsNullOrWhiteSpace(profile.Name) ? plan.ChurchName : profile.Name;
            var text = claim.Status == GiftClaimStatus.Confirmed
                ? GiftSmsText.Confirmed(member.FirstName, claim.GivingType.Name, claim.Amount, church)
                : GiftSmsText.Rejected(member.FirstName, claim.Amount, claim.TransactionId, church);
            var segments = Math.Max(1, SmsService.CountSegments(text));

            var allowed = await allowance.GetAsync(ct);
            if (!allowed.Covers(segments))
            {
                logger.LogInformation("Gift text for claim {ClaimId} not sent: monthly SMS limit reached and no prepaid credit left", claimId);
                return;
            }

            var broadcast = new SmsBroadcast
            {
                Message = text,
                AudienceLabel = claim.Status == GiftClaimStatus.Confirmed ? "Gift confirmed" : "Gift not confirmed",
                Status = SmsBroadcastStatus.Queued,
                SenderId = allowed.SenderId
            };
            broadcast.Recipients.Add(new SmsRecipient
            {
                MemberId = member.Id,
                RecipientName = Member.BuildFullName(member.FirstName, member.OtherNames, member.LastName),
                Phone = phone,
                Content = text,
                Segments = segments,
                Status = SmsRecipientStatus.Pending
            });
            db.SmsBroadcasts.Add(broadcast);
            await wallet.TakeAsync(allowed.FromWallet(segments), broadcast.Id, ct); // saved together with the broadcast
            await db.SaveChangesAsync(ct);
            queue.Enqueue(tenant.Require(), broadcast.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not queue the gift text for claim {ClaimId}", claimId);
        }
    }
}
