using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Api.Dtos;

public class PastorNoteDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
    public bool IsPinned { get; set; }
    public DateOnly? PreachOn { get; set; }
    public int WordCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

// The list leaves out the body: a few lines of the text are enough to recognise a note
public class PastorNoteSummaryDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Snippet { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
    public bool IsPinned { get; set; }
    public DateOnly? PreachOn { get; set; }
    public int WordCount { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class PastorNoteTagDto
{
    public string Tag { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class PastorNoteListQuery : PagedQuery
{
    [StringLength(100)]
    public string? Search { get; set; }

    [StringLength(30)]
    public string? Tag { get; set; }
}

public abstract class PastorNoteWriteModel
{
    // An empty title is allowed while typing; it is saved as "Untitled"
    [StringLength(200)]
    public string? Title { get; set; }

    [MaxLength(300_000)]
    public string Body { get; set; } = string.Empty;

    public List<string>? Tags { get; set; }
    public bool IsPinned { get; set; }
    public DateOnly? PreachOn { get; set; }
}

public class CreatePastorNoteRequest : PastorNoteWriteModel;

public class UpdatePastorNoteRequest : PastorNoteWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class PinPastorNoteRequest
{
    public bool IsPinned { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}
