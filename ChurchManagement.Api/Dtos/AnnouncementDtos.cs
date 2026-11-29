using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Api.Dtos;

public class AnnouncementDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    // True once the last day has passed (only staff ever see these)
    public bool IsExpired { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class AnnouncementWriteModel
{
    [Required, StringLength(150, MinimumLength = 2)]
    public string Title { get; set; } = string.Empty;

    [Required, StringLength(4000, MinimumLength = 2)]
    public string Body { get; set; } = string.Empty;

    public bool IsPinned { get; set; }

    public DateOnly? ExpiresOn { get; set; }
}

public class CreateAnnouncementRequest : AnnouncementWriteModel;

public class UpdateAnnouncementRequest : AnnouncementWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class AnnouncementListQuery : PagedQuery
{
    // Admin and Pastor only: also list the ones that have expired, so they can be edited or removed
    public bool IncludeExpired { get; set; }
}
