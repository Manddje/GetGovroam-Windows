using EduRoam.Connect.Eap;
using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Identity;
using EduRoam.Localization;

using Microsoft.Win32;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace EduRoam.Connect.Tasks
{
    public class EapConfigTask
    {
        private readonly ManualResetEvent? mainThread;

        private readonly ManualResetEvent? cancelThread;

        public EapConfigTask()
        { }

        public EapConfigTask(ManualResetEvent mainThread, ManualResetEvent cancelThread)
        {
            this.mainThread = mainThread;
            this.cancelThread = cancelThread;
        }

        /// <summary>
        /// Connect by a institutes profile
        /// </summary>
        /// <param name="nameOfinstitute"></param>
        /// <param name="profileName"></param>
        /// <param name="forceConfiguration">
        ///     Force automatic configuration (for example install certificates) 
        ///     if the profile is not already configured (fully).
        /// </param>
        /// <exception cref="ArgumentException"
        /// <exception cref="ApiParsingException" />
        /// <exception cref="ApiUnreachableException" />
        /// <exception cref="UnknownInstituteException" />
        /// <exception cref="UnknownProfileException" />
        /// <exception cref="EduroamAppUserException"/>
        public async Task<EapConfig?> GetEapConfigAsync(string nameOfinstitute, string profileName)
        {
            if (string.IsNullOrWhiteSpace(nameOfinstitute))
            {
                throw new ArgumentNullException(nameof(nameOfinstitute));
            }
            if (string.IsNullOrWhiteSpace(profileName))
            {
                throw new ArgumentNullException(nameof(profileName));
            }

            var profiles = await ProfilesTask.GetProfilesAsync(nameOfinstitute);
            var profile = profiles.FirstOrDefault(p => string.Equals(p.Name, profileName, StringComparison.InvariantCultureIgnoreCase));

            if (profile == null)
            {
                ConsoleExtension.WriteError($"Institute '{nameOfinstitute}' has no profile named '{profileName}'");
                throw new UnknownProfileException(nameOfinstitute, profileName);
            }

            return await this.ProcessProfileAsync(profile);

        }

        public static EapConfig? GetEapConfig(FileInfo eapConfigPath)
        {
            var filePath = eapConfigPath.FullName;
            var eapConfigContent = File.ReadAllText(filePath);

            // create and return EapConfig object
            var eapConfig = EapConfig.FromXmlData(eapConfigContent);
            eapConfig.ProfileId = filePath;

            return eapConfig;
        }

        public static Task<EapConfig?> GetEapConfigAsync()
        {
            // create and return EapConfig object
            return LetsWifi.Instance.RequestAndDownloadEapConfig();
        }

        public async Task<EapConfig?> GetEapConfigAsync(string profileId)
        {
            var profile = await ProfilesTask.GetProfileAsync(profileId) ?? throw new UnknownProfileException(profileId);
            return await this.GetEapConfigAsync(profile);
        }
        public async Task<EapConfig?> GetEapConfigAsync(IdentityProviderProfile profile)
        {
            return await this.ProcessProfileAsync(profile);
        }

        public static bool IsEapConfigSupported(EapConfig eapConfig)
        {
            return EduRoamNetwork.IsEapConfigSupported(eapConfig);
        }

        private async Task<EapConfig?> ProcessProfileAsync(IdentityProviderProfile fullProfile)
        {
            EapConfig? eapConfig;

            if (fullProfile.OAuth)
            {
                await IdentityProviderDownloader.Instance.ResolveProfileEndpoints(fullProfile);
                var oauthHandler = new OAuthHandler(fullProfile)
                {
                    MainThread = this.mainThread,
                    CancelThread = this.cancelThread
                };

                await oauthHandler.Handle();

                eapConfig = oauthHandler.EapConfig;
            }
            else
            {
                eapConfig = await DownloadEapConfigAsync(fullProfile, IdentityProviderDownloader.Instance);
            }

            return eapConfig;
        }

        /// <summary>
        /// Gets EAP-config file, either directly or after browser authentication.
        /// Prepares for redirect if no EAP-config.
        /// </summary>
        /// <returns>EapConfig object.</returns>
        /// <exception cref="EduroamAppUserException">description</exception>
        private static async Task<EapConfig?> DownloadEapConfigAsync(IdentityProviderProfile profile, IdentityProviderDownloader idpDownloader)
        {
            if (string.IsNullOrEmpty(profile?.Id))
            {
                return null;
            }

            // if OAuth
            if (profile!.OAuth || !string.IsNullOrEmpty(profile.Redirect))
            {
                return null;
            }

            try
            {
                return await Task.Run(()
                    => idpDownloader.DownloadEapConfig(profile.Id!)
                );
            }
            catch (ApiUnreachableException e)
            {
                throw new EduroamAppUserException("HttpRequestException",
                    string.Format(Resources.ErrorCannotConnectWithServer, e.Message));
            }
            catch (ApiParsingException e)
            {
                throw new EduroamAppUserException("xml parse exception",
                    string.Format(Resources.ErrorUnsupportedInstituteOrProfile, e.Message));
            }
        }

        /// <summary>
		/// Checks if an EAP-config file exists in the same folder as the executable.
		/// If the installed app and a EAP-config was bundled in a EXE using 7z, then this case will trigger
		/// </summary>
		/// <remarks>
		/// A file only counts as bundled when it is the only EAP-config file in that folder,
		/// and the folder is not the Downloads or Desktop folder of the user:
		/// files there were most likely downloaded earlier and are not meant to be installed.
		/// </remarks>
		/// <returns>Path of the file or null</returns>
		public static string? GetBundledEapConfigFile()
        {
            var appExeLocation = Path.GetDirectoryName(Assembly.GetEntryAssembly()!.Location);

            if (appExeLocation == null)
            {
                return null;
            }

            return FindBundledEapConfigFile(appExeLocation, GetDownloadAndDesktopDirectories());
        }

        /// <summary>
        /// Finds the EAP-config file that was bundled with an executable in <paramref name="directory"/>.
        /// </summary>
        /// <param name="directory">The folder of the executable</param>
        /// <param name="personalDirectories">Folders where loose files are not treated as bundled</param>
        /// <returns>Path of the file, null when there is none, more than one, or the folder is a personal one</returns>
        public static string? FindBundledEapConfigFile(string directory, IEnumerable<string> personalDirectories)
        {
            if (personalDirectories.Any(personal => IsSameDirectory(personal, directory)))
            {
                return null;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(directory, "*.eap-config");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }

            return files.Length == 1 ? files[0] : null;
        }

        private static bool IsSameDirectory(string first, string second)
        {
            if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
            {
                return false;
            }

            try
            {
                return string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException)
            {
                return false;
            }

            static string Normalize(string path)
                => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        /// <summary>
        /// The Downloads and Desktop folders of the current user, and the Desktop folder that all users share
        /// </summary>
        private static List<string> GetDownloadAndDesktopDirectories()
        {
            var directories = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            };

            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(userProfile))
            {
                directories.Add(Path.Combine(userProfile, "Downloads"));
            }

            try
            {
                // The user can have moved Downloads; Windows keeps its location under the id of that folder
                using var shellFolders = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
                if (shellFolders?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") is string downloads && !string.IsNullOrWhiteSpace(downloads))
                {
                    directories.Add(Environment.ExpandEnvironmentVariables(downloads));
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)
            {
                // The default location above is still checked
            }

            return directories.Where(directory => !string.IsNullOrWhiteSpace(directory)).ToList();
        }
        /// <summary>
		/// Checks if an EAP-config file exists in the same folder as the executable.
		/// If the installed app and a EAP-config was bundled in a EXE using 7z, then this case will trigger
		/// </summary>
		/// <returns>EapConfig or null</returns>
		public static EapConfig? GetBundledEapConfig()
        {
            try
            {
                var eapConfigContent = File.ReadAllText(GetBundledEapConfigFile());
                var eapConfig = EapConfig.FromXmlData(eapConfigContent);

                return EduRoamNetwork.IsEapConfigSupported(eapConfig)
                    ? eapConfig
                    : null;
            }
            catch (XmlException) { }

            return null;
        }
    }
}
