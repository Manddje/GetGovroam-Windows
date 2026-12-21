using Xunit;

namespace EduRoam.Connect.Tests;

public class BrowserLoginTests
{
    [Fact]
    public void A_login_in_the_browser_is_known_while_it_waits_for_the_user()
    {
        var changes = 0;
        void Count(object? sender, EventArgs e) => changes++;
        BrowserLogin.Changed += Count;
        try
        {
            var address = new Uri("https://organisation.example/oauth/authorize/?state=abc");

            BrowserLogin.Started(address, browserOpened: false);
            Assert.Equal(address, BrowserLogin.Address);
            Assert.True(BrowserLogin.BrowserFailed);

            BrowserLogin.Started(address, browserOpened: true);
            Assert.False(BrowserLogin.BrowserFailed);

            BrowserLogin.Ended();
            Assert.Null(BrowserLogin.Address);
            Assert.False(BrowserLogin.BrowserFailed);
            Assert.Equal(3, changes);
        }
        finally
        {
            BrowserLogin.Changed -= Count;
            BrowserLogin.Ended();
        }
    }
}
