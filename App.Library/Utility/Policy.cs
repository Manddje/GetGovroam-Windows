using App.Settings;

using Microsoft.Win32;

using System;
using System.Collections.Generic;

namespace App.Library.Utility;

/// <summary>
/// Settings that an administrator can deploy to managed computers through the registry
/// (Intune, Group Policy). They are read from, in this order:
/// <list type="bullet">
/// <item>HKEY_LOCAL_MACHINE\Software\Policies\&lt;application&gt;</item>
/// <item>HKEY_LOCAL_MACHINE\Software\&lt;application&gt;</item>
/// <item>HKEY_CURRENT_USER\Software\Policies\&lt;application&gt;</item>
/// <item>HKEY_CURRENT_USER\Software\&lt;application&gt;</item>
/// </list>
/// The first location that has the value wins, so the machine wide setting cannot be overruled by a user.
/// A switch like DisableAutoUpdate is on when it is on in any of the locations.
/// The settings in <see cref="MachineOnlyNames"/> are only read from HKEY_LOCAL_MACHINE.
/// </summary>
public static class Policy
{
    public const string DisableAutoUpdateName = PolicyNames.DisableAutoUpdate;
    public const string InstitutionIdName = PolicyNames.InstitutionId;
    public const string ProfileIdName = PolicyNames.ProfileId;
    public const string EmbeddedLoginName = PolicyNames.EmbeddedLogin;
    public const string VerboseLoggingName = PolicyNames.VerboseLogging;
    public const string UpdateSourceName = PolicyNames.UpdateSource;
    public const string UpdateUrlName = PolicyNames.UpdateUrl;

    /// <summary>
    /// The names of all settings, for the diagnostics. They are described in <see cref="PolicyNames"/>
    /// </summary>
    public static readonly string[] Names = PolicyNames.All;

    /// <inheritdoc cref="PolicyNames.MachineOnly"/>
    public static readonly string[] MachineOnlyNames = PolicyNames.MachineOnly;

    public static bool IsMachineOnly(string name) => Array.IndexOf(MachineOnlyNames, name) >= 0;

    public static bool AutoStart => GetBoolean(PolicyNames.AutoStart);

    public static bool DisableEapConfigFile => GetBoolean(PolicyNames.DisableEapConfigFile);

    public static bool HideRemoveOptions => GetBoolean(PolicyNames.HideRemoveOptions);

    /// <summary>
    /// The address for the menu item Help, null when not set or not a web address:
    /// it is opened by Windows, and anything but a web address could start a program
    /// </summary>
    public static string? HelpUrl
    {
        get
        {
            var value = GetString(PolicyNames.HelpUrl);
            return Uri.TryCreate(value, UriKind.Absolute, out var url)
                && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
                ? url.AbsoluteUri
                : null;
        }
    }

    public static string? UpdateSource => GetString(UpdateSourceName);

    public static string? UpdateUrl => GetString(UpdateUrlName);

    public static bool EmbeddedLogin => GetBoolean(EmbeddedLoginName);

    public static bool VerboseLogging => GetBoolean(VerboseLoggingName);

    public static bool DisableAutoUpdate => GetBoolean(DisableAutoUpdateName);

    public static string? InstitutionId => GetString(InstitutionIdName);

    public static string? ProfileId => GetString(ProfileIdName);

    private static bool GetBoolean(string name)
    {
        foreach (var value in GetValues(name))
        {
            try
            {
                if (Convert.ToBoolean(value))
                {
                    return true;
                }
            }
            catch (Exception e) when (e is FormatException || e is InvalidCastException)
            {
                // not a boolean, ignore
            }
        }

        return false;
    }

    private static string? GetString(string name)
    {
        foreach (var value in GetValues(name))
        {
            var text = value.ToString()?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }

        return null;
    }

    private static IEnumerable<object> GetValues(string name)
    {
        foreach (var (_, value) in GetLocations(name))
        {
            yield return value;
        }
    }

    /// <summary>
    /// Where a setting is set and to what, in the order in which the locations are read
    /// </summary>
    public static IEnumerable<(string Location, object Value)> GetLocations(string name)
    {
        var application = Settings.Settings.ApplicationName;
        var hives = IsMachineOnly(name)
            ? new[] { Registry.LocalMachine }
            : new[] { Registry.LocalMachine, Registry.CurrentUser };

        foreach (var hive in hives)
        {
            foreach (var path in new[] { $@"Software\Policies\{application}", $@"Software\{application}" })
            {
                object? value = null;
                try
                {
                    using var key = hive.OpenSubKey(path);
                    value = key?.GetValue(name);
                }
                catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException)
                {
                    // not allowed to read this location, try the next
                }

                if (value != null)
                {
                    yield return ($@"{hive.Name}\{path}", value);
                }
            }
        }
    }
}
