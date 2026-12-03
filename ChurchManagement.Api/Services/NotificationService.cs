using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Push;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

// What the bell shows. Everything here is scoped to the signed-in account: nobody can read, count or mark another person's notifications.
public interface INotificationService
{
    Task<PagedResult<NotificationDto>> ListAsync(NotificationListQuery query, CancellationToken ct);
    Task<int> UnreadCountAsync(CancellationToken ct);
    Task MarkReadAsync(Guid id, CancellationToken ct);
    Task<int> MarkAllReadAsync(CancellationToken ct);
}

// How the rest of the app puts something in a bell. Best effort: never throws, so the action that triggered it is never held up.
public interface INotificationPublisher
{
    Task NotifyUserAsync(Guid userId, NotificationType type, string title, string body, string? link, CancellationToken ct);

    // Every active account of this church except one (usually the author)
    Task NotifyEveryoneAsync(NotificationType type, string title, string body, string? link, Guid? exceptUserId, CancellationToken ct);
}

// Used by platform work (the back office), where no church is in use: the church is named, not taken from the request.
public interface IChurchNotifier
{
    // The church's active administrators, plus one more account (usually whoever asked). Best effort: never throws.
    Task NotifyChurchAdminsAsync(Guid churchId, Guid? alsoUserId, NotificationType type, string title, string body, string? link, CancellationToken ct);
}

public class NotificationService(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider time,
    ITenantContext tenant,
    IPushQueue push,
    ILogger<NotificationService> logger) : INotificationService, INotificationPublisher, IChurchNotifier
{
    private Guid Me => currentUser.UserId ?? throw new UnauthorizedAccessException();

    public async Task<PagedResult<NotificationDto>> ListAsync(NotificationListQuery query, CancellationToken ct)
    {
        var me = Me;
        var q = db.Notifications.AsNoTracking().Where(n => n.UserId == me);
        if (query.UnreadOnly) q = q.Where(n => n.ReadAt == null);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id)
            .Skip(query.Skip).Take(query.Take)
            .ToListAsync(ct);

        return new PagedResult<NotificationDto>
        {
            Items = rows.Select(ToDto).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public Task<int> UnreadCountAsync(CancellationToken ct)
    {
        var me = Me;
        return db.Notifications.CountAsync(n => n.UserId == me && n.ReadAt == null, ct);
    }

    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var me = Me;
        // Someone else's notification is reported as missing, not as forbidden
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == me, ct)
                ?? throw new NotFoundException("Notification not found.");
        if (n.ReadAt is not null) return;
        n.ReadAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken ct)
    {
        var me = Me;
        var now = time.GetUtcNow().UtcDateTime;
        var unread = await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null).ToListAsync(ct);
        foreach (var n in unread) n.ReadAt = now;
        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    public async Task NotifyUserAsync(Guid userId, NotificationType type, string title, string body, string? link, CancellationToken ct)
    {
        try
        {
            db.Notifications.Add(Build(userId, type, title, body, link));
            await db.SaveChangesAsync(ct);
            QueuePush([userId], type, title, body, link);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not save a notification for user {UserId}", userId);
        }
    }

    public async Task NotifyEveryoneAsync(NotificationType type, string title, string body, string? link, Guid? exceptUserId, CancellationToken ct)
    {
        try
        {
            var church = tenant.TenantId;
            // Accounts are not filtered by church automatically, so the church is checked by hand
            var users = await db.Users.AsNoTracking()
                .Where(u => u.TenantId == church && u.IsActive && u.Id != exceptUserId)
                .Select(u => u.Id)
                .ToListAsync(ct);
            if (users.Count == 0) return;

            db.Notifications.AddRange(users.Select(id => Build(id, type, title, body, link)));
            await db.SaveChangesAsync(ct);
            QueuePush(users, type, title, body, link);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not save notifications for everyone");
        }
    }

    public async Task NotifyChurchAdminsAsync(Guid churchId, Guid? alsoUserId, NotificationType type, string title, string body, string? link, CancellationToken ct)
    {
        try
        {
            var users = await db.Users.AsNoTracking()
                .Where(u => u.TenantId == churchId && u.IsActive &&
                            (u.Id == alsoUserId || db.UserRoles.Any(ur => ur.UserId == u.Id &&
                                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Admin))))
                .Select(u => u.Id)
                .ToListAsync(ct);
            if (users.Count == 0) return;

            foreach (var id in users)
            {
                var notice = Build(id, type, title, body, link);
                notice.TenantId = churchId;
                db.Notifications.Add(notice);
            }
            await db.SaveChangesAsync(ct);
            push.Enqueue(new PushJob(churchId, users, Clip(title, 60), Clip(body, 120), link, type.ToString()));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not save notifications for church {ChurchId}", churchId);
        }
    }

    // Also alert their phones and browsers. Handed to a background worker, so this never waits for the push services.
    private void QueuePush(IReadOnlyList<Guid> users, NotificationType type, string title, string body, string? link)
    {
        // A lock screen can be seen by anyone: money details stay inside the app
        var text = type is NotificationType.GiftConfirmed or NotificationType.GiftRejected ? "Open Overseer to see the details." : body;
        push.Enqueue(new PushJob(tenant.TenantId, users, Clip(title, 60), Clip(text, 120), link, type.ToString()));
    }

    private static Notification Build(Guid userId, NotificationType type, string title, string body, string? link) => new()
    {
        UserId = userId,
        Type = type,
        Title = Clip(title, 150),
        Body = Clip(body, 500),
        Link = link
    };

    private static string Clip(string s, int max)
    {
        s = s.Trim();
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }

    private static NotificationDto ToDto(Notification n) => new()
    {
        Id = n.Id,
        Type = n.Type,
        Title = n.Title,
        Body = n.Body,
        Link = n.Link,
        CreatedAt = n.CreatedAt,
        IsRead = n.ReadAt is not null
    };
}
