using System.Security.Cryptography;
using System.Text;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Push;

public interface IPushSubscriptionService
{
    PushConfigDto GetConfig();
    Task SubscribeAsync(PushSubscribeRequest request, string? userAgent, CancellationToken ct);
    Task UnsubscribeAsync(string endpoint, CancellationToken ct);
}

// A person turns alerts on or off for the browser they are using. Only their own devices are ever touched.
public class PushSubscriptionService(AppDbContext db, ICurrentUser currentUser, IOptions<PushOptions> options) : IPushSubscriptionService
{
    private Guid Me => currentUser.UserId ?? throw new UnauthorizedAccessException();

    public PushConfigDto GetConfig() => new() { Enabled = options.Value.Enabled, PublicKey = options.Value.Enabled ? options.Value.PublicKey : null };

    public async Task SubscribeAsync(PushSubscribeRequest r, string? userAgent, CancellationToken ct)
    {
        if (!options.Value.Enabled) throw new BadRequestException("Alerts are not set up on this server yet.");
        if (!Uri.TryCreate(r.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new BadRequestException("That is not a valid push address.");

        var me = Me;
        var hash = Hash(r.Endpoint);

        // The same browser may have been used by someone else before (a shared phone): the newest sign-in owns it
        var existing = await db.WebPushSubscriptions.Where(s => s.EndpointHash == hash).ToListAsync(ct);
        db.WebPushSubscriptions.RemoveRange(existing.Where(s => s.Endpoint == r.Endpoint));

        db.WebPushSubscriptions.Add(new WebPushSubscription
        {
            UserId = me,
            Endpoint = r.Endpoint,
            EndpointHash = hash,
            P256dh = r.P256dh,
            Auth = r.Auth,
            UserAgent = userAgent is { Length: > 200 } ? userAgent[..200] : userAgent
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task UnsubscribeAsync(string endpoint, CancellationToken ct)
    {
        var me = Me;
        var hash = Hash(endpoint);
        var mine = await db.WebPushSubscriptions.Where(s => s.UserId == me && s.EndpointHash == hash && s.Endpoint == endpoint).ToListAsync(ct);
        if (mine.Count == 0) return; // already off: nothing to report
        db.WebPushSubscriptions.RemoveRange(mine);
        await db.SaveChangesAsync(ct);
    }

    public static string Hash(string endpoint) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));
}
