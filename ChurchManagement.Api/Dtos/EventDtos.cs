using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Api.Dtos;

public class EventDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public string? Description { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class EventWriteModel
{
    [Required, StringLength(150, MinimumLength = 2)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public DateOnly? Date { get; set; }

    [StringLength(2000)]
    public string? Description { get; set; }
}

public class CreateEventRequest : EventWriteModel;

public class UpdateEventRequest : EventWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class EventListQuery : PagedQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}
