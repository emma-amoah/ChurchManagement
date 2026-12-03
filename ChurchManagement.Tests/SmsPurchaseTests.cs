using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Payments;
using ChurchManagement.Api.Services.Sms;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ChurchManagement.Tests;

public class PaystackWebhookTests
{
    private const string Key = "sk_test_abc123";
    private const string Body = "{\"event\":\"charge.success\",\"data\":{\"status\":\"success\",\"amount\":2500,\"currency\":\"GHS\",\"reference\":\"sms_1\"}}";

    [Fact]
    public void A_call_signed_with_our_key_is_accepted_and_anything_else_is_not()
    {
        var signature = PaystackWebhook.Sign(Body, Key);
        Assert.True(PaystackWebhook.IsValid(Body, signature, Key));
        Assert.True(PaystackWebhook.IsValid(Body, signature.ToUpperInvariant(), Key));

        Assert.False(PaystackWebhook.IsValid(Body + " ", signature, Key));      // body changed
        Assert.False(PaystackWebhook.IsValid(Body, signature, "sk_test_other")); // someone else's key
        Assert.False(PaystackWebhook.IsValid(Body, null, Key));
        Assert.False(PaystackWebhook.IsValid(Body, "", Key));
        Assert.False(PaystackWebhook.IsValid(Body, signature, null));            // no key set: nothing is trusted
    }

    [Fact]
    public void Only_a_successful_charge_is_read()
    {
        var charge = PaystackWebhook.ReadSuccessfulCharge(Body);
        Assert.NotNull(charge);
        Assert.True(charge!.Succeeded);
        Assert.Equal(2500, charge.AmountPesewas);
        Assert.Equal("GHS", charge.Currency);
        Assert.Equal("sms_1", charge.Reference);

        Assert.Null(PaystackWebhook.ReadSuccessfulCharge("{\"event\":\"transfer.success\",\"data\":{}}"));
        Assert.Null(PaystackWebhook.ReadSuccessfulCharge("not json"));
        Assert.Null(PaystackWebhook.ReadSuccessfulCharge("{\"event\":\"charge.success\"}"));
    }

    [Fact]
    public void A_fee_added_on_top_still_counts_as_paid_but_paying_less_does_not()
    {
        Assert.True(new PaystackCharge("success", 2500, "GHS", "r").Covers(2500));
        Assert.True(new PaystackCharge("success", 2550, "GHS", "r", 2500).Covers(2500));   // customer paid the fee
        Assert.False(new PaystackCharge("success", 2550, "GHS", "r").Covers(2500));        // more, with nothing to explain it
        Assert.False(new PaystackCharge("success", 100, "GHS", "r", 2500).Covers(2500));   // paid less than asked
        Assert.False(new PaystackCharge("success", 2550, "GHS", "r", 100).Covers(2500));   // asked for something else

        var body = Body.Replace("\"amount\":2500", "\"amount\":2550,\"requested_amount\":2500");
        Assert.Equal(2500, PaystackWebhook.ReadSuccessfulCharge(body)!.RequestedPesewas);
    }

    // Stands in for the network
    private sealed class Handler(Func<HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(reply());
    }

    [Fact]
    public async Task A_slow_or_unreadable_reply_is_reported_like_any_other_connection_problem()
    {
        PaystackClient Client(Func<HttpResponseMessage> reply) =>
            new(new HttpClient(new Handler(reply)), Options.Create(new PaystackOptions { SecretKey = Key }));

        var slow = Client(() => throw new TaskCanceledException());
        var broken = Client(() => new HttpResponseMessage(System.Net.HttpStatusCode.BadGateway)
        {
            Content = new StringContent("<html>Bad gateway</html>")
        });

        foreach (var client in new[] { slow, broken })
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => client.InitializeAsync("a@b.com", 2500, "r", null, CancellationToken.None));
            await Assert.ThrowsAsync<HttpRequestException>(() => client.VerifyAsync("r", CancellationToken.None));
        }
    }

    [Fact]
    public void Packs_cost_less_per_text_as_they_get_bigger_and_can_be_found_by_id()
    {
        var perText = SmsPack.All.Select(p => (decimal)p.PricePesewas / p.Credits).ToList();
        Assert.Equal(perText.OrderByDescending(x => x), perText);
        Assert.Equal(SmsPack.All.Count, SmsPack.All.Select(p => p.Id).Distinct().Count());
        Assert.NotNull(SmsPack.Find("P500"));
        Assert.Null(SmsPack.Find("nonsense"));
        Assert.Null(SmsPack.Find(null));
    }
}

