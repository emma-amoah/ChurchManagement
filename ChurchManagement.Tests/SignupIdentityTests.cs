using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Services.Platform;
using Xunit;

namespace ChurchManagement.Tests;

public class SignupIdentityTests
{
    [Theory]
    [InlineData("0241234567")]
    [InlineData("024 123 4567")]
    [InlineData("+233 24-123-4567")]
    [InlineData("233241234567")]
    public void Ghana_numbers_are_stored_one_way(string entered) => Assert.Equal("0241234567", SignupIdentity.Phone(entered));

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("024123456")]
    [InlineData("02412345678")]
    [InlineData("0141234567")]
    [InlineData("+2348012345678")]
    [InlineData("024123456a")]
    public void Anything_else_is_refused(string entered) => Assert.Throws<BadRequestException>(() => SignupIdentity.Phone(entered));

    [Fact]
    public void A_branch_names_its_denomination_and_an_independent_church_has_none()
    {
        Assert.Equal(("Branch", "Church of Pentecost"), SignupIdentity.Structure("branch", " Church of Pentecost "));
        Assert.Equal(("Independent", (string?)null), SignupIdentity.Structure("Independent", "left over"));
        Assert.Throws<BadRequestException>(() => SignupIdentity.Structure("Branch", " "));
        Assert.Throws<BadRequestException>(() => SignupIdentity.Structure("", null));
    }

    [Fact]
    public void The_role_is_one_of_the_offered_ones()
    {
        Assert.Equal("Secretary", SignupIdentity.Role("secretary"));
        Assert.Throws<BadRequestException>(() => SignupIdentity.Role("Visitor"));
    }
}
