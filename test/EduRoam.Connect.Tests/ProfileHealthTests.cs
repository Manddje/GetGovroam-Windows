using EduRoam.Connect.Tasks;

using Xunit;

namespace EduRoam.Connect.Tests;

public class ProfileHealthTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0);

    private static ProfileHealth Evaluate(bool configured = true, int? daysLeft = 60, bool needsLogin = false, bool? wifiProfileInstalled = true)
        => ProfileHealthRules.Evaluate(configured, daysLeft == null ? null : Now.AddDays(daysLeft.Value), Now, warnDays: 10, needsLogin, wifiProfileInstalled);

    [Fact]
    public void A_configured_network_with_a_valid_certificate_is_in_order()
    {
        Assert.Equal(ProfileHealth.Ok, Evaluate());
    }

    [Fact]
    public void A_configuration_without_a_certificate_is_in_order()
    {
        Assert.Equal(ProfileHealth.Ok, Evaluate(daysLeft: null));
    }

    [Fact]
    public void A_computer_without_a_WiFi_adapter_is_not_reported_as_broken()
    {
        Assert.Equal(ProfileHealth.Ok, Evaluate(wifiProfileInstalled: null));
    }

    [Fact]
    public void Not_configured_comes_before_everything_else()
    {
        Assert.Equal(ProfileHealth.NotConfigured, Evaluate(configured: false, daysLeft: -1, needsLogin: true, wifiProfileInstalled: false));
    }

    [Theory]
    [InlineData(11, ProfileHealth.Ok)]
    [InlineData(10, ProfileHealth.ExpiresSoon)]
    [InlineData(1, ProfileHealth.ExpiresSoon)]
    [InlineData(0, ProfileHealth.Expired)]
    [InlineData(-5, ProfileHealth.Expired)]
    public void The_certificate_expires(int daysLeft, ProfileHealth expected)
    {
        Assert.Equal(expected, Evaluate(daysLeft: daysLeft));
    }

    [Fact]
    public void What_stops_the_network_now_comes_before_what_stops_it_later()
    {
        Assert.Equal(ProfileHealth.Expired, Evaluate(daysLeft: -1, needsLogin: true, wifiProfileInstalled: false));
        Assert.Equal(ProfileHealth.WifiProfileMissing, Evaluate(daysLeft: 5, needsLogin: true, wifiProfileInstalled: false));
        Assert.Equal(ProfileHealth.NeedsLogin, Evaluate(daysLeft: 5, needsLogin: true));
    }

    [Fact]
    public void The_exit_codes_do_not_change()
    {
        // Scripts of administrators depend on these numbers
        Assert.Equal(0, (int)ProfileHealth.Ok);
        Assert.Equal(10, (int)ProfileHealth.NotConfigured);
        Assert.Equal(11, (int)ProfileHealth.ExpiresSoon);
        Assert.Equal(12, (int)ProfileHealth.Expired);
        Assert.Equal(13, (int)ProfileHealth.NeedsLogin);
        Assert.Equal(14, (int)ProfileHealth.WifiProfileMissing);
    }
}
