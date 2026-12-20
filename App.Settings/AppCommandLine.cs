using System;

namespace App.Settings
{
    /// <summary>
    /// What the arguments of the application ask for
    /// </summary>
    public sealed class AppCommandLine
    {
        public const string Install = "/install";
        public const string Uninstall = "/uninstall";
        public const string CertificateNotify = "/certificate-notify";
        public const string Close = "/close";
        public const string Refresh = "/refresh";
        public const string Cleanup = "/cleanup";
        public const string AutoConfigure = "/autoconfigure";
        public const string AutoStart = "/autostart";
        public const string Diagnostics = "/diagnostics";
        public const string Status = "/status";
        public const string Help = "/help";

        /// <summary>
        /// The command to run instead of showing the window, one of the constants of this class.
        /// Null to show the window.
        /// </summary>
        public string? Action { get; private set; }

        public bool Force { get; private set; }

        /// <summary>
        /// True with /verbose, false with /silent, null when neither is given and the command decides
        /// </summary>
        public bool? Verbose { get; private set; }

        /// <summary>
        /// The file to write, for the commands that take one (/diagnostics, /status)
        /// </summary>
        public string? Path { get; private set; }

        /// <summary>
        /// The .eap-config file to open in the window
        /// </summary>
        public string? EapConfigFile { get; private set; }

        /// <summary>
        /// The command is about the installation in the profile of the user itself, so the application
        /// that the user installed runs it, also when the application is installed for all users as well
        /// </summary>
        public bool IsForUserInstallation => this.Action == Install || this.Action == Uninstall;

        public static AppCommandLine Parse(string[] args)
        {
            var result = new AppCommandLine();

            if (args.Length == 0 || (args.Length == 2 && "-ToastActivated -Embedding".Equals(string.Join(" ", args))))
            {
                // When the Toast button is pressed, we get these arguments
                // If we actually want to have different kinds of Toast buttons,
                // we should do something smarter here, but for now the button just launches the app.
                return result;
            }

            // We use / flags, and Toast uses -ToastActivated -Embedding
            // So probably best to not assume that an argument starting with - is a file name
            if (args[0].Length > 0 && args[0][0] != '/' && args[0][0] != '-')
            {
                result.EapConfigFile = args[0];
                return result;
            }

            string? action = null;

            for (var i = 0; i < args.Length; i++)
            {
                var argument = args[i].ToLowerInvariant();
                switch (argument)
                {
                    case "/force":
                        result.Force = true;
                        break;

                    case "/silent":
                        result.Verbose = false;
                        break;

                    case "/verbose":
                        result.Verbose = true;
                        break;

                    case Install:
                    case Uninstall:
                    case CertificateNotify:
                    case Close:
                    case Refresh:
                    case Cleanup:
                    case AutoConfigure:
                    case AutoStart:
                    case Help:
                        action = action == null ? argument : Help;
                        break;

                    case Diagnostics:
                    case Status:
                        action = action == null ? argument : Help;
                        // Optionally followed by the file to write
                        if (i + 1 < args.Length && args[i + 1].Length > 0 && args[i + 1][0] != '/')
                        {
                            result.Path = args[++i];
                        }
                        break;

                    case "/force-refresh":
                    case "/refresh-force":
                        result.Force = true;
                        action = action == null ? Refresh : Help;
                        break;

                    case "/check-certificate":
                        action = action == null ? CertificateNotify : Help;
                        break;

                    case "/background":
                        action = action == null ? Close : Help;
                        break;

                    default:
                        // Among which /? and everything that is not known
                        action = Help;
                        break;
                }
            }

            // /force only on the actions that support it
            if (result.Force)
            {
                switch (action)
                {
                    case Install:
                    case Uninstall:
                    case AutoConfigure:
                    case AutoStart:
                    case Status:
                    case null:
                        action = Help;
                        break;
                }
            }

            // Arguments without a command, like /silent alone, ask for nothing that can be done
            result.Action = action ?? Help;
            return result;
        }
    }
}
