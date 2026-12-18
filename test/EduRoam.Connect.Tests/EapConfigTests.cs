using System.Xml;

using EduRoam.Connect.Eap;

using Xunit;

namespace EduRoam.Connect.Tests;

public class EapConfigTests
{
    private static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    [Fact]
    public void CredentialsProfileAsksForUsernameAndPassword()
    {
        var config = EapConfig.FromXmlData(Read("template - credentials.eap-config"));

        var method = Assert.Single(config.AuthenticationMethods);
        Assert.Equal(EapType.PEAP, method.EapType);
        Assert.Equal(InnerAuthType.EAP_MSCHAPv2, method.InnerAuthType);
        Assert.Equal(new[] { "eduroam.eduroam.test" }, method.ServerNames);
        Assert.Single(method.ServerCertificateAuthorities);
        Assert.Equal(new[] { "eduroam" }, config.SSIDs);
        Assert.True(config.NeedsLoginCredentials);
        Assert.False(config.NeedsClientCertificate);
        Assert.Single(config.SupportedAuthenticationMethods);
    }

    [Theory]
    [InlineData("template - passphrase.eap-config")]
    [InlineData("template - clientcertificate and passphrase.eap-config")]
    public void CertificateProfileAsksForACertificate(string file)
    {
        var config = EapConfig.FromXmlData(Read(file));

        var method = Assert.Single(config.AuthenticationMethods);
        Assert.Equal(EapType.TLS, method.EapType);
        Assert.False(config.NeedsLoginCredentials);
        Assert.True(config.NeedsClientCertificate);
    }

    [Fact]
    public void TheOriginalXmlIsKept()
    {
        var xml = Read("template - credentials.eap-config");

        Assert.Equal(xml, EapConfig.FromXmlData(xml).RawOriginalEapConfigXmlData);
    }

    [Fact]
    public void BrokenXmlIsRefused()
    {
        Assert.ThrowsAny<XmlException>(() => EapConfig.FromXmlData(Read("dummy.eap-config")));
    }

    [Fact]
    public void ExternalEntitiesAreNotResolved()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE EAPIdentityProviderList [<!ENTITY secret SYSTEM "file:///etc/hostname">]>
            <EAPIdentityProviderList><EAPIdentityProvider ID="&secret;" /></EAPIdentityProviderList>
            """;

        Assert.ThrowsAny<XmlException>(() => EapConfig.FromXmlData(xml));
    }
}
