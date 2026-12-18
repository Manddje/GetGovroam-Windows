using Semver;

using System.Net;
using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using App.Library.Models;
using System.IO;
using System.Diagnostics;
using Microsoft.Win32;
using App.Library.Install;
using Microsoft.Extensions.Logging;

namespace App.Library.Utility;

public static class UpdateChecker
{
    private const string UpdateUrlBase = "{0}/windows/{1}/update.json"; // {0} has to be replaced with the base url from the settings and {1} has to be replaced with the arch

    public static UpdateResponseRootDto UpdateData { get; set; } = new();       
    public static bool IsUpdateAvailable { get; set; }
    public static SemVersion? MinimalSupportedVersion { get; set; } 
    public static SemVersion? NewVersion { get; set; }

    /// <summary>
    /// Asks the update server which version is current.
    /// </summary>
    /// <returns>True if a newer version can be installed</returns>
    public async static Task<bool> CheckIfUpdateAvailableAsync()
    {
        if (Policy.DisableAutoUpdate)
        {
            AppLog.Logger.LogInformation("Updates are disabled by policy");
            return false;
        }

        await DownloadUpdateJsonAsync();
        try
        {
            NewVersion = SemVersion.Parse(UpdateData.CurrentVersion, SemVersionStyles.Strict);

            var parsedMinimalSupportedVersion = Version.Parse(UpdateData.MinimalSupportedVersion);
            MinimalSupportedVersion = new SemVersion(parsedMinimalSupportedVersion.Major, parsedMinimalSupportedVersion.Minor, parsedMinimalSupportedVersion.Build);
        }
        catch (Exception e)
        {
            // may happen if internet is down
            AppLog.Logger.LogInformation("No usable version information from the update server, continuing as if no update is available: {Message}", e.Message);
            return false;
        }

        // If the app was already installed, we should already have aborted here 
        IsUpdateAvailable = SelfInstaller.DefaultInstance.CanUpdateRunning(NewVersion);

        return IsUpdateAvailable;
    }

    /// <summary>
    /// Downloads the correct executable from the location specified in the updateUrl response,
    /// installs it and restarts the application. Does not return when the update succeeds.
    /// </summary>
    /// <returns>False when the update is not installed; the reason is logged</returns>
    public static async Task<bool> DownloadUpdateAsync()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}_{Settings.Settings.ApplicationName}.exe");
        try
        {
            // The update is executable code, so it must come over https
            // and must be signed by the publisher of the running application
            if (!Uri.TryCreate(UpdateData.DownloadUrl, UriKind.Absolute, out var downloadUri)
                || downloadUri.Scheme != Uri.UriSchemeHttps)
            {
                AppLog.Logger.LogError("Update refused, the download url is not https: {Url}", UpdateData.DownloadUrl);
                return false;
            }

            using (var client = new WebClient())
            {
                await client.DownloadFileTaskAsync(downloadUri, tempPath);
            }

            if (!AuthenticodeVerifier.IsTrustedUpdate(tempPath, SelfInstaller.RunningExePath, out var reason))
            {
                AppLog.Logger.LogError("Update refused, {Reason}", reason);
                return false;
            }

            if (!SelfInstaller.DefaultInstance.UpdateWithFile(tempPath, true))
            {
                AppLog.Logger.LogError("The update could not be installed");
                return false;
            }

            SelfInstaller.DefaultInstance.StartApplicationFromInstallLocation();
        }
        catch (Exception e)
        {
            AppLog.Logger.LogError(e, "Update failed");
            return false;
        }
        finally
        {
            try
            {
                File.Delete(tempPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        Environment.Exit(0);
        return true;
    }

    #region Private helper functions
    private static Uri GetUpdateUrl()
    {
        var arch = ArchitectureHelper.GetNativeArch();
        var updateUrl = string.Format(UpdateUrlBase, Settings.Settings.UpdateBaseUrl, arch.ToString().ToLower());

        return new Uri(updateUrl);
    }

    private static async Task DownloadUpdateJsonAsync()
    {
        var url = GetUpdateUrl();

        try
        {
            using var webClient = new WebClient();
            var response = await webClient.DownloadStringTaskAsync(url);

            var deserializedObject = JsonConvert.DeserializeObject<UpdateResponseDto>(response);
            UpdateData = deserializedObject?.UpdateRoot ?? new();
        }
        catch (Exception e)
        {
            AppLog.Logger.LogInformation("Cannot retrieve version information from {Url}: {Message}", url, e.Message);
        }
    }
    #endregion

}
