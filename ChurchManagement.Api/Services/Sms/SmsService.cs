using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
using System.Text.RegularExpressions;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

public interface ISmsService
{
    Task<SmsStatusDto> GetStatusAsync(CancellationToken ct);
    Task<SmsPreviewDto> PreviewAsync(SmsPreviewRequest request, CancellationToken ct);
    Task<SmsBroadcastDto> CreateAsync(CreateSmsBroadcastRequest request, CancellationToken ct);
    Task<PagedResult<SmsBroadcastDto>> ListAsync(PagedQuery query, CancellationToken ct);
    Task<SmsBroadcastDto> GetAsync(Guid id, CancellationToken ct);
    Task<PagedResult<SmsRecipientDto>> ListRecipientsAsync(Guid id, SmsRecipientListQuery query, CancellationToken ct);
}

public class SmsService(
    AppDbContext db,
    ISmsQueue queue,
    IOptions<SmsOptions> options,
    TimeProvider time,
    IUserNameLookup names,
    IEntitlementService entitlements,
    ISmsAllowanceService allowance,
    ISmsWalletService wallet,
    INotificationPublisher bell,
    ITenantContext tenant) : ISmsService
{
    // A church is warned when its prepaid credit falls to this or below
    public const int LowCreditWarning = 100;

    private static readonly Regex Placeholder = new(@"\{(\w+)\}", RegexOptions.Compiled);
    private static readonly string[] KnownPlaceholders = ["FirstName", "FullName"];

    private sealed record Target(Guid MemberId, string FirstName, string FullName, string Phone);
    private sealed record Audience(string Label, List<Target> Targets, int NoPhone, int InvalidPhone, int Duplicates);

    public async Task<SmsStatusDto> GetStatusAsync(CancellationToken ct)
    {
        var a = await allowance.GetAsync(ct);
        return new SmsStatusDto
        {
            Configured = options.Value.IsConfigured,
            SenderId = string.IsNullOrWhiteSpace(a.SenderId) ? null : a.SenderId,
            UsingDefaultSender = a.UsingDefaultSender,
            MaxRecipientsPerBroadcast = options.Value.MaxRecipientsPerBroadcast,
            UsedThisMonth = a.UsedThisMonth,
            MonthlyLimit = a.MonthlyLimit,
            RemainingThisMonth = a.Remaining,
            WalletCredits = a.WalletCredits,
            LowCreditWarning = LowCreditWarning
        };
    }

    public async Task<SmsPreviewDto> PreviewAsync(SmsPreviewRequest r, CancellationToken ct)
    {
        var audience = await ResolveAsync(r.Audience, ct);
        var preview = new SmsPreviewDto
        {
            AudienceLabel = audience.Label,
            EligibleCount = audience.Targets.Count,
            NoPhoneCount = audience.NoPhone,
            InvalidPhoneCount = audience.InvalidPhone,
            DuplicatePhoneCount = audience.Duplicates,
            MaxRecipients = options.Value.MaxRecipientsPerBroadcast
        };

        var message = r.Message?.Trim();
        if (!string.IsNullOrEmpty(message))
        {
            ValidateTemplate(message);
            var rendered = audience.Targets.Select(t => Render(message, t)).ToList();
            var longest = rendered.Count > 0 ? rendered.Max(x => x.Length) : Render(message, new Target(Guid.Empty, "", "", "")).Length;
            preview.Characters = longest;
            preview.Segments = CountSegments(rendered.Count > 0 ? rendered.OrderByDescending(x => x.Length).First() : message);
            preview.Samples = audience.Targets.Take(3)
                .Select(t => new SmsSampleDto { RecipientName = t.FullName, Phone = t.Phone, Content = Render(message, t) })
                .ToList();
        }
        return preview;
    }

    public async Task<SmsBroadcastDto> CreateAsync(CreateSmsBroadcastRequest r, CancellationToken ct)
    {
        await entitlements.RequireMessagingAsync(ct);
        if (!options.Value.IsConfigured)
            throw new BadRequestException("Text messaging is not set up yet. Add the BMS API key and Sender ID");

        var message = r.Message.Trim();
        ValidateTemplate(message);

        var audience = await ResolveAsync(r.Audience, ct);
        if (audience.Targets.Count == 0)
            throw new BadRequestException("Nobody in this audience has a usable phone number.");
        if (audience.Targets.Count > options.Value.MaxRecipientsPerBroadcast)
            throw new BadRequestException(
                $"This audience has {audience.Targets.Count} recipients; the limit is {options.Value.MaxRecipientsPerBroadcast} per broadcast. Choose a smaller audience.");

        // Guard against a double click sending the same thing twice
        var since = time.GetUtcNow().UtcDateTime.AddMinutes(-2);
        if (await db.SmsBroadcasts.AnyAsync(b => b.Message == message && b.AudienceLabel == audience.Label && b.CreatedAt >= since, ct))
            throw new ConflictException("The same message was just sent to this audience. Wait a couple of minutes before sending it again.");

        // Fix the sender ID now and check the plan's monthly limit before anything is queued
        var allowed = await allowance.GetAsync(ct);
        var broadcast = new SmsBroadcast { Message = message, AudienceLabel = audience.Label, Status = SmsBroadcastStatus.Queued, SenderId = allowed.SenderId };
        foreach (var t in audience.Targets)
        {
            var content = Render(message, t);
            broadcast.Recipients.Add(new SmsRecipient
            {
                MemberId = t.MemberId,
                RecipientName = t.FullName,
                Phone = t.Phone,
                Content = content,
                Segments = Math.Max(1, CountSegments(content)),
                Status = SmsRecipientStatus.Pending
            });
        }

        var needed = broadcast.Recipients.Sum(x => x.Segments);
        if (!allowed.Covers(needed))
        {
            var limit = allowed.MonthlyLimit ?? 0;
            var left = allowed.Remaining ?? 0;
            var credits = allowed.WalletCredits;
            var canSend = left + credits;
            throw new BadRequestException(
                $"Your plan includes {limit} text messages a month (a long message counts as more than one). " +
                $"You have used {allowed.UsedThisMonth} and this broadcast needs {needed}. " +
                (credits > 0 ? $"Your prepaid credit ({credits}) does not cover the rest. " : "") +
                (canSend > 0 ? $"You can send {canSend} more now: choose a smaller audience or a shorter message." : "The limit resets at the start of next month; ask your administrator about a bigger plan or more text credit."));
        }

        db.SmsBroadcasts.Add(broadcast);
        // Beyond the plan's monthly texts, prepaid credit pays; the credit is taken in the same save as the broadcast
        await wallet.TakeAsync(allowed.FromWallet(needed), broadcast.Id, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Your text credit changed while this was being sent. Please try again.");
        }
        queue.Enqueue(tenant.Require(), broadcast.Id); // the background worker takes it from here
        await WarnIfCreditLowAsync(allowed.WalletCredits, allowed.FromWallet(needed), ct);

        return await GetAsync(broadcast.Id, ct);
    }

    // Tells the church's administrators once, when a send takes the prepaid credit from above the warning level down to it
    private async Task WarnIfCreditLowAsync(int before, int taken, CancellationToken ct)
    {
        if (taken <= 0) return;
        var after = before - taken;
        if (before <= LowCreditWarning || after > LowCreditWarning) return;

        var church = tenant.Require();
        var admins = await (from ur in db.UserRoles
                            join r in db.Roles on ur.RoleId equals r.Id
                            join u in db.Users on ur.UserId equals u.Id
                            where r.Name == Roles.Admin && u.TenantId == church && u.IsActive
                            select u.Id).ToListAsync(ct);
        foreach (var id in admins)
            await bell.NotifyUserAsync(id, NotificationType.General, "Text credit is running low",
                $"Your church has {after} text credits left. Ask Overseer to add more so messages keep going out.", "/messages", ct);
    }

    public async Task<PagedResult<SmsBroadcastDto>> ListAsync(PagedQuery query, CancellationToken ct)
    {
        var q = db.SmsBroadcasts.AsNoTracking();
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id)
            .Skip(query.Skip).Take(query.Take)
            .ToListAsync(ct);

        var counts = await CountsAsync(rows.Select(b => b.Id).ToList(), ct);
        var lookup = await names.GetNamesAsync(rows.Select(b => b.CreatedBy), ct);
        return new PagedResult<SmsBroadcastDto>
        {
            Items = rows.Select(b => ToDto(b, counts, lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<SmsBroadcastDto> GetAsync(Guid id, CancellationToken ct)
    {
        var b = await db.SmsBroadcasts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Broadcast not found.");
        var counts = await CountsAsync([id], ct);
        var lookup = await names.GetNamesAsync([b.CreatedBy], ct);
        return ToDto(b, counts, lookup);
    }

    public async Task<PagedResult<SmsRecipientDto>> ListRecipientsAsync(Guid id, SmsRecipientListQuery query, CancellationToken ct)
    {
        if (!await db.SmsBroadcasts.AnyAsync(b => b.Id == id, ct))
            throw new NotFoundException("Broadcast not found.");

        var q = db.SmsRecipients.AsNoTracking().Where(r => r.BroadcastId == id);
        if (query.Status is { } status) q = q.Where(r => r.Status == status);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(r => r.RecipientName).ThenBy(r => r.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(r => new SmsRecipientDto
            {
                Id = r.Id,
                MemberId = r.MemberId,
                RecipientName = r.RecipientName,
                Phone = r.Phone,
                Status = r.Status,
                Error = r.Error,
                SentAt = r.SentAt
            })
            .ToListAsync(ct);

        return new PagedResult<SmsRecipientDto> { Items = rows, Page = query.Page, PageSize = query.Take, TotalCount = total };
    }

    // ---------- helpers ----------

    private async Task<Audience> ResolveAsync(SmsAudienceRequest a, CancellationToken ct)
    {
        var kind = a.Kind ?? throw new BadRequestException("Choose who the message is for.");
        IQueryable<Member> q = db.Members.AsNoTracking();
        string label;

        switch (kind)
        {
            case SmsAudienceKind.ActiveMembers:
                q = q.Where(m => m.MembershipStatus == MembershipStatus.Active);
                label = "All active members";
                break;

            case SmsAudienceKind.FirstTimeVisitors:
                q = q.Where(m => m.MembershipStatus == MembershipStatus.Visitor);
                if (a.AddedWithinDays is { } days)
                {
                    var since = time.GetUtcNow().UtcDateTime.AddDays(-days);
                    q = q.Where(m => m.CreatedAt >= since);
                    label = $"First-time visitors added in the last {days} days";
                }
                else
                {
                    label = "All visitors";
                }
                break;

            case SmsAudienceKind.Ministry:
            {
                var ministryId = a.MinistryId ?? throw new BadRequestException("Choose a ministry.");
                var ministry = await db.Ministries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ministryId, ct)
                               ?? throw new NotFoundException("Ministry not found.");
                q = q.Where(m =>
                    (m.MembershipStatus == MembershipStatus.Active || m.MembershipStatus == MembershipStatus.Visitor)
                    && db.MinistryMembers.Any(mm => mm.MemberId == m.Id && mm.MinistryId == ministryId && mm.LeftOn == null));
                label = $"Ministry: {ministry.Name}";
                break;
            }

            case SmsAudienceKind.SelectedMembers:
            {
                var ids = (a.MemberIds ?? []).Distinct().ToList();
                if (ids.Count == 0) throw new BadRequestException("Choose at least one member.");
                q = q.Where(m => ids.Contains(m.Id) && m.MembershipStatus != MembershipStatus.Deceased);
                label = ids.Count == 1 ? "1 selected member" : $"{ids.Count} selected members";
                break;
            }

            default:
                throw new BadRequestException("Unknown audience.");
        }

        var members = await q.OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .Select(m => new { m.Id, m.FirstName, m.OtherNames, m.LastName, m.Phone })
            .ToListAsync(ct);

        var cc = options.Value.DefaultCountryCode;
        var seen = new HashSet<string>();
        var targets = new List<Target>();
        int noPhone = 0, invalid = 0, duplicates = 0;

        foreach (var m in members)
        {
            if (string.IsNullOrWhiteSpace(m.Phone)) { noPhone++; continue; }
            if (!PhoneNumber.TryNormalize(m.Phone, cc, out var phone)) { invalid++; continue; }
            // Family members often share a number: message it once
            if (!seen.Add(phone)) { duplicates++; continue; }

            targets.Add(new Target(m.Id, m.FirstName, Member.BuildFullName(m.FirstName, m.OtherNames, m.LastName), phone));
        }

        return new Audience(label, targets, noPhone, invalid, duplicates);
    }

    // Reject typos such as {Frstname} so nobody receives a literal "{Frstname}"
    private static void ValidateTemplate(string message)
    {
        var unknown = Placeholder.Matches(message)
            .Select(m => m.Groups[1].Value)
            .Where(token => !KnownPlaceholders.Contains(token, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (unknown.Count > 0)
            throw new BadRequestException(
                "Unknown placeholder(s): " + string.Join(", ", unknown.Select(u => "{" + u + "}")) +
                ". You can use {FirstName} and {FullName}.");
    }

    private static string Render(string message, Target t) =>
        Placeholder.Replace(message, m => m.Groups[1].Value.Equals("FirstName", StringComparison.OrdinalIgnoreCase) ? t.FirstName : t.FullName);

    // Estimate of SMS parts: 160 characters (70 when any non-ASCII character is used); 153 (67) per part when it is split
    internal static int CountSegments(string text)
    {
        if (text.Length == 0) return 0;
        var unicode = text.Any(c => c > 127);
        var single = unicode ? 70 : 160;
        var multi = unicode ? 67 : 153;
        return text.Length <= single ? 1 : (int)Math.Ceiling(text.Length / (double)multi);
    }

    private async Task<Dictionary<Guid, (int Sent, int Failed, int Pending)>> CountsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var rows = await db.SmsRecipients.AsNoTracking()
            .Where(r => ids.Contains(r.BroadcastId))
            .GroupBy(r => new { r.BroadcastId, r.Status })
            .Select(g => new { g.Key.BroadcastId, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);

        var result = new Dictionary<Guid, (int Sent, int Failed, int Pending)>();
        foreach (var row in rows)
        {
            result.TryGetValue(row.BroadcastId, out var c);
            result[row.BroadcastId] = row.Status switch
            {
                SmsRecipientStatus.Sent => (c.Sent + row.Count, c.Failed, c.Pending),
                SmsRecipientStatus.Failed => (c.Sent, c.Failed + row.Count, c.Pending),
                _ => (c.Sent, c.Failed, c.Pending + row.Count)
            };
        }
        return result;
    }

    private static SmsBroadcastDto ToDto(
        SmsBroadcast b,
        Dictionary<Guid, (int Sent, int Failed, int Pending)> counts,
        IReadOnlyDictionary<Guid, string> names)
    {
        counts.TryGetValue(b.Id, out var c);
        return new SmsBroadcastDto
        {
            Id = b.Id,
            Message = b.Message,
            AudienceLabel = b.AudienceLabel,
            Status = b.Status,
            RecipientCount = c.Sent + c.Failed + c.Pending,
            SentCount = c.Sent,
            FailedCount = c.Failed,
            PendingCount = c.Pending,
            CreatedAt = b.CreatedAt,
            CreatedByName = b.CreatedBy is { } id && names.TryGetValue(id, out var name) ? name : null
        };
    }
}
