using App.Library.Install;
using App.Library.Utility;

using EduRoam.Connect.Tasks;
using EduRoam.Localization;

using Microsoft.Extensions.Logging;


using System.Windows;

namespace App.Library.Tasks
{
    public class UninstallTask
    {
        public static bool AppIsInstalled
        {
            get
            {
                return SelfInstaller.DefaultInstance.IsUserInstalled;
            }
        }
        /// <summary>
        /// Removes what the application configured for the current user: the Wi-Fi profile,
        /// the certificates, the stored login and the scheduled tasks. The application itself stays.
        /// Meant to run for each user before an installation for all users is removed.
        /// </summary>
        /// <param name="removeRootCa">Also remove the root certificate, which makes Windows ask the user for confirmation</param>
        public static void CleanupUserData(bool removeRootCa)
        {
            try
            {
                RemoveWiFiConfigurationTask.Remove(omitRootCa: !removeRootCa);
            }
            catch (System.Exception e)
            {
                AppLog.Logger.LogError(e, "Unable to remove the Wi-Fi configuration");
            }

            try
            {
                SelfInstaller.DefaultInstance.SetScheduledTask(false);
            }
            catch (System.Exception e)
            {
                AppLog.Logger.LogError(e, "Unable to remove the scheduled tasks");
            }
        }

        public static bool Uninstall(bool showMessageBox)
        {
            // The message is shown by the application itself, when everything but its own file is removed
            // and before that file is: the job that deletes the file waits for this process to end.
            // No other program (like mshta or a script host) is started to show it, those are often
            // blocked on managed computers.
            return SelfInstaller.DefaultInstance.EnsureIsUserUninstalled(beforeRemovingFile: () =>
            {
                if (showMessageBox)
                {
                    MessageBox.Show(
                        string.Format(Resources.UninstallNotification, Settings.Settings.ApplicationName),
                        string.Format(Resources.UninstallNotificationTitle, Settings.Settings.ApplicationName),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            });
        }
    }
}
