namespace ChurchManagement.Api.Models;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Pastor = "Pastor";
    public const string Treasurer = "Treasurer";
    public const string Member = "Member";

    public static readonly string[] All = [Admin, Pastor, Treasurer, Member];
}
