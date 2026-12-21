using EduRoam.Connect;
using EduRoam.Connect.Store;
using EduRoam.Connect.Tasks;

using ManagedNativeWifi;

using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Microsoft.Win32.TaskScheduler;

using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace App.Library.Utility;

/// <summary>
/// Collects what a helpdesk or administrator needs to find out why the network does not work for a user
/// in one .zip file: the log files, the settings, and the state of the Wi-Fi profiles, certificates and
/// scheduled tasks of the current user.
/// Passwords, private keys and tokens are never included.
/// </summary>
public static class DiagnosticsReport
{
    private const string WlanEventLog = "Microsoft-Windows-WLAN-AutoConfig/Operational";
    private const int MaxWlanEvents = 300;

    public static string ApplicationVersion
    {
        get
        {
            var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString()
                ?? "unknown";
        }
    }

    public static string ApplicationPath
    {
        get
        {
            try
            {
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                return process.MainModule?.FileName ?? "unknown";
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is NotSupportedException)
            {
                return "unknown";
            }
        }
    }

    /// <summary>
    /// The version of Windows from the registry, because Windows tells an application
    /// an older version than the real one when it does not declare support for it.
    /// </summary>
    public static string WindowsVersion
    {
        get
        {
            var architecture = $"{RuntimeInformation.ProcessArchitecture} process on {RuntimeInformation.OSArchitecture}";
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key != null)
                {
                    return $"Windows build {key.GetValue("CurrentBuild")}.{key.GetValue("UBR")} ({key.GetValue("DisplayVersion")}), {architecture}";
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)
            {
                // use what Windows tells us
            }

            return $"{Environment.OSVersion}, {architecture}";
        }
    }

    /// <summary>
    /// The file that is written when no file is asked for: on the desktop of the user, where it is easy to find
    /// </summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        $"{Settings.Settings.ApplicationName}-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");

    /// <summary>
    /// Writes the diagnostics to a .zip file
    /// </summary>
    /// <param name="path">The file to write, <see cref="DefaultPath"/> when empty</param>
    /// <returns>The file that was written</returns>
    public static string Create(string? path = null)
    {
        path = string.IsNullOrWhiteSpace(path) ? DefaultPath : Path.GetFullPath(Environment.ExpandEnvironmentVariables(path!));

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        AppLog.Logger.LogInformation("Writing the diagnostics to {Path}", path);

        using (var file = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
        {
            var profiles = new List<(string Name, string Xml)>();

            AddText(zip, "report.txt", CreateReport(profiles));
            AddText(zip, "wlan-events.txt", Section(WriteWlanEvents));

            foreach (var (name, xml) in profiles)
            {
                AddText(zip, $"profiles/{SafeFileName(name)}.xml", xml);
            }

            AddLogFiles(zip);
        }

        return path;
    }

    private static string CreateReport(List<(string Name, string Xml)> profiles)
    {
        var report = new StringBuilder();

        void Add(string title, Action<StringBuilder> write)
        {
            report.AppendLine(title);
            report.AppendLine(new string('=', title.Length));
            report.Append(Section(write));
            report.AppendLine();
        }

        report.AppendLine($"Diagnostics of {Settings.Settings.ApplicationName}, created {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        report.AppendLine("This file has no passwords, private keys or tokens. It does have the name of the user, the computer and the organisation.");
        report.AppendLine();

        Add("Application", WriteApplication);
        Add("Settings of the administrator", WriteSettings);
        Add("Configuration of the user", WriteConfiguration);
        Add("Wi-Fi", text => WriteWifi(text, profiles));
        Add("Certificates installed by the application", WriteCertificates);
        Add("Scheduled tasks", WriteScheduledTasks);

        return report.ToString();
    }

    /// <summary>
    /// A part of the report. When it cannot be made, the reason is in the report and the other parts are still made.
    /// </summary>
    private static string Section(Action<StringBuilder> write)
    {
        var text = new StringBuilder();
        try
        {
            write(text);
        }
        catch (Exception e)
        {
            text.AppendLine($"Not available: {e.GetType().Name}: {e.Message}");
            AppLog.Logger.LogWarning(e, "A part of the diagnostics is not available");
        }

        return text.ToString();
    }

    private static void WriteApplication(StringBuilder text)
    {
        text.AppendLine($"Application:      {Settings.Settings.ApplicationName} {ApplicationVersion}");
        text.AppendLine($"Started from:     {ApplicationPath}");
        text.AppendLine($"Windows:          {WindowsVersion}");
        text.AppendLine($"Language:         {CultureInfo.CurrentUICulture.Name}");
        text.AppendLine($"Computer:         {Environment.MachineName}");
        text.AppendLine($"User:             {Environment.UserDomainName}\\{Environment.UserName}");
        text.AppendLine($"As administrator: {YesNo(StatusTask.RunAsAdministrator)}");
        text.AppendLine($"Updates:          {(Install.SelfInstaller.DefaultInstance.IsRunningInGlobalInstallLocation ? "not by itself, installed in Program Files: deploy a newer package" : UpdateChecker.Source.Description)}");
        text.AppendLine($"Log files:        {ServicesConfiguration.LogDirectory}");
        text.AppendLine($"Windows event log: {(WindowsEventLogTarget.IsSourceRegistered(Settings.Settings.ApplicationName) ? $"warnings and errors are written to the {WindowsEventLogTarget.LogName} log, source {Settings.Settings.ApplicationName}" : "not used, the event source is not registered (the .msi registers it)")}");
    }

    private static void WriteSettings(StringBuilder text)
    {
        var any = false;
        foreach (var name in Policy.Names)
        {
            var first = true;
            foreach (var (location, value) in Policy.GetLocations(name))
            {
                any = true;
                text.AppendLine($"{name} = {value}   ({location}{(first ? string.Empty : ", overruled by the location above unless it is a switch")})");
                first = false;
            }
        }

        if (!any)
        {
            text.AppendLine("None");
        }
    }

    private static void WriteConfiguration(StringBuilder text)
    {
        var store = RegistryStore.Instance;
        var identity = store.IdentityProvider;

        if (identity == null)
        {
            text.AppendLine("No organisation is configured for this user");
        }
        else
        {
            var provider = identity.Value;
            text.AppendLine($"Organisation:       {provider.DisplayName} (id {provider.InstId})");
            text.AppendLine($"Profile:            {provider.ProfileId}");
            text.AppendLine($"Login in browser:   {YesNo(provider.IsOauth)}");
            text.AppendLine($"Method (SSID):      {Describe(provider.EapTypeSsid)}");
            text.AppendLine($"Method (Passpoint): {Describe(provider.EapTypeHs2)}");
            text.AppendLine($"Valid from:         {Date(provider.NotBefore)}");
            text.AppendLine($"Valid until:        {Date(provider.NotAfter)}{(provider.NotAfter < DateTime.Now ? "   EXPIRED" : string.Empty)}");
        }

        text.AppendLine($"User name:          {store.Username ?? "-"}");

        var endpoint = store.WifiEndpoint;
        text.AppendLine($"Renewal:            {(store.IsRefreshable ? "possible without the user" : "not possible without the user")}");
        text.AppendLine($"  token:            {(string.IsNullOrEmpty(store.WifiRefreshToken) ? "not stored" : "stored (not shown)")}");
        text.AppendLine($"  token address:    {endpoint?.TokenEndpoint?.ToString() ?? "-"}");
        text.AppendLine($"  profile address:  {endpoint?.EapEndpoint?.ToString() ?? "-"}");

        var refresh = store.RefreshState;
        text.AppendLine($"  last attempt:     {(refresh.LastAttempt == null ? "none that contacted the server" : $"{Date(refresh.LastAttempt)}, {refresh.LastResult}")}"
            + (refresh.NeedsLogin ? "   THE USER HAS TO LOG IN AGAIN" : string.Empty));
        text.AppendLine($"  last success:     {Date(refresh.LastSuccess)}");
        text.AppendLine($"  failed in a row:  {refresh.Failures}");

        var status = StatusReport.Create();
        text.AppendLine($"Status:             {status.Status} ({status.ExitCode}): {status.Description}");
    }

    private static void WriteWifi(StringBuilder text, List<(string Name, string Xml)> profiles)
    {
        if (!EduRoamNetwork.IsWlanServiceApiAvailable())
        {
            text.AppendLine("The Wi-Fi service of Windows (WLAN AutoConfig) is not available: there is no Wi-Fi adapter or the service is not running");
            return;
        }

        text.AppendLine("Adapters:");
        foreach (var adapter in NativeWifi.EnumerateInterfaceConnections())
        {
            text.AppendLine($"  {adapter.Description} ({adapter.Id}): {adapter.State}, radio {(adapter.IsRadioOn ? "on" : "off")}"
                + (adapter.IsConnected ? $", connected with profile {adapter.ProfileName}" : string.Empty));
        }

        var inRange = new HashSet<string>(NativeWifi.EnumerateAvailableNetworkSsids().Select(ssid => ssid.ToString()), StringComparer.Ordinal);
        var installed = NativeWifi.EnumerateProfiles().ToList();
        var configured = RegistryStore.Instance.ConfiguredWLANProfiles;

        text.AppendLine();
        text.AppendLine("Profiles installed by the application:");
        if (configured.Count == 0)
        {
            text.AppendLine("  None");
        }

        foreach (var profile in configured.OrderBy(profile => profile.ProfileName, StringComparer.OrdinalIgnoreCase))
        {
            var inWindows = installed.FirstOrDefault(pack => pack.Interface.Id == profile.InterfaceId && pack.Name == profile.ProfileName);

            text.AppendLine($"  {profile.ProfileName} on {profile.InterfaceId}: {(profile.IsHs2 ? "Passpoint" : "SSID")}, "
                + $"credentials {(profile.HasUserData ? "installed" : "NOT installed")}, "
                + (inWindows == null ? "NOT in Windows anymore" : $"in Windows ({inWindows.ProfileType}, {inWindows.Document.Authentication}/{inWindows.Document.Encryption}, connects automatically: {YesNo(inWindows.Document.IsAutoConnectEnabled)})")
                + (profile.IsHs2 ? string.Empty : $", network in range: {YesNo(inRange.Contains(profile.ProfileName))}"));

            if (inWindows != null && !profiles.Any(known => known.Name == inWindows.Name))
            {
                profiles.Add((inWindows.Name, Redaction.WlanProfile(inWindows.Document.Xml)));
            }
        }

        // Another profile for the same network is a common reason for Windows to use the wrong settings
        text.AppendLine();
        text.AppendLine($"All Wi-Fi profiles in Windows ({installed.Count}):");
        foreach (var pack in installed)
        {
            text.AppendLine($"  {pack.Position,2}. {pack.Name} on {pack.Interface.Description}: {pack.ProfileType}, {pack.Document.Authentication}/{pack.Document.Encryption}");
        }
    }

    /// <summary>
    /// Where Windows keeps the private key of a certificate
    /// </summary>
    private static string KeyLocation(X509Certificate2 certificate)
    {
        if (!certificate.HasPrivateKey)
        {
            return string.Empty;
        }

        var provider = EduRoam.Connect.Install.PlatformKey.ProviderOf(certificate);
        return EduRoam.Connect.Install.PlatformKey.IsInPlatform(certificate)
            ? $", in the TPM ({provider})"
            : $", kept by Windows on disk ({provider ?? "unknown provider"})";
    }

    private static void WriteCertificates(StringBuilder text)
    {
        text.AppendLine($"TPM: {EduRoam.Connect.Install.PlatformKey.Describe() ?? "none that can be used"}");
        text.AppendLine();

        var certificates = RegistryStore.Instance.InstalledCertificates;
        if (certificates.Count == 0)
        {
            text.AppendLine("None");
            return;
        }

        foreach (var certificate in certificates.OrderBy(certificate => certificate.StoreName).ThenBy(certificate => certificate.Subject, StringComparer.OrdinalIgnoreCase))
        {
            text.AppendLine($"{certificate.StoreLocation}\\{certificate.StoreName}: {certificate.Subject}");
            text.AppendLine($"  Issuer:      {certificate.Issuer}");
            text.AppendLine($"  Thumbprint:  {certificate.Thumbprint}");
            text.AppendLine($"  Valid:       {Date(certificate.NotBefore)} until {Date(certificate.NotAfter)}{(certificate.NotAfter < DateTime.Now ? "   EXPIRED" : string.Empty)}");

            try
            {
                using var store = new X509Store(certificate.StoreName, certificate.StoreLocation);
                store.Open(OpenFlags.ReadOnly);
                var found = store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false);

                text.AppendLine(found.Count == 0
                    ? "  In Windows:  NO, it was removed"
                    : $"  In Windows:  yes{(certificate.StoreName == StoreName.My ? $", private key present: {YesNo(found[0].HasPrivateKey)}{KeyLocation(found[0])}" : string.Empty)}");
            }
            catch (System.Security.Cryptography.CryptographicException e)
            {
                text.AppendLine($"  In Windows:  unknown, {e.Message}");
            }
        }
    }

    private static void WriteScheduledTasks(StringBuilder text)
    {
        using var service = new TaskService();
        var folderPath = $"\\{Settings.Settings.ApplicationName}\\{Environment.UserName}";

        TaskFolder? folder = null;
        try
        {
            folder = service.GetFolder(folderPath);
        }
        catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException || e is COMException)
        {
            // no tasks for this user
        }

        if (folder == null || folder.Tasks.Count == 0)
        {
            text.AppendLine($"None in {folderPath}: the certificate is not renewed automatically");
            return;
        }

        foreach (var task in folder.Tasks)
        {
            text.AppendLine($"{task.Path}: {task.State}{(task.Enabled ? string.Empty : ", DISABLED")}");
            text.AppendLine($"  Last run:  {(task.LastRunTime.Year < 2000 ? "never" : $"{Date(task.LastRunTime)}, result 0x{task.LastTaskResult:X}")}");
            text.AppendLine($"  Next run:  {(task.NextRunTime.Year < 2000 ? "-" : Date(task.NextRunTime))}");
            foreach (var action in task.Definition.Actions)
            {
                text.AppendLine($"  Action:    {action}");
            }
        }
    }

    /// <summary>
    /// What Windows itself logged about Wi-Fi in the last day. When the login to the network is refused,
    /// the reason is here and not in the log of the application.
    /// </summary>
    private static void WriteWlanEvents(StringBuilder text)
    {
        text.AppendLine($"The last events (at most {MaxWlanEvents}, of the last 24 hours) of the Windows log {WlanEventLog}, newest first");
        text.AppendLine();

        var query = new EventLogQuery(WlanEventLog, PathType.LogName, "*[System[TimeCreated[timediff(@SystemTime) <= 86400000]]]")
        {
            ReverseDirection = true
        };

        using var reader = new EventLogReader(query);
        var count = 0;
        for (var record = reader.ReadEvent(); record != null && count < MaxWlanEvents; record = reader.ReadEvent())
        {
            using (record)
            {
                string? description;
                try
                {
                    description = record.FormatDescription();
                }
                catch (EventLogException)
                {
                    description = null;
                }

                description ??= string.Join("; ", record.Properties.Select(property => Convert.ToString(property.Value, CultureInfo.InvariantCulture)));

                text.AppendLine($"{record.TimeCreated:yyyy-MM-dd HH:mm:ss}  {record.LevelDisplayNameOrLevel(),-11}  event {record.Id}");
                text.AppendLine("  " + Redaction.WlanProfile(description).Trim().Replace("\n", "\n  "));
                count++;
            }
        }

        if (count == 0)
        {
            text.AppendLine("No events");
        }
    }

    private static string LevelDisplayNameOrLevel(this EventRecord record)
    {
        try
        {
            return record.LevelDisplayName ?? $"level {record.Level}";
        }
        catch (EventLogException)
        {
            return $"level {record.Level}";
        }
    }

    private static void AddLogFiles(ZipArchive zip)
    {
        try
        {
            var directory = new DirectoryInfo(ServicesConfiguration.LogDirectory);
            if (!directory.Exists)
            {
                return;
            }

            foreach (var log in directory.GetFiles("*.log"))
            {
                var entry = zip.CreateEntry($"logs/{log.Name}", CompressionLevel.Optimal);
                entry.LastWriteTime = log.LastWriteTime;

                // The log of today is in use by this application, and maybe by the scheduled task
                using var source = new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var target = entry.Open();
                source.CopyTo(target);
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            AppLog.Logger.LogWarning(e, "Not all log files are in the diagnostics");
        }
    }

    private static void AddText(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.Write(text);
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(character => invalid.Contains(character) || character == '/' || character == '\\' ? '_' : character).ToArray());
    }

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string Date(DateTime? date) => date == null ? "-" : date.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Describe((EduRoam.Connect.Eap.EapType outer, EduRoam.Connect.Eap.InnerAuthType inner)? method)
        => method == null ? "-" : $"{method.Value.outer}/{method.Value.inner}";
}
