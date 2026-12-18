using App.Settings;

using EduRoam.Connect.Eap;
using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Identity;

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
        private readonly IdentityProviderProfile profile;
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
                    userFacingMessage: "Refusing to use an address that is not secured with https");
            }

            this.profile = profile;
            this.oauth = new OAuth(authorizationEndpoint);
        }

        public EapConfig? EapConfig { get; private set; }

        /// <summary>
        /// Cancellation thread (Optional)
        /// </summary>
        public ManualResetEvent? CancelThread { get; set; }

        /// <summary>
        /// Creates cancellation token, used when cancelling BeginGetContext method. (Optional)
        /// </summary>
        private CancellationTokenSource? CancelTokenSource { get; set; }

        /// <summary>
        /// Main thread (Optional)
        /// </summary>
        public ManualResetEvent? MainThread { get; set; }

        public async Task Handle()
        {
            // starts HTTP listener in new thread so UI stays responsive
            var listenerThread = new Thread(this.NonblockingListener)
            {
                IsBackground = true
            };
            listenerThread.Start();

            // wait until oauth done and continue process
            await Task.Run(listenerThread.Join);
        }

        /// <summary>
		/// Listens for incoming HTTP requests.
		/// </summary>
		private void NonblockingListener()
        {
            var attempts = 0;
            var isSuccesfull = false;

            do
            {
                attempts++;

                try
                {
                    // creates a listener
                    using var listener = new HttpListener();
                    // add prefix to listener
                    listener.Prefixes.Add(this.oauth.RedirectUri.ToString());
                    // starts listener
                    listener.Start();

                    // creates BeginGetContext task for retrieving HTTP request
                    var result = listener.BeginGetContext(this.ListenerCallback, listener);

                    // opens authentication URI in default browser
                    var startInfo = new ProcessStartInfo()
                    {
                        FileName = this.oauth.CreateAuthUri().ToString(),
                        LoadUserProfile = true,
                        UseShellExecute = true,
                    };

                    using var process = Process.Start(startInfo);

                    var processThread = new ManualResetEvent(false);

                    var context = listener.GetContext();
                    var request = context.Request;

                    // creates WaitHandle array with two or three tasks: BeginGetContext, Process thread and optionally cancel thread
                    var handles = new List<WaitHandle>() { result.AsyncWaitHandle, processThread };
                    if (this.CancelThread != null)
                    {
                        handles.Add(this.CancelThread);
                    }
                    // waits for any task in the handles list to complete, gets array index of the first one to complete
                    var handleResult = WaitHandle.WaitAny(handles.ToArray());

                    // if BeginGetContext completes first
                    if (handleResult == 0)
                    {
                        // freezes main thread so ListenerCallback function can finish
                        this.MainThread?.WaitOne();
                    }

                    // closes HTTP listener
                    listener.Close();

                    isSuccesfull = true;
                }
                catch (HttpListenerException)
                {
                    isSuccesfull = false;
#if DEBUG
                    Debugger.Break();
#endif
                    // creating a new OAuth object will change the oauth's redirect uri,
                    //  which hopefully will prevent a HttpListenerException on a new attempt 
                    this.oauth = new OAuth(new Uri(this.profile.AuthorizationEndpoint));
                }

            } while (!isSuccesfull && attempts < 4);

            if (!isSuccesfull)
            {
                Debug.WriteLine($"Could not open browser window");
            }
        }

        /// <summary>
        /// Callback function for incoming HTTP requests.
        /// </summary>
        /// <param name="result">Result of BeginGetContext task.</param>
        private async void ListenerCallback(IAsyncResult result)
        {
            // This is an async void callback on a thread pool thread:
            // any exception that escapes it terminates the whole application.
            // So everything is caught here, and a failure results in no EapConfig.
            try
            {
                // cancels and returns if cancellation is requested
                if (this.CancelTokenSource != null && this.CancelTokenSource.Token.IsCancellationRequested)
                {
                    return;
                }

                // sets the callback listener equals to the http listener
                var callbackListener = (HttpListener?)result.AsyncState;

                if (callbackListener == null || !callbackListener.IsListening)
                {
                    return;
                }

                // calls EndGetContext to complete the asynchronous operation
                var context = callbackListener.EndGetContext(result);

                // gets the URL of the target web site
                var responseUrl = context.Request.Url;

                // Parse the result; the authorization was rejected or the request is not
                // a valid answer to our authorization request if this throws
                string? authorizationCode = null;
                string? codeVerifier = null;
                try
                {
                    (authorizationCode, codeVerifier) = this.oauth.ParseAndExtractAuthorizationCode(responseUrl);
                }
                catch (EduroamAppUserException e)
                {
                    Debug.Print(e.ToString());
                    authorizationCode = null;
                }

                this.WriteBrowserResponse(context, accepted: authorizationCode != null);

                if (authorizationCode == null || codeVerifier == null)
                {
                    this.EapConfig = null;
                    return;
                }

                // download the eap config
                var success = await LetsWifi.Instance.AuthorizeAccess(this.profile, authorizationCode, codeVerifier, this.oauth.RedirectUri);

                this.EapConfig = success ? await LetsWifi.Instance.RequestAndDownloadEapConfig() : null;
            }
            catch (Exception e)
            {
                // Includes ApiUnreachableException, ApiParsingException, EduroamAppUserException
                // and errors from a listener that was closed in the meantime
                Debug.Print(e.ToString());
                this.EapConfig = null;
            }
            finally
            {
                // resumes main thread
                this.MainThread?.Set();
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
