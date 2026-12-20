using App.Settings;

namespace Roam.App
{
    /// <summary>
    /// What makes this application getgovroam
    /// </summary>
    internal static class Brand
    {
        public static void Apply()
        {
            Settings.OAuthClientId = "app.getgovroam.win";
            Settings.ApplicationName = "getgovroam";
            Settings.NetworkName = "govroam";
            Settings.UpdateBaseUrl = "https://getgovroam.nl";
            // The releases of this repository; a release only describes an update when its applications are signed
            Settings.GitHubUpdateUrl = "https://github.com/Manddje/getgovroam-windows/releases/latest/download";
            Settings.HelpUrl = "https://govroam.nl/support";
            Settings.BrowserDownloadUrl = "https://www.govroam.app/";
            Settings.DiscoveryUrl = "https://getgovroam.nl/v3/discovery.json";
        }
    }
}
