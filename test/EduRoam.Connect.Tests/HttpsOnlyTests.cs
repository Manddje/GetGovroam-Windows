using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Identity;

using Xunit;

namespace EduRoam.Connect.Tests;

/// <summary>
/// Tokens and profiles are never sent to or fetched from an address that is not https
/// </summary>
public class HttpsOnlyTests
{
    [WindowsTheory]
    [InlineData("http://example.org/token")]
    [InlineData("ftp://example.org/token")]
    [InlineData("file:///c:/token")]
    public async Task TokenRequestToAnInsecureAddressIsRefused(string url)
    {
        var data = new[] { new KeyValuePair<string, string?>("refresh_token", "secret") };

        var exception = await Assert.ThrowsAsync<EduroamAppUserException>(
            () => IdentityProviderDownloader.Instance.PostForm(new Uri(url), data));

        Assert.DoesNotContain("secret", exception.Message);
    }
}
