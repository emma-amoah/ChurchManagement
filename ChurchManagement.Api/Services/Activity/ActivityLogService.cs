using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Activity;

public interface IActivityLogService
{
    Task<PagedResult<ActivityLogDto>> ListAsync(ActivityLogQuery query, CancellationToken ct);
    Task<ActivityLogDetailDto> GetAsync(Guid id, CancellationToken ct);
    Task<ActivitySummaryDto> SummaryAsync(Guid? tenantId, CancellationToken ct);
}

public class ActivityLogService(AppDbContext db, IOptions<ActivityLogOptions> options, TimeProvider time) : IActivityLogService
{
    private int Days => Math.Max(options.Value.RetentionDays, 1);
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<ActivityLogDto>> ListAsync(ActivityLogQuery q, CancellationToken ct)
    {
        var from = Now.AddDays(-Days);
        if (q.From is { } f && f > from) from = f.ToUniversalTime();

        var query = db.ActivityLogs.AsNoTracking().Where(a => a.At >= from);
        if (q.To is { } to) query = query.Where(a => a.At <= to.ToUniversalTime());
        if (q.TenantId is { } t) query = query.Where(a => a.TenantId == t);
        if (q.UserId is { } u) query = query.Where(a => a.UserId == u);
        if (Enum.TryParse<ActivityLevel>(q.Level, out var level)) query = query.Where(a => a.Level == level);
        if (Enum.TryParse<ActivityCategory>(q.Category, out var category)) query = query.Where(a => a.Category == category);
        if (!string.IsNullOrWhiteSpace(q.TraceId)) { var trace = q.TraceId.Trim(); query = query.Where(a => a.TraceId == trace); }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(a => a.Summary.Contains(s) || (a.Path != null && a.Path.Contains(s)) || (a.UserName != null && a.UserName.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Skip(q.Skip).Take(q.Take).ToListAsync(ct);

        return new PagedResult<ActivityLogDto>
        {
            Items = await ToDtosAsync(rows, ct),
            Page = q.Page,
            PageSize = q.Take,
            TotalCount = total
        };
    }

    public async Task<ActivityLogDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await db.ActivityLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct)
                  ?? throw new NotFoundException("Activity line not found. It may be older than the retention period.");

        var related = string.IsNullOrEmpty(row.TraceId)
            ? []
            : await db.ActivityLogs.AsNoTracking()
                .Where(a => a.TraceId == row.TraceId && a.Id != row.Id)
                .OrderBy(a => a.At).Take(50).ToListAsync(ct);

        var dtos = await ToDtosAsync([row, .. related], ct);
        return new ActivityLogDetailDto
        {
            Id = row.Id, At = row.At, TenantId = row.TenantId, ChurchName = dtos[0].ChurchName, UserId = row.UserId,
            UserName = row.UserName, Category = row.Category.ToString(), Level = row.Level.ToString(), Summary = row.Summary,
            Method = row.Method, Path = row.Path, StatusCode = row.StatusCode, DurationMs = row.DurationMs, TraceId = row.TraceId,
            Route = row.Route, IpAddress = row.IpAddress, UserAgent = row.UserAgent, Details = row.Details,
            Related = dtos.Skip(1).ToList()
        };
    }

    public async Task<ActivitySummaryDto> SummaryAsync(Guid? tenantId, CancellationToken ct)
    {
        var since = Now.AddDays(-Days);
        var query = db.ActivityLogs.AsNoTracking().Where(a => a.At >= since);
        if (tenantId is { } t) query = query.Where(a => a.TenantId == t);

        // One lightweight pass; the table only holds a few days
        var rows = await query.Select(a => new
        {
            a.At, a.Level, a.Category, a.Summary, a.Route, a.StatusCode, a.TraceId
        }).ToListAsync(ct);

        var today = Now.Date;
        var days = Enumerable.Range(0, Days).Select(i => today.AddDays(-(Days - 1 - i)))
            .Select(d => new ActivityDayDto
            {
                Date = d,
                Total = rows.Count(r => r.At.Date == d),
                Errors = rows.Count(r => r.At.Date == d && r.Level == ActivityLevel.Error)
            }).ToList();

        var spots = rows
            .Where(r => r.Category == ActivityCategory.Request && r.StatusCode >= 400 && r.Route != null)
            .GroupBy(r => r.Route!)
            .Select(g =>
            {
                var last = g.OrderByDescending(r => r.At).First();
                return new ActivityTroubleSpotDto
                {
                    Route = g.Key,
                    Failures = g.Count(),
                    ServerErrors = g.Count(r => r.StatusCode >= 500),
                    LastAt = last.At,
                    LastTraceId = last.TraceId
                };
            })
            .OrderByDescending(s => s.ServerErrors).ThenByDescending(s => s.Failures).Take(5).ToList();

        return new ActivitySummaryDto
        {
            RetentionDays = Days,
            Total = rows.Count,
            Errors = rows.Count(r => r.Level == ActivityLevel.Error),
            Warnings = rows.Count(r => r.Level == ActivityLevel.Warning),
            FailedSignIns = rows.Count(r => r.Category == ActivityCategory.Auth && r.Level != ActivityLevel.Info),
            LastActivityAt = rows.Count == 0 ? null : rows.Max(r => r.At),
            Days = days,
            TroubleSpots = spots
        };
    }

    private async Task<List<ActivityLogDto>> ToDtosAsync(List<ActivityLog> rows, CancellationToken ct)
    {
        var ids = rows.Where(r => r.TenantId != null).Select(r => r.TenantId!.Value).Distinct().ToList();
        var names = ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Tenants.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        return rows.Select(r => new ActivityLogDto
        {
            Id = r.Id, At = r.At, TenantId = r.TenantId,
            ChurchName = r.TenantId is { } id && names.TryGetValue(id, out var n) ? n : null,
            UserId = r.UserId, UserName = r.UserName, Category = r.Category.ToString(), Level = r.Level.ToString(),
            Summary = r.Summary, Method = r.Method, Path = r.Path, StatusCode = r.StatusCode, DurationMs = r.DurationMs,
            TraceId = r.TraceId
        }).ToList();
    }
}
