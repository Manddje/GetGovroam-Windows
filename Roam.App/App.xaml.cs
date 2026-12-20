using App.Library;
using App.Library.Utility;

using Microsoft.Extensions.DependencyInjection;

using System;
using System.Windows;

using LanguageResources = EduRoam.Localization.Resources;

namespace Roam.App
{
    /// <summary>
    /// Interaction logic for App.xaml, shared by all branded applications (geteduroam, getgovroam).
    /// What differs per application is in the Brand class of each application project.
    /// </summary>
    public partial class App : Application
    {
        private ServiceProvider? serviceProvider;

        private async void App_OnStartup(object sender, StartupEventArgs e)
        {
            LanguageResources.Culture = System.Globalization.CultureInfo.CurrentUICulture;
            Brand.Apply();

            // Before anything else, so the background actions (like the scheduled refresh) are logged as well
            this.serviceProvider = ServicesConfiguration.ConfigureServices();

            // Installed for all users (by the .msi) while this user had installed the application themselves:
            // the installation for all users takes over, the network configuration of the user stays
            var installer = global::App.Library.Install.SelfInstaller.DefaultInstance;
            if (installer.IsRunningInGlobalInstallLocation)
            {
                installer.CompleteTransitionToGlobal();
            }
            else if (installer.IsRunningInUserInstallLocation && installer.IsGloballyInstalled)
            {
                var arguments = global::App.Settings.AppCommandLine.Parse(e.Args);
                if (!arguments.IsForUserInstallation)
                {
                    var exitCode = installer.HandOverToGlobal(e.Args, wait: arguments.Action != null);
                    if (exitCode != null)
                    {
                        this.Shutdown(exitCode.Value);
                        return;
                    }
                }
            }

            if (await CommandLineArgumentsHandler.PreGuiCommandLineArgs(e.Args))
            {
                this.Shutdown(CommandLineArgumentsHandler.ExitCode);
                return;
            }

            if (Policy.EmbeddedLogin)
            {
                EduRoam.Connect.InteractiveAuthorization.Authorizer = EmbeddedLogin.AuthorizeAsync;
            }

            #region SelfInstaller AutoInstall
            var resultObject = AutoInstaller.CheckIfInstalled();
            if (!resultObject)
            {
                AutoInstaller.StartApplicationFromInstallLocation();
                this.Shutdown(1);
                return;
            }
            #endregion

            // A file to open is for a window of its own, otherwise one window per user
            if (string.IsNullOrEmpty(global::App.Settings.Settings.EapConfigFileLocation) && !SingleInstance.TryClaim())
            {
                this.Shutdown(0);
                return;
            }

            global::App.Library.Styling.HighContrast.Follow(this);

            var mainWindow = this.serviceProvider.GetRequiredService<MainWindow>();
            mainWindow.Show();
            mainWindow.Activate();
        }
    }
}
