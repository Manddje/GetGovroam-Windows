using App.Library.Command;

using EduRoam.Connect;
using EduRoam.Connect.Eap;
using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Identity;

using Microsoft.Extensions.Logging;

using EduRoam.Connect.Tasks;

using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;

using SharedResources = EduRoam.Localization.Resources;

namespace App.Library.ViewModels
{
    public class OAuthViewModel : BaseViewModel
    {
        private readonly IdentityProviderProfile profile;

        public OAuthViewModel(MainViewModel owner)
            : base(owner)
        {
            this.profile = this.Owner.State.SelectedProfile ?? throw new ArgumentNullException(nameof(this.profile));
            this.OpenBrowserAgainCommand = new DelegateCommand(this.OpenBrowserAgain, () => BrowserLogin.Address != null);
            this.CopyLoginAddressCommand = new DelegateCommand(this.CopyLoginAddress, () => BrowserLogin.Address != null);

            BrowserLogin.Changed += this.OnBrowserLoginChanged;

            Task.Run(
                async () =>
                {
                    EapConfig? eapConfig = null;
                    string? failure = null;
                    try
                    {
                        var eapConfiguration = new EapConfigTask(new System.Threading.ManualResetEvent(false), new System.Threading.ManualResetEvent(false));
                        eapConfig = await eapConfiguration.GetEapConfigAsync(this.profile);
                    }
                    catch (EduroamAppUserException e)
                    {
                        this.Owner.Logger.LogError(e, "Authorization failed");
                        failure = e.UserFacingMessage;
                    }
                    catch (ApiUnreachableException e)
                    {
                        this.Owner.Logger.LogError(e, "Authorization failed");
                        failure = SharedResources.ErrorNoInternet;
                    }
                    catch (Exception e)
                    {
                        this.Owner.Logger.LogError(e, "Authorization failed");
                        failure = SharedResources.ErrorApi;
                    }
                    finally
                    {
                        BrowserLogin.Changed -= this.OnBrowserLoginChanged;
                    }

                    // Forces the window to be focussed again after returning from OAuth flow
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        Application.Current.MainWindow.Activate();
                        Application.Current.MainWindow.Focus();
                        Application.Current.MainWindow.Topmost = true;
                    });

                    if (eapConfig != null)
                    {
                        await this.Owner.SetActiveContent(new CertificateViewModel(this.Owner, eapConfig));
                    }
                    else if (failure != null)
                    {
                        // Tell why, then return to the page before this one (this page is one step back from the message)
                        await this.Owner.SetActiveContent(new ConfirmViewModel(this.Owner, failure, () =>
                        {
                            this.Owner.SetPreviousActiveContent();
                            this.Owner.SetPreviousActiveContent();
                        }));
                    }
                    else
                    {
                        // The user did not finish the authorization in time, do not keep waiting forever
                        this.Owner.Logger.LogWarning("Authorization was not completed");
                        this.Owner.SetPreviousActiveContent();
                    }
                });
        }

        public OAuthViewModel(MainViewModel owner, IdentityProviderProfile profile)
            : base(owner)
        {
            this.profile = profile;
            this.OpenBrowserAgainCommand = new DelegateCommand(this.OpenBrowserAgain, () => BrowserLogin.Address != null);
            this.CopyLoginAddressCommand = new DelegateCommand(this.CopyLoginAddress, () => BrowserLogin.Address != null);
        }

        public DelegateCommand OpenBrowserAgainCommand { get; }

        public DelegateCommand CopyLoginAddressCommand { get; }

        /// <summary>
        /// The user logs in in the webbrowser, so opening it again and copying the address are offered.
        /// Not when the login is shown in a window of the application.
        /// </summary>
        public bool ShowBrowserActions => BrowserLogin.Address != null;

        private string browserMessage = string.Empty;

        /// <summary>
        /// What happened to the browser or the address, empty when there is nothing to tell
        /// </summary>
        public string BrowserMessage
        {
            get => this.browserMessage;
            private set
            {
                this.browserMessage = value;
                this.CallPropertyChanged();
                this.CallPropertyChanged(nameof(this.ShowBrowserMessage));
            }
        }

        public bool ShowBrowserMessage => !string.IsNullOrEmpty(this.browserMessage);

        private void OnBrowserLoginChanged(object? sender, EventArgs e)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                this.CallPropertyChanged(nameof(this.ShowBrowserActions));
                if (BrowserLogin.BrowserFailed)
                {
                    this.BrowserMessage = SharedResources.OAuthBrowserFailed;
                }
                DelegateCommand.RaiseCanExecuteChanged();
            }));
        }

        /// <summary>
        /// Opens the same login again: the application keeps waiting for the answer to that one
        /// </summary>
        private void OpenBrowserAgain()
        {
            var address = BrowserLogin.Address;
            if (address == null)
            {
                return;
            }

            try
            {
                using (Process.Start(new ProcessStartInfo(address.ToString()) { UseShellExecute = true })) { }
                this.BrowserMessage = string.Empty;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
            {
                this.Owner.Logger.LogWarning("The webbrowser could not be opened for the login: {Message}", e.Message.Trim());
                this.BrowserMessage = SharedResources.OAuthBrowserFailed;
            }
        }

        private void CopyLoginAddress()
        {
            var address = BrowserLogin.Address;
            if (address == null)
            {
                return;
            }

            try
            {
                Clipboard.SetText(address.ToString());
                this.BrowserMessage = SharedResources.OAuthLoginAddressCopied;
            }
            catch (System.Runtime.InteropServices.ExternalException e)
            {
                // Another program holds the clipboard
                this.Owner.Logger.LogWarning("The login address could not be copied: {Message}", e.Message.Trim());
            }
        }

        public override string PageTitle => SharedResources.OAuthWaitingTitle;

        protected override bool CanNavigateNextAsync()
        {
            return false;
        }

        protected override Task NavigateNextAsync()
        {
            throw new NotImplementedException();
        }
    }
}