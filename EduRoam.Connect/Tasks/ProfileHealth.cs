using System;

namespace EduRoam.Connect.Tasks
{
    /// <summary>
    /// The state of the network configuration of a user in one word. The numbers are the exit codes of
    /// the /status command, which management tools like Intune act on, so they never change meaning.
    /// </summary>
    public enum ProfileHealth
    {
        /// <summary>The network is configured and nothing needs attention</summary>
        Ok = 0,

        /// <summary>The user has not configured the network (yet)</summary>
        NotConfigured = 10,

        /// <summary>The certificate expires soon and has not been renewed yet</summary>
        ExpiresSoon = 11,

        /// <summary>The certificate is expired, the network does not work</summary>
        Expired = 12,

        /// <summary>The certificate cannot be renewed until the user logs in again</summary>
        NeedsLogin = 13,

        /// <summary>The Wi-Fi profile is not in Windows anymore, the network does not work</summary>
        WifiProfileMissing = 14,
    }

    public static class ProfileHealthRules
    {
        /// <summary>
        /// The most urgent thing that is wrong, or <see cref="ProfileHealth.Ok"/>
        /// </summary>
        /// <param name="configured">The user has configured the network</param>
        /// <param name="notAfter">Until when the certificate is valid, null when the configuration has no certificate</param>
        /// <param name="warnDays">From how many days before the end the certificate "expires soon"</param>
        /// <param name="needsLogin">The last renewal failed in a way that only a new login solves</param>
        /// <param name="wifiProfileInstalled">A Wi-Fi profile of the application is in Windows; null when that cannot be determined (no Wi-Fi adapter)</param>
        public static ProfileHealth Evaluate(
            bool configured,
            DateTime? notAfter,
            DateTime now,
            int warnDays,
            bool needsLogin,
            bool? wifiProfileInstalled)
        {
            if (!configured)
            {
                return ProfileHealth.NotConfigured;
            }

            if (notAfter != null && notAfter.Value <= now)
            {
                return ProfileHealth.Expired;
            }

            if (wifiProfileInstalled == false)
            {
                return ProfileHealth.WifiProfileMissing;
            }

            if (needsLogin)
            {
                return ProfileHealth.NeedsLogin;
            }

            if (notAfter != null && notAfter.Value - now <= TimeSpan.FromDays(warnDays))
            {
                return ProfileHealth.ExpiresSoon;
            }

            return ProfileHealth.Ok;
        }
    }
}
