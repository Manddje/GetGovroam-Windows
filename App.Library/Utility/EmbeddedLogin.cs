using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

using SharedResources = EduRoam.Localization.Resources;

namespace App.Library.Utility
{
    /// <summary>
    /// Shows the login page of the organisation in a window of the application (WebView2),
    /// instead of in the webbrowser of the user. The window logs in with the Windows account
    /// of the user (single sign-on) when the organisation supports that.
    /// </summary>
    public static class EmbeddedLogin
    {
        private static readonly object LoaderLock = new();
        private static bool loaderPrepared;

        private static string DataFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Settings.Settings.ApplicationName);

        /// <summary>
        /// Implementation of <see cref="EduRoam.Connect.InteractiveAuthorizer"/>
        /// </summary>
        /// <exception cref="NotSupportedException">WebView2 is not available on this computer</exception>
        public static Task<Uri?> AuthorizeAsync(Uri authorizationUri, Uri redirectUri, CancellationToken cancellationToken)
        {
            var application = Application.Current;
            if (application == null)
            {
                throw new NotSupportedException("There is no window to show the login in");
            }

            try
            {
                PrepareLoader();
                // throws when the WebView2 runtime is not installed
                var version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(version))
                {
                    throw new NotSupportedException("The WebView2 runtime is not installed");
                }
            }
            catch (Exception e) when (e is not NotSupportedException)
            {
                throw new NotSupportedException("WebView2 is not available: " + e.Message, e);
            }

            return application.Dispatcher
                .InvokeAsync(() => ShowAsync(authorizationUri, redirectUri, cancellationToken))
                .Task
                .Unwrap();
        }

        private static async Task<Uri?> ShowAsync(Uri authorizationUri, Uri redirectUri, CancellationToken cancellationToken)
        {
            // The main window belongs to the thread of the user interface, so it is only asked for here
            var owner = Application.Current?.MainWindow
                ?? throw new NotSupportedException("There is no window to show the login in");
            var answer = new TaskCompletionSource<Uri?>();
            var webView = new WebView2();
            var window = new Window
            {
                Title = SharedResources.OAuthAuthorizationTitle,
                Owner = owner,
                Icon = owner.Icon,
                Width = 560,
                Height = 760,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Content = webView,
            };
            window.Closed += (_, _) =>
            {
                answer.TrySetResult(null);
                webView.Dispose();
            };

            using var cancelRegistration = cancellationToken.Register(
                () => window.Dispatcher.BeginInvoke(new Action(window.Close)));

            try
            {
                // The control needs a window on screen before it can start
                window.Show();

                var environment = await CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    // Next to the executable is the default, which is not writable when installed for all users
                    userDataFolder: Path.Combine(DataFolder, "WebView2"),
                    options: new CoreWebView2EnvironmentOptions
                    {
                        // Log in with the account the user is logged in with on Windows, when the login page accepts that
                        AllowSingleSignOnUsingOSPrimaryAccount = true,
                    });
                await webView.EnsureCoreWebView2Async(environment);
            }
            catch (Exception e)
            {
                AppLog.Logger.LogWarning(e, "Cannot show the login in the application");
                window.Close();
                throw new NotSupportedException("WebView2 cannot be started: " + e.Message, e);
            }

            var browser = webView.CoreWebView2;
            browser.Settings.AreDevToolsEnabled = false;
            browser.Settings.AreDefaultContextMenusEnabled = false;
            browser.Settings.IsStatusBarEnabled = false;
            browser.Settings.IsPasswordAutosaveEnabled = false;
            browser.Settings.IsGeneralAutofillEnabled = false;

            browser.NavigationStarting += (_, e) =>
            {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var target))
                {
                    e.Cancel = true;
                    return;
                }

                if (IsRedirect(target, redirectUri))
                {
                    // The login has finished. Nothing listens on this address, the answer is in the address itself
                    e.Cancel = true;
                    answer.TrySetResult(target);
                    window.Dispatcher.BeginInvoke(new Action(window.Close));
                }
                else if (target.Scheme != Uri.UriSchemeHttps && e.Uri != "about:blank")
                {
                    AppLog.Logger.LogWarning("Refused to open {Uri} in the login window", target.GetLeftPart(UriPartial.Path));
                    e.Cancel = true;
                }
            };
            // Keep everything in this one window
            browser.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) && target.Scheme == Uri.UriSchemeHttps)
                {
                    browser.Navigate(target.AbsoluteUri);
                }
            };
            // Show the user where they are entering their credentials
            browser.SourceChanged += (_, _) =>
            {
                if (Uri.TryCreate(browser.Source, UriKind.Absolute, out var source) && !string.IsNullOrEmpty(source.Host))
                {
                    window.Title = $"{SharedResources.OAuthAuthorizationTitle} - {source.Host}";
                }
            };

            if (!answer.Task.IsCompleted)
            {
                browser.Navigate(authorizationUri.AbsoluteUri);
            }

            return await answer.Task;
        }

        private static bool IsRedirect(Uri target, Uri redirectUri)
        {
            return Uri.Compare(
                target,
                redirectUri,
                UriComponents.SchemeAndServer | UriComponents.Path,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase) == 0;
        }

        /// <summary>
        /// WebView2 needs a native library (WebView2Loader.dll). The application is distributed
        /// as one file, so the library is inside this assembly and is written to disk before use.
        /// </summary>
        private static void PrepareLoader()
        {
            lock (LoaderLock)
            {
                if (loaderPrepared)
                {
                    return;
                }

                var architecture = RuntimeInformation.ProcessArchitecture.ToString();
                var assembly = typeof(EmbeddedLogin).Assembly;
                using var resource = assembly.GetManifestResourceStream($"WebView2Loader.{architecture}.dll");
                if (resource != null)
                {
                    using var memory = new MemoryStream();
                    resource.CopyTo(memory);
                    var bytes = memory.ToArray();

                    var folder = Path.Combine(DataFolder, "WebView2Loader", architecture);
                    var file = Path.Combine(folder, "WebView2Loader.dll");
                    Directory.CreateDirectory(folder);
                    if (!File.Exists(file) || !ContentEquals(File.ReadAllBytes(file), bytes))
                    {
                        File.WriteAllBytes(file, bytes);
                    }

                    CoreWebView2Environment.SetLoaderDllFolderPath(folder);
                }

                loaderPrepared = true;
            }
        }

        private static bool ContentEquals(byte[] left, byte[] right)
        {
            if (left.Length != right.Length)
            {
                return false;
            }

            for (var i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
