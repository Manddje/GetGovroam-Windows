using EduRoam.Connect.Update;

using Xunit;

namespace EduRoam.Connect.Tests;

public class UpdateSourceTests
{
    private const string Website = "https://getgovroam.nl";
    private const string GitHub = "https://github.com/Manddje/getgovroam-windows/releases/latest/download";

    private static UpdateSource Resolve(string? setting = null, string? customUrl = null, bool disabled = false, string? gitHub = GitHub, string architecture = "amd64")
        => UpdateSource.Resolve(setting, customUrl, disabled, Website, gitHub, "getgovroam", architecture);

    [Fact]
    public void Without_a_setting_the_releases_on_GitHub_are_used()
    {
        var source = Resolve();

        Assert.Equal(UpdateSourceKind.GitHub, source.Kind);
        Assert.Equal(GitHub + "/getgovroam-update-amd64.json", source.UpdateUrl?.ToString());
    }

    [Fact]
    public void Without_a_setting_an_application_without_releases_on_GitHub_uses_its_website()
    {
        var source = Resolve(gitHub: null, architecture: "arm64");

        Assert.Equal(UpdateSourceKind.Website, source.Kind);
        Assert.Equal(Website + "/windows/arm64/update.json", source.UpdateUrl?.ToString());
    }

    [Theory]
    [InlineData("website", UpdateSourceKind.Website, "https://getgovroam.nl/windows/amd64/update.json")]
    [InlineData(" GitHub ", UpdateSourceKind.GitHub, "https://github.com/Manddje/getgovroam-windows/releases/latest/download/getgovroam-update-amd64.json")]
    [InlineData("off", UpdateSourceKind.Off, null)]
    public void The_administrator_chooses_the_source(string setting, UpdateSourceKind kind, string? url)
    {
        var source = Resolve(setting);

        Assert.Equal(kind, source.Kind);
        Assert.Equal(url, source.UpdateUrl?.ToString());
    }

    [Theory]
    [InlineData("https://updates.example.org/apps", "https://updates.example.org/apps/windows/amd64/update.json")]
    [InlineData("https://updates.example.org/", "https://updates.example.org/windows/amd64/update.json")]
    public void An_own_address_has_the_layout_of_the_update_server(string customUrl, string url)
    {
        var source = Resolve("custom", customUrl);

        Assert.Equal(UpdateSourceKind.Custom, source.Kind);
        Assert.Equal(url, source.UpdateUrl?.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://updates.example.org")]
    [InlineData("\\\\server\\share")]
    [InlineData("file:///C:/updates")]
    [InlineData("updates.example.org")]
    public void An_own_address_that_is_not_https_turns_updates_off(string? customUrl)
    {
        var source = Resolve("custom", customUrl);

        Assert.Equal(UpdateSourceKind.Off, source.Kind);
        Assert.Null(source.UpdateUrl);
    }

    [Fact]
    public void An_own_address_is_ignored_for_another_source()
    {
        var source = Resolve("website", "https://updates.example.org");

        Assert.Equal(Website + "/windows/amd64/update.json", source.UpdateUrl?.ToString());
    }

    [Fact]
    public void An_unknown_value_turns_updates_off_instead_of_using_another_source()
    {
        var source = Resolve("githb");

        Assert.Equal(UpdateSourceKind.Off, source.Kind);
        Assert.Contains("githb", source.Description);
    }

    [Fact]
    public void GitHub_for_an_application_without_releases_there_turns_updates_off()
    {
        Assert.Equal(UpdateSourceKind.Off, Resolve("github", gitHub: null).Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("website")]
    [InlineData("custom")]
    public void Turning_updates_off_wins_from_the_source(string? setting)
    {
        Assert.Equal(UpdateSourceKind.Off, Resolve(setting, "https://updates.example.org", disabled: true).Kind);
    }
}
