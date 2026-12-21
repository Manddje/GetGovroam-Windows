using EduRoam.Connect.Store;
using EduRoam.Connect.Tasks;
using EduRoam.Localization;

using Xunit;

namespace EduRoam.Connect.Tests;

public class StatusTests
{
    private static IdentityProviderInfo Identity(DateTime notAfter)
        => new("Organisation", "", "", "", "org", "profile", isOauth: true, notBefore: null, notAfter: notAfter, eapTypeSsid: null, eapTypeHs2: null, eapConfigXml: null);

    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    [InlineData(-100000)]
    public void No_time_is_left_when_the_end_date_has_passed(int minutes)
    {
        Assert.Equal("", Status.FormatTimeLeft(TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void Time_left_is_told_in_whole_days_hours_or_minutes()
    {
        Assert.Equal(string.Format(Resources.DaysLeft, "30"), Status.FormatTimeLeft(TimeSpan.FromDays(30.9)));
        Assert.Equal(string.Format(Resources.DaysLeft, "2"), Status.FormatTimeLeft(TimeSpan.FromDays(2)));
        Assert.Equal(string.Format(Resources.HoursLeft, "29"), Status.FormatTimeLeft(new TimeSpan(1, 5, 30, 0)));
        Assert.Equal(string.Format(Resources.HoursLeft, "2"), Status.FormatTimeLeft(TimeSpan.FromHours(2)));
        Assert.Equal(string.Format(Resources.MinutesLeft, "119"), Status.FormatTimeLeft(TimeSpan.FromMinutes(119.5)));
        Assert.Equal(string.Format(Resources.MinutesLeft, "0"), Status.FormatTimeLeft(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public void An_expired_account_is_called_expired()
    {
        var status = new Status { Identity = Identity(DateTime.Now.AddMinutes(-7)) };

        Assert.True(status.IsExpired);
        Assert.Equal("", status.TimeLeft);
        Assert.Equal(Resources.AccountExpired, status.ValidityText);
    }

    [Fact]
    public void A_valid_account_tells_how_long_it_is_valid()
    {
        var status = new Status { Identity = Identity(DateTime.Now.AddDays(10).AddHours(1)) };

        Assert.False(status.IsExpired);
        Assert.Equal($"{Resources.LabelAccountValidFor}: {string.Format(Resources.DaysLeft, "10")}", status.ValidityText);
    }

    [Fact]
    public void An_account_without_end_date_says_nothing_about_its_validity()
    {
        var status = new Status();

        Assert.False(status.IsExpired);
        Assert.Equal("", status.ValidityText);
    }
}
