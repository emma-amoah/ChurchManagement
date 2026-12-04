using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace ChurchManagement.Tests;

// A signed access token must stop working soon after an administrator deactivates the account.
public class AccountStatusTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    [SkippableFact]
    public async Task A_deactivated_account_is_refused_and_forgetting_makes_it_immediate()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");

        var email = $"status-{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), UserName = email, Email = email,
            FullName = "Status Tester", IsActive = true, TenantId = fx.ChurchA
        };
        await using (var setup = fx.Db(null)) { setup.Users.Add(user); await setup.SaveChangesAsync(); }

        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var db = fx.Db(null);
        var status = new AccountStatus(db, cache);

        Assert.True(await status.IsActiveAsync(user.Id, CancellationToken.None));

        await using (var admin = fx.Db(null))
        {
            var loaded = await admin.Users.FindAsync(user.Id);
            loaded!.IsActive = false;
            await admin.SaveChangesAsync();
        }

        // Still remembered for a few seconds...
        Assert.True(await status.IsActiveAsync(user.Id, CancellationToken.None));
        // ...until the administrator's change is announced
        status.Forget(user.Id);
        Assert.False(await status.IsActiveAsync(user.Id, CancellationToken.None));
    }

    [SkippableFact]
    public async Task An_unknown_account_is_not_active()
    {
        Skip.IfNot(fx.Available, "Set TEST_PGSQL_CONNECTION to run the database tests.");

        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var db = fx.Db(null);
        Assert.False(await new AccountStatus(db, cache).IsActiveAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
