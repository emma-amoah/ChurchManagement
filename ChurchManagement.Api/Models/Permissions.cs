namespace ChurchManagement.Api.Models;

// Everything a person in a church can be allowed to do. A church builds its roles out of these.
// The list is fixed in code: a role can only hold keys that exist here.
public static class Permissions
{
    public const string MembersView = "members.view";
    public const string MembersEdit = "members.edit";
    public const string MembersAdmin = "members.admin";
    public const string MembersLookup = "members.lookup";
    public const string HouseholdsManage = "households.manage";
    public const string AttendanceManage = "attendance.manage";
    public const string EventsManage = "events.manage";
    public const string AnnouncementsManage = "announcements.manage";
    public const string MinistriesManage = "ministries.manage";
    public const string GivingManage = "giving.manage";
    public const string GivingReopen = "giving.reopen";
    public const string ReportsView = "reports.view";
    public const string ReportsAttendance = "reports.attendance";
    public const string SmsSend = "sms.send";
    public const string UsersManage = "users.manage";
    public const string RolesManage = "roles.manage";
    public const string ChurchProfile = "church.profile";
    public const string PastorNotesUse = "pastornotes.use";

    public sealed record Info(string Key, string Group, string Label, string Description);

    // In the order a screen should show them
    public static readonly IReadOnlyList<Info> Catalogue =
    [
        new(MembersView, "People", "See the member list", "Open the member list and a member's full record, including photo."),
        new(MembersEdit, "People", "Add and edit members", "Add members, change their details and photos, and remove them."),
        new(MembersAdmin, "People", "Restore members and link sign-ins", "Bring back a removed member and connect a member to a sign-in account."),
        new(MembersLookup, "People", "Find a member by name", "Search for a member when recording something, without seeing the full member list."),
        new(HouseholdsManage, "People", "Manage households", "Create households and choose who belongs to them."),
        new(AttendanceManage, "Church life", "Take attendance", "Create gatherings and record who attended."),
        new(EventsManage, "Church life", "Manage events", "Add, change and remove events on the calendar."),
        new(AnnouncementsManage, "Church life", "Post announcements", "Write, change and remove announcements."),
        new(MinistriesManage, "Church life", "Manage ministries and groups", "Create ministries and groups, and manage their members and leaders."),
        new(GivingManage, "Money", "Record and confirm giving", "Giving batches, records and types, and confirming or rejecting mobile money gifts."),
        new(GivingReopen, "Money", "Reopen closed giving batches", "Reopen a closed batch and take a batch back out of the bank."),
        new(ReportsView, "Reports", "See the dashboard and giving reports", "The dashboard, giving summaries, timelines and trends."),
        new(ReportsAttendance, "Reports", "See attendance reports", "Attendance summaries."),
        new(SmsSend, "Messages", "Send text messages", "Send texts to members and see text credit and history."),
        new(ChurchProfile, "Church settings", "Edit the church profile", "Change the church's name, details and logo."),
        new(UsersManage, "Access", "Manage sign-in accounts", "Create accounts, change their role and switch them on or off."),
        new(RolesManage, "Access", "Manage roles", "Create roles and choose what each one can do."),
        new(PastorNotesUse, "Pastoral care", "Keep private pastoral notes", "Write and read your own private notes. Notes are only ever visible to their author."),
    ];

    public static readonly IReadOnlySet<string> Keys = Catalogue.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

    // The four roles every church starts with, and what each can do. These match what the fixed roles could do before roles became editable.
    public static IReadOnlyList<string> DefaultsFor(string systemRole) => systemRole switch
    {
        Roles.Admin => Catalogue.Select(p => p.Key).Where(k => k != PastorNotesUse).ToList(), // pastoral notes are private to pastors
        Roles.Pastor =>
        [
            MembersView, MembersEdit, MembersLookup, HouseholdsManage, AttendanceManage, EventsManage,
            AnnouncementsManage, MinistriesManage, ReportsView, ReportsAttendance, ChurchProfile, PastorNotesUse
        ],
        Roles.Treasurer => [MembersLookup, GivingManage, ReportsView],
        // Keeps the church's records and notices; no money, no accounts, no private pastoral notes
        Roles.Secretary =>
        [
            MembersView, MembersEdit, MembersLookup, HouseholdsManage, AttendanceManage, EventsManage,
            AnnouncementsManage, MinistriesManage, ReportsAttendance, SmsSend
        ],
        _ => []
    };

    // Keeps only known keys, once each, in catalogue order. Stored as a comma-separated list.
    public static string Join(IEnumerable<string> keys)
    {
        var wanted = keys.ToHashSet(StringComparer.Ordinal);
        return string.Join(',', Catalogue.Select(p => p.Key).Where(wanted.Contains));
    }

    public static IReadOnlyList<string> Split(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? [] : stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
