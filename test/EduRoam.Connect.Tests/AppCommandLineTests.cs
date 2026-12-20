using App.Settings;

using Xunit;

namespace EduRoam.Connect.Tests;

public class AppCommandLineTests
{
    private static AppCommandLine Parse(params string[] args) => AppCommandLine.Parse(args);

    [Fact]
    public void Without_arguments_the_window_is_shown()
    {
        var result = Parse();

        Assert.Null(result.Action);
        Assert.Null(result.EapConfigFile);
    }

    [Fact]
    public void A_click_on_a_notification_shows_the_window()
    {
        Assert.Null(Parse("-ToastActivated", "-Embedding").Action);
    }

    [Fact]
    public void A_file_is_opened_in_the_window()
    {
        var result = Parse(@"C:\Users\someone\Downloads\organisation.eap-config");

        Assert.Null(result.Action);
        Assert.Equal(@"C:\Users\someone\Downloads\organisation.eap-config", result.EapConfigFile);
    }

    [Theory]
    [InlineData("/install")]
    [InlineData("/uninstall")]
    [InlineData("/certificate-notify")]
    [InlineData("/close")]
    [InlineData("/refresh")]
    [InlineData("/cleanup")]
    [InlineData("/autoconfigure")]
    [InlineData("/autostart")]
    [InlineData("/diagnostics")]
    [InlineData("/status")]
    [InlineData("/help")]
    public void Every_command_is_recognised(string command)
    {
        Assert.Equal(command, Parse(command).Action);
        Assert.Equal(command, Parse(command.ToUpperInvariant()).Action);
    }

    [Theory]
    [InlineData("/check-certificate", AppCommandLine.CertificateNotify, false)]
    [InlineData("/background", AppCommandLine.Close, false)]
    [InlineData("/force-refresh", AppCommandLine.Refresh, true)]
    [InlineData("/refresh-force", AppCommandLine.Refresh, true)]
    public void The_names_of_older_versions_keep_working(string argument, string action, bool force)
    {
        var result = Parse(argument);

        Assert.Equal(action, result.Action);
        Assert.Equal(force, result.Force);
    }

    [Theory]
    [InlineData("/?")]
    [InlineData("/unknown")]
    [InlineData("-unknown")]
    [InlineData("/silent")]
    [InlineData("/force")]
    public void Anything_that_cannot_be_done_shows_the_help(string argument)
    {
        Assert.Equal(AppCommandLine.Help, Parse(argument).Action);
    }

    [Fact]
    public void Two_commands_show_the_help()
    {
        Assert.Equal(AppCommandLine.Help, Parse("/refresh", "/uninstall").Action);
        Assert.Equal(AppCommandLine.Help, Parse("/status", "/diagnostics").Action);
    }

    [Theory]
    [InlineData("/refresh")]
    [InlineData("/certificate-notify")]
    [InlineData("/cleanup")]
    [InlineData("/diagnostics")]
    public void Force_is_accepted_where_it_means_something(string command)
    {
        var result = Parse(command, "/force");

        Assert.Equal(command, result.Action);
        Assert.True(result.Force);
    }

    [Theory]
    [InlineData("/install")]
    [InlineData("/uninstall")]
    [InlineData("/autoconfigure")]
    [InlineData("/autostart")]
    [InlineData("/status")]
    public void Force_is_refused_where_it_means_nothing(string command)
    {
        Assert.Equal(AppCommandLine.Help, Parse(command, "/force").Action);
        Assert.Equal(AppCommandLine.Help, Parse("/force", command).Action);
    }

    [Fact]
    public void Silent_and_verbose_are_remembered()
    {
        Assert.Null(Parse("/uninstall").Verbose);
        Assert.False(Parse("/uninstall", "/silent").Verbose);
        Assert.True(Parse("/verbose", "/uninstall").Verbose);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/diagnostics")]
    public void A_file_to_write_can_follow_the_command(string command)
    {
        var result = Parse(command, @"C:\Temp\result.out");

        Assert.Equal(command, result.Action);
        Assert.Equal(@"C:\Temp\result.out", result.Path);
        Assert.Null(result.EapConfigFile);
    }

    [Fact]
    public void An_option_after_the_command_is_not_taken_for_the_file()
    {
        var result = Parse("/diagnostics", "/silent");

        Assert.Equal(AppCommandLine.Diagnostics, result.Action);
        Assert.Null(result.Path);
        Assert.False(result.Verbose);
    }

    [Fact]
    public void A_file_after_a_command_that_takes_none_shows_the_help()
    {
        Assert.Equal(AppCommandLine.Help, Parse("/refresh", @"C:\Temp\result.out").Action);
    }

    [Theory]
    [InlineData(true, "/install")]
    [InlineData(true, "/uninstall", "/silent")]
    [InlineData(false)]
    [InlineData(false, "/refresh", "/silent")]
    [InlineData(false, "/status")]
    [InlineData(false, "/autostart")]
    [InlineData(false, @"C:\Users\someone\Downloads\organisation.eap-config")]
    public void Only_its_own_installation_keeps_the_application_of_the_user_from_handing_over(bool expected, params string[] arguments)
    {
        Assert.Equal(expected, AppCommandLine.Parse(arguments).IsForUserInstallation);
    }
}
