namespace App.Settings
{
    /// <summary>
    /// The names of the settings that an administrator can deploy to managed computers through the registry,
    /// under Software\Policies\&lt;application&gt;. The administrative templates in the folder policy
    /// have to offer exactly these.
    /// </summary>
    public static class PolicyNames
    {
        /// <summary>
        /// Do not check for, nor install, updates of the application (DWORD, 1 = disabled)
        /// </summary>
        public const string DisableAutoUpdate = "DisableAutoUpdate";

        /// <summary>
        /// Id of the organisation in the discovery, which is selected for the user (string)
        /// </summary>
        public const string InstitutionId = "InstitutionId";

        /// <summary>
        /// Id of the profile of the organisation, which is selected for the user (string).
        /// Not needed when the organisation has one profile.
        /// </summary>
        public const string ProfileId = "ProfileId";

        /// <summary>
        /// Show the login page in a window of the application, which logs in with the Windows account
        /// of the user when the organisation supports that, instead of in the webbrowser (DWORD, 1 = enabled)
        /// </summary>
        public const string EmbeddedLogin = "EmbeddedLogin";

        /// <summary>
        /// Write every step to the log file, instead of only the main steps and the errors (DWORD, 1 = enabled)
        /// </summary>
        public const string VerboseLogging = "VerboseLogging";

        /// <summary>
        /// Where the application looks for updates of itself: off, website, github or custom (string).
        /// Only read from HKEY_LOCAL_MACHINE.
        /// </summary>
        public const string UpdateSource = "UpdateSource";

        /// <summary>
        /// The https address of the update server, for the update source custom (string).
        /// Only read from HKEY_LOCAL_MACHINE.
        /// </summary>
        public const string UpdateUrl = "UpdateUrl";

        /// <summary>
        /// Show the application at logon to a user who has no network configuration yet,
        /// when the organisation is set (DWORD, 1 = enabled). Needs the installation by the .msi.
        /// </summary>
        public const string AutoStart = "AutoStart";

        /// <summary>
        /// The user cannot open an .eap-config file: not from the menu and not by starting the
        /// application with a file (DWORD, 1 = enabled)
        /// </summary>
        public const string DisableEapConfigFile = "DisableEapConfigFile";

        /// <summary>
        /// Hide the menu items that remove the Wi-Fi profile, the root certificates
        /// and the application of the user (DWORD, 1 = enabled)
        /// </summary>
        public const string HideRemoveOptions = "HideRemoveOptions";

        /// <summary>
        /// The web address that the menu item Help opens, instead of that of the application (string, http or https)
        /// </summary>
        public const string HelpUrl = "HelpUrl";

        /// <summary>
        /// The names of all settings
        /// </summary>
        public static readonly string[] All =
        {
            InstitutionId, ProfileId, EmbeddedLogin, AutoStart, DisableEapConfigFile, HideRemoveOptions, HelpUrl,
            DisableAutoUpdate, UpdateSource, UpdateUrl, VerboseLogging
        };

        /// <summary>
        /// Settings that decide where executable code is downloaded from. They are only read from
        /// HKEY_LOCAL_MACHINE: a user, or software running as the user, can write the settings of the user
        /// and must not be able to point the application to another update server.
        /// </summary>
        public static readonly string[] MachineOnly = { UpdateSource, UpdateUrl };
    }
}
