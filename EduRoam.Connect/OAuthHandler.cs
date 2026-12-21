using App.Settings;

using EduRoam.Connect.Eap;
using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Identity;

using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using SharedResources = EduRoam.Localization.Resources;

namespace EduRoam.Connect
{
    internal class OAuthHandler
    {
        /// <summary>
        /// How long the user gets to log in, in the webbrowser
        /// </summary>
        private static readonly TimeSpan AuthorizationTimeout = TimeSpan.FromMinutes(15);

        private readonly IdentityProviderProfile profile;
        private readonly Uri authorizationEndpoint;
        private OAuth oauth;

        internal OAuthHandler(IdentityProviderProfile profile)
        {
            if (!profile.OAuth)
            {
                throw new ArgumentException("Profile is not targeted for OAuth", nameof(profile));
            }
            if (string.IsNullOrWhiteSpace(profile.AuthorizationEndpoint))
            {
                throw new ArgumentException("The profile does not contain a valid authorization endpoint");
            }

            // The user logs in on this page, never send them to an insecure address
            if (!Uri.TryCreate(profile.AuthorizationEndpoint, UriKind.Absolute, out var authorizationEndpoint)
                || authorizationEndpoint.Scheme != Uri.UriSchemeHttps)
            {
                throw new EduroamAppUserException("insecure authorization endpoint " + profile.AuthorizationEndpoint,
                    userFacingMessage: string.Format(SharedResources.ErrorInsecureAddress, profile.AuthorizationEndpoint));
            }

            this.profile = profile;
            this.authorizationEndpoint = authorizationEndpoint;
            this.oauth = new OAuth(authorizationEndpoint);
        }

        /// <summary>
        /// The result, null when the user did not complete the authorization
        /// </summary>
        public EapConfig? EapConfig { get; private set; }

        /// <summary>
        /// Signal this to stop waiting for the user (Optional)
        /// </summary>
        public ManualResetEvent? CancelThread { get; set; }

        /// <summary>
        /// Is signalled when the authorization has ended, successful or not (Optional)
        /// </summary>
        public ManualResetEvent? MainThread { get; set; }

        /// <summary>
        /// Opens the webbrowser for the user to log in, waits for the browser to be redirected
        /// back to this application and downloads the EAP configuration.
        /// </summary>
        /// <exception cref="EduroamAppUserException">The authorization was rejected or cannot be started</exception>
        /// <exception cref="ApiUnreachableException">The server cannot be reached</exception>
        /// <exception cref="ApiParsingException">The server gave an answer that is not understood</exception>
        public async Task Handle()
        {
            this.EapConfig = null;

            using var cancellation = new CancellationTokenSource(AuthorizationTimeout);
            var cancelRegistration = this.CancelThread == null
                ? null
                : ThreadPool.RegisterWaitForSingleObject(
                    this.CancelThread,
                    (_, _) =>
                    {
                        try { cancellation.Cancel(); }
                        catch (ObjectDisposedException) { }
                    },
                    state: null,
                    millisecondsTimeOutInterval: Timeout.Infinite,
                    executeOnlyOnce: true);

            try
            {
                var (handled, embeddedAnswer) = await this.AuthorizeInApplicationAsync(cancellation.Token).ConfigureAwait(false);
                if (handled)
                {
                    if (embeddedAnswer == null)
                    {
                        // the user closed the login window, or it took too long
                        return;
                    }

                    var (embeddedCode, embeddedVerifier) = this.oauth.ParseAndExtractAuthorizationCode(embeddedAnswer);
                    if (embeddedCode == null || embeddedVerifier == null)
                    {
                        return;
                    }

                    var authorized = await LetsWifi.Instance.AuthorizeAccess(this.profile, embeddedCode, embeddedVerifier, this.oauth.RedirectUri).ConfigureAwait(false);
                    this.EapConfig = authorized ? await LetsWifi.Instance.RequestAndDownloadEapConfig().ConfigureAwait(false) : null;
                    return;
                }

                using var listener = this.StartListener()
                    ?? throw new EduroamAppUserException("oauth listener",
                        userFacingMessage: SharedResources.ErrorAuthorizationNotStarted);

                // opens authentication URI in default browser
                var authUri = this.oauth.CreateAuthUri();
                var browserOpened = true;
                try
                {
                    using (Process.Start(new ProcessStartInfo()
                    {
                        FileName = authUri.ToString(),
                        UseShellExecute = true,
                    })) { }
                }
                catch (System.ComponentModel.Win32Exception e)
                {
                    // Keep waiting: the user can still open the address, the application offers to copy it
                    ConnectLog.Logger.LogWarning("The webbrowser could not be opened for the login: {Message}", e.Message.Trim());
                    browserOpened = false;
                }

                BrowserLogin.Started(authUri, browserOpened);

                var (authorizationCode, codeVerifier) = await this.WaitForAuthorizationAsync(listener, cancellation.Token).ConfigureAwait(false);
                BrowserLogin.Ended();
                if (authorizationCode == null || codeVerifier == null)
                {
                    // cancelled or timed out
                    return;
                }

                var success = await LetsWifi.Instance.AuthorizeAccess(this.profile, authorizationCode, codeVerifier, this.oauth.RedirectUri).ConfigureAwait(false);

                this.EapConfig = success ? await LetsWifi.Instance.RequestAndDownloadEapConfig().ConfigureAwait(false) : null;
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                throw new EduroamAppUserException("oauth browser: " + e.Message,
                    userFacingMessage: SharedResources.ErrorAuthorizationNotStarted);
            }
            finally
            {
                BrowserLogin.Ended();
                cancelRegistration?.Unregister(null);
                this.MainThread?.Set();
            }
        }

