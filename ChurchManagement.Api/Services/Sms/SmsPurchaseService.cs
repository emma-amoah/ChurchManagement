using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Payments;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

// Buying prepaid text credit online (Paystack). The credit is added only when Paystack itself confirms the money,
// never because the browser says so, and a payment can only ever add its credit once.
public interface ISmsPurchaseService
{
    SmsPacksDto GetPacks();

    // The current church starts paying for a pack
    Task<SmsPurchaseStartedDto> StartAsync(string packId, CancellationToken ct);

    // The person came back from Paystack: ask Paystack what happened and credit the church if it was paid
    Task<SmsPurchaseResultDto> VerifyAsync(string reference, CancellationToken ct);

    // Paystack's own call to us. False when the signature is wrong (not from Paystack).
    Task<bool> HandleWebhookAsync(string body, string? signature, CancellationToken ct);
}

public class SmsPurchaseService(
    AppDbContext db,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IPaystackClient paystack,
    IOptions<PaystackOptions> options,
    TimeProvider time,
    ILogger<SmsPurchaseService> log) : ISmsPurchaseService
{
    private PaystackOptions Opt => options.Value;

    public SmsPacksDto GetPacks() => new()
    {
        Enabled = Opt.Enabled,
        Packs = SmsPack.All.Select(p => new SmsPackDto
        {
            Id = p.Id,
            Credits = p.Credits,
            Price = p.PricePesewas / 100m,
            PricePerText = Math.Round(p.PricePesewas / 100m / p.Credits, 4)
        }).ToList()
    };

    public async Task<SmsPurchaseStartedDto> StartAsync(string packId, CancellationToken ct)
    {
        if (!Opt.Enabled) throw new BadRequestException("Buying credit online is not available yet. Please ask your platform administrator.");
        var pack = SmsPack.Find(packId) ?? throw new BadRequestException("Choose one of the credit packs.");

        var churchId = tenant.Require();
        var userId = currentUser.UserId;
        var email = userId is { } id
            ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync(ct)
            : null;
        if (string.IsNullOrWhiteSpace(email))
            throw new BadRequestException("Your account needs an email address before you can pay online.");

        var purchase = new SmsPurchase
        {
            TenantId = churchId,
            Reference = "sms_" + Guid.NewGuid().ToString("N"),
            PackId = pack.Id,
            Credits = pack.Credits,
            AmountPesewas = pack.PricePesewas,
            Status = SmsPurchaseStatus.Pending
        };
        db.SmsPurchases.Add(purchase);
        await db.SaveChangesAsync(ct);

        string url;
        try
        {
            url = await paystack.InitializeAsync(email, purchase.AmountPesewas, purchase.Reference, Opt.CallbackUrl, ct);
        }
        catch (HttpRequestException e)
        {
            log.LogError(e, "Paystack did not start payment {Reference}", purchase.Reference);
            purchase.Status = SmsPurchaseStatus.Failed;
            await db.SaveChangesAsync(ct);
            throw new BadRequestException("We could not reach the payment service. Please try again in a moment.");
        }
        return new SmsPurchaseStartedDto { Reference = purchase.Reference, PaymentUrl = url };
    }

    public async Task<SmsPurchaseResultDto> VerifyAsync(string reference, CancellationToken ct)
    {
        var churchId = tenant.Require();
        var purchase = await db.SmsPurchases.FirstOrDefaultAsync(p => p.Reference == reference && p.TenantId == churchId, ct)
                       ?? throw new NotFoundException("Payment not found.");

        if (purchase.Status == SmsPurchaseStatus.Pending)
        {
            PaystackCharge? charge;
            try { charge = await paystack.VerifyAsync(reference, ct); }
            catch (HttpRequestException e)
            {
                log.LogWarning(e, "Could not check payment {Reference} with Paystack", reference);
                return Result(purchase); // still pending: the webhook, or another check, will settle it
            }
            if (charge is not null) await CompleteAsync(purchase, charge, ct);
            // Read it again: it may have been settled by the webhook at the same moment
            purchase = await db.SmsPurchases.AsNoTracking().FirstAsync(p => p.Id == purchase.Id, ct);
        }
        return Result(purchase);
    }

    public async Task<bool> HandleWebhookAsync(string body, string? signature, CancellationToken ct)
    {
        if (!PaystackWebhook.IsValid(body, signature, Opt.SecretKey)) return false;

        var charge = PaystackWebhook.ReadSuccessfulCharge(body);
        if (charge is null || string.IsNullOrEmpty(charge.Reference)) return true; // some other event: nothing to do

        // No church is selected here (Paystack is calling), so look across churches
        var purchase = await db.SmsPurchases.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Reference == charge.Reference && !p.IsDeleted, ct);
        if (purchase is null)
        {
            log.LogWarning("Paystack reported payment {Reference}, which is not one of ours", charge.Reference);
            return true;
        }
        await CompleteAsync(purchase, charge, ct);
        return true;
    }

    // Adds the credit once, when the payment really succeeded for the right amount. Safe to call any number of times, even at the same moment.
    private async Task CompleteAsync(SmsPurchase purchase, PaystackCharge charge, CancellationToken ct)
    {
        if (purchase.Status != SmsPurchaseStatus.Pending || !charge.Succeeded) return;

        if (charge.AmountPesewas != purchase.AmountPesewas || !string.Equals(charge.Currency, "GHS", StringComparison.OrdinalIgnoreCase))
        {
            log.LogError("Payment {Reference} was for {Amount} {Currency}, not {Expected} GHS. No credit added.",
                purchase.Reference, charge.AmountPesewas, charge.Currency, purchase.AmountPesewas);
            purchase.Status = SmsPurchaseStatus.Failed;
            await db.SaveChangesAsync(ct);
            return;
        }

        var church = await db.Tenants.FirstOrDefaultAsync(t => t.Id == purchase.TenantId, ct)
                     ?? throw new NotFoundException("Church not found.");
        church.SmsCredits += purchase.Credits;
        purchase.Status = SmsPurchaseStatus.Paid;
        purchase.PaidAt = time.GetUtcNow().UtcDateTime;
        db.SmsCreditEntries.Add(new SmsCreditEntry
        {
            TenantId = purchase.TenantId,
            Kind = SmsCreditKind.TopUp,
            Amount = purchase.Credits,
            Reference = $"pay:{purchase.Reference}",
            Note = $"Bought {purchase.Credits:N0} texts online"
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (e is DbUpdateException or DbUpdateConcurrencyException)
        {
            // The webhook and the browser can arrive together; the other one got there first. That is fine as long as it was credited.
            db.ChangeTracker.Clear();
            var status = await db.SmsPurchases.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.Id == purchase.Id).Select(p => p.Status).FirstAsync(ct);
            if (status != SmsPurchaseStatus.Paid) throw;
        }
    }

    private static SmsPurchaseResultDto Result(SmsPurchase p) =>
        new() { Reference = p.Reference, Status = p.Status.ToString(), Credits = p.Credits };
}
