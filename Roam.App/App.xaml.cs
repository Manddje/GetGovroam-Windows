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

            if (await CommandLineArgumentsHandler.PreGuiCommandLineArgs(e.Args))
            {
                this.Shutdown(1);
                return;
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

            this.serviceProvider = ServicesConfiguration.ConfigureServices();

            var mainWindow = this.serviceProvider.GetRequiredService<MainWindow>();
            mainWindow.Show();
            mainWindow.Activate();
        }
    }
}
