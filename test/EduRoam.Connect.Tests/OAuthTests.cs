using System.Security.Cryptography;
using System.Text;
using System.Web;

using EduRoam.Connect.Exceptions;

using Xunit;

namespace EduRoam.Connect.Tests;

public class OAuthTests
{
    private static readonly Uri Endpoint = new("https://login.example.org/oauth/authorize/");

    private static (OAuth oauth, string state, string challenge) Start()
    {
        var oauth = new OAuth(Endpoint);
        var query = HttpUtility.ParseQueryString(oauth.CreateAuthUri().Query);
        return (oauth, query["state"]!, query["code_challenge"]!);
    }

    private static Uri Answer(OAuth oauth, string query) => new(oauth.RedirectUri, "?" + query);

    [Fact]
    public void AuthorizationRequestUsesPkceAndTheLoopbackRedirect()
    {
        var oauth = new OAuth(Endpoint);
        var uri = oauth.CreateAuthUri();
        var query = HttpUtility.ParseQueryString(uri.Query);

        Assert.Equal(Endpoint.Host, uri.Host);
        Assert.Equal(Uri.UriSchemeHttps, uri.Scheme);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(oauth.RedirectUri.ToString(), query["redirect_uri"]);
        Assert.False(string.IsNullOrEmpty(query["state"]));
        Assert.True(oauth.RedirectUri.IsLoopback);
    }

    [Fact]
    public void ChallengeIsTheHashOfTheVerifier()
    {
        var (oauth, state, challenge) = Start();

        var (code, verifier) = oauth.ParseAndExtractAuthorizationCode(Answer(oauth, $"code=abc&state={state}"));

        Assert.Equal("abc", code);
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier!));
        var expected = Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, challenge);
    }

    [Fact]
    public void EveryRequestHasItsOwnState()
    {
        var (_, first, _) = Start();
        var (_, second, _) = Start();

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void IPv4LoopbackCanBeUsed()
    {
        var oauth = new OAuth(Endpoint, "127.0.0.1");

        Assert.Equal("127.0.0.1", oauth.RedirectUri.Host);
    }

    [Fact]
    public void AnswerWithOurStateIsRecognised()
    {
        var (oauth, state, _) = Start();

        Assert.True(oauth.IsAnswerToAuthorizationRequest(Answer(oauth, $"code=abc&state={state}")));
    }

    [Fact]
    public void AnswerWithAnotherStateIsIgnored()
    {
        var (oauth, _, _) = Start();

        Assert.False(oauth.IsAnswerToAuthorizationRequest(Answer(oauth, "code=abc&state=somebody-else")));
        Assert.False(oauth.IsAnswerToAuthorizationRequest(Answer(oauth, "code=abc")));
    }

    [Fact]
    public void ErrorWithoutStateIsRecognised()
    {
        var (oauth, _, _) = Start();

        Assert.True(oauth.IsAnswerToAuthorizationRequest(Answer(oauth, "error=access_denied")));
    }

    [Fact]
    public void RejectionByTheUserIsReported()
    {
        var (oauth, state, _) = Start();

        Assert.Throws<EduroamAppUserException>(
            () => oauth.ParseAndExtractAuthorizationCode(Answer(oauth, $"error=access_denied&state={state}")));
    }

    [Fact]
    public void WrongStateIsRefused()
    {
        var (oauth, _, _) = Start();

        Assert.Throws<EduroamAppUserException>(
            () => oauth.ParseAndExtractAuthorizationCode(Answer(oauth, "code=abc&state=somebody-else")));
    }

    [Fact]
    public void MissingCodeIsRefused()
    {
        var (oauth, state, _) = Start();

        Assert.Throws<EduroamAppUserException>(
            () => oauth.ParseAndExtractAuthorizationCode(Answer(oauth, $"state={state}")));
    }
}
