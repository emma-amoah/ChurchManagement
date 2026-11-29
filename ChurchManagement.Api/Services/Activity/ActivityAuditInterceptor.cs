using System.Runtime.CompilerServices;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Activity;

// Notes what changed in the database ("Updated Member: Phone, Email"), after the save succeeded.
// Only the kind of change, the record ids and the NAMES of changed fields are kept, never the values.
public sealed class ActivityAuditInterceptor(
    IActivityLog activity,
    IHttpContextAccessor accessor,
    IOptions<ActivityLogOptions> options,
    TimeProvider time) : SaveChangesInterceptor
{
    // Too noisy to be useful (every message status update, ...). PastorNote is left out on purpose: a pastor's
    // private notes are autosaved all the time, and the activity log should not even show when they are written.
    private static readonly HashSet<string> Ignored = ["SmsRecipient", "MembershipStatusChange", "PastorNote"];
    private static readonly HashSet<string> Housekeeping = ["UpdatedAt", "UpdatedBy", "CreatedAt", "CreatedBy", "DeletedAt", "DeletedBy", "RowVersion"];

    private sealed record Change(string Entity, string Verb, Guid? TenantId, Guid Id, string[] Fields);

    private readonly ConditionalWeakTable<DbContext, List<Change>> _pending = new();

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken ct = default)
    {
        Flush(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Flush(eventData.Context);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken ct = default)
    {
        if (eventData.Context is { } c) _pending.Remove(c);
        return Task.CompletedTask;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } c) _pending.Remove(c);
    }

    private void Collect(DbContext? db)
    {
        if (db is null || !options.Value.Enabled) return;
        try
        {
            var changes = new List<Change>();
            foreach (var entry in db.ChangeTracker.Entries<BaseEntity>())
            {
                var name = entry.Entity.GetType().Name;
                if (Ignored.Contains(name)) continue;

                string verb;
                string[] fields = [];
                switch (entry.State)
                {
                    case EntityState.Added:
                        verb = "Created";
                        break;
                    case EntityState.Modified:
                        // Deletes are turned into soft deletes by AppDbContext before this runs
                        if (entry.Property(nameof(ISoftDeletable.IsDeleted)).IsModified && entry.Entity.IsDeleted)
                        {
                            verb = "Deleted";
                            break;
                        }
                        verb = "Updated";
                        fields = entry.Properties.Where(p => p.IsModified && !Housekeeping.Contains(p.Metadata.Name))
                            .Select(p => p.Metadata.Name).ToArray();
                        if (fields.Length == 0) continue;
                        break;
                    default:
                        continue;
                }

                var tenantId = entry.Entity is ITenantOwned owned && owned.TenantId != Guid.Empty ? owned.TenantId : (Guid?)null;
                changes.Add(new Change(name, verb, tenantId, entry.Entity.Id, fields));
            }
            if (changes.Count > 0) _pending.AddOrUpdate(db, changes);
        }
        catch
        {
            // auditing must never stop a save
        }
    }

    private void Flush(DbContext? db)
    {
        if (db is null || !_pending.TryGetValue(db, out var changes)) return;
        _pending.Remove(db);
        try
        {
            var http = accessor.HttpContext;
            var user = http?.User;
            var userId = Guid.TryParse(user?.FindFirst("sub")?.Value, out var uid) ? uid : (Guid?)null;
            var userName = user?.FindFirst("name")?.Value;
            var trace = http?.TraceIdentifier;
            var now = time.GetUtcNow().UtcDateTime;

            // One line per kind of change in this save, so importing 300 rows is one line, not 300
            foreach (var group in changes.GroupBy(c => (c.Entity, c.Verb, c.TenantId)))
            {
                var items = group.ToList();
                var fieldNames = items.SelectMany(c => c.Fields).Distinct().ToList();
                var summary = items.Count == 1
                    ? $"{group.Key.Verb} {group.Key.Entity}"
                    : $"{group.Key.Verb} {items.Count} × {group.Key.Entity}";
                if (fieldNames.Count > 0) summary += $" ({string.Join(", ", fieldNames.Take(8))}{(fieldNames.Count > 8 ? ", …" : "")})";

                var ids = string.Join(", ", items.Take(5).Select(c => c.Id));
                activity.Write(new ActivityLog
                {
                    At = now,
                    TenantId = group.Key.TenantId,
                    UserId = userId,
                    UserName = userName ?? (http is null ? "(background job)" : null),
                    Category = ActivityCategory.Data,
                    Level = ActivityLevel.Info,
                    Summary = summary,
                    TraceId = trace,
                    Details = $"{group.Key.Entity} ids: {ids}{(items.Count > 5 ? $" and {items.Count - 5} more" : "")}"
                });
            }
        }
        catch
        {
            // see above
        }
    }
}
