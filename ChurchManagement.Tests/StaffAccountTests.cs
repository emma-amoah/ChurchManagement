using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ChurchManagement.Tests;

public class StaffAccountTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task Only_staff_accounts_count_towards_the_plan_limit_not_plain_members()
    {
        var ct = CancellationToken.None;
        var plan = await fx.Db(null).Plans.FirstAsync(ct);
        var church = new Tenant { Name = "Staff Count Church", Code = "staff-" + Guid.NewGuid().ToString("N")[..8], PlanId = plan.Id };
        var db = fx.Db(null);
        db.Tenants.Add(church);
        await db.SaveChangesAsync(ct);

        var member = new ChurchRole { TenantId = church.Id, Name = Roles.Member, IsSystem = true };
        var admin = new ChurchRole { TenantId = church.Id, Name = Roles.Admin, IsSystem = true };
        var leaders = new ChurchRole { TenantId = church.Id, Name = "Ministry leaders" };
        db.ChurchRoles.AddRange(member, admin, leaders);
        await db.SaveChangesAsync(ct);

        ApplicationUser U(string n, Guid? role) => new()
        {
            Id = Guid.CreateVersion7(), UserName = $"{n}-{church.Code}@test.local", Email = $"{n}-{church.Code}@test.local",
            FullName = n, TenantId = church.Id, ChurchRoleId = role
        };
        db.Users.AddRange(U("admin", admin.Id), U("leader", leaders.Id), U("m1", member.Id), U("m2", member.Id), U("m3", member.Id));
        await db.SaveChangesAsync(ct);

        Assert.Equal(2, await StaffAccounts.CountAsync(fx.Db(null), church.Id, ct));
    }
}
