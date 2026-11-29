using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IPastorNoteService
{
    Task<PagedResult<PastorNoteSummaryDto>> ListAsync(PastorNoteListQuery query, CancellationToken ct);
    Task<List<PastorNoteTagDto>> TagsAsync(CancellationToken ct);
    Task<PastorNoteDto> GetAsync(Guid id, CancellationToken ct);
    Task<PastorNoteDto> CreateAsync(CreatePastorNoteRequest request, CancellationToken ct);
    Task<PastorNoteDto> UpdateAsync(Guid id, UpdatePastorNoteRequest request, CancellationToken ct);
    Task<PastorNoteDto> SetPinnedAsync(Guid id, PinPastorNoteRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

// A pastor's private notes. THE rule: every query starts from Mine(), which keeps only the signed-in account's own rows.
// Someone else's note is reported as missing (404), so even its existence is not revealed. The controller also
// allows the Pastor role only, so an Admin who is not a pastor is refused before reaching this class.
public class PastorNoteService(AppDbContext db, ICurrentUser currentUser) : IPastorNoteService
{
    private Guid Me => currentUser.UserId ?? throw new UnauthorizedAccessException();

    private IQueryable<PastorNote> Mine()
    {
        var me = Me;
        return db.PastorNotes.Where(n => n.OwnerUserId == me);
    }

    public async Task<PagedResult<PastorNoteSummaryDto>> ListAsync(PastorNoteListQuery query, CancellationToken ct)
    {
        var q = Mine().AsNoTracking();

        if (query.Tag is { } rawTag && NoteText.CleanTags(new[] { rawTag }).FirstOrDefault() is { } tag)
        {
            var packed = "," + tag + ",";
            q = q.Where(n => n.Tags.Contains(packed));
        }

        foreach (var word in (query.Search ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(6))
        {
            var w = word.ToLowerInvariant();
            q = q.Where(n => n.Title.Contains(w) || n.PlainText.Contains(w) || n.Tags.Contains(w));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.UpdatedAt ?? n.CreatedAt).ThenBy(n => n.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(n => new
            {
                n.Id, n.Title, n.Tags, n.IsPinned, n.PreachOn, n.WordCount, n.CreatedAt, n.UpdatedAt, n.RowVersion,
                Snippet = n.PlainText.Length > 160 ? n.PlainText.Substring(0, 160) : n.PlainText
            })
            .ToListAsync(ct);

        return new PagedResult<PastorNoteSummaryDto>
        {
            Items = rows.Select(n => new PastorNoteSummaryDto
            {
                Id = n.Id,
                Title = n.Title,
                Snippet = n.Snippet.Replace('\n', ' '),
                Tags = NoteText.UnpackTags(n.Tags),
                IsPinned = n.IsPinned,
                PreachOn = n.PreachOn,
                WordCount = n.WordCount,
                UpdatedAt = n.UpdatedAt ?? n.CreatedAt,
                RowVersion = n.RowVersion.ToRowVersionString()
            }).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<List<PastorNoteTagDto>> TagsAsync(CancellationToken ct)
    {
        var packed = await Mine().AsNoTracking().Select(n => n.Tags).ToListAsync(ct);
        return packed.SelectMany(NoteText.UnpackTags)
            .GroupBy(t => t)
            .Select(g => new PastorNoteTagDto { Tag = g.Key, Count = g.Count() })
            .OrderByDescending(t => t.Count).ThenBy(t => t.Tag)
            .ToList();
    }

    public async Task<PastorNoteDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await FindAsync(id, track: false, ct));

    public async Task<PastorNoteDto> CreateAsync(CreatePastorNoteRequest r, CancellationToken ct)
    {
        var n = new PastorNote { OwnerUserId = Me };
        Apply(n, r);
        db.PastorNotes.Add(n);
        await db.SaveChangesAsync(ct);
        return ToDto(n);
    }

    public async Task<PastorNoteDto> UpdateAsync(Guid id, UpdatePastorNoteRequest r, CancellationToken ct)
    {
        var n = await FindAsync(id, track: true, ct);
        db.SetClientRowVersion(n, r.RowVersion);
        Apply(n, r);
        await db.SaveChangesAsync(ct);
        return ToDto(n);
    }

    public async Task<PastorNoteDto> SetPinnedAsync(Guid id, PinPastorNoteRequest r, CancellationToken ct)
    {
        var n = await FindAsync(id, track: true, ct);
        db.SetClientRowVersion(n, r.RowVersion);
        n.IsPinned = r.IsPinned;
        await db.SaveChangesAsync(ct);
        return ToDto(n);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var n = await FindAsync(id, track: true, ct);
        // Rows are normally only soft-deleted. A private note should not linger, so the writing is wiped first.
        n.Title = "Deleted";
        n.Body = string.Empty;
        n.PlainText = string.Empty;
        n.Tags = ",";
        n.WordCount = 0;
        db.PastorNotes.Remove(n);
        await db.SaveChangesAsync(ct);
    }

    private async Task<PastorNote> FindAsync(Guid id, bool track, CancellationToken ct)
    {
        var q = track ? Mine() : Mine().AsNoTracking();
        return await q.FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new NotFoundException("Note not found.");
    }

    private static void Apply(PastorNote n, PastorNoteWriteModel r)
    {
        var title = (r.Title ?? string.Empty).Trim();
        n.Title = title.Length == 0 ? "Untitled" : title;
        n.Body = r.Body;
        n.PlainText = NoteText.ToPlain(r.Body);
        n.WordCount = NoteText.CountWords(n.PlainText);
        n.Tags = NoteText.PackTags(NoteText.CleanTags(r.Tags));
        n.IsPinned = r.IsPinned;
        n.PreachOn = r.PreachOn;
    }

    private static PastorNoteDto ToDto(PastorNote n) => new()
    {
        Id = n.Id,
        Title = n.Title,
        Body = n.Body,
        Tags = NoteText.UnpackTags(n.Tags),
        IsPinned = n.IsPinned,
        PreachOn = n.PreachOn,
        WordCount = n.WordCount,
        CreatedAt = n.CreatedAt,
        UpdatedAt = n.UpdatedAt ?? n.CreatedAt,
        RowVersion = n.RowVersion.ToRowVersionString()
    };
}
