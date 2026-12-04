using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Tenancy;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace ChurchManagement.Tests;

public class PushOptionsTests
{
    [Fact]
    public void Alerts_are_on_only_when_all_three_settings_are_present()
    {
        Assert.False(new PushOptions().Enabled);
        Assert.False(new PushOptions { PublicKey = "pub", PrivateKey = "priv" }.Enabled);
        Assert.True(new PushOptions { PublicKey = "pub", PrivateKey = "priv", Subject = "mailto:a@b.c" }.Enabled);
    }
}

public class PushSubscriptionTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private sealed class FakeUser(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }

    private static readonly PushOptions On = new() { PublicKey = "pub", PrivateKey = "priv", Subject = "mailto:a@b.c" };

    private PushSubscriptionService As(Guid user, PushOptions? o = null) =>
        new(fx.Db(fx.ChurchA), new FakeUser(user), Options.Create(o ?? On));

    private static PushSubscribeRequest Device(string endpoint) =>
        new() { Endpoint = endpoint, P256dh = "p256dh-key", Auth = "auth-secret" };

    private static string NewEndpoint() => "https://push.example.test/send/" + Guid.NewGuid().ToString("N");

    private async Task<List<(Guid User, string Endpoint)>> RowsAsync(string endpoint)
    {
        await using var db = fx.Db(fx.ChurchA);
        return (await db.WebPushSubscriptions.AsNoTracking().Where(s => s.Endpoint == endpoint).ToListAsync())
            .Select(s => (s.UserId, s.Endpoint)).ToList();
    }

    [SkippableFact]
    public void Config_hides_the_key_when_alerts_are_not_set_up()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        var off = As(Guid.NewGuid(), new PushOptions { PublicKey = "pub" }).GetConfig();
        Assert.False(off.Enabled);
        Assert.Null(off.PublicKey);
        Assert.Equal("pub", As(Guid.NewGuid()).GetConfig().PublicKey);
    }

    [SkippableFact]
    public async Task Subscribing_stores_the_device_and_a_shared_phone_moves_to_the_newest_person()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        var ann = Guid.NewGuid();
        var ben = Guid.NewGuid();
        var endpoint = NewEndpoint();

        await As(ann).SubscribeAsync(Device(endpoint), "Chrome on Android", CancellationToken.None);
        Assert.Equal(ann, Assert.Single(await RowsAsync(endpoint)).User);

        await As(ben).SubscribeAsync(Device(endpoint), null, CancellationToken.None); // same phone, Ben signs in
        Assert.Equal(ben, Assert.Single(await RowsAsync(endpoint)).User);
    }

    [SkippableFact]
    public async Task Unsubscribing_only_removes_the_callers_own_device()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        var ann = Guid.NewGuid();
        var ben = Guid.NewGuid();
        var endpoint = NewEndpoint();
        await As(ann).SubscribeAsync(Device(endpoint), null, CancellationToken.None);

        await As(ben).UnsubscribeAsync(endpoint, CancellationToken.None); // not Ben's device
        Assert.Single(await RowsAsync(endpoint));

        await As(ann).UnsubscribeAsync(endpoint, CancellationToken.None);
        Assert.Empty(await RowsAsync(endpoint));
    }

    [SkippableFact]
    public async Task Only_https_addresses_are_accepted_and_nothing_is_stored_when_alerts_are_off()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");
        await Assert.ThrowsAsync<BadRequestException>(() =>
            As(Guid.NewGuid()).SubscribeAsync(Device("http://push.example.test/insecure"), null, CancellationToken.None));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            As(Guid.NewGuid(), new PushOptions()).SubscribeAsync(Device(NewEndpoint()), null, CancellationToken.None));
    }
}
