
using Microsoft.Win32;
using Microsoft.Win32.TaskScheduler;

using Semver;

using System;
using System.Diagnostics;
using System.IO;
using EduRoam.Connect.Tasks;
using App.Library.Utility;
using Microsoft.Extensions.Logging;

namespace App.Library.Install
{
    /// <summary>
    /// Because reinventing the wheel is fun.
    /// This is probably not achievable with the provided installer?
    /// </summary>
	public partial class SelfInstaller
    {
        private readonly string applicationIdentifier;
        private ApplicationMeta applicationMetadata;

        public SelfInstaller(
            string applicationIdentifier,
            ApplicationMeta applicationMetadata)
        {
            this.applicationIdentifier = applicationIdentifier
                ?? throw new ArgumentNullException(paramName: nameof(applicationIdentifier));

            applicationMetadata.SetRequired(this);
            applicationMetadata.Nullcheck();
            this.applicationMetadata = applicationMetadata;
        }

        public static SelfInstaller DefaultInstance => new(
            applicationIdentifier: Settings.Settings.ApplicationName,
            applicationMetadata: new ApplicationMeta()
            {
                DisplayName = Settings.Settings.ApplicationName,  // [REQUIRED] ProductName
                Publisher = Settings.Settings.Publisher,  // [REQUIRED] Manufacturer
                Version = RunningVersion!.ToString(),
                VersionMajor = RunningVersion!.Major.ToString(),
                VersionMinor = RunningVersion!.Minor.ToString(),
                HelpLink = Settings.Settings.HelpUrl,  // ARPHELPLINK
                HelpTelephone = null!,  // ARPHELPTELEPHONE
                InstallSource = null!,  // SourceDir
                URLInfoAbout = null!,  // ARPURLINFOABOUT
                URLUpdateInfo = null!,  // ARPURLUPDATEINFO
                AuthorizedCDFPrefix = null!,  // ARPAUTHORIZEDCDFPREFIX
                Comments = null!,  // [NICE TO HAVE] ARPCOMMENTS. Comments provided to the Add or Remove Programs control panel.
                Contact = null!,  // [NICE TO HAVE] ARPCONTACT. Contact provided to the Add or Remove Programs control panel.
                Language = null,  // ProductLanguage
                Readme = null!,  // [NICE TO HAVE] ARPREADME. Readme provided to the Add or Remove Programs control panel.
                SettingsIdentifier = null!,  // MSIARPSETTINGSIDENTIFIER. contains a semi-colon delimited list of the registry locations where the application stores a user's settings and preferences.
                NoRepair = true,
                NoModify = true,
            }
        );

        // Shorthands

