using System.CommandLine;
using System.IO;

namespace App.MsiCreator.Commands
{
    public static class Options
    {
        public static Option<FileInfo> GetInstallerTemplateOption() => new("--template", "-t")
        {
            Description = "Path to installer json. For example: c:\\test\\geteduroam-installer.json",
            Required = true
        };

        public static Option<string> GetPlatformOption() => new("--platform", "-p")
        {
            Description = "Platform of the executable: x64 (default), arm64 or x86. Decides if the package installs to the native Program Files folder",
            DefaultValueFactory = _ => "x64"
        };

        public static Option<bool> GetAutoStartOption() => new("--autostart", "-a")
        {
            Description = "Start the application when a user logs on, with /autoconfigure: it only shows itself when an organisation is set by policy and the user has no network configuration yet"
        };

        public static Option<FileInfo> GetExePath() => new("--exe", "-e")
        {
            Description = "Path to executable. For example: c:\\test\\geteduroam.exe",
            Required = true
        };
    }
}
