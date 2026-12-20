using App.Library.Tasks;

using EduRoam.Connect.Tasks;
using EduRoam.Localization;

using CommunityToolkit.WinUI.Notifications;

using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace App.Library
{
    public static class CommandLineArgumentsHandler
    {
        /// <summary>
        /// Exit code of /refresh when the server could not be reached; the next run tries again
        /// </summary>
        public const int ExitCodeUnreachable = 20;

        /// <summary>
        /// The exit code of the application when the startup is aborted. 0 when the command did what was asked,
        /// 1 for the commands that always ended with 1 (among which /autoconfigure with nothing to configure),
        /// and for /status and /refresh a number that tells what is wrong, see <see cref="ProfileHealth"/>.
        /// </summary>
        public static int ExitCode { get; private set; } = 1;

        /// <summary>
        /// The application was started at logon with /autoconfigure, not by the user
        /// </summary>
        public static bool StartedByAutoConfigure { get; private set; }

        /// <summary>
        /// Handles command line args not related to wpf behaviour
        /// </summary>
        /// <returns>true if startup is to be aborted</returns>
        public static async Task<bool> PreGuiCommandLineArgs(string[] args)
        {
            ExitCode = 1;

            if (args.Length == 0 || (args.Length == 2 && "-ToastActivated -Embedding".Equals(String.Join(" ", args)))) {
                // When the Toast button is pressed, we get these arguments
                // If we actually want to have different kinds of Toast buttons,
                // we should do something smarter here, but for now the button just launches the app.

                return false; // continue to app
            }
            // We use / flags, and Toast uses -ToastActivated -Embedding
            // So probably best to not assume that an argument starting with - is a file name
            if (args[0][0] != '/' && args[0][0] != '-')
            {
                Settings.Settings.EapConfigFileLocation = args[0];
                return false; // continue to app
            }

            var force = false;
            Boolean? verbose = null;
            string action = null;
            string diagnosticsPath = null;
            string statusPath = null;

            for(var i=0;i<args.Length;i++) switch (args[i].ToLowerInvariant())
            {
                case "/force":
                    force = true;
                    break;

                case "/silent":
                    verbose = false;
                    break;

                case "/verbose":
                    verbose = true;
                    break;

                case "/install":
                case "/uninstall":
                case "/certificate-notify":
                case "/close":
                case "/refresh":
                case "/cleanup":
                case "/autoconfigure":
                case "/help":
                    action = action == null ? args[i].ToLowerInvariant() : "/help";
                    break;

                case "/diagnostics":
                    action = action == null ? "/diagnostics" : "/help";
                    // Optionally followed by the file to write
                    if (i + 1 < args.Length && args[i + 1].Length > 0 && args[i + 1][0] != '/')
                    {
                        diagnosticsPath = args[++i];
                    }
                    break;

                case "/status":
                    action = action == null ? "/status" : "/help";
                    // Optionally followed by the file to write
                    if (i + 1 < args.Length && args[i + 1].Length > 0 && args[i + 1][0] != '/')
                    {
                        statusPath = args[++i];
                    }
                    break;

                case "/force-refresh":
                case "/refresh-force":
                    force = true;
                    action = action == null ? "/refresh" : "/help";
                    break;

                case "/check-certificate":
                    action = action == null ? "/certificate-notify" : "/help";
                    break;

                case "/background":
                    action = action == null ? "/close" : "/help";
                    break;

                case "/?":
                default:
                    action = "/help";
                    break;
            }

            // Prevent /force on actions that don't support it
            if (force) switch (action)
            {
                case "/install":
                case "/uninstall":
                case "/autoconfigure":
                case "/status":
                case null:
                    action = "/help";
                    break;
            }

            switch (action)
            {
                case "/install": InstallTask.Install(verbose ?? false); return true;
                case "/uninstall": UninstallTask.Uninstall(verbose ?? true); return true;
                case "/cleanup": UninstallTask.CleanupUserData(removeRootCa: force); ExitCode = 0; return true;
                case "/refresh": return await RefreshCertificate(force, verbose ?? false);
                case "/certificate-notify": CertificateToast(force || (verbose ?? false)); ExitCode = 0; return true;
                case "/autoconfigure": StartedByAutoConfigure = NeedsConfiguration(); return !StartedByAutoConfigure;
                case "/diagnostics": ExitCode = SaveDiagnostics(diagnosticsPath, showResult: verbose ?? diagnosticsPath == null) ? 0 : 1; return true;
                case "/status": ExitCode = Status(statusPath); return true;
                case "/close": return true;
                case "/help":
                case null:
                default:
                    ShowHelpText();
                    return true;
            }
        }

        /// <summary>
        /// Used when the application is started for the user at logon: the application is only shown
        /// when the administrator has set the organisation and this user has no network configuration yet.
        /// </summary>
        private static bool NeedsConfiguration()
        {
            if (string.IsNullOrEmpty(Utility.Policy.InstitutionId))
            {
                return false;
            }

            try
            {
                return !EduRoam.Connect.Store.RegistryStore.Instance.AnyValidWLANProfile;
            }
            catch (Exception e)
            {
                Utility.AppLog.Logger.LogError(e, "Cannot determine if the network is configured");
                return false;
            }
        }

        /// <summary>
        /// Writes the diagnostics file
        /// </summary>
        /// <param name="path">The file to write, a file on the desktop when empty</param>
        /// <param name="showResult">Show the file in Explorer, or the reason when it could not be written</param>
        /// <returns>True when the file is written</returns>
        public static bool SaveDiagnostics(string path, bool showResult)
        {
            try
            {
                var file = Utility.DiagnosticsReport.Create(path);

                if (showResult)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
                }

                return true;
            }
            catch (Exception e)
            {
                Utility.AppLog.Logger.LogError(e, "The diagnostics could not be saved");

                if (showResult)
                {
                    MessageBox.Show(
                        string.Format(Resources.ErrorDiagnostics, e.Message),
                        caption: Settings.Settings.ApplicationName,
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }

                return false;
            }
        }

        /// <summary>
        /// Determines the state of the network configuration of the user, for management tools
        /// </summary>
        /// <param name="path">Optionally the file in which the details are saved as JSON</param>
        /// <returns>The exit code: the number of the <see cref="ProfileHealth"/>, or 1 when the status could not be determined</returns>
        private static int Status(string path)
        {
            try
            {
                return (int)Utility.StatusReport.Write(path);
            }
            catch (Exception e)
            {
                Utility.AppLog.Logger.LogError(e, "The status could not be determined");
                return 1;
            }
        }

        /// <summary>
        /// Renews the client certificate when needed. Runs from the scheduled task, without the user.
        /// </summary>
        /// <returns>False to show the application: the certificate was renewed and the caller asked to see that</returns>
        private async static Task<bool> RefreshCertificate(bool force, bool verbose)
        {
            // An installation that was configured by an earlier version gets the current schedule
            Install.SelfInstaller.DefaultInstance.UpgradeScheduledTask();

            // Not verbose: nobody is waiting, so there is time to try again when the server cannot be reached
            var response = await RefreshTask.RefreshWithResultAsync(force, retry: !verbose);

            switch (response)
            {
                case EduRoam.Connect.RefreshResponse.Success:
                case EduRoam.Connect.RefreshResponse.UpdatedEapXml:
                    ExitCode = 0;
                    return !verbose;

                case EduRoam.Connect.RefreshResponse.StillValid:
                case EduRoam.Connect.RefreshResponse.NotRefreshable:
                    // Nothing to do
                    ExitCode = 0;
                    return true;

                case EduRoam.Connect.RefreshResponse.AccessDenied:
                case EduRoam.Connect.RefreshResponse.NewRootCaRequired:
                    // Only the user can solve this, so do not wait with telling until the certificate is about to expire
                    ExitCode = (int)ProfileHealth.NeedsLogin;
                    NeedsLoginToast();
                    return true;

                default:
                    ExitCode = ExitCodeUnreachable;
                    return true;
            }
        }

        /// <summary>
        /// Tells the user that the account could not be renewed and that logging in again is needed.
        /// At most once a day, however often the renewal runs.
        /// </summary>
        private static void NeedsLoginToast()
        {
            try
            {
                var store = EduRoam.Connect.Store.RegistryStore.Instance;
                var state = store.RefreshState;
                if (!state.ShouldNotify(DateTime.Now))
                {
                    return;
                }

                new ToastContentBuilder()
                    .AddText(string.Format(Resources.RefreshNeedsLoginToastP1, Settings.Settings.ApplicationName))
                    .AddText(string.Format(Resources.RefreshNeedsLoginToastP2, Settings.Settings.NetworkName))
                    .AddButton(new ToastButton() { ActivationType = ToastActivationType.Foreground }
                        .SetContent(Resources.CheckCertificateToastButton)
                    )
                    .Show();

                state.LastNotified = DateTime.Now;
                store.UpdateRefreshState(state);
            }
            catch (Exception e)
            {
                Utility.AppLog.Logger.LogWarning(e, "The user could not be told to log in again");
            }
        }

        private static void CertificateToast(bool verbose)
        {
            var st = new StatusTask();
            var gst = st.GetStatus();
            if (gst.ExpirationDate == null)
            {
                // No certificate (anymore), so there is nothing to warn about
                return;
            }

            var diffDate = (gst.ExpirationDate.Value - DateTime.Now).Days;

            if (verbose || diffDate <= Settings.Settings.DaysLeftForNotification)
            {
                new ToastContentBuilder()
                    .AddText(string.Format(Resources.CheckCertificateToastP1, Settings.Settings.ApplicationName))
                    .AddText(string.Format(Resources.CheckCertificateToastP2, diffDate))
                    .AddButton(new ToastButton() { ActivationType = ToastActivationType.Foreground }
                        .SetContent(Resources.CheckCertificateToastButton)                        
                    )
                    .Show();
            }
        }

        private static void ShowHelpText() =>
            MessageBox.Show(
                string.Join(
                    "\r\n",
                    new List<string>
                    {
                        Resources.AppCommandLineHelpFlagsTitle,
                        string.Empty,
                        "      /help, /? :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsHelp),
                        "      /install :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsInstall),
                        "      /uninstall :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsUninstall),
                        "      /refresh :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsRefresh),
                        "      /cleanup :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsCleanup),
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsAutoConfigure),
                        "      /diagnostics [file] :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsDiagnostics),
                        "      /status [file] :",
                        HelpTextIndent(Resources.AppCommandLineHelpFlagsStatus),
                    }),
                caption: Settings.Settings.ApplicationName);

        private static string HelpTextIndent(string s) =>
            "            " + s.Replace("\n", "\n            ");
    }
}