        public static string AppdataLocalDir
        {
            get => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        public static string ProgramFilesDir
        {
            get => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        }

        public static string UserStartmenuProgramsDir
        {
            get => Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        }

        public static string RunningExePath
        {
            get => Process.GetCurrentProcess().MainModule!.FileName!;
        }

        public static string UserTemporaryDir
        {
            get => AppdataLocalDir + Path.DirectorySeparatorChar + "Temp";
        }

        public string UserInstallDir
        {
            get => AppdataLocalDir + Path.DirectorySeparatorChar + this.applicationIdentifier;
        }
        public string GlobalInstallDir
        {
            get => ProgramFilesDir + Path.DirectorySeparatorChar + this.applicationIdentifier;
        }

        public string UserInstallExePath
        {
            get => this.UserInstallDir + Path.DirectorySeparatorChar + this.applicationIdentifier + ".exe";
        }

        public string GlobalInstallExePath
        {
            get => this.GlobalInstallDir + Path.DirectorySeparatorChar + this.applicationIdentifier + ".exe";
        }

        public string UninstallDir
        {
            get => UserTemporaryDir + Path.DirectorySeparatorChar + this.applicationIdentifier + ".delete";
        }

        // TODO: add /Refresh as a property

        public string UserUninstallCommand
        {
            get => "\"" + this.UserInstallExePath + "\" /uninstall /verbose";
        }

        public string UserStartMenuLnkPath
        {
            get => UserStartmenuProgramsDir + Path.DirectorySeparatorChar + this.applicationIdentifier + ".lnk";
        }

        // Public interface

        /// <summary>
        /// If false, it is probably running from %HOME%/Downloads or something
        /// </summary>
        public bool IsUserInstalled
        {
            get => System.IO.File.Exists(this.UserInstallExePath);
        }
        public bool IsGloballyInstalled
        {
            get=> System.IO.File.Exists(this.GlobalInstallExePath);
        }
        public bool IsInstalled
        {
            get => this.IsUserInstalled || this.IsGloballyInstalled;
        }
        public string? InstalledExePath
        {
            get => this.IsGloballyInstalled ? this.GlobalInstallExePath : this.IsUserInstalled ? this.UserInstallExePath : null;
        }
        public static SemVersion? RunningVersion { 
            get => _getFileVersion(RunningExePath); 
        }

        /// <summary>
        /// If false, it is probably running from %HOME%/Downloads or something
        /// </summary>
        public bool IsRunningInUserInstallLocation
        {
            get => string.Equals(this.UserInstallExePath, RunningExePath, StringComparison.OrdinalIgnoreCase);
        }

        public bool IsRunningInGlobalInstallLocation
        {
            get => string.Equals(this.GlobalInstallExePath, RunningExePath, StringComparison.OrdinalIgnoreCase);
        }
        public bool UpdateWithFile(string path, bool deleteSource)
        {
            if(this.IsUserInstalled)
            {
                if (!this.CanUpdateUserInstalled(this.GetFileVersion(path)))
                {
                    return false;
                }
                if (!this.InstallToUserLocal(path, deleteSource))
                {
                    return false;
                }
                this.SetUserInstalledState(true);
                if (deleteSource)
                {
                    TryDelete(path);
                }
                return true;
            }
            else
            {
                return this.EnsureIsInstalled(path);
            }
        }
        public bool EnsureIsInstalled(string? path = null)
        {
            if (!this.IsGloballyInstalled) {
                if (!this.IsUserInstalled
                    || path == null
                    ? this.IsRunningNewerThanUserInstalled()
                    : this.CanUpdateUserInstalled(this.GetFileVersion(path))
                )
                {
                    if (!this.InstallToUserLocal(path))
                    {
                        return false;
                    }
                    this.SetUserInstalledState(true);
                }
            }
            this.SetFileAssociationRegistered(true);
            this.SetStartMenuEntry(true);
            return true;
        }
        /// <summary>
        /// Uninstalls the program, this will also remove all configuration unless the application is also globally installed
        /// </summary>
        /// <param name="shutdownAction">a action which will shut down the application in the way you want, receives true on successful uninstall</param>
        /// <returns>Whether removing succeeded, same value as was passed to shutdownAction</returns>
        /// <param name="beforeRemovingFile">
        /// Called when everything but the application itself is removed. The last moment to show something:
        /// after it the application is removed, and has to end before that can be completed
        /// </param>
        public bool EnsureIsUserUninstalled(System.Action? beforeRemovingFile = null)
        {
            if (!this.IsGloballyInstalled) try
            {
                RemoveWiFiConfigurationTask.Remove(omitRootCa: false);
            }
            catch (Exception)
            {
                return false;
            }

            this.CleanupRegistry();

            this.SetStartMenuEntry(false);
            if (this.IsGloballyInstalled)
            {
                // The network configuration stays, so its renewal and the file type have to stay as well:
                // they are handed to the installation for all users
                this.PointScheduledTasksToInstalled();
                this.PointFileAssociationToInstalled();
            }
            else
            {
                this.SetScheduledTask(false);
                this.SetFileAssociationRegistered(false);
            }

            beforeRemovingFile?.Invoke();

            if (this.DeleteFromUserLocal())
            {
                this.SetUserInstalledState(false);
                return true;
            }
            return false;
        }

        private void CleanupRegistry()
        {
            // remove autorun registry entries (we don't make these, but a very old version of the app did, so remove those)
            Debug.WriteLine("Delete registry value: Software\\Microsoft\\Windows\\CurrentVersion\\Run\\" + this.applicationIdentifier);
            using (var key = Registry.CurrentUser
                    .OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true))
            {
                key?.DeleteValue(this.applicationIdentifier, false);
            }
        }

