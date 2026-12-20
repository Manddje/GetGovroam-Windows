using Xunit;

namespace EduRoam.Connect.Tests;

public class RedactionTests
{
    [Fact]
    public void The_key_of_a_network_is_removed()
    {
        var xml = "<WLANProfile><name>home</name><MSM><security><sharedKey><keyType>passPhrase</keyType>"
            + "<protected>false</protected><keyMaterial>correct horse</keyMaterial></sharedKey></security></MSM></WLANProfile>";

        var redacted = Redaction.WlanProfile(xml);

        Assert.DoesNotContain("correct horse", redacted);
        Assert.Contains("<keyMaterial>(removed)</keyMaterial>", redacted);
        Assert.Contains("<name>home</name>", redacted);
    }

    [Fact]
    public void Passwords_are_removed_also_with_a_prefix_and_over_more_lines()
    {
        var xml = "<eap:Credentials>\n<eap:Username>user@example.org</eap:Username>\n<eap:Password xml:space=\"preserve\">s3cret\nline</eap:Password>\n</eap:Credentials>";

        var redacted = Redaction.WlanProfile(xml);

        Assert.DoesNotContain("s3cret", redacted);
        Assert.Contains("<eap:Password>(removed)</eap:Password>", redacted);
        Assert.Contains("user@example.org", redacted);
    }

    [Fact]
    public void A_profile_without_secrets_is_not_changed()
    {
        var xml = "<WLANProfile><name>govroam</name><SSIDConfig><SSID><name>govroam</name></SSID></SSIDConfig></WLANProfile>";

        Assert.Equal(xml, Redaction.WlanProfile(xml));
    }

    [Fact]
    public void Nothing_gives_an_empty_text()
    {
        Assert.Equal(string.Empty, Redaction.WlanProfile(null));
    }
}
