using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Store;

using System.Net;

using Xunit;

namespace EduRoam.Connect.Tests;

public class RefreshStateTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0);

    [Theory]
    [InlineData(RefreshResponse.AccessDenied)]
    [InlineData(RefreshResponse.NewRootCaRequired)]
    public void A_refusal_needs_the_user_to_log_in_again(RefreshResponse response)
    {
        var state = new RefreshState().After(response, Now);

        Assert.True(state.NeedsLogin);
        Assert.Equal(1, state.Failures);
        Assert.Equal(Now, state.LastAttempt);
        Assert.Null(state.LastSuccess);
    }

    [Fact]
    public void A_server_that_cannot_be_reached_does_not_need_the_user()
    {
        var state = new RefreshState().After(RefreshResponse.Failed, Now).After(RefreshResponse.Failed, Now.AddHours(12));

        Assert.False(state.NeedsLogin);
        Assert.Equal(2, state.Failures);
        Assert.False(state.ShouldSkipAttempt(Now.AddHours(12).AddMinutes(1)));
    }

    [Fact]
    public void A_success_clears_what_went_wrong()
    {
        var state = new RefreshState().After(RefreshResponse.AccessDenied, Now).After(RefreshResponse.Success, Now.AddDays(1));

        Assert.False(state.NeedsLogin);
        Assert.Equal(0, state.Failures);
        Assert.Equal(Now.AddDays(1), state.LastSuccess);
    }

    [Theory]
    [InlineData(RefreshResponse.StillValid)]
    [InlineData(RefreshResponse.NotRefreshable)]
    public void An_attempt_with_nothing_to_do_changes_nothing(RefreshResponse response)
    {
        var denied = new RefreshState().After(RefreshResponse.AccessDenied, Now);

        Assert.Same(denied, denied.After(response, Now.AddDays(1)));
    }

    [Fact]
    public void A_refused_renewal_is_tried_again_after_a_day_not_at_every_run()
    {
        var state = new RefreshState().After(RefreshResponse.AccessDenied, Now);

        Assert.True(state.ShouldSkipAttempt(Now.AddHours(12)));
        Assert.False(state.ShouldSkipAttempt(Now.AddHours(24)));
        // A clock that was set back must not block the renewal
        Assert.False(state.ShouldSkipAttempt(Now.AddDays(-2)));
    }

    [Fact]
    public void The_user_is_told_once_a_day()
    {
        var state = new RefreshState().After(RefreshResponse.AccessDenied, Now);
        Assert.True(state.ShouldNotify(Now));

        state.LastNotified = Now;
        Assert.False(state.ShouldNotify(Now.AddHours(12)));
        Assert.True(state.ShouldNotify(Now.AddHours(24)));

        // Told before, and still told after a later refusal only once a day
        var later = state.After(RefreshResponse.AccessDenied, Now.AddHours(13));
        Assert.False(later.ShouldNotify(Now.AddHours(13)));
    }

    [Fact]
    public void Nobody_is_told_when_nothing_is_wrong()
    {
        Assert.False(new RefreshState().ShouldNotify(Now));
        Assert.False(new RefreshState().After(RefreshResponse.Failed, Now).ShouldNotify(Now));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.Forbidden, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    [InlineData(HttpStatusCode.BadGateway, false)]
    public void Only_a_refusal_of_the_server_is_final(HttpStatusCode status, bool refusal)
    {
        Assert.Equal(refusal, new HttpStatusException(status, "test").IsRefusal);
    }
}
