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
    /// <summary>
    /// Do not check for, nor install, updates of the application (DWORD, 1 = disabled)
    /// </summary>
    public const string DisableAutoUpdateName = "DisableAutoUpdate";

    /// <summary>
    /// Id of the organisation in the discovery, which is selected for the user (string)
    /// </summary>
    public const string InstitutionIdName = "InstitutionId";

    /// <summary>
    /// Id of the profile of the organisation, which is selected for the user (string).
    /// Not needed when the organisation has one profile.
    /// </summary>
    public const string ProfileIdName = "ProfileId";

    /// <summary>
    /// Show the login page in a window of the application, which logs in with the Windows account
    /// of the user when the organisation supports that, instead of in the webbrowser (DWORD, 1 = enabled)
    /// </summary>
    public const string EmbeddedLoginName = "EmbeddedLogin";

    /// <summary>
    /// Write every step to the log file, instead of only the main steps and the errors (DWORD, 1 = enabled)
    /// </summary>
    public const string VerboseLoggingName = "VerboseLogging";

    /// <summary>
    /// Where the application looks for updates of itself: off, website, github or custom (string).
    /// Only read from HKEY_LOCAL_MACHINE.
    /// </summary>
    public const string UpdateSourceName = "UpdateSource";

    /// <summary>
    /// The https address of the update server, for the update source custom (string).
    /// Only read from HKEY_LOCAL_MACHINE.
    /// </summary>
    public const string UpdateUrlName = "UpdateUrl";

    /// <summary>
    /// The names of all settings, for the diagnostics
    /// </summary>
    public static readonly string[] Names =
    {
        InstitutionIdName, ProfileIdName, EmbeddedLoginName, DisableAutoUpdateName, UpdateSourceName, UpdateUrlName, VerboseLoggingName
    };

    /// <summary>
    /// Settings that decide where executable code is downloaded from. They are only read from
    /// HKEY_LOCAL_MACHINE: a user, or software running as the user, can write the settings of the user
    /// and must not be able to point the application to another update server.
    /// </summary>
    public static readonly string[] MachineOnlyNames = { UpdateSourceName, UpdateUrlName };

    public static bool IsMachineOnly(string name) => Array.IndexOf(MachineOnlyNames, name) >= 0;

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
