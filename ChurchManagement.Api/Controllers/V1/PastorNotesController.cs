using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// A pastor's private notepad. Pastor role only (Admin is deliberately not let in), and each pastor only ever
// sees their own notes: someone else's note is a 404.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/pastor-notes")]
[RequirePermission(Permissions.PastorNotesUse)]
[Produces("application/json")]
public class PastorNotesController(IPastorNoteService notes) : ControllerBase
{
    // Pinned first, then most recently edited. Without a body: open one note to read it.
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<PastorNoteSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PastorNoteSummaryDto>>> List([FromQuery] PastorNoteListQuery query, CancellationToken ct) =>
        Ok(await notes.ListAsync(query, ct));

    [HttpGet("tags")]
    [ProducesResponseType(typeof(List<PastorNoteTagDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<PastorNoteTagDto>>> Tags(CancellationToken ct) => Ok(await notes.TagsAsync(ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PastorNoteDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PastorNoteDto>> Get(Guid id, CancellationToken ct) => Ok(await notes.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType(typeof(PastorNoteDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreatePastorNoteRequest request, CancellationToken ct)
    {
        var created = await notes.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    // Used by autosave. A stale rowVersion is a 409 (the note changed in another window).
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(PastorNoteDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PastorNoteDto>> Update(Guid id, UpdatePastorNoteRequest request, CancellationToken ct) =>
        Ok(await notes.UpdateAsync(id, request, ct));

    [HttpPut("{id:guid}/pinned")]
    [ProducesResponseType(typeof(PastorNoteDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PastorNoteDto>> Pin(Guid id, PinPastorNoteRequest request, CancellationToken ct) =>
        Ok(await notes.SetPinnedAsync(id, request, ct));

    // Wipes the writing as well as removing the note
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await notes.DeleteAsync(id, ct);
        return NoContent();
    }
}
