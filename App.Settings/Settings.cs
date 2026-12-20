namespace App.Settings
{
    public static class Settings
    {
        public static string OAuthClientId { get; set; } = "app.geteduroam.win";
        public static string ApplicationName { get; set; } = "geteduroam";
        public static string NetworkName { get; set; } = "eduroam";
        public static string Publisher { get; set; } = "SURF";
        public static string UpdateBaseUrl { get; set; } = "https://dl.eduroam.app";
        /// <summary>
        /// Where the files of the latest release on GitHub are downloaded from, null when the application
        /// is not released on GitHub. When set, this is where the application looks for updates by default.
        /// </summary>
        public static string? GitHubUpdateUrl { get; set; } = null;
        public static int DaysLeftForNotification { get; set; } = 10;
        public static string? EapConfigFileLocation { get; set; } = null;
        public static string HelpUrl { get; set; } = "https://www.eduroam.app/";
        public static string BrowserDownloadUrl { get; set; } = "https://www.eduroam.app/";
        public static string DiscoveryUrl { get; set; } = "https://discovery.eduroam.app/v3/discovery.json";
    }
}
