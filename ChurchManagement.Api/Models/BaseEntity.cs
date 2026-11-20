using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Models;

// Anything that is never physically deleted
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAt { get; set; }
    Guid? DeletedBy { get; set; }
}

// A row that belongs to exactly one church. AppDbContext hides other churches' rows from every query
// and stamps TenantId on every new row, so no service has to remember either.
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

// Base for every business entity. Audit fields and soft-delete fields are filled
// by AppDbContext.SaveChanges, never by the client. RowVersion gives optimistic concurrency.
public abstract class BaseEntity : ISoftDeletable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];
}
