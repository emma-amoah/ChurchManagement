using System.Security.Cryptography;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

// Membership numbers such as "CT 6784577": the church's initials and seven random digits.
// Random, so a number does not give away how many members a church has. Unique within a church
// (archived members keep theirs, so a number is never handed out twice) and never changed.
public static class MemberNumbers
{
    public static string Format(string prefix, int digits) => $"{prefix} {digits:D7}";

    // A number nobody in this church has
    public static async Task<string> NextAsync(AppDbContext db, Guid churchId, string prefix, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var number = Format(prefix, RandomNumberGenerator.GetInt32(1_000_000, 10_000_000));
            if (!await db.Members.IgnoreQueryFilters().AnyAsync(m => m.TenantId == churchId && m.MemberNumber == number, ct))
                return number;
        }
        throw new InvalidOperationException("Could not find a free membership number.");
    }

    // The church's initials. A church from before membership numbers gets them from its name, once.
    public static async Task<string> PrefixAsync(AppDbContext db, Guid churchId, CancellationToken ct)
    {
        var church = await db.Tenants.AsNoTracking().Where(t => t.Id == churchId)
            .Select(t => new { t.Name, t.MemberIdPrefix }).FirstAsync(ct);
        if (church.MemberIdPrefix is not null) return church.MemberIdPrefix;

        // The name the church shows (its profile) wins over the name it was set up with
        var shown = await db.ChurchProfiles.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == churchId && !p.IsDeleted).Select(p => p.Name).FirstOrDefaultAsync(ct);
        var prefix = ChurchDetailRules.SuggestPrefix(string.IsNullOrWhiteSpace(shown) ? church.Name : shown);
        await db.Tenants.Where(t => t.Id == churchId && t.MemberIdPrefix == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.MemberIdPrefix, prefix), ct);
        return await db.Tenants.AsNoTracking().Where(t => t.Id == churchId).Select(t => t.MemberIdPrefix!).FirstAsync(ct);
    }

    // Gives a number to every member of the church who has none (members from before this feature, archived ones too).
    // Safe to run again. Returns how many were numbered.
    public static async Task<int> BackfillAsync(AppDbContext db, Guid churchId, CancellationToken ct)
    {
        var prefix = await PrefixAsync(db, churchId, ct);
        var missing = await db.Members.IgnoreQueryFilters()
            .Where(m => m.TenantId == churchId && m.MemberNumber == null)
            .Select(m => m.Id).ToListAsync(ct);

        foreach (var id in missing)
        {
            var number = await NextAsync(db, churchId, prefix, ct);
            // Only the number is written: the member's "last changed" details stay as they were
            await db.Members.IgnoreQueryFilters().Where(m => m.Id == id && m.MemberNumber == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.MemberNumber, number), ct);
        }
        return missing.Count;
    }
}
