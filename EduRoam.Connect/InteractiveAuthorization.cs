using System;
using System.Threading;
using System.Threading.Tasks;

namespace EduRoam.Connect
{
    /// <summary>
    /// Lets the application show the login page itself, instead of in the webbrowser of the user.
    /// </summary>
    /// <param name="authorizationUri">The page to show</param>
    /// <param name="redirectUri">The address the login page sends the user to when the login has finished</param>
    /// <param name="cancellationToken">Cancelled when the login takes too long or is not needed anymore</param>
    /// <returns>
    /// The complete address, including the query, of the redirect that ended the login;
    /// null when the user closed the login page
    /// </returns>
    /// <exception cref="NotSupportedException">The login page cannot be shown here, the webbrowser is used instead</exception>
    public delegate Task<Uri?> InteractiveAuthorizer(Uri authorizationUri, Uri redirectUri, CancellationToken cancellationToken);

    public static class InteractiveAuthorization
    {
        /// <summary>
        /// When set, this is used for the login. When not set the webbrowser of the user is used.
        /// </summary>
        public static InteractiveAuthorizer? Authorizer { get; set; }
    }
}