        /// <summary>
        /// Installs the running EXE to %USER%/AppData/Local,
        /// registering it to the registry for the current user
        /// </summary>
        /// <param name="path">Path of the file to install, null for the currently running file</param>
        /// <param name="tryMove">Normally the installation is done by copying the file, removing all metadata, but with this setting the file is moved instead; if moving fails the normal copy method is used regardless</param>
        private bool InstallToUserLocal(string? path, bool tryMove = false)
        {
            path = path ?? RunningExePath;

            if (path == null || path == this.UserInstallExePath || !System.IO.File.Exists(path))
            {
                throw new ArgumentException("Invalid path for application to install: " + path, nameof(path));
            }
            if (!this.IsSameApplication(path))
            {
                throw new ArgumentException("Path to install is a different application: " + path, nameof(path));
            }

            // Create target install directory
            if (!Directory.Exists(this.UserInstallDir))
            {
                Directory.CreateDirectory(this.UserInstallDir);
            }

            if (System.IO.File.Exists(this.UserInstallExePath))
            {
                // Version 4.2.0 and 4.2.1 will call us with /install, running from user install exe path.
                // We're on a temporary location, and the user install exe is also still running.
                // This would be a deadlock since we can't install and they won't quit.
                // But we can try to move the user installed exe somewhere else instead.
                // Actually, let's do that anyway, so rollback gets easier.

                var tryDelete = false;
                SemVersion? version = null;
                try
                {
                    version = this.GetFileVersion(this.UserInstallExePath);
                }
                catch (Exception) {}

                var moveTarget = version == null ? null
                    : this.UserInstallDir + Path.DirectorySeparatorChar + this.applicationIdentifier + "-" + version + ".exe";
                while (moveTarget == null || !TryDelete(moveTarget))
                {
                    // The rename target exists already, then we'll move the existing exe to
                    // AppData\Local\Temp instead, and try to delete it.
                    moveTarget = this.UninstallDir + Path.DirectorySeparatorChar + this.applicationIdentifier + "_exe-" + Guid.NewGuid() + ".delete";
                    tryDelete = true;
                }

                if (tryDelete) {
                    // We try to delete the currently installed file
                    DeleteOrMoveFile(this.UserInstallExePath, moveTarget, this.UninstallDir);
                }
                else
                {
                    // We try to rename the currently installed file to <appname>-<version>.exe
                    MoveFile(this.UserInstallExePath, moveTarget);
                }
            }

            if (tryMove && MoveFile(path, this.UserInstallExePath))
            {
                return true;
            }

            // write executable, not retaining Zone.Identifier NTFS stream
            /*
            File.Copy(ThisExePath, InstallExePath, overwrite: true); // BAD: keeps NTFS streams which we don't want
            */
            //
            // Reading and writing manually works better, because then the resulting .exe can be opened
            // at startup or by the scheduler without the user getting "Are you sure you want to run this software?"
            var binaryExe = System.IO.File.ReadAllBytes(path);
            System.IO.File.WriteAllBytes(this.UserInstallExePath, binaryExe);
            return true;
        }
        /// <summary>
        /// Removes the installed executable when its running from installed location
        /// </summary>
        public bool DeleteFromUserLocal()
        {
            var uninstallTempFile = this.UninstallDir + Path.DirectorySeparatorChar + this.applicationIdentifier + "_exe-" + Guid.NewGuid() + ".delete";
            if (!DeleteOrMoveFile(this.UserInstallExePath, uninstallTempFile, this.UninstallDir)) return false;

            // Delete myself after 15 seconds:
            if (System.IO.File.Exists(uninstallTempFile))
            {
                // this process delays 15 seconds then deletes the moved exe file
                var extinguishMe = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/C timeout 15" +
                        "& Del " + ShellEscape(uninstallTempFile) +
                        "& Del /Q " + ShellEscape(this.UserInstallDir) +
                        "& Del /Q " + ShellEscape(this.UninstallDir) +
                        "& rmdir " + ShellEscape(this.UserInstallDir) +
                        "& rmdir " + ShellEscape(this.UninstallDir),
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    WorkingDirectory = "C:\\"
                };
                Process.Start(extinguishMe);
            }
            return true;
        }
        private static string ShellEscape(string arg)
        {
            return arg.Replace("^", "^^").Replace("&", "^&").Replace("<", "^<").Replace(">", "^>").Replace("|", "^|").Replace("%", "%%").Replace(" ", "^ ");
        }
        private static bool TryDelete(string path)
        {
            if (!System.IO.File.Exists(path))
                return true;

            try
            {
                System.IO.File.Delete(path);
            }
            catch (IOException e) { Debug.WriteLine(e); }
            catch (UnauthorizedAccessException e) { Debug.WriteLine(e); }
            return !System.IO.File.Exists(path);
        }
        private static bool DeleteOrMoveFile(string path, string moveTarget, string? moveDirectory = null)
        {
            // Maybe we can just remove it anyway, since it's not us
            if (TryDelete(path)) return true;

            // We were not allowed to remove ourselves, probably because the application is still running
            // We move the file to a Temp directory instead
            return MoveFile(path, moveTarget, moveDirectory);
        }

