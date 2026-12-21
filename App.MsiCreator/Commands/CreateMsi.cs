using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

using WixSharp;

namespace App.MsiCreator.Commands
{
    internal class CreateMsi : ICommand
    {
        public static readonly string CommandName = "create";

        public static readonly string CommandDescription = "Create Msi (.msi) package";

        public Command GetCommand()
        {
            var installerTemplateOption = Options.GetInstallerTemplateOption();
            var exePathOption = Options.GetExePath();
            var platformOption = Options.GetPlatformOption();
            var autoStartOption = Options.GetAutoStartOption();

            var command = new Command(CommandName, CommandDescription)
            {
                installerTemplateOption,
                exePathOption,
                platformOption,
                autoStartOption
            };

            command.SetAction(parseResult =>
            {
                var installerTemplatePath = parseResult.GetRequiredValue(installerTemplateOption);
                var exePath = parseResult.GetRequiredValue(exePathOption);
                var platform = parseResult.GetRequiredValue(platformOption);

                var installerTemplateStr = System.IO.File.ReadAllText(installerTemplatePath.FullName);
                var installerTemplate = Newtonsoft.Json.JsonConvert.DeserializeObject<MsiTemplate>(installerTemplateStr)
                    ?? throw new InvalidDataException($"The installer template {installerTemplatePath.FullName} is empty");
                Create(installerTemplate, exePath, (Platform)Enum.Parse(typeof(Platform), platform, ignoreCase: true), parseResult.GetValue(autoStartOption));

                Console.WriteLine(".msi created");
                Console.ReadLine();
            });

            return command;
        }

        internal static void Create(MsiTemplate appTemplate, FileInfo exePath, Platform platform = Platform.x64, bool autoStart = false)
        {
            // WixSharp only takes %ProgramFiles% as the native folder for x64,
            // for ARM64 it has to be told, or the package installs to "Program Files (x86)"
            var programFiles = platform == Platform.arm64 ? "%ProgramFiles64Folder%" : "%ProgramFiles%";

            var project = new Project(appTemplate.AppTitle,
                          new Dir($"{programFiles}\\{appTemplate.ProgramFolder}",
                              new WixSharp.File(exePath.FullName,
                                  // Start menu entry for all users, the application
                                  // does not create its own when it is installed by this package
                                  new FileShortcut(appTemplate.AppTitle, "%ProgramMenu%")
                                  {
                                      WorkingDirectory = "[INSTALLDIR]"
                                  })))
            {
                GUID = appTemplate.InstallerId,
                UI = WUI.WixUI_ProgressOnly,
                Version = new Version(AssemblyName.GetAssemblyName(exePath.FullName).Version.ToString()),

                // The application recognises a managed installation by its location in the native
                // Program Files folder. A package without a platform is a 32 bit package,
                // which Windows redirects to "Program Files (x86)" instead.
                Platform = platform,

                // Windows Installer 5.0 is the lowest version that knows ARM64, WiX warns and raises a lower value itself
                InstallerVersion = platform == Platform.arm64 ? 500 : 200,

                // Install for all users, so it can be deployed from the system context (Intune, GPO)
                InstallScope = InstallScope.perMachine,

                // A package with a higher version replaces the installed one, instead of installing next to it
                MajorUpgrade = new MajorUpgrade
                {
                    Schedule = UpgradeSchedule.afterInstallInitialize,
                    DowngradeErrorMessage = "A later version of [ProductName] is already installed."
                }
            };

            // Register the application as a source of the Windows event log, which only an administrator can do.
            // The application writes its warnings and errors there when the source exists.
            // The name is the name of the application (Settings.ApplicationName), which is the name of the executable.
            var eventSource = $@"SYSTEM\CurrentControlSet\Services\EventLog\Application\{Path.GetFileNameWithoutExtension(exePath.Name)}";
            var framework = platform == Platform.x86 ? "Framework" : "Framework64";
            var regValues = new List<RegValue>
            {
                // The message file of the .NET Framework shows the text of an event as it was written
                new RegValue(RegistryHive.LocalMachine, eventSource, "EventMessageFile", $@"[WindowsFolder]Microsoft.NET\{framework}\v4.0.30319\EventLogMessages.dll"),
                new RegValue(RegistryHive.LocalMachine, eventSource, "TypesSupported", 7)
            };

            // Run for every user that logs on; the application decides if there is something to do.
            // Built with the option to start automatically it always looks (/autoconfigure), otherwise
            // only when the administrator turned the setting "AutoStart" on (/autostart). That way the
            // same package serves both, and the choice is made with a policy instead of at build time.
            regValues.Add(new RegValue(
                RegistryHive.LocalMachine,
                @"Software\Microsoft\Windows\CurrentVersion\Run",
                appTemplate.AppTitle,
                $"\"[INSTALLDIR]{exePath.Name}\" {(autoStart ? "/autoconfigure" : "/autostart")}"));

            project.RegValues = regValues.ToArray();

            var appIconFileInfo = new FileInfo(appTemplate.AppIconPath);

            if (appIconFileInfo.Directory.FullName != Directory.GetCurrentDirectory())
            {
                appIconFileInfo = appIconFileInfo.CopyTo(Path.Combine(Directory.GetCurrentDirectory(), appIconFileInfo.Name), true);
            }
            project.ControlPanelInfo.ProductIcon = appIconFileInfo.Name;
            project.ControlPanelInfo.Manufacturer = appTemplate.Manufacturer;
            project.ControlPanelInfo.NoModify = true;

            // When not only showing progress (WixUI_ProgressOnly) but showing a minimal UI, set the following attributes
            // project.BackgroundImage = <Image path>
            // project.BannerImage  = <Image path>
            // project.LicenceFile = <path to .rtf file>;            

            if (platform == Platform.arm64)
            {
                project.WixSourceGenerated += MarkComponentsAs64Bit;
            }

            var msi = Compiler.BuildMsi(project);

            if (msi == null)
            {
                Debug.WriteLine("Could not create .msi");
            }
            else
            {
                Debug.WriteLine($".msi created ({msi})");
            }
        }

        /// <summary>
        /// WixSharp only knows x64 as a 64 bit platform. For ARM64 it leaves the component of the executable
        /// 32 bit and places the registry components in the 32 bit Program Files folder, which the validation
        /// of the package reports as errors (ICE80).
        /// </summary>
        private static void MarkComponentsAs64Bit(XDocument document)
        {
            foreach (var component in document.Descendants().Where(element => element.Name.LocalName == "Component"))
            {
                if (component.Attribute("Win64") == null)
                {
                    component.SetAttributeValue("Win64", "yes");
                }
            }

            var directories = document.Descendants().Where(element => element.Name.LocalName == "Directory").ToList();
            var folder32 = directories.FirstOrDefault(directory => (string?)directory.Attribute("Id") == "ProgramFilesFolder");
            var folder64 = directories.FirstOrDefault(directory => (string?)directory.Attribute("Id") == "ProgramFiles64Folder");
            if (folder32 == null || folder64 == null)
            {
                return;
            }

            // The folder only holds the registry components, which need a folder to belong to
            foreach (var child in folder32.Elements().ToList())
            {
                child.Remove();
                folder64.Add(child);
            }

            folder32.Remove();
        }
    }
}
