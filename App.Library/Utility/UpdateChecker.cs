using Semver;

using System.Net.Http;
using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using App.Library.Models;
using System.IO;
using System.Diagnostics;
using Microsoft.Win32;
using App.Library.Install;
using Microsoft.Extensions.Logging;
using EduRoam.Connect.Update;

namespace App.Library.Utility;

public static class UpdateChecker
{
    /// <summary>
    /// Where this installation looks for updates, decided by the settings of the administrator
    /// (UpdateSource, UpdateUrl, DisableAutoUpdate) and otherwise the default of the application
    /// </summary>
    public static UpdateSource Source => UpdateSource.Resolve(
        setting: Policy.UpdateSource,
        customUrl: Policy.UpdateUrl,
        disabled: Policy.DisableAutoUpdate,
        websiteBaseUrl: Settings.Settings.UpdateBaseUrl,
        gitHubBaseUrl: Settings.Settings.GitHubUpdateUrl,
        applicationName: Settings.Settings.ApplicationName,
        architecture: ArchitectureHelper.GetNativeArch().ToString().ToLower());

    private static readonly HttpClient Http = new();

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
        if (SelfInstaller.DefaultInstance.IsRunningInGlobalInstallLocation)
        {
            // Replaced by deploying a newer package, never by itself
            return false;
        }

        var source = Source;
        AppLog.Logger.LogInformation("Update source: {Source}", source.Description);
        if (source.UpdateUrl == null)
        {
            return false;
        }

        await DownloadUpdateJsonAsync(source.UpdateUrl);
        if (string.IsNullOrEmpty(UpdateData.CurrentVersion))
        {
            // The reason is logged; also the normal situation for a source that has no signed release yet
            return false;
        }

        try
        {
            NewVersion = SemVersion.Parse(UpdateData.CurrentVersion!, SemVersionStyles.Strict);

            var parsedMinimalSupportedVersion = Version.Parse(UpdateData.MinimalSupportedVersion ?? string.Empty);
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

            // Only the headers are awaited here, so the time limit of the client does not cut off a slow download
            using (var response = await Http.GetAsync(downloadUri, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();

                using var file = File.Create(tempPath);
                await response.Content.CopyToAsync(file);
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
    private static async Task DownloadUpdateJsonAsync(Uri url)
    {
        try
        {
            var response = await Http.GetStringAsync(url);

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
