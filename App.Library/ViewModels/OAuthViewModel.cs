using EduRoam.Connect.Eap;
using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Identity;

using Microsoft.Extensions.Logging;

using EduRoam.Connect.Tasks;

using System;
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

                    // Forces the window to be focussed again after returning from OAuth flow
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        Application.Current.MainWindow.Activate();
                        Application.Current.MainWindow.Focus();
                        Application.Current.MainWindow.Topmost = true;
                    });

                    if (eapConfig != null)
                    {
                        this.Owner.SetActiveContent(new CertificateViewModel(this.Owner, eapConfig));
                    }
                    else if (failure != null)
                    {
                        // Tell why, then return to the page before this one (this page is one step back from the message)
                        this.Owner.SetActiveContent(new ConfirmViewModel(this.Owner, failure, () =>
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