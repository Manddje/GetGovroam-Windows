using System;

namespace EduRoam.Connect
{
    /// <summary>
    /// The login that the user is doing in the webbrowser at this moment.
    /// The application shows it, so the user can open the browser again or copy the address
    /// when the browser did not open, or was closed.
    /// </summary>
    public static class BrowserLogin
    {
        private static Uri? address;
        private static bool browserFailed;

        /// <summary>
        /// The address the user logs in on, null when no login in the webbrowser is waiting for the user
        /// </summary>
        public static Uri? Address => address;

        /// <summary>
        /// The webbrowser could not be started for the login that is waiting
        /// </summary>
        public static bool BrowserFailed => browserFailed;

        /// <summary>
        /// A login started or ended
        /// </summary>
        public static event EventHandler? Changed;

        internal static void Started(Uri loginAddress, bool browserOpened)
        {
            address = loginAddress;
            browserFailed = !browserOpened;
            Changed?.Invoke(null, EventArgs.Empty);
        }

        internal static void Ended()
        {
            address = null;
            browserFailed = false;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }
}
