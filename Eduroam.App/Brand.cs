using App.Settings;

namespace Roam.App
{
    /// <summary>
    /// What makes this application geteduroam
    /// </summary>
    internal static class Brand
    {
        public static void Apply()
        {
            Settings.OAuthClientId = "app.geteduroam.win";
            Settings.ApplicationName = "geteduroam";
            Settings.NetworkName = "eduroam";
            Settings.UpdateBaseUrl = "https://dl.eduroam.app";
            Settings.HelpUrl = "https://geteduroam.app/";
            Settings.BrowserDownloadUrl = "https://www.eduroam.app/";
            Settings.DiscoveryUrl = "https://discovery.eduroam.app/v3/discovery.json";
        }
    }
}
