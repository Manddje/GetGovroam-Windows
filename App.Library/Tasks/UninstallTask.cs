using App.Library.Install;
using App.Library.Utility;

using EduRoam.Connect.Tasks;
using EduRoam.Localization;

using Microsoft.Extensions.Logging;


using System.Diagnostics;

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
            // we cannot show a normal message box on success,
            // since we've dispatched a job to delete the running binary at this point
            // but we can spawn a PowerShell that will show the success message
            if (SelfInstaller.DefaultInstance.EnsureIsUserUninstalled())
            {
                if (showMessageBox)
                {
                    var messageBoxProcess = new ProcessStartInfo
                    {
                        FileName = "mshta",
                        Arguments = $"vbscript:Execute(\"msgbox \"\"{string.Format(Resources.UninstallNotification, Settings.Settings.ApplicationName)}\"\", 0, \"\"{string.Format(Resources.UninstallNotificationTitle, Settings.Settings.ApplicationName)}\"\":close\")",
                        WindowStyle = ProcessWindowStyle.Normal, // Shows a console in the taskbar, but it's hidden
                        CreateNoWindow = true,
                        WorkingDirectory = "C:\\"
                    };
                    Process.Start(messageBoxProcess);
                }
                return true;
            }
            return false;
        }
    }
}
