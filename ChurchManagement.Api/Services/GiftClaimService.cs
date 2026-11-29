using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Sms;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IGiftClaimService
{
    Task<MomoAccountDto> GetMomoAccountAsync(Guid userId, CancellationToken ct);
    Task<MomoAccountDto> UpdateMomoAccountAsync(UpdateMomoAccountRequest request, CancellationToken ct);

    Task<GiftClaimDto> CreateAsync(Guid userId, CreateGiftClaimRequest request, CancellationToken ct);
    Task<PagedResult<GiftClaimDto>> MineAsync(Guid userId, PagedQuery query, CancellationToken ct);

    Task<PagedResult<GiftClaimDto>> ListAsync(GiftClaimListQuery query, CancellationToken ct);
    Task<List<GiftClaimDto>> PendingForMatchingAsync(CancellationToken ct);
    Task<HashSet<string>> RecordedTransactionIdsAsync(List<string> transactionIds, CancellationToken ct);
    Task<GiftClaimDto> ConfirmAsync(Guid id, ConfirmGiftClaimRequest request, CancellationToken ct);
    Task<GiftClaimDto> RejectAsync(Guid id, RejectGiftClaimRequest request, CancellationToken ct);
}

public class GiftClaimService(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider time,
    IGiftSmsNotifier notifier,
    INotificationPublisher bell,
    ILogger<GiftClaimService> logger) : IGiftClaimService
{
    private const int MaxPendingPerMember = 20;
    private const int MaxDaysBack = 90;

    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<MomoAccountDto> GetMomoAccountAsync(Guid userId, CancellationToken ct)
    {
        var profile = await db.ChurchProfiles.AsNoTracking().OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(ct);
        var memberId = await db.Members.Where(m => m.UserId == userId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        return new MomoAccountDto
        {
            Number = profile?.MomoNumber,
            AccountName = profile?.MomoAccountName,
            SmsOnReview = profile?.SmsOnGiftReview ?? false,
            MyReference = memberId is { } id ? MomoRules.MemberReference(id) : null,
            Types = await db.GivingTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name)
                .Select(t => new GivingTypeOptionDto { Id = t.Id, Name = t.Name }).ToListAsync(ct)
        };
    }

    public async Task<MomoAccountDto> UpdateMomoAccountAsync(UpdateMomoAccountRequest r, CancellationToken ct)
    {
        if (!PhoneNumber.TryNormalize(r.Number, "233", out var number))
            throw new BadRequestException("Enter a valid mobile money number.");

        var profile = await db.ChurchProfiles.OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(ct);
        if (profile is null)
        {
            profile = new ChurchProfile();
            db.ChurchProfiles.Add(profile);
        }
        profile.MomoNumber = number;
        profile.MomoAccountName = string.IsNullOrWhiteSpace(r.AccountName) ? null : r.AccountName.Trim();
        if (r.SmsOnReview is { } sms) profile.SmsOnGiftReview = sms;
        await db.SaveChangesAsync(ct);
        return new MomoAccountDto { Number = profile.MomoNumber, AccountName = profile.MomoAccountName, SmsOnReview = profile.SmsOnGiftReview };
    }

    public async Task<GiftClaimDto> CreateAsync(Guid userId, CreateGiftClaimRequest r, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.UserId == userId, ct)
                     ?? throw new BadRequestException("Your account is not linked to a member record. Ask the church office.");

        if (!MomoRules.TryNormalizeTransactionId(r.TransactionId, out var txn))
            throw new BadRequestException("Enter the transaction ID from your mobile money confirmation message (letters and numbers only).");
        if (!MomoRules.HasAtMostTwoDecimals(r.Amount))
            throw new BadRequestException("Amount can have at most 2 decimal places.");

        if (!MomoRules.TryNormalizeNetwork(r.Network, out var network))
            throw new BadRequestException("Choose MTN, Telecel, AirtelTigo or Other.");

        var sentOn = r.SentOn ?? Today;
        if (sentOn > Today) throw new BadRequestException("The date cannot be in the future.");
        if (sentOn < Today.AddDays(-MaxDaysBack)) throw new BadRequestException($"Gifts older than {MaxDaysBack} days must be recorded by the treasurer.");

        var type = await db.GivingTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == r.GivingTypeId, ct)
                   ?? throw new BadRequestException("Choose a giving type.");
        if (!type.IsActive) throw new BadRequestException("That giving type is not active.");

        if (await db.GiftClaims.CountAsync(c => c.MemberId == member.Id && c.Status == GiftClaimStatus.Pending, ct) >= MaxPendingPerMember)
            throw new ConflictException("You have many gifts waiting for confirmation. Please wait for the treasurer to confirm them.");

        await EnsureTransactionFreeAsync(txn, ct);

        var claim = new GiftClaim
        {
            MemberId = member.Id,
            GivingTypeId = type.Id,
            Amount = r.Amount,
            SentOn = sentOn,
            TransactionId = txn,
            Network = network,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim()
        };
        db.GiftClaims.Add(claim);
        await SaveAsync(ct);
        return await GetAsync(claim.Id, ct);
    }

    public async Task<PagedResult<GiftClaimDto>> MineAsync(Guid userId, PagedQuery query, CancellationToken ct)
    {
        var memberId = await db.Members.Where(m => m.UserId == userId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (memberId is null) return new PagedResult<GiftClaimDto> { Page = query.Page, PageSize = query.Take };
        return await PageAsync(db.GiftClaims.AsNoTracking().Where(c => c.MemberId == memberId), query, ct);
    }

    public async Task<PagedResult<GiftClaimDto>> ListAsync(GiftClaimListQuery query, CancellationToken ct)
    {
        var q = db.GiftClaims.AsNoTracking().AsQueryable();
        if (query.Status is { } s) q = q.Where(c => c.Status == s);
        return await PageAsync(q, query, ct);
    }

    // Every pending claim (up to 1,000) for matching against a statement
    public async Task<List<GiftClaimDto>> PendingForMatchingAsync(CancellationToken ct) =>
        await db.GiftClaims.AsNoTracking().Where(c => c.Status == GiftClaimStatus.Pending)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(1000).Select(Projection).ToListAsync(ct);

    // Which of these transaction IDs are already in the books: a confirmed gift, or a mobile money giving record
    public async Task<HashSet<string>> RecordedTransactionIdsAsync(List<string> transactionIds, CancellationToken ct)
    {
        if (transactionIds.Count == 0) return [];

        var fromClaims = await db.GiftClaims.AsNoTracking()
            .Where(c => c.Status == GiftClaimStatus.Confirmed && transactionIds.Contains(c.TransactionId))
            .Select(c => c.TransactionId).ToListAsync(ct);
        var fromRecords = await db.GivingRecords.AsNoTracking()
            .Where(r => r.Method == PaymentMethod.MobileMoney && r.Reference != null && transactionIds.Contains(r.Reference))
            .Select(r => r.Reference).ToListAsync(ct);

        var result = new HashSet<string>(fromClaims);
        foreach (var r in fromRecords) if (r is not null) result.Add(r);
        return result;
    }

    public async Task<GiftClaimDto> ConfirmAsync(Guid id, ConfirmGiftClaimRequest r, CancellationToken ct)
    {
        var claim = await db.GiftClaims.Include(c => c.GivingType).FirstOrDefaultAsync(c => c.Id == id, ct)
                    ?? throw new NotFoundException("Gift not found.");
        db.SetClientRowVersion(claim, r.RowVersion);
        EnsurePending(claim);

        if (!claim.GivingType.IsActive)
            throw new ConflictException("This giving type has been deactivated. Reject the gift or reactivate the type.");
        if (await db.GivingRecords.AnyAsync(x => x.Method == PaymentMethod.MobileMoney && x.Reference == claim.TransactionId, ct))
            throw new ConflictException("A giving record with this transaction ID already exists.");

        var batch = await FindOrCreateBatchAsync(claim.SentOn, ct);
        var record = new GivingRecord
        {
            BatchId = batch.Id,
            MemberId = claim.MemberId,
            GivingTypeId = claim.GivingTypeId,
            Amount = claim.Amount,
            Method = PaymentMethod.MobileMoney,
            Reference = claim.TransactionId,
            GivenOn = claim.SentOn,
            Notes = claim.Note
        };
        db.GivingRecords.Add(record);

        // The statement is the count for this batch, so the declared total follows what was confirmed
        batch.DeclaredTotal += claim.Amount;

        claim.Status = GiftClaimStatus.Confirmed;
        claim.ReviewedAt = time.GetUtcNow().UtcDateTime;
        claim.ReviewedBy = currentUser.UserId;
        claim.GivingRecordId = record.Id;

        await SaveAsync(ct);
        logger.LogInformation("Gift claim {ClaimId} confirmed by {UserId}", id, currentUser.UserId);
        await notifier.NotifyReviewedAsync(id, ct);
        await NotifyBellAsync(id, ct);
        return await GetAsync(id, ct);
    }

    public async Task<GiftClaimDto> RejectAsync(Guid id, RejectGiftClaimRequest r, CancellationToken ct)
    {
        var claim = await db.GiftClaims.FirstOrDefaultAsync(c => c.Id == id, ct)
                    ?? throw new NotFoundException("Gift not found.");
        db.SetClientRowVersion(claim, r.RowVersion);
        EnsurePending(claim);

        claim.Status = GiftClaimStatus.Rejected;
        claim.RejectReason = r.Reason.Trim();
        claim.ReviewedAt = time.GetUtcNow().UtcDateTime;
        claim.ReviewedBy = currentUser.UserId;

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Gift claim {ClaimId} rejected by {UserId}", id, currentUser.UserId);
        await notifier.NotifyReviewedAsync(id, ct);
        await NotifyBellAsync(id, ct);
        return await GetAsync(id, ct);
    }

    // The in-app message for the member. Best effort, like the text.
    private async Task NotifyBellAsync(Guid claimId, CancellationToken ct)
    {
        try
        {
            var claim = await db.GiftClaims.AsNoTracking().Include(c => c.GivingType).FirstOrDefaultAsync(c => c.Id == claimId, ct);
            if (claim is null || claim.Status == GiftClaimStatus.Pending) return;
            var userId = await db.Members.AsNoTracking().Where(m => m.Id == claim.MemberId).Select(m => m.UserId).FirstOrDefaultAsync(ct);
            if (userId is not { } user) return;

            if (claim.Status == GiftClaimStatus.Confirmed)
                await bell.NotifyUserAsync(user, NotificationType.GiftConfirmed, "Gift confirmed",
                    $"Your GHS {claim.Amount:N2} gift to {claim.GivingType.Name} was confirmed. Thank you!", "/me", ct);
            else
                await bell.NotifyUserAsync(user, NotificationType.GiftRejected, "Gift not confirmed",
                    $"We could not confirm your GHS {claim.Amount:N2} gift (ref {claim.TransactionId}). {claim.RejectReason}", "/me", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not queue the bell message for claim {ClaimId}", claimId);
        }
    }

    private static void EnsurePending(GiftClaim c)
    {
        if (c.Status != GiftClaimStatus.Pending)
            throw new ConflictException($"This gift has already been {c.Status.ToString().ToLowerInvariant()}.");
    }

    private async Task EnsureTransactionFreeAsync(string txn, CancellationToken ct)
    {
        if (await db.GiftClaims.AnyAsync(c => c.TransactionId == txn, ct) ||
            await db.GivingRecords.AnyAsync(x => x.Method == PaymentMethod.MobileMoney && x.Reference == txn, ct))
            throw new ConflictException("This transaction ID has already been submitted.");
    }

    private async Task<GivingBatch> FindOrCreateBatchAsync(DateOnly sentOn, CancellationToken ct)
    {
        var (date, description) = MomoRules.MonthlyBatch(sentOn);
        var batch = await db.GivingBatches.FirstOrDefaultAsync(b => b.Date == date && b.Description == description, ct);
        if (batch is null)
        {
            batch = new GivingBatch { Date = date, Description = description, DeclaredTotal = 0m };
            db.GivingBatches.Add(batch);
        }
        else if (batch.Status != GivingBatchStatus.Open)
        {
            throw new ConflictException($"The \"{description}\" batch is closed. Reopen it to confirm more gifts for that month.");
        }
        return batch;
    }

    // The unique index is the real guard; this turns a lost race into the same friendly message
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("IX_GiftClaims_TenantId_TransactionId") == true)
        {
            throw new ConflictException("This transaction ID has already been submitted.");
        }
    }

    private async Task<PagedResult<GiftClaimDto>> PageAsync(IQueryable<GiftClaim> q, PagedQuery query, CancellationToken ct)
    {
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(Projection)
            .ToListAsync(ct);
        return new PagedResult<GiftClaimDto> { Items = rows, Page = query.Page, PageSize = query.Take, TotalCount = total };
    }

    private async Task<GiftClaimDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.GiftClaims.AsNoTracking().Where(c => c.Id == id).Select(Projection).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Gift not found.");

    // Members hidden by the query filter (archived) show a placeholder instead of vanishing
    private static readonly System.Linq.Expressions.Expression<Func<GiftClaim, GiftClaimDto>> Projection = c => new GiftClaimDto
    {
        Id = c.Id,
        MemberId = c.MemberId,
        MemberName = c.Member != null ? c.Member.FirstName + " " + c.Member.LastName : "(archived member)",
        MemberPhone = c.Member != null ? c.Member.Phone : null,
        GivingTypeId = c.GivingTypeId,
        GivingTypeName = c.GivingType.Name,
        Amount = c.Amount,
        SentOn = c.SentOn,
        TransactionId = c.TransactionId,
        Note = c.Note,
        Network = c.Network,
        Status = c.Status,
        RejectReason = c.RejectReason,
        CreatedAt = c.CreatedAt,
        ReviewedAt = c.ReviewedAt,
        RowVersion = Convert.ToBase64String(c.RowVersion)
    };
}
