using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ChurchManagement.Tests;

// The notepad is private to each pastor: not even an Admin, nor another pastor, can see it.
public class PastorNoteRulesTests
{
    [Fact]
    public void Only_the_Pastor_role_may_use_the_notepad_and_Admin_is_not_let_in()
    {
        var options = new AuthorizationOptions();
        Policies.Register(options);

        var policy = options.GetPolicy(Policies.PastorOnly);
        Assert.NotNull(policy);
        var roles = Assert.Single(policy!.Requirements.OfType<Microsoft.AspNetCore.Authorization.Infrastructure.RolesAuthorizationRequirement>()).AllowedRoles;
        Assert.Equal(new[] { Roles.Pastor }, roles.ToArray());
    }

    [Fact]
    public void The_notes_controller_is_locked_to_that_policy()
    {
        var attribute = typeof(ChurchManagement.Api.Controllers.V1.PastorNotesController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();
        Assert.Equal(Policies.PastorOnly, attribute.Policy);
    }

    [Fact]
    public void Html_becomes_plain_text_and_words_are_counted()
    {
        var plain = NoteText.ToPlain("<h1>Grace</h1><p>For by grace &amp; faith</p><ul><li>one</li><li>two</li></ul>");
        Assert.Equal("Grace\nFor by grace & faith\none\ntwo", plain);
        Assert.Equal(8, NoteText.CountWords(plain));
    }

    [Fact]
    public void Tags_are_cleaned_lower_cased_and_limited()
    {
        var tags = NoteText.CleanTags(new[] { " Faith, GRACE ", "faith", "", new string('x', 80) });
        Assert.Equal(new[] { "faith grace", "faith", new string('x', NoteText.MaxTagLength) }, tags.ToArray());
        Assert.Equal(",faith grace,faith,", NoteText.PackTags(new[] { "faith grace", "faith" }));
        Assert.Equal(",", NoteText.PackTags(Array.Empty<string>()));
        Assert.Empty(NoteText.UnpackTags(","));
        Assert.Equal(NoteText.MaxTags, NoteText.CleanTags(Enumerable.Range(0, 30).Select(i => "t" + i)).Count);
    }
}

public class PastorNoteTests(SqlServerFixture fx) : IClassFixture<SqlServerFixture>
{
    private sealed class FakeUser(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public string? IpAddress => null;
        public bool IsInRole(string role) => role == Roles.Pastor;
    }

    private void NeedDatabase() => Skip.IfNot(fx.Available, "Set TEST_SQL_CONNECTION to run the database tests.");

    private PastorNoteService As(Guid user) => new(fx.Db(fx.ChurchA), new FakeUser(user));

    private static CreatePastorNoteRequest Note(string title, string html = "<p>text</p>", params string[] tags) =>
        new() { Title = title, Body = html, Tags = tags.ToList() };

    private static readonly PastorNoteListQuery All = new() { PageSize = 100 };

    [SkippableFact]
    public async Task A_pastor_sees_only_their_own_notes()
    {
        NeedDatabase();
        var ann = Guid.NewGuid();
        var ben = Guid.NewGuid();
        var mine = await As(ann).CreateAsync(Note("Ann sermon"), CancellationToken.None);
        await As(ben).CreateAsync(Note("Ben sermon"), CancellationToken.None);

        var list = await As(ann).ListAsync(All, CancellationToken.None);
        Assert.Contains(list.Items, n => n.Id == mine.Id);
        Assert.DoesNotContain(list.Items, n => n.Title == "Ben sermon");
        Assert.Single((await As(ben).ListAsync(All, CancellationToken.None)).Items);
    }