        private static bool MoveFile(string path, string moveTarget, string? moveDirectory = null)
        {
            try
            {
                if (moveDirectory != null)
                    Directory.CreateDirectory(moveDirectory);
                System.IO.File.Move(path, moveTarget);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        #region Installers/uninstallers for different Windows components

        public bool SetUserInstalledState(bool installed)
        {
            // The key does not exist in a profile in which no application was installed for the user before
            var installedAppsRegKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
            if (installedAppsRegKey == null)
            {
                return false;
            }
            var applicationRegKey = installedAppsRegKey.CreateSubKey(this.applicationIdentifier);

            // According to StackOverflow, this is impossible. But we've had multiple reports of it happening.
            // https://stackoverflow.com/questions/19849870/under-what-circumstances-will-registrykey-createsubkeystring-return-null
            Debug.Assert(applicationRegKey != null, "CreateSubKey returned NULL, this is a bug in the Win32 API");

            if (applicationRegKey == null)
            {
                return false;
            }
            else
            {
                if (installed)
                {
                    this.applicationMetadata.Write(
                        intWriter: (key, value) =>
                        {
                            if (value != null)
                                applicationRegKey.SetValue(key, value, RegistryValueKind.DWord);
                        },
                        strWriter: (key, value) =>
                        {
                            if (value != null)
                                applicationRegKey.SetValue(key, value);
                        }
                    );
                }
                else
                {
                    installedAppsRegKey.DeleteSubKeyTree(this.applicationIdentifier, throwOnMissingSubKey: false);
                }

                return true;
            }
        }
        public void SetFileAssociationRegistered(bool registered)
        {
            const string REGISTRY_KEY = "Software\\Classes\\.eap-config";

            if (registered)
            {
                // Add file association, to the executable that is actually installed:
                // the one in Program Files when installed for all users (by the .msi)
                var exePath = this.InstalledExePath ?? this.UserInstallExePath;
                var fileRegEapConfig = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY);
                fileRegEapConfig.CreateSubKey("shell\\open\\command").SetValue(null, $"\"{exePath}\" \"%1\"");
                // TODO: Use a document icon instead of the same icon as the exe file
                fileRegEapConfig.CreateSubKey("DefaultIcon").SetValue(null, $"{exePath}");
                fileRegEapConfig.Close();
            }
            else
            {
                // remove file association
                var fileRegEapConfig = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY);
                if (fileRegEapConfig != null)
                {
                    var subkey = fileRegEapConfig.OpenSubKey("shell\\open\\command");
                    var command = subkey?.GetValue(null) as string;
                    // If .eap-config is still ours, remove the file association
                    // Older versions wrote the path without quotes
                    if (command != null && (
                        command == $"{this.UserInstallExePath} \"%1\""
                        || command == $"\"{this.UserInstallExePath}\" \"%1\""
                        || command == $"\"{this.GlobalInstallExePath}\" \"%1\""))
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(REGISTRY_KEY, false);
                    }
                    fileRegEapConfig.Close();
                }
            }
        }
        public void SetStartMenuEntry(bool present)
        {
            if (present)
            {
                if (this.IsGloballyInstalled)
                {
                    // The installer package provides a start menu entry for all users,
                    // a personal one would point to an executable that does not exist
                    if (!this.IsUserInstalled)
                    {
                        // Clean up such an entry if an earlier version created it
                        TryDelete(this.UserStartMenuLnkPath);
                    }
                    return;
                }

                // Add shortcut to start menu
                Debug.WriteLine("Create shortcut: " + this.UserStartMenuLnkPath);
                // Windows Script Host creates the .lnk file, late bound so no COM interop assembly is needed
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType != null)
                {
                    dynamic wshell = Activator.CreateInstance(shellType)!;
                    var lnk = wshell.CreateShortcut(this.UserStartMenuLnkPath);
                    lnk.TargetPath = this.UserInstallExePath;
                    lnk.WorkingDirectory = this.UserInstallDir;
                    lnk.Save();
                }
            } else
            {
                // Remove start menu link
                Debug.WriteLine("Delete file: " + this.UserStartMenuLnkPath);
                TryDelete(this.UserStartMenuLnkPath);
            }
        }
        private const string RefreshTaskName = "Profile autorefresh";
        private const string NotificationTaskName = "Notification";

        /// <summary>
        /// The version of the definition of the scheduled tasks. Raised when the definition changes,
        /// so tasks that were registered by an earlier version of the application are replaced.
        /// </summary>
        private static readonly Version ScheduledTaskVersion = new(2, 0);

        private string ScheduledTaskFolder => string.Format("{0}\\{1}\\", this.applicationIdentifier, Environment.UserName);

        /// <summary>
        /// Registers a scheduled task that starts the application with the arguments, as the current user
        /// </summary>
        /// <returns>False when Windows refused the task; the reason is logged</returns>
        private bool RegisterTask(TaskService service, string name, string arguments, bool atLogon, params int[] hours)
        {
            try
            {
                var task = service.NewTask();
                task.Settings.AllowDemandStart = true;
                task.Settings.StartWhenAvailable = true; // run as soon as possible after a scheduled start is missed
                task.Settings.DisallowStartIfOnBatteries = false;
                task.Settings.StopIfGoingOnBatteries = false;
                task.RegistrationInfo.Version = ScheduledTaskVersion;

                if (this.applicationMetadata.Publisher != null)
                {
                    task.RegistrationInfo.Author = this.applicationMetadata.Publisher;
                }

                task.Actions.Add(new ExecAction(this.InstalledExePath, arguments: arguments));

                foreach (var hour in hours)
                {
                    task.Triggers.Add(new DailyTrigger(daysInterval: 1) { StartBoundary = DateTime.Today.AddHours(hour) });
                }

                if (atLogon)
                {
                    using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();

                    // A moment after the logon of this user, so the network has had time to connect
                    task.Triggers.Add(new LogonTrigger { UserId = identity.Name, Delay = TimeSpan.FromMinutes(1) });
                }

                service.RootFolder.RegisterTaskDefinition(name, task);
                AppLog.Logger.LogInformation("Scheduled task {Task} is registered{AtLogon}", name, atLogon ? ", also at logon" : string.Empty);
                return true;
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Runtime.InteropServices.COMException || e is ArgumentException || e is IOException)
            {
                AppLog.Logger.LogWarning(e, "Windows refused the scheduled task {Task}{AtLogon}", name, atLogon ? " with a trigger at logon" : string.Empty);
                return false;
            }
        }

        /// <summary>
        /// Replaces the scheduled tasks of this user when they were registered by an earlier version
        /// of the application, so an existing installation gets the current triggers.
        /// Does nothing when the user has no scheduled tasks.
        /// </summary>
        public void UpgradeScheduledTask()
        {
            try
            {
                using var service = new TaskService();
                using var task = service.GetTask("\\" + this.ScheduledTaskFolder + RefreshTaskName);
                if (task == null)
                {
                    return;
                }

                var version = task.Definition.RegistrationInfo.Version;
                if (version == null || version < ScheduledTaskVersion)
                {
                    AppLog.Logger.LogInformation("The scheduled tasks are replaced by those of this version");
                    this.SetScheduledTask(true);
                }
                else
                {
                    // Or when they start an executable that is not the installed one anymore
                    this.PointScheduledTasksToInstalled();
                }
            }
            catch (Exception e)
            {
                // Never let a renewal fail on its own schedule
                AppLog.Logger.LogWarning(e, "The scheduled tasks could not be checked");
            }
        }

        public void SetScheduledTask(bool installed)
        {
            using var ts = new TaskService();
            var taskDefinitionName = this.ScheduledTaskFolder;

            if (installed)
            {
                if (this.InstalledExePath == null)
                {
                    Debug.WriteLine("Unable to create scheduled task unless application is installed");
                    return;
                }

                Debug.WriteLine("Create scheduled task: " + taskDefinitionName);

                // Renews the certificate. Twice a day: a check is cheap, it only contacts the server when the
                // certificate is in the last third of its lifetime, and a missed check runs as soon as possible.
                // Also at logon, when a computer that was off for a while is most likely to be online;
                // Windows may refuse a user that trigger, then the task is registered without it.
                if (!this.RegisterTask(ts, taskDefinitionName + RefreshTaskName, "/refresh /silent", atLogon: true, 0, 12))
                {
                    this.RegisterTask(ts, taskDefinitionName + RefreshTaskName, "/refresh /silent", atLogon: false, 0, 12);
                }

                // Warns the user when the certificate is about to expire anyway
                this.RegisterTask(ts, taskDefinitionName + NotificationTaskName, "/certificate-notify", atLogon: false, 12);
            }
            else
            {
                // remove update task
                Debug.WriteLine("Delete scheduled task: " + taskDefinitionName);
                foreach (var taskName in new string[] { 
                    taskDefinitionName + NotificationTaskName, 
                    taskDefinitionName + RefreshTaskName, 
                    this.applicationIdentifier + " - Check for updated config", 
                    this.applicationIdentifier + " - Check for updated config - Toast" 
                })
                {
                    try
                    {
                        ts.RootFolder.DeleteTask(taskName, exceptionOnNotExists: false);
                    }
                    catch (System.Runtime.InteropServices.COMException e)
                    {
                        Debug.Assert(false, e.Message);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Since we remove some of the old task names,
                        // it's possible the task was created by another user and we're not allowed to remove it
                        // So we ignore this error silently
                    }
                }

                foreach (var folderName in new string[] { taskDefinitionName.TrimEnd('\\'), this.applicationIdentifier })
                {
                    try
                    {
                        ts.RootFolder.DeleteFolder(folderName, exceptionOnNotExists: false);
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                        // Exception from HRESULT: 0x80070091
                    }
                }
            }
        }
        #endregion

        #region Transition from an installation of the user to an installation for all users

        private const string UninstallRegistryKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

        private static bool SamePath(string? a, string? b)
        {
            return a != null && b != null
                && string.Equals(a.Trim().Trim('"'), b.Trim().Trim('"'), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The executables in the installation folder of the user: the application and
        /// the earlier versions that an update kept next to it
        /// </summary>
        private string[] UserInstalledExecutables()
        {
            if (!Directory.Exists(this.UserInstallDir))
            {
                return new string[0];
            }

            var files = new System.Collections.Generic.List<string>();
            if (System.IO.File.Exists(this.UserInstallExePath))
            {
                files.Add(this.UserInstallExePath);
            }
            files.AddRange(Directory.GetFiles(this.UserInstallDir, this.applicationIdentifier + "-*.exe"));
            return files.ToArray();
        }

        /// <summary>
        /// True when the application is installed for all users, and this user still has
        /// (something of) an installation of their own
        /// </summary>
        public bool HasUserInstallationNextToGlobal
        {
            get
            {
                if (!this.IsGloballyInstalled)
                {
                    return false;
                }

                try
                {
                    if (this.UserInstalledExecutables().Length > 0
                        || System.IO.File.Exists(this.UserStartMenuLnkPath)
                        || Directory.Exists(this.UninstallDir))
                    {
                        return true;
                    }

                    using var key = Registry.CurrentUser.OpenSubKey(UninstallRegistryKey + "\\" + this.applicationIdentifier);
                    return key != null;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// The executable that a scheduled task of this user starts
        /// </summary>
        /// <returns>Null when the user does not have the task</returns>
        private string? ScheduledTaskTarget(TaskService service, string name)
        {
            using var task = service.GetTask("\\" + this.ScheduledTaskFolder + name);
            if (task == null)
            {
                return null;
            }

            foreach (var action in task.Definition.Actions)
            {
                if (action is ExecAction exec)
                {
                    return exec.Path ?? string.Empty;
                }
            }
            return string.Empty;
        }

        /// <summary>
        /// Has the scheduled tasks of this user start the installed application, when they start another
        /// executable: the one in the profile of the user, after the application is installed for all users.
        /// Does nothing when the user has no scheduled tasks.
        /// </summary>
        /// <returns>False when a task still starts another executable</returns>
        public bool PointScheduledTasksToInstalled()
        {
            try
            {
                var installed = this.InstalledExePath;
                if (installed == null)
                {
                    return false;
                }

                bool StartInstalled()
                {
                    using var service = new TaskService();
                    foreach (var name in new[] { RefreshTaskName, NotificationTaskName })
                    {
                        var target = this.ScheduledTaskTarget(service, name);
                        if (target != null && !SamePath(target, installed))
                        {
                            return false;
                        }
                    }
                    return true;
                }

                if (StartInstalled())
                {
                    return true;
                }

                AppLog.Logger.LogInformation("The scheduled tasks are registered again, to start {Path}", installed);
                this.SetScheduledTask(true);
                return StartInstalled();
            }
            catch (Exception e)
            {
                AppLog.Logger.LogWarning(e, "The scheduled tasks could not be changed to start the installed application");
                return false;
            }
        }

        /// <summary>
        /// Has the file type .eap-config of this user open with the installed application,
        /// when it opens with the executable in the profile of the user
        /// </summary>
        public void PointFileAssociationToInstalled()
        {
            using var key = Registry.CurrentUser.OpenSubKey("Software\\Classes\\.eap-config\\shell\\open\\command");
            var command = key?.GetValue(null) as string;

            if (command != null
                && command.IndexOf(this.UserInstallExePath, StringComparison.OrdinalIgnoreCase) >= 0
                && !SamePath(this.InstalledExePath, this.UserInstallExePath))
            {
                this.SetFileAssociationRegistered(true);
            }
        }

        /// <summary>
        /// Removes an executable of the installation of the user. When it is in use it is moved aside
        /// and removed a moment later, when the process that runs it has ended.
        /// </summary>
        private bool RemoveUserExecutable(string path)
        {
            // Often it is the application that handed over to this one, and is about to end
            for (var attempt = 0; attempt < 5; attempt++)
            {
                if (TryDelete(path))
                {
                    return true;
                }
                System.Threading.Thread.Sleep(200);
            }

            var aside = this.UninstallDir + Path.DirectorySeparatorChar + this.applicationIdentifier + "_exe-" + Guid.NewGuid() + ".delete";
            if (!MoveFile(path, aside, this.UninstallDir))
            {
                return false;
            }

            // Only the file that was moved: the log files in the folder of the user stay
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/C timeout 15" +
                    "& Del " + ShellEscape(aside) +
                    "& rmdir " + ShellEscape(this.UninstallDir),
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                WorkingDirectory = "C:\\"
            });
            return true;
        }

        /// <summary>
        /// Completes the transition of this user to the installation for all users (in Program Files, by the .msi):
        /// what the installation of the user left behind is removed or handed over, so there is one application,
        /// one start menu entry and one schedule. The network configuration of the user (Wi-Fi profile,
        /// certificates, login) is not touched. Does nothing when there is nothing to hand over,
        /// and can be repeated: what did not succeed is tried again the next time.
        /// </summary>
        /// <returns>True when nothing of the installation of the user is left</returns>
        public bool CompleteTransitionToGlobal()
        {
            if (!this.HasUserInstallationNextToGlobal)
            {
                return true;
            }

            var log = AppLog.Logger;
            log.LogInformation(
                "The application is installed for all users in {Global}: the installation of this user in {User} is replaced by it. The network configuration stays",
                this.GlobalInstallDir, this.UserInstallDir);

            void Step(string what, System.Action action)
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    log.LogWarning(e, "Transition to the installation for all users: {What} failed", what);
                }
            }

            // First the renewal of the certificate: it has to keep running whatever happens next
            var tasksHandedOver = this.PointScheduledTasksToInstalled();

            Step("the file type .eap-config", this.PointFileAssociationToInstalled);

            // The package has a start menu entry for all users, that of the user would be a second one
            Step("the start menu entry of the user", () => TryDelete(this.UserStartMenuLnkPath));
            Step("the start at logon of an old version", this.CleanupRegistry);

            if (!tasksHandedOver)
            {
                // The scheduled tasks still start the application of the user, which hands over
                // to this one when it runs. It stays until the tasks are changed.
                log.LogWarning("The application of this user is kept, because the scheduled tasks still start it");
                return false;
            }

            var removed = true;
            Step("the application of the user", () =>
            {
                foreach (var file in this.UserInstalledExecutables())
                {
                    if (!this.RemoveUserExecutable(file))
                    {
                        removed = false;
                        log.LogWarning("{File} could not be removed", file);
                    }
                }

                // What an earlier run or an update moved aside while it was in use
                if (Directory.Exists(this.UninstallDir))
                {
                    foreach (var file in Directory.GetFiles(this.UninstallDir))
                    {
                        TryDelete(file);
                    }
                    if (Directory.GetFileSystemEntries(this.UninstallDir).Length == 0)
                    {
                        Directory.Delete(this.UninstallDir);
                    }
                }
            });

            if (removed)
            {
                // The entry of the user in "Installed apps"; the package has its own
                Step("the entry in the installed apps of the user", () =>
                {
                    using var key = Registry.CurrentUser.OpenSubKey(UninstallRegistryKey, writable: true);
                    key?.DeleteSubKeyTree(this.applicationIdentifier, throwOnMissingSubKey: false);
                });
                log.LogInformation("The installation of this user is removed, the installation for all users is used from now on");
            }

            return removed;
        }

        /// <summary>
        /// Starts the installation for all users with the arguments this application was started with.
        /// Used by the application in the profile of the user once the application is installed for all users.
        /// </summary>
        /// <param name="wait">Wait until it has ended, to pass on its exit code</param>
        /// <returns>The exit code for this process, null when the application could not be started</returns>
        public int? HandOverToGlobal(string[] arguments, bool wait)
        {
            try
            {
                AppLog.Logger.LogInformation("The application is installed for all users: handing over to {Path}", this.GlobalInstallExePath);

                var quoted = new System.Collections.Generic.List<string>();
                foreach (var argument in arguments)
                {
                    quoted.Add(QuoteArgument(argument));
                }

                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = this.GlobalInstallExePath,
                    Arguments = string.Join(" ", quoted),
                    WorkingDirectory = this.GlobalInstallDir,
                    UseShellExecute = false
                });

                if (process == null)
                {
                    return null;
                }
                if (!wait)
                {
                    return 0;
                }

                // A renewal that has to try again can take a while
                return process.WaitForExit(15 * 60 * 1000) ? process.ExitCode : 0;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is IOException)
            {
                AppLog.Logger.LogWarning(e, "The installation for all users could not be started");
                return null;
            }
        }

        private static string QuoteArgument(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            {
                return argument;
            }

            // A backslash before a quote would escape it
            var trailing = argument.Length - argument.TrimEnd('\\').Length;
            return "\"" + argument.Replace("\"", "\\\"") + new string('\\', trailing) + "\"";
        }
        #endregion

        #region AutoInstaller and UpdateChecker helper functions
        /// <summary>
        /// For AutoInstaller, location is Install Path
        /// </summary>
        public bool IsRunningNewerThanUserInstalled()
        {
            return this.CanUpdateUserInstalled(RunningVersion);
        }
        /// <summary>
        /// For UpdateChecker, location is Current path
        /// </summary>
        /// <param name="latestVersion"></param>
        /// <returns></returns>
        public bool CanUpdateRunning(SemVersion latestVersion)
        {
            return !this.IsRunningInGlobalInstallLocation && CanUpdate(RunningVersion, latestVersion);
        }
        public static bool CanUpdate(SemVersion? current, SemVersion? latest)
        {
            return SemVersion.ComparePrecedence(current, latest) == -1;
        }
        /// <summary>
        /// For UpdateChecker, location is installed path
        /// </summary>
        /// <param name="latestVersion"></param>
        /// <returns></returns>
        public bool CanUpdateUserInstalled(SemVersion? latestVersion)
        {
            if (this.IsRunningInGlobalInstallLocation) return false;
            var installedVersion = this.GetFileVersion(this.UserInstallExePath);
            return CanUpdate(installedVersion, latestVersion);
        }

        public void StartApplicationFromInstallLocation()
        {
            // The process that is started takes over the window from this one, which ends
            SingleInstance.Release();

            Process.Start(this.IsGloballyInstalled ? this.GlobalInstallExePath : this.UserInstallExePath);
        }

        public SemVersion? GetFileVersion(string path)
        {
            return this.IsSameApplication(path) ? _getFileVersion(path) : null;
        }
        private static SemVersion? _getFileVersion(string path)
        {
            try
            {
                var fileVersion = FileVersionInfo.GetVersionInfo(path);
                // Cannot use SemVersion.Parse() because fileVersion.Version also contains the FilePrivatePart number,
                // which SemVersion.Parse will throw an exception for.
                return new SemVersion(fileVersion.FileMajorPart, fileVersion.FileMinorPart, fileVersion.FileBuildPart);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }
        /// <summary>
        /// Determine if the path refers to the same application (but maybe a different version or arch)
        /// This is a simple check to make sure that we're only replacing geteduroam with geteduroam, and getgovroam with getgovroam.
        /// </summary>
        /// <param name="path">Path of the file to test</param>
        /// <returns>Whether it's the same application</returns>
        private bool IsSameApplication(string path)
        {
            try
            {
                var fileVersion = FileVersionInfo.GetVersionInfo(path);
                if (fileVersion == null) return false;
                return fileVersion.ProductName == Settings.Settings.ApplicationName;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
        }

        public SemVersion? GetRunningVersion() => RunningVersion;
        #endregion
    }

}