        /// <summary>
        /// Lets the application show the login page, when it offers to do so.
        /// The redirect back to this application is caught by the application, nothing listens for it.
        /// </summary>
        /// <returns>
        /// handled is false when the webbrowser has to be used instead.
        /// answer is the address the login ended on, null when the user did not finish the login.
        /// </returns>
        private async Task<(bool handled, Uri? answer)> AuthorizeInApplicationAsync(CancellationToken cancellationToken)
        {
            var authorizer = InteractiveAuthorization.Authorizer;
            if (authorizer == null)
            {
                return (false, null);
            }

            this.oauth = new OAuth(this.authorizationEndpoint);
            try
            {
                var answer = await authorizer(this.oauth.CreateAuthUri(), this.oauth.RedirectUri, cancellationToken).ConfigureAwait(false);
                if (answer != null && !this.oauth.IsAnswerToAuthorizationRequest(answer))
                {
                    ConnectLog.Logger.LogWarning("The login ended on an address that is not an answer to our request");
                    return (true, null);
                }

                return (true, answer);
            }
            catch (NotSupportedException e)
            {
                ConnectLog.Logger.LogWarning("The login cannot be shown in the application, using the webbrowser: {Message}", e.Message);
                return (false, null);
            }
            catch (OperationCanceledException)
            {
                return (true, null);
            }
        }

        /// <summary>
        /// Starts listening on a free port on the loopback interface.
        /// IPv6 is preferred, IPv4 is used when IPv6 is not available on this computer.
        /// </summary>
        /// <returns>A started listener, or null when no listener can be started</returns>
        private HttpListener? StartListener()
        {
            foreach (var host in new[] { "[::1]", "[::1]", "[::1]", "127.0.0.1", "127.0.0.1", "127.0.0.1" })
            {
                // a new OAuth object has a new redirect uri, with another port
                this.oauth = new OAuth(this.authorizationEndpoint, host);

                var listener = new HttpListener();
                try
                {
                    listener.Prefixes.Add(this.oauth.RedirectUri.ToString());
                    listener.Start();
                    return listener;
                }
                catch (HttpListenerException e)
                {
                    ConnectLog.Logger.LogWarning("Cannot listen on {RedirectUri}: {Message}", this.oauth.RedirectUri, e.Message);
                    listener.Close();
                }
            }

            return null;
        }