public class SmsPurchaseTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private const string Key = "sk_test_abc123";

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private sealed class NobodyUser : ICurrentUser
    {
        public Guid? UserId => null;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }

    // Answers verify calls with whatever the test sets up
    private sealed class FakePaystack : IPaystackClient
    {
        public PaystackCharge? Charge { get; set; }
        public Task<string> InitializeAsync(string email, int amountPesewas, string reference, string? callbackUrl, CancellationToken ct) =>
            Task.FromResult("https://checkout.paystack.test/" + reference);
        public Task<PaystackCharge?> VerifyAsync(string reference, CancellationToken ct) => Task.FromResult(Charge);
    }

    private SmsPurchaseService Service(Guid? church, FakePaystack? paystack = null, string? key = Key)
    {
        var tenant = new TenantContext();
        if (church is { } id) tenant.Use(id);
        return new SmsPurchaseService(fx.Db(church), tenant, new NobodyUser(), paystack ?? new FakePaystack(),
            Options.Create(new PaystackOptions { SecretKey = key }), TimeProvider.System, NullLogger<SmsPurchaseService>.Instance);
    }

    private async Task<SmsPurchase> PendingAsync(Guid church, int credits = 500, int pesewas = 2500)
    {
        await using var db = fx.Db(church);
        var p = new SmsPurchase { TenantId = church, Reference = "sms_" + Guid.NewGuid().ToString("N"), PackId = "p500", Credits = credits, AmountPesewas = pesewas };
        db.SmsPurchases.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    private static string Webhook(string reference, int amount = 2500, string currency = "GHS") =>
        $"{{\"event\":\"charge.success\",\"data\":{{\"status\":\"success\",\"amount\":{amount},\"currency\":\"{currency}\",\"reference\":\"{reference}\"}}}}";

    private async Task<int> CreditsAsync(Guid church)
    {
        await using var db = fx.Db(null);
        return await db.Tenants.AsNoTracking().Where(t => t.Id == church).Select(t => t.SmsCredits).FirstAsync();
    }

    [SkippableFact]
    public async Task A_paid_webhook_adds_the_credit_once_however_often_it_arrives()
    {
        NeedDatabase();
        var p = await PendingAsync(fx.ChurchA);
        var before = await CreditsAsync(fx.ChurchA);
        var body = Webhook(p.Reference);
        var signature = PaystackWebhook.Sign(body, Key);

        for (var i = 0; i < 3; i++)
            Assert.True(await Service(null).HandleWebhookAsync(body, signature, CancellationToken.None));

        Assert.Equal(before + 500, await CreditsAsync(fx.ChurchA));
        await using var db = fx.Db(fx.ChurchA);
        Assert.Equal(SmsPurchaseStatus.Paid, (await db.SmsPurchases.FirstAsync(x => x.Id == p.Id)).Status);
        Assert.Equal(1, await db.SmsCreditEntries.CountAsync(e => e.Reference == $"pay:{p.Reference}" && e.Kind == SmsCreditKind.TopUp && e.Amount == 500));
    }

    [SkippableFact]
    public async Task A_call_with_a_wrong_signature_changes_nothing()
    {
        NeedDatabase();
        var p = await PendingAsync(fx.ChurchA);
        var before = await CreditsAsync(fx.ChurchA);

        Assert.False(await Service(null).HandleWebhookAsync(Webhook(p.Reference), PaystackWebhook.Sign(Webhook(p.Reference), "sk_test_other"), CancellationToken.None));
        Assert.False(await Service(null, key: null).HandleWebhookAsync(Webhook(p.Reference), "x", CancellationToken.None));

        Assert.Equal(before, await CreditsAsync(fx.ChurchA));
    }

    [SkippableFact]
    public async Task A_payment_for_the_wrong_amount_or_currency_adds_nothing()
    {
        NeedDatabase();
        var wrongAmount = await PendingAsync(fx.ChurchA);
        var wrongCurrency = await PendingAsync(fx.ChurchA);
        var before = await CreditsAsync(fx.ChurchA);

        var a = Webhook(wrongAmount.Reference, amount: 100);
        var c = Webhook(wrongCurrency.Reference, currency: "USD");
        await Service(null).HandleWebhookAsync(a, PaystackWebhook.Sign(a, Key), CancellationToken.None);
        await Service(null).HandleWebhookAsync(c, PaystackWebhook.Sign(c, Key), CancellationToken.None);

        Assert.Equal(before, await CreditsAsync(fx.ChurchA));
        await using var db = fx.Db(fx.ChurchA);
        Assert.Equal(SmsPurchaseStatus.Failed, (await db.SmsPurchases.FirstAsync(x => x.Id == wrongAmount.Id)).Status);
        Assert.Equal(SmsPurchaseStatus.Failed, (await db.SmsPurchases.FirstAsync(x => x.Id == wrongCurrency.Id)).Status);
    }

    [SkippableFact]
    public async Task An_unknown_reference_is_ignored()
    {
        NeedDatabase();
        var before = await CreditsAsync(fx.ChurchA);
        var body = Webhook("sms_not_ours");
        Assert.True(await Service(null).HandleWebhookAsync(body, PaystackWebhook.Sign(body, Key), CancellationToken.None));
        Assert.Equal(before, await CreditsAsync(fx.ChurchA));
    }

    [SkippableFact]
    public async Task Coming_back_from_paystack_credits_once_even_if_the_webhook_also_arrives()
    {
        NeedDatabase();
        var p = await PendingAsync(fx.ChurchA);
        var before = await CreditsAsync(fx.ChurchA);
        var paystack = new FakePaystack { Charge = new PaystackCharge("success", 2500, "GHS", p.Reference) };

        var first = await Service(fx.ChurchA, paystack).VerifyAsync(p.Reference, CancellationToken.None);
        Assert.Equal("Paid", first.Status);
        var again = await Service(fx.ChurchA, paystack).VerifyAsync(p.Reference, CancellationToken.None);
        Assert.Equal("Paid", again.Status);
        var body = Webhook(p.Reference);
        await Service(null).HandleWebhookAsync(body, PaystackWebhook.Sign(body, Key), CancellationToken.None);

        Assert.Equal(before + 500, await CreditsAsync(fx.ChurchA));
    }

    [SkippableFact]
    public async Task An_unpaid_payment_stays_pending_and_another_church_cannot_check_it()
    {
        NeedDatabase();
        var p = await PendingAsync(fx.ChurchA);
        var before = await CreditsAsync(fx.ChurchA);

        var abandoned = new FakePaystack { Charge = new PaystackCharge("abandoned", 2500, "GHS", p.Reference) };
        Assert.Equal("Pending", (await Service(fx.ChurchA, abandoned).VerifyAsync(p.Reference, CancellationToken.None)).Status);
        Assert.Equal(before, await CreditsAsync(fx.ChurchA));

        var paid = new FakePaystack { Charge = new PaystackCharge("success", 2500, "GHS", p.Reference) };
        await Assert.ThrowsAsync<NotFoundException>(() => Service(fx.ChurchB, paid).VerifyAsync(p.Reference, CancellationToken.None));
        Assert.Equal(before, await CreditsAsync(fx.ChurchA));
    }

    [SkippableFact]
    public async Task Buying_is_refused_when_online_payment_is_off_or_the_pack_is_unknown()
    {
        NeedDatabase();
        await Assert.ThrowsAsync<BadRequestException>(() => Service(fx.ChurchA, key: null).StartAsync("p500", CancellationToken.None));
        await Assert.ThrowsAsync<BadRequestException>(() => Service(fx.ChurchA).StartAsync("p999999", CancellationToken.None));

        Assert.False(Service(fx.ChurchA, key: null).GetPacks().Enabled);
        Assert.True(Service(fx.ChurchA).GetPacks().Enabled);
    }
}
