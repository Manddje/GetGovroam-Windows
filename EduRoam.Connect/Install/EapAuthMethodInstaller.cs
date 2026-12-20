using EduRoam.Connect.Exceptions;
using EduRoam.Connect.Install;
using EduRoam.Localization;

using Microsoft.Extensions.Logging;

using System;

namespace EduRoam.Connect
{

    /// <summary>
    /// A class which helps you install one of the authMethods
    /// in a EapConfig, designed to be interactive wiht the user.
    /// </summary>
    public class EapAuthMethodInstaller
    {
        // To track proper order of operations
        private bool hasInstalledCertificates = false;

        // reference to the EAP config
        public Eap.AuthenticationMethod AuthMethod { get; }

        /// <summary>
        /// Constructs a EapAuthMethodInstaller
        /// </summary>
        /// <param name="authMethod">The authentification method to attempt to install</param>
        public EapAuthMethodInstaller(Eap.AuthenticationMethod authMethod)
        {
            this.AuthMethod = authMethod ?? throw new ArgumentNullException(paramName: nameof(authMethod));
        }

        /// <summary>
        /// Will install root CAs, intermediate CAs and user certificates provided by the authMethod.
        /// Installing a root CA in windows will produce a dialog box which the user must accept.
        /// This will quit partway through if the user refuses to install any CA, but it is safe to run again.
        /// Use EnumerateCAInstallers to have the user install the CAs in a controlled manner before installing the EAP config
        /// </summary>
        /// <returns>Returns true if all certificates has been successfully installed</returns>
        public void InstallCertificates()
        {
            if (this.AuthMethod.NeedsClientCertificate)
            {
                ConnectLog.Logger.LogError("The profile needs a client certificate, but none was provided");
                throw new EduroamAppUserException(Resources.ErrorNoClientCertificateProvided);
            }

            // If we use thumbprints, we won't install any root CA
            // Server verification is done by fingerprint instead,
            var installRootCA = this.AuthMethod.CertificateThumbprints.Count == 0;
            ConnectLog.Logger.LogInformation("Installing the certificates of the profile, {Trust}",
                installRootCA ? "the server is verified with the root certificate" : "the server is verified by thumbprint, no root certificate is installed");
            foreach (var cert in this.AuthMethod.CertificateAuthoritiesAsX509Certificate2())
            {                   
                var isRootCA = CertificateStore.CertificateIsRootCA(cert);
                if (isRootCA && !installRootCA) continue;

                CertificateStore.InstallCertificate(cert,
                    isRootCA ? CertificateStore.RootCaStoreName : CertificateStore.InterCaStoreName,
                    CertificateStore.CertStoreLocation);
            }

            // Install client certificate if any
            if (!string.IsNullOrEmpty(this.AuthMethod.ClientCertificate))
            {
                using var clientCert = this.AuthMethod.ClientCertificateAsX509Certificate2();

                if (clientCert != null)
                {
                    ConnectLog.Logger.LogInformation("Client certificate {Subject} ({Thumbprint}), valid from {NotBefore:yyyy-MM-dd HH:mm} until {NotAfter:yyyy-MM-dd HH:mm}",
                        clientCert.Subject, clientCert.Thumbprint, clientCert.NotBefore, clientCert.NotAfter);
                    this.InstallClientCertificate(clientCert);
                }
            }

            this.hasInstalledCertificates = true;
        }

        /// <summary>
        /// Installs the client certificate of the user with its private key: in the TPM when the
        /// computer has one that can keep it, otherwise kept by Windows on disk
        /// </summary>
        private void InstallClientCertificate(System.Security.Cryptography.X509Certificates.X509Certificate2 clientCert)
        {
            var storeName = CertificateStore.UserCertStoreName;
            var storeLocation = CertificateStore.UserCertStoreLocation;

            if (CertificateStore.IsCertificateInstalled(clientCert, storeName, storeLocation))
            {
                // It keeps the key it was installed with
                CertificateStore.InstallCertificate(clientCert, storeName, storeLocation);
                return;
            }

            using var inPlatform = PlatformKey.TryCreateCertificate(
                Convert.FromBase64String(this.AuthMethod.ClientCertificate!),
                this.AuthMethod.ClientCertificatePassphrase);

            if (inPlatform != null)
            {
                try
                {
                    CertificateStore.InstallCertificate(inPlatform, storeName, storeLocation);
                    return;
                }
                catch
                {
                    PlatformKey.DeleteKeyOf(inPlatform);
                    throw;
                }
            }

            using var onDisk = this.AuthMethod.ClientCertificateAsX509Certificate2(persistKey: true);
            if (onDisk != null)
            {
                CertificateStore.InstallCertificate(onDisk, storeName, storeLocation);
            }
        }

        /// <summary>
        /// Will install the authMethod as a profile
        /// Having run InstallCertificates successfully before calling this is a prerequisite
        /// If this returns FALSE: It means there is a missing TLS client certificate left to be installed
        /// </summary>
        /// <returns>True if the profile was installed on any interface</returns>
        public void InstallWLANProfile()
        {
            if (!this.hasInstalledCertificates)
            {
                ConnectLog.Logger.LogError("The Wi-Fi profile cannot be installed before the certificates are installed");
                throw new EduroamAppUserException(Resources.WarningMissingCertificates,
                    Resources.WarningInstallCertificates);
            }

            // Install wlan profile
            var interfaces = 0;
            foreach (var network in EduRoamNetwork.GetAll(this.AuthMethod.EapConfig))
            {
                interfaces++;
                network.InstallProfiles(this.AuthMethod, forAllUsers: true);
            }

            if (interfaces == 0)
            {
                ConnectLog.Logger.LogWarning("No Wi-Fi profile is installed: Windows has no usable Wi-Fi adapter, or the WLAN AutoConfig service is not running");
            }
        }

        public (DateTime From, DateTime? To) GetTimeWhenValid()
        {
            using var cert = this.AuthMethod.ClientCertificateAsX509Certificate2();
            return cert == null
                ? (DateTime.Now.AddSeconds(-30), null)
                : (cert.NotBefore, cert.NotAfter);
        }
    }
}
