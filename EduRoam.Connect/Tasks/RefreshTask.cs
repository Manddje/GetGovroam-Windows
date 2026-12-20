using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Store;
using EduRoam.Localization;

using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace EduRoam.Connect.Tasks
{
    public class RefreshTask
    {
        /// <summary>
        /// How long to wait before trying again when the server could not be reached. The scheduled renewal
        /// often runs right after logon or resume, when the computer has no connection yet.
        /// </summary>
        public static readonly IReadOnlyList<TimeSpan> RetryDelays = new[]
        {
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(2),
            TimeSpan.FromMinutes(5),
        };

        /// <summary>
        /// Renews the client certificate when it is about to expire
        /// </summary>
        /// <returns>Until when the account is valid when it was renewed, an empty string otherwise</returns>
        public static async Task<string> RefreshAsync(bool force)
        {
            var response = await RefreshWithResultAsync(force, retry: false);

            return response == RefreshResponse.Success || response == RefreshResponse.UpdatedEapXml
                ? GetExpirationInfo()
                : string.Empty;
        }

        /// <summary>
        /// Renews the client certificate when it is about to expire, and remembers how that went
        /// </summary>
        /// <param name="force">Renew also when the certificate is not about to expire, and when the server refused before</param>
        /// <param name="retry">Try again after a while when the server cannot be reached. For use without the user waiting</param>
        public static async Task<RefreshResponse> RefreshWithResultAsync(bool force, bool retry)
        {
            var store = RegistryStore.Instance;
            var state = store.RefreshState;

            if (!force && state.ShouldSkipAttempt(DateTime.Now))
            {
                ConnectLog.Logger.LogInformation(
                    "The profile is not refreshed: the server refused on {LastAttempt} and the user has not logged in since",
                    state.LastAttempt);
                return (RefreshResponse)Enum.Parse(typeof(RefreshResponse), state.LastResult!);
            }

            var response = await TryRefreshAsync(force);

            for (var attempt = 0; retry && response == RefreshResponse.Failed && attempt < RetryDelays.Count; attempt++)
            {
                ConnectLog.Logger.LogInformation("Refreshing the profile is tried again in {Delay}", RetryDelays[attempt]);
                await Task.Delay(RetryDelays[attempt]);
                response = await TryRefreshAsync(force);
            }

            ConnectLog.Logger.LogInformation("Refresh of the profile: {Response}", response);

            try
            {
                // Read again: a successful renewal installs the profile, which starts with a clean state
                store.UpdateRefreshState(store.RefreshState.After(response, DateTime.Now));
            }
            catch (Exception e)
            {
                ConnectLog.Logger.LogWarning(e, "The result of the refresh could not be saved");
            }

            return response;
        }

        private static async Task<RefreshResponse> TryRefreshAsync(bool force)
        {
            try
            {
                return await LetsWifi.Instance.RefreshAndInstallEapConfig(force, onlyLetsWifi: true);
            }
            catch (EduroamAppUserException e)
            {
                // For example a stored endpoint that is refused because it is not https: the user has to connect again
                ConnectLog.Logger.LogError(e, "Refreshing the profile failed");
                return RefreshResponse.AccessDenied;
            }
            catch (Exception e)
            {
                // The server could not be reached or sent something unusable
                ConnectLog.Logger.LogWarning(e, "Refreshing the profile failed");
                return RefreshResponse.Failed;
            }
        }

        /// <summary>
        /// Loads info regarding the certficate of the persising store and displays it to the usr
        /// </summary>
        private static string GetExpirationInfo()
        {
            if (RegistryStore.Instance.IdentityProvider?.NotAfter != null)
            {
                var statusTask = new StatusTask();
                var status = statusTask.GetStatus();

                return $"{Resources.LabelAccountValidFor}: {status.TimeLeft}";

            }

            return string.Empty;
        }
    }
}
