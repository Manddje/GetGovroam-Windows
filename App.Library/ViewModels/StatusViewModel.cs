using App.Library.Command;

using EduRoam.Connect.Identity;
using EduRoam.Connect.Tasks;
using EduRoam.Localization;

using System;
using System.Threading.Tasks;

namespace App.Library.ViewModels
{
    internal class StatusViewModel : BaseViewModel
    {
        private readonly StatusTask statusTask;
        private Status status => this.statusTask.GetStatus();

        public StatusViewModel(MainViewModel owner) : base(owner)
        {
            this.SelectOtherInstitutionCommand = new DelegateCommand(this.SelectOtherInstitution, () => true);
            this.RenewAccountCommand = new DelegateCommand(this.Reauthenticate, () => true);
            this.statusTask = new StatusTask();
        }

        public override string PageTitle => this.ShowProfileStatus ? this.ProfileName : string.Empty;

        public DelegateCommand SelectOtherInstitutionCommand { get; private set; }

        public DelegateCommand RenewAccountCommand { get; private set; }

        protected override bool CanNavigateNextAsync()
        {
            return false;
        }

        protected override Task NavigateNextAsync()
        {
            throw new NotImplementedException();
        }

        public override bool ShowNavigatePrevious => false;

        public override bool ShowNavigateNext => false;

        // The page shows the image of the application itself
        public override bool ShowLogo => false;

        public bool ShowProfileStatus => this.status.ActiveProfile;

        public string ProfileName => this.status.ProfileName ?? string.Empty;

        public bool ShowTimeLeft => !string.IsNullOrWhiteSpace(this.status.TimeLeft);

        /// <summary>
        /// The account has expired: said in words, in place of the time that is left
        /// </summary>
        public bool ShowExpired => this.status.ActiveProfile && this.status.IsExpired;

        /// <summary>
        /// The certificate could not be renewed without the user, logging in again is needed
        /// </summary>
        public bool NeedsLogin => this.status.ActiveProfile && EduRoam.Connect.Store.RegistryStore.Instance.RefreshState.NeedsLogin;

        public string NeedsLoginText => string.Format(Resources.StatusNeedsLogin, Settings.Settings.NetworkName);

        public bool ShowRenewButton { 
            get {
                try
                {
                    if (this.NeedsLogin) return true;

                    var diffDate = (this.status.ExpirationDate - DateTime.Now);
                    if (!diffDate.HasValue || !this.ShowProfileStatus) return false;

                    return ((this.status.ExpirationDate - DateTime.Now).Value.Days <= Settings.Settings.DaysLeftForNotification);
                } catch(Exception ex)
                {
                    return false;
                }
            } 
        }

        public bool ShowRepairButton => this.status.ActiveProfile && !this.ShowRenewButton;

        public string TimeLeft => this.status.TimeLeft ?? "-";

        public string ConnectToResource => string.Format(Resources.ButtonAppConnect, Settings.Settings.NetworkName);

        /// <summary>
        /// What a screen reader calls the first button: it tells which profile is selected now
        /// </summary>
        public string SelectOtherAccessibleName => this.ShowProfileStatus
            ? string.Format(Resources.EnrollmentChangeProfile, this.ProfileName)
            : this.ConnectToResource;

        private void SelectOtherInstitution()
        {
            this.Owner.SelectInstitution();
        }   
        
        private async void Reauthenticate()
        {
            if (await this.Owner.RefreshAsync())
            {
                CallPropertyChanged(nameof(ShowTimeLeft));
                CallPropertyChanged(nameof(ShowExpired));
                CallPropertyChanged(nameof(TimeLeft));
                CallPropertyChanged(nameof(ShowRepairButton));
                CallPropertyChanged(nameof(ShowRenewButton));
                CallPropertyChanged(nameof(NeedsLogin));
            }
            else {
                // RefreshAsync runs without user interaction,
                // so if new server certificates must be installed,
                // we end up here.
                //
                // TODO: This probably doesn't try the refresh token
                // TODO: If we do support refresh token, don't use it unless certificate is about to expire,
                //  as to not trigger rate limit on the server
                await IdentityProviderDownloader.Instance.LoadProviders();
                this.Owner.Reauthenticate();
                // At the end of this, we will have moved to another view,
                // so we don't need to notify anyone about any changes
            }
        }
    }
}
