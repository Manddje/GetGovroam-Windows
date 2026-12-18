using EduRoam.Connect.Eap;

using Xunit;

namespace EduRoam.Connect.Tests;

/// <summary>
/// A Wi-Fi profile must always verify the server it connects to
/// </summary>
public class ProfileXmlTests
{
    private static AuthenticationMethod Method()
    {
        var xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "template - credentials.eap-config"));
        return EapConfig.FromXmlData(xml).AuthenticationMethods.Single();
    }

    [WindowsFact]
    public void ProfileIsCreatedForACompleteMethod()
    {
        var (name, profile) = ProfileXml.CreateSSIDProfileXml(Method(), "eduroam");

        Assert.Equal("eduroam", name);
        Assert.Contains("eduroam.eduroam.test", profile);
    }

    [Fact]
    public void ProfileWithoutServerNameIsRefused()
    {
        var method = Method();
        method.ServerNames.Clear();

        Assert.Throws<ArgumentException>(() => ProfileXml.CreateSSIDProfileXml(method, "eduroam"));
    }

    [Fact]
    public void ProfileWithoutCertificateAuthorityIsRefused()
    {
        var method = Method();
        method.ServerCertificateAuthorities.Clear();

        Assert.Throws<ArgumentException>(() => ProfileXml.CreateSSIDProfileXml(method, "eduroam"));
    }

    [Fact]
    public void ProfileForAnotherNetworkIsRefused()
    {
        Assert.Throws<ArgumentException>(() => ProfileXml.CreateSSIDProfileXml(Method(), "another-network"));
    }
}
