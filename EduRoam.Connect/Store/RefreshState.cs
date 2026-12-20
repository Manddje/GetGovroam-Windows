using System;

namespace EduRoam.Connect.Store
{
    /// <summary>
    /// What happened the last times the client certificate was renewed without the user.
    /// Kept so the user is told once, and not twice a day, that logging in again is needed,
    /// and so an administrator can see it in the status and the diagnostics.
    /// </summary>
    public sealed class RefreshState
    {
        /// <summary>
        /// How often the user is reminded to log in again, and how often a refused renewal is tried again
        /// </summary>
        public static readonly TimeSpan RepeatInterval = TimeSpan.FromHours(20);

        public DateTime? LastAttempt { get; set; }

        public DateTime? LastSuccess { get; set; }

        /// <summary>
        /// The name of the <see cref="RefreshResponse"/> of the last attempt that contacted the server
        /// </summary>
        public string? LastResult { get; set; }

        /// <summary>
        /// The number of attempts in a row that did not renew the certificate
        /// </summary>
        public int Failures { get; set; }

        /// <summary>
        /// When the user was last told to log in again
        /// </summary>
        public DateTime? LastNotified { get; set; }

        /// <summary>
        /// Renewing is only possible after the user has logged in again:
        /// the server refuses the stored login, or wants a root certificate that the user has to accept
        /// </summary>
        public bool NeedsLogin =>
            this.LastResult == nameof(RefreshResponse.AccessDenied)
            || this.LastResult == nameof(RefreshResponse.NewRootCaRequired);

        /// <summary>
        /// The state after an attempt. An attempt that found nothing to do does not change it.
        /// </summary>
        public RefreshState After(RefreshResponse response, DateTime now)
        {
            switch (response)
            {
                case RefreshResponse.StillValid:
                case RefreshResponse.NotRefreshable:
                    return this;

                case RefreshResponse.Success:
                case RefreshResponse.UpdatedEapXml:
                    return new RefreshState { LastAttempt = now, LastSuccess = now, LastResult = response.ToString() };

                default:
                    return new RefreshState
                    {
                        LastAttempt = now,
                        LastSuccess = this.LastSuccess,
                        LastResult = response.ToString(),
                        Failures = this.Failures + 1,
                        LastNotified = this.LastNotified,
                    };
            }
        }

        /// <summary>
        /// A renewal the server refused is only tried again after a while: until the user has logged in
        /// the answer stays the same, and the server should not be asked twice a day and at every logon.
        /// </summary>
        public bool ShouldSkipAttempt(DateTime now) =>
            this.NeedsLogin && this.LastAttempt != null && now - this.LastAttempt.Value < RepeatInterval && now >= this.LastAttempt.Value;

        /// <summary>
        /// Tell the user to log in again, at most once per <see cref="RepeatInterval"/>
        /// </summary>
        public bool ShouldNotify(DateTime now) =>
            this.NeedsLogin && (this.LastNotified == null || now - this.LastNotified.Value >= RepeatInterval || now < this.LastNotified.Value);
    }
}
