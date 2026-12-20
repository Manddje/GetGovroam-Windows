using App.Settings;

using Microsoft.Win32;

using Newtonsoft.Json;

using System.Collections.Immutable;
using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace EduRoam.Connect.Store
{
    public class RegistryStore : BaseConfigStore
    {
        private const string UserNameEntry = "Username";
        private const string IdentityProviderEntry = "IdentityProvider";
        private const string ConfiguredWLANProfilesEntry = "ConfiguredWLANProfiles";
        private const string InstalledCertificatesEntry = "InstalledCertificates";
        private const string LetsWifiEndpointsEntry = "LetsWifiEndpoints";
        private const string LetsWifiRefreshTokenEntry = "LetsWifiRefreshToken";
        private const string RefreshStateEntry = "RefreshState";

        public RegistryStore() : base()
        { }

        public override string? Username => GetValue<string>(UserNameEntry);

        public override IdentityProviderInfo? IdentityProvider => GetValue<IdentityProviderInfo?>(IdentityProviderEntry);

        public override ImmutableHashSet<WLANProfile> ConfiguredWLANProfiles => GetValue<ImmutableHashSet<WLANProfile>>(ConfiguredWLANProfilesEntry) ?? ImmutableHashSet<WLANProfile>.Empty;

        public override ImmutableHashSet<Certificate> InstalledCertificates => GetValue<ImmutableHashSet<Certificate>>(InstalledCertificatesEntry) ?? ImmutableHashSet<Certificate>.Empty;

        public override WifiEndpoint? WifiEndpoint => GetValue<WifiEndpoint?>(LetsWifiEndpointsEntry);

        public override string? WifiRefreshToken
        {
            get
            {
                var stored = GetValue<string?>(LetsWifiRefreshTokenEntry);
                if (string.IsNullOrEmpty(stored))
                {
                    return null;
                }

                if (!stored!.StartsWith(ProtectedPrefix, StringComparison.Ordinal))
                {
                    // Written in plain text by an earlier version, protect it from now on
                    this.UpdateWifiRefreshToken(stored);
                    return stored;
                }

                try
                {
                    var unprotected = ProtectedData.Unprotect(
                        Convert.FromBase64String(stored.Substring(ProtectedPrefix.Length)),
                        optionalEntropy: null,
                        scope: DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(unprotected);
                }
                catch (Exception e) when (e is CryptographicException || e is FormatException)
                {
                    // Not readable anymore (for example a profile copied from another computer),
                    // the user has to log in again
                    Debug.WriteLine("Unable to read the stored refresh token: " + e.Message);
                    return null;
                }
            }
        }

        /// <summary>
        /// Marks a value that is encrypted for the current Windows user (DPAPI)
        /// </summary>
        private const string ProtectedPrefix = "dpapi:";

        public static RegistryStore Instance => new();

        public override void AddConfiguredWLANProfile(WLANProfile profile)
        {
            var currentProfiles = GetValue<ImmutableHashSet<WLANProfile>>(ConfiguredWLANProfilesEntry) ?? ImmutableHashSet<WLANProfile>.Empty;

            var newProfiles = currentProfiles.Add(profile);

            SetValue(ConfiguredWLANProfilesEntry, newProfiles);
        }

        public override void RemoveConfiguredWLANProfile(WLANProfile profile)
        {
            var currentProfiles = GetValue<ImmutableHashSet<WLANProfile>>(ConfiguredWLANProfilesEntry);

            if (currentProfiles == null)
            {
                return;
            }
            var newProfiles = currentProfiles.Remove(profile);

            SetValue(ConfiguredWLANProfilesEntry, newProfiles);
        }

        public override void AddInstalledCertificate(Certificate certificate)
        {
            var currentCertificates = GetValue<ImmutableHashSet<Certificate>>(InstalledCertificatesEntry) ?? ImmutableHashSet<Certificate>.Empty;

            var newCertificates = currentCertificates.Add(certificate);

            SetValue(InstalledCertificatesEntry, newCertificates);
        }

        public override void RemoveInstalledCertificate(Certificate certificate)
        {
            var currentCertificates = GetValue<ImmutableHashSet<Certificate>>(InstalledCertificatesEntry);

            if (currentCertificates == null)
            {
                return;
            }
            var newCertificates = currentCertificates.Remove(certificate);

            SetValue(InstalledCertificatesEntry, newCertificates);
        }

        /// <summary>
        /// How the last renewals of the client certificate went, never null
        /// </summary>
        public RefreshState RefreshState => GetValue<RefreshState>(RefreshStateEntry) ?? new RefreshState();

        public void UpdateRefreshState(RefreshState? state)
        {
            SetValue(RefreshStateEntry, state);
        }

        public override void UpdateIdentity(string userName, IdentityProviderInfo provider)
        {
            SetValue(UserNameEntry, userName);
            SetValue(IdentityProviderEntry, provider);

            // A new configuration: what went wrong with the renewal of the previous one is history
            this.UpdateRefreshState(null);
        }

        public override void UpdateIdentity(IdentityProviderInfo? provider)
        {
            SetValue(IdentityProviderEntry, provider);
        }

        public override void ClearIdentity()
        {
            this.UpdateIdentity(null);
        }

        public override void UpdateWifiEndpoint(WifiEndpoint? endpoint)
        {
            SetValue(LetsWifiEndpointsEntry, endpoint);
        }

        public override void ClearWifiEndpoint()
        {
            this.UpdateWifiEndpoint(null);
        }

        public override void UpdateWifiRefreshToken(string? refreshToken)
        {
            // The refresh token gives access to new client certificates, so it is not stored in plain text
            // but encrypted with a key that only the current Windows user can use
            var stored = string.IsNullOrEmpty(refreshToken)
                ? null
                : ProtectedPrefix + Convert.ToBase64String(ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(refreshToken),
                    optionalEntropy: null,
                    scope: DataProtectionScope.CurrentUser));
            SetValue(LetsWifiRefreshTokenEntry, stored);
        }

        public override void ClearWifiRefreshToken()
        {
            this.UpdateWifiRefreshToken(null);
        }

        private readonly static string AppRegistryNamespace = $"HKEY_CURRENT_USER\\Software\\{Settings.ApplicationName}";

        private static T? GetValue<T>(string key)
        {
            try
            {
                var value = (string?)Registry.GetValue(AppRegistryNamespace, key, null);

                if (value == null || value == "null")
                {
                    return default;
                }
                return JsonConvert.DeserializeObject<T>(value);
            }
            catch (JsonReaderException)
            {
                return default;
            }
        }

        private static void SetValue<T>(string key, T value)
        {
            var serialized = JsonConvert.SerializeObject(value);

            if (serialized != (string?)Registry.GetValue(AppRegistryNamespace, key, null)) // only write when we make a change
            {
                Debug.WriteLine("Write to {0}\\{1}: {2}", AppRegistryNamespace, key, serialized);
                Registry.SetValue(AppRegistryNamespace, key, serialized);
            }
        }
    }
}