        /// <summary>
        /// Waits until the webbrowser is redirected to us with the answer to our authorization request.
        /// Any other request is answered and ignored: webbrowsers ask for a favicon,
        /// and other software on this computer can reach the listener as well.
        /// </summary>
        /// <returns>The authorization code and code verifier, or nulls when cancelled</returns>
        /// <exception cref="EduroamAppUserException">The authorization was rejected</exception>
        private async Task<(string?, string?)> WaitForAuthorizationAsync(HttpListener listener, CancellationToken cancellationToken)
        {
            var cancelled = new TaskCompletionSource<bool>();
            using var registration = cancellationToken.Register(() => cancelled.TrySetResult(true));

            while (true)
            {
                var contextTask = listener.GetContextAsync();
                if (await Task.WhenAny(contextTask, cancelled.Task).ConfigureAwait(false) != contextTask)
                {
                    // The listener is closed by our caller, which makes this task fail; nobody waits for it anymore
                    _ = contextTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    return (null, null);
                }

                var context = await contextTask.ConfigureAwait(false);
                var responseUrl = context.Request.Url;

                if (responseUrl == null
                    || responseUrl.AbsolutePath != "/"
                    || string.IsNullOrEmpty(responseUrl.Query)
                    || !this.oauth.IsAnswerToAuthorizationRequest(responseUrl))
                {
                    WriteNotFound(context);
                    continue;
                }

                try
                {
                    var result = this.oauth.ParseAndExtractAuthorizationCode(responseUrl);
                    this.WriteBrowserResponse(context, accepted: true);
                    return result;
                }
                catch (EduroamAppUserException)
                {
                    this.WriteBrowserResponse(context, accepted: false);
                    throw;
                }
            }
        }

        private static void WriteNotFound(HttpListenerContext context)
        {
            try
            {
                context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                context.Response.Close();
            }
            catch (Exception e)
            {
                Debug.Print("{0} occurred replying 404 to the webbrowser", e.GetType());
            }
        }

        /// <summary>
        /// Tells the user in the webbrowser whether the authorization was accepted.
        /// </summary>
        private void WriteBrowserResponse(HttpListenerContext context, bool accepted)
        {
            try
            {
                using var response = context.Response;
                // constructs a response
                var responseString = this.GetResponseString(
                    title: accepted ? SharedResources.OAuthResponseAcceptedTitle : SharedResources.OAuthResponseRejectedTitle,
                    message: SharedResources.OAuthResponseCloseMessage
                );

                // outputs response to web server; the length is in bytes, not in characters
                var responseBytes = Encoding.UTF8.GetBytes(responseString);
                response.ContentType = "text/html; charset=utf-8";
                response.ContentLength64 = responseBytes.Length;
                response.OutputStream.Write(responseBytes, 0, responseBytes.Length);
                response.Close();
            }
            catch (Exception e)
            {
                Debug.Print("{0} occurred replying {1} to the webbrowser", e.GetType(), accepted ? "OK" : "REJECT");
            }
        }

        private string GetResponseString(string title, string message)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
              .Single(str => str.EndsWith(".OAuthResponse.html"));

            using var stream = assembly.GetManifestResourceStream(resourceName);
            using var reader = new StreamReader(stream);

            // The complete file contains { and } in CSS,
            // so it's not a valid string for string.Format
            return reader.ReadToEnd()
                .Replace("{0}", Settings.ApplicationName)
                .Replace("{1}", SharedResources.OAuthAuthorizationTitle)
                .Replace("{2}", title)
                .Replace("{3}", message)
                .Replace("{4}", GetSvgEscaped(".logo-light.svg") ?? "")
                .Replace("{5}", GetSvgEscaped(".logo-dark.svg") ?? GetSvgEscaped(".logo-light.svg") ?? "");
        }
        public static string? GetSvgEscaped(string filename)
        {
            var assembly = Assembly.GetEntryAssembly();
            var names = assembly.GetManifestResourceNames();
            try
            {
                var resourceName = names.Single(str => str.EndsWith(filename));

                using var stream = assembly.GetManifestResourceStream(resourceName);
                using var memoryStream = new MemoryStream();
                stream.CopyTo(memoryStream);
                var base64 = Convert.ToBase64String(memoryStream.ToArray());
                return "data:image/svg+xml; base64," + base64;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }
}
