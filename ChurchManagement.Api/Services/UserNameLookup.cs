using ChurchManagement.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

// Turns CreatedBy / UpdatedBy ids into display names with ONE query per page
public interface IUserNameLookup
{
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct);
}

public class UserNameLookup(AppDbContext db) : IUserNameLookup
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        if (wanted.Count == 0) return new Dictionary<Guid, string>();

        return await db.Users.AsNoTracking()
            .Where(u => wanted.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }
}
