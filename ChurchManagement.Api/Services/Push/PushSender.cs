using System.Net;
using System.Text.Json;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebPush;

namespace ChurchManagement.Api.Services.Push;

// Sends one alert to every registered device of the named people. Runs inside the background worker, with the church already chosen.
public class PushSender(AppDbContext db, IOptions<PushOptions> options, ILogger<PushSender> logger)
{
    private static readonly WebPushClient Client = new();

    public async Task SendAsync(PushJob job, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.Enabled) return; // keys not set up: alerts are simply off

        var devices = await db.WebPushSubscriptions.Where(s => job.UserIds.Contains(s.UserId)).ToListAsync(ct);
        if (devices.Count == 0) return;

        var payload = JsonSerializer.Serialize(new { title = job.Title, body = job.Body, link = job.Link, tag = job.Tag });
        var vapid = new VapidDetails(o.Subject, o.PublicKey, o.PrivateKey);
        var expired = new List<WebPushSubscription>();

        using var limit = new SemaphoreSlim(8); // a few at a time: an announcement may reach hundreds of devices
        await Task.WhenAll(devices.Select(async d =>
        {
            await limit.WaitAsync(ct);
            try
            {
                await Client.SendNotificationAsync(new PushSubscription(d.Endpoint, d.P256dh, d.Auth), payload, vapid, ct);
            }
            catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                lock (expired) expired.Add(d); // the person removed the app or turned alerts off: forget the device
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not send a push alert to one device");
            }
            finally
            {
                limit.Release();
            }
        }));

        if (expired.Count > 0)
        {
            db.WebPushSubscriptions.RemoveRange(expired);
            await db.SaveChangesAsync(ct);
        }
    }
}
