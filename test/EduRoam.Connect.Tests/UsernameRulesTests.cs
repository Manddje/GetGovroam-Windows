using EduRoam.Connect.Identity;

using Xunit;

namespace EduRoam.Connect.Tests;

public class UsernameRulesTests
{
    [Theory]
    [InlineData("user@example.org", "example.org", false)]
    [InlineData("user@example.org", "example.org", true)]
    [InlineData("user@sub.example.org", "example.org", false)]
    public void ValidUsernameBreaksNoRules(string username, string realm, bool noSubDomain)
    {
        Assert.Empty(IdentityProviderParser.GetRulesBrokenOnUsername(username, realm, noSubDomain));
    }

    [Theory]
    [InlineData("user", "example.org", false)]
    [InlineData("user@other.org", "example.org", false)]
    [InlineData("user@sub.example.org", "example.org", true)]
    [InlineData("user@evilexample.org", "example.org", false)]
    public void InvalidUsernameBreaksARule(string username, string realm, bool noSubDomain)
    {
        Assert.NotEmpty(IdentityProviderParser.GetRulesBrokenOnUsername(username, realm, noSubDomain));
    }
}
