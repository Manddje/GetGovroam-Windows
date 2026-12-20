using App.Library.Utility;

using EduRoam.Connect.Eap;
using EduRoam.Connect.Tasks;

using Microsoft.Extensions.Logging;

using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace App.Library.ViewModels
{
    public class CertificateViewModel : BaseViewModel
    {
        private readonly EapConfig eapConfig;

        public CertificateViewModel(MainViewModel owner, EapConfig eapConfig)
            : base(owner)
        {
            //todo maybe subscribe to NotifyChanged or custom event to trigger AllInstalled
            var configureTask = new ConfigureTask(eapConfig);
            var installers = configureTask.GetCertificateInstallers();

            this.Installers = new ObservableCollection<CertificateInstallerViewModel>(
                installers.Select(installer => new CertificateInstallerViewModel(installer)));
            this.eapConfig = eapConfig;

            this.Owner.PropertyChanged += SkipInstallCertificatesIfInstalled;

        }

        public void SkipInstallCertificatesIfInstalled(object sender, PropertyChangedEventArgs e)
        {
            this.Owner.PropertyChanged -= SkipInstallCertificatesIfInstalled;
            if (this.CanNavigateNextAsync())
            {
                this.NavigateNextAsync();
            }
            else if (this.IsOrganisationSetByAdministrator)
            {
                // On the thread of the window: Windows asks the user to confirm a new root certificate
                Application.Current?.Dispatcher.BeginInvoke(new Action(this.InstallAndContinue));
            }
        }

        /// <summary>
        /// The certificates are those of the organisation that the administrator has set for this computer or user
        /// </summary>
        private bool IsOrganisationSetByAdministrator
        {
            get
            {
                var presetId = Policy.InstitutionId;
                return presetId != null
                    && string.Equals(this.Owner.State.SelectedIdentityProvider?.Id, presetId, StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Installs the certificates without the user pressing the button for each of them, and goes on.
        /// Windows still asks the user to confirm a root certificate that is new to the computer.
        /// When one is not installed (the user declined), the page stays, with its buttons.
        /// </summary>
        private void InstallAndContinue()
        {
            foreach (var installer in this.Installers.Where(installer => !installer.IsInstalled))
            {
                try
                {
                    installer.InstallCommand.Execute(null);
                }
                catch (Exception e)
                {
                    this.Owner.Logger.LogWarning(e, "Certificate {Certificate} was not installed", installer.Text);
                }
            }

            this.CallPropertyChanged(nameof(this.AllCertificatesAreInstalled));
            App.Library.Command.DelegateCommand.RaiseCanExecuteChanged();

            if (this.CanNavigateNextAsync())
            {
                this.NavigateNextAsync();
            }
        }

        public override string PageTitle => string.Empty;

        public ObservableCollection<CertificateInstallerViewModel> Installers { get; }

        public bool AllCertificatesAreInstalled => this.Installers.All(installer => installer.IsInstalled);


        protected override bool CanNavigateNextAsync()
        {
            return this.AllCertificatesAreInstalled;
        }

        protected override Task NavigateNextAsync()
        {
            this.Owner.Connect(this.eapConfig);
            return Task.CompletedTask;
        }
    }
}