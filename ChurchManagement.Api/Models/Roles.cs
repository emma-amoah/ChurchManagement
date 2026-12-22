namespace ChurchManagement.Api.Models;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Pastor = "Pastor";
    public const string Treasurer = "Treasurer";
    public const string Secretary = "Secretary";
    public const string Member = "Member";

    /// <summary>The Overseer platform account. Deliberately not in <see cref="All"/>, so church administrators can never assign it.</summary>
    public const string SuperAdmin = "SuperAdmin";

    public static readonly string[] All = [Admin, Pastor, Treasurer, Secretary, Member];
}
