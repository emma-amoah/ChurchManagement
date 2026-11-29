namespace ChurchManagement.Api.Models.Entities;

// A pastor's private note (sermon outline, prayer list, ...). It belongs to the pastor who wrote it and is never
// readable by anyone else, Admin included: every query in PastorNoteService is filtered by OwnerUserId.
// It is stored as plain text in the database like everything else (not end-to-end encrypted).
public class PastorNote : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    // The sign-in account that wrote it (ApplicationUser.Id)
    public Guid OwnerUserId { get; set; }

    public string Title { get; set; } = string.Empty;

    // What the rich-text editor produced (HTML). Only the owner's editor ever reads it back.
    public string Body { get; set; } = string.Empty;

    // The same text without markup, kept for search and the word count. Always made by the server from Body.
    public string PlainText { get; set; } = string.Empty;

    // Lower-case tags written ",grace,faith," so one can be found with a plain contains (",grace,")
    public string Tags { get; set; } = ",";

    public bool IsPinned { get; set; }

    // The Sunday it is for, if it is a sermon
    public DateOnly? PreachOn { get; set; }

    public int WordCount { get; set; }
}