    [SkippableFact]
    public async Task Another_account_cannot_read_change_pin_or_delete_a_note_it_looks_like_it_does_not_exist()
    {
        NeedDatabase();
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var n = await As(owner).CreateAsync(Note("Private", "<p>secret</p>"), CancellationToken.None);
        var intruder = As(other);

        await Assert.ThrowsAsync<NotFoundException>(() => intruder.GetAsync(n.Id, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            intruder.UpdateAsync(n.Id, new UpdatePastorNoteRequest { Title = "x", Body = "y", RowVersion = n.RowVersion }, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            intruder.SetPinnedAsync(n.Id, new PinPastorNoteRequest { IsPinned = true, RowVersion = n.RowVersion }, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => intruder.DeleteAsync(n.Id, CancellationToken.None));

        // and it is untouched
        var still = await As(owner).GetAsync(n.Id, CancellationToken.None);
        Assert.Equal("<p>secret</p>", still.Body);
    }

    [SkippableFact]
    public async Task Search_tag_filter_and_pinning_work_on_the_owners_notes()
    {
        NeedDatabase();
        var me = Guid.NewGuid();
        var svc = As(me);
        var a = await svc.CreateAsync(Note("Grace alone", "<p>Saved by grace through faith</p>", "Grace", "Sunday"), CancellationToken.None);
        var b = await svc.CreateAsync(Note("Prayer list", "<p>Pray for the sick</p>", "prayer"), CancellationToken.None);

        var found = await svc.ListAsync(new PastorNoteListQuery { Search = "FAITH grace" }, CancellationToken.None);
        Assert.Equal(new[] { a.Id }, found.Items.Select(n => n.Id).ToArray());
        Assert.Contains("faith", found.Items[0].Snippet);

        var byTag = await svc.ListAsync(new PastorNoteListQuery { Tag = "Prayer" }, CancellationToken.None);
        Assert.Equal(new[] { b.Id }, byTag.Items.Select(n => n.Id).ToArray());

        var tags = await svc.TagsAsync(CancellationToken.None);
        Assert.Contains(tags, t => t.Tag == "grace" && t.Count == 1);

        await svc.SetPinnedAsync(a.Id, new PinPastorNoteRequest { IsPinned = true, RowVersion = a.RowVersion }, CancellationToken.None);
        var ordered = await svc.ListAsync(All, CancellationToken.None);
        Assert.Equal(a.Id, ordered.Items[0].Id); // pinned first
    }

    [SkippableFact]
    public async Task Saving_makes_the_plain_text_and_word_count_and_a_stale_save_is_refused()
    {
        NeedDatabase();
        var svc = As(Guid.NewGuid());
        var n = await svc.CreateAsync(Note("", "<p>one two three</p>"), CancellationToken.None);
        Assert.Equal("Untitled", n.Title);
        Assert.Equal(3, n.WordCount);

        var saved = await svc.UpdateAsync(n.Id, new UpdatePastorNoteRequest { Title = "Three", Body = "<p>one two three four</p>", RowVersion = n.RowVersion }, CancellationToken.None);
        Assert.Equal(4, saved.WordCount);
        Assert.NotEqual(n.RowVersion, saved.RowVersion);

        // the old row version (another window's copy) must not overwrite the newer save
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            svc.UpdateAsync(n.Id, new UpdatePastorNoteRequest { Title = "Old", Body = "<p>old</p>", RowVersion = n.RowVersion }, CancellationToken.None));
    }

    [SkippableFact]
    public async Task Deleting_a_note_wipes_the_writing_as_well_as_hiding_it()
    {
        NeedDatabase();
        var me = Guid.NewGuid();
        var n = await As(me).CreateAsync(Note("To go", "<p>very private words</p>", "gone"), CancellationToken.None);

        await As(me).DeleteAsync(n.Id, CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundException>(() => As(me).GetAsync(n.Id, CancellationToken.None));
        await using var db = fx.Db(fx.ChurchA);
        var row = await db.PastorNotes.IgnoreQueryFilters().SingleAsync(x => x.Id == n.Id);
        Assert.True(row.IsDeleted);
        Assert.Equal(string.Empty, row.Body);
        Assert.Equal(string.Empty, row.PlainText);
        Assert.DoesNotContain("private", row.Title);
    }
}
