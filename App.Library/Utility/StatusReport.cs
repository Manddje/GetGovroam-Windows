using EduRoam.Connect;
using EduRoam.Connect.Store;
using EduRoam.Connect.Tasks;

using ManagedNativeWifi;

using Microsoft.Extensions.Logging;

using Newtonsoft.Json;

using System;
using System.IO;
using System.Linq;

namespace App.Library.Utility;

/// <summary>
/// The state of the network configuration of the current user, for management tools like Intune:
/// one word and number (<see cref="ProfileHealth"/>) to act on, and the details as JSON.
/// </summary>
public static class StatusReport
{
    public sealed class Renewal
    {
        /// <summary>The certificate can be renewed without the user</summary>
        public bool Automatic { get; set; }

        /// <summary>Renewing is only possible after the user has logged in again</summary>
        public bool NeedsLogin { get; set; }

        public DateTime? LastAttempt { get; set; }

        public DateTime? LastSuccess { get; set; }

        public string? LastResult { get; set; }

        public int Failures { get; set; }
    }

    public sealed class Report
    {
        public string Application { get; set; } = string.Empty;

        public string Version { get; set; } = string.Empty;

        public string Computer { get; set; } = string.Empty;

        public string User { get; set; } = string.Empty;

        public DateTime CheckedAt { get; set; }

        /// <summary>The name of the <see cref="ProfileHealth"/></summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>The number of the <see cref="ProfileHealth"/>, also the exit code of /status</summary>
        public int ExitCode { get; set; }

        public string Description { get; set; } = string.Empty;

        public bool Configured { get; set; }

        public string? Organisation { get; set; }

        public string? OrganisationId { get; set; }

        public string? ProfileId { get; set; }

        public DateTime? CertificateValidFrom { get; set; }

        public DateTime? CertificateValidUntil { get; set; }

        public int? DaysLeft { get; set; }

        /// <summary>Null when it cannot be determined, for example without a Wi-Fi adapter</summary>
        public bool? WifiProfileInstalled { get; set; }

        /// <summary>
        /// Where the private key of the client certificate is kept: "tpm" (it cannot leave this computer)
        /// or "software" (kept by Windows on disk). Null without a client certificate.
        /// </summary>
        public string? KeyProtection { get; set; }

        public Renewal Renewal { get; set; } = new();

        /// <summary>Installed in Program Files, so updated by deploying a newer package</summary>
        public bool ManagedInstallation { get; set; }

        [JsonIgnore]
        public ProfileHealth Health { get; set; }
    }

    public static Report Create()
    {
        var now = DateTime.Now;
        var store = RegistryStore.Instance;
        var identity = store.IdentityProvider;
        var refreshState = store.RefreshState;
        var wifiProfileInstalled = identity == null ? null : IsWifiProfileInstalled(store);

        var health = ProfileHealthRules.Evaluate(
            configured: identity != null,
            notAfter: identity?.NotAfter,
            now: now,
            warnDays: Settings.Settings.DaysLeftForNotification,
            needsLogin: refreshState.NeedsLogin,
            wifiProfileInstalled: wifiProfileInstalled);

        return new Report
        {
            Application = Settings.Settings.ApplicationName,
            Version = DiagnosticsReport.ApplicationVersion,
            Computer = Environment.MachineName,
            User = $"{Environment.UserDomainName}\\{Environment.UserName}",
            CheckedAt = now,
            Health = health,
            Status = health.ToString(),
            ExitCode = (int)health,
            Description = Describe(health),
            Configured = identity != null,
            Organisation = identity?.DisplayName,
            OrganisationId = identity?.InstId,
            ProfileId = identity?.ProfileId,
            CertificateValidFrom = identity?.NotBefore,
            CertificateValidUntil = identity?.NotAfter,
            DaysLeft = identity?.NotAfter == null ? null : (int)Math.Floor((identity.Value.NotAfter.Value - now).TotalDays),
            WifiProfileInstalled = wifiProfileInstalled,
            KeyProtection = identity == null ? null : EduRoam.Connect.Install.CertificateStore.ClientKeyProtection(),
            Renewal = new Renewal
            {
                Automatic = store.IsRefreshable,
                NeedsLogin = identity != null && refreshState.NeedsLogin,
                LastAttempt = refreshState.LastAttempt,
                LastSuccess = refreshState.LastSuccess,
                LastResult = refreshState.LastResult,
                Failures = refreshState.Failures,
            },
            ManagedInstallation = Install.SelfInstaller.DefaultInstance.IsRunningInGlobalInstallLocation,
        };
    }

    /// <summary>
    /// Determines the status and, with a path, saves the details as JSON
    /// </summary>
    public static ProfileHealth Write(string? path)
    {
        var report = Create();
        AppLog.Logger.LogInformation("Status: {Status} ({ExitCode}), {Description}", report.Status, report.ExitCode, report.Description);

        if (!string.IsNullOrWhiteSpace(path))
        {
            path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path!));
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, ToJson(report));
        }

        return report.Health;
    }

    public static string ToJson(Report report) => JsonConvert.SerializeObject(
        report,
        Formatting.Indented,
        new JsonSerializerSettings
        {
            ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver(),
            DateFormatString = "yyyy-MM-ddTHH:mm:ssK",
        });

    public static string Describe(ProfileHealth health) => health switch
    {
        ProfileHealth.Ok => "The network is configured",
        ProfileHealth.NotConfigured => "The user has not configured the network",
        ProfileHealth.ExpiresSoon => "The certificate expires soon and is not renewed yet",
        ProfileHealth.Expired => "The certificate is expired",
        ProfileHealth.NeedsLogin => "The certificate cannot be renewed until the user logs in again",
        ProfileHealth.WifiProfileMissing => "The Wi-Fi profile is not in Windows anymore",
        _ => health.ToString(),
    };

    /// <summary>
    /// Whether a Wi-Fi profile that the application installed is still in Windows.
    /// Null when Windows cannot tell, for example on a computer without a Wi-Fi adapter.
    /// </summary>
    private static bool? IsWifiProfileInstalled(RegistryStore store)
    {
        try
        {
            if (!EduRoamNetwork.IsWlanServiceApiAvailable())
            {
                return null;
            }

            var installed = NativeWifi.EnumerateProfiles().ToList();

            return store.ConfiguredWLANProfiles.Any(profile =>
                installed.Any(pack => pack.Interface.Id == profile.InterfaceId && pack.Name == profile.ProfileName));
        }
        catch (Exception e)
        {
            AppLog.Logger.LogWarning(e, "Cannot determine if the Wi-Fi profile is installed");
            return null;
        }
    }
}
