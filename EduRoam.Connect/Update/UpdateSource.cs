using System;

namespace EduRoam.Connect.Update
{
    public enum UpdateSourceKind
    {
        /// <summary>The application does not look for updates</summary>
        Off,

        /// <summary>The website of the application (the update server of letswifi)</summary>
        Website,

        /// <summary>The releases of the application on GitHub</summary>
        GitHub,

        /// <summary>An address chosen by the administrator</summary>
        Custom,
    }

    /// <summary>
    /// Where the application looks for a newer version of itself. The administrator chooses it with the
    /// settings UpdateSource and UpdateUrl; without a choice it is the default of the application.
    /// </summary>
    public sealed class UpdateSource
    {
        public const string Off = "off";
        public const string Website = "website";
        public const string GitHub = "github";
        public const string Custom = "custom";

        private UpdateSource(UpdateSourceKind kind, Uri? updateUrl, string description)
        {
            this.Kind = kind;
            this.UpdateUrl = updateUrl;
            this.Description = description;
        }

        public UpdateSourceKind Kind { get; }

        /// <summary>
        /// The address of the description of the current version (update.json), null when updates are off
        /// </summary>
        public Uri? UpdateUrl { get; }

        /// <summary>
        /// The choice and why it was made, for the log and the diagnostics
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// Decides where to look for updates.
        /// A setting that cannot be used turns updates off, instead of falling back to another source:
        /// the administrator who mistypes an address does not want updates from somewhere else.
        /// </summary>
        /// <param name="setting">The setting UpdateSource: off, website, github or custom. Empty for the default</param>
        /// <param name="customUrl">The setting UpdateUrl, used with the source custom</param>
        /// <param name="disabled">The setting DisableAutoUpdate</param>
        /// <param name="websiteBaseUrl">The update server of the application</param>
        /// <param name="gitHubBaseUrl">The address of the files of the latest release of the application on GitHub, null when it has none</param>
        /// <param name="applicationName">The name of the application, part of the file name on GitHub</param>
        /// <param name="architecture">The architecture of Windows: amd64 or arm64</param>
        public static UpdateSource Resolve(
            string? setting,
            string? customUrl,
            bool disabled,
            string? websiteBaseUrl,
            string? gitHubBaseUrl,
            string applicationName,
            string architecture)
        {
            if (disabled)
            {
                return TurnedOff("updates are turned off by the setting DisableAutoUpdate");
            }

            var source = setting?.Trim().ToLowerInvariant();
            var byDefault = string.IsNullOrEmpty(source);
            if (byDefault)
            {
                source = string.IsNullOrWhiteSpace(gitHubBaseUrl) ? Website : GitHub;
            }

            var why = byDefault ? "the default" : "set by the administrator";

            switch (source)
            {
                case Off:
                    return TurnedOff("updates are turned off by the setting UpdateSource");

                case Website:
                    return FromBase(UpdateSourceKind.Website, websiteBaseUrl, $"windows/{architecture}/update.json", $"the website of {applicationName} ({why})");

                case GitHub:
                    return string.IsNullOrWhiteSpace(gitHubBaseUrl)
                        ? TurnedOff($"updates are off: {applicationName} has no releases on GitHub (setting UpdateSource)")
                        : FromBase(UpdateSourceKind.GitHub, gitHubBaseUrl, $"{applicationName}-update-{architecture}.json", $"the releases on GitHub ({why})");

                case Custom:
                    return string.IsNullOrWhiteSpace(customUrl)
                        ? TurnedOff("updates are off: the setting UpdateSource is custom, but the setting UpdateUrl is empty")
                        : FromBase(UpdateSourceKind.Custom, customUrl, $"windows/{architecture}/update.json", "the address in the setting UpdateUrl");

                default:
                    return TurnedOff($"updates are off: the setting UpdateSource has the unknown value '{setting}'");
            }
        }

        private static UpdateSource TurnedOff(string reason) => new(UpdateSourceKind.Off, null, reason);

        private static UpdateSource FromBase(UpdateSourceKind kind, string? baseUrl, string path, string description)
        {
            var address = (baseUrl ?? string.Empty).Trim().TrimEnd('/') + "/" + path;

            // What is downloaded is executable code, so only https and nothing that Windows resolves itself (file, UNC)
            if (!Uri.TryCreate(address, UriKind.Absolute, out var url)
                || url.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrEmpty(url.Host))
            {
                return TurnedOff($"updates are off: {description} is not an https address ({baseUrl})");
            }

            return new UpdateSource(kind, url, $"{description}: {url}");
        }
    }
}
