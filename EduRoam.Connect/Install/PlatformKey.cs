using App.Settings;

using Microsoft.Extensions.Logging;

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace EduRoam.Connect.Install
{
    /// <summary>
    /// Keeps the private key of the client certificate in the TPM of the computer, when it has one.
    ///
    /// A key in the TPM cannot be read or copied: the network login only works from this computer,
    /// also for someone who obtained the files or the Windows account of the user. The key remains the
    /// key of the user, in the certificate store of the user. Without a (working) TPM the key is kept
    /// by Windows on disk, protected with the Windows account, as before.
    ///
    /// The server makes the key and sends it with the certificate, so the key is not born in the TPM.
    /// It is moved there right away, and no copy is kept outside it.
    /// </summary>
    public static class PlatformKey
    {
        /// <summary>
        /// The key storage provider of Windows that keeps keys in the TPM
        /// </summary>
        public const string PlatformProvider = "Microsoft Platform Crypto Provider";

        /// <summary>
        /// The key storage provider of Windows that keeps keys on disk. Used to test this class on a computer without a TPM.
        /// </summary>
        public const string SoftwareProvider = "Microsoft Software Key Storage Provider";

        /// <summary>
        /// The two ways Windows offers to store an existing key under a name
        /// </summary>
        public enum ImportMethod
        {
            /// <summary>Create a key with the name, give it the key material and finalize it</summary>
            CreateAndSet,

            /// <summary>Import the key material, with the name as a parameter</summary>
            Import
        }

        private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        /// <summary>
        /// The name of a key of this application, so only its own keys are ever removed
        /// </summary>
        private static string KeyNamePrefix => $"{Settings.ApplicationName}-client-";

        /// <summary>
        /// Describes the TPM as Windows sees it, null when the computer has none that can be used
        /// </summary>
        public static string? Describe()
        {
            if (!IsWindows)
            {
                return null;
            }

            try
            {
                if (NCryptOpenStorageProvider(out var provider, PlatformProvider, 0) != 0)
                {
                    return null;
                }

                try
                {
                    var buffer = new byte[1024];
                    if (NCryptGetProperty(provider, "PCP_PLATFORM_TYPE", buffer, buffer.Length, out var length, 0) != 0 || length < 2)
                    {
                        return null;
                    }

                    return Encoding.Unicode.GetString(buffer, 0, length).TrimEnd('\0');
                }
                finally
                {
                    _ = NCryptFreeObject(provider);
                }
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                return null;
            }
        }

        /// <summary>
        /// Stores the private key of a certificate bundle in the TPM
        /// </summary>
        /// <param name="pkcs12">The certificate with its private key</param>
        /// <param name="passphrase">The passphrase of the bundle</param>
        /// <returns>
        /// The certificate, bound to the key in the TPM and ready to be added to the certificate store.
        /// Null when the key cannot be kept in the TPM: there is none, it does not accept this key, or it
        /// does not sign correctly. Nothing is left behind then, and the caller keeps the key as before.
        /// </returns>
        public static X509Certificate2? TryCreateCertificate(byte[] pkcs12, string? passphrase)
        {
            if (Describe() is not { } platform)
            {
                ConnectLog.Logger.LogInformation("This computer has no TPM that can be used, the private key is kept by Windows on disk");
                return null;
            }

            foreach (var method in new[] { ImportMethod.CreateAndSet, ImportMethod.Import })
            {
                var certificate = TryCreateCertificate(pkcs12, passphrase, PlatformProvider, method);
                if (certificate != null)
                {
                    ConnectLog.Logger.LogInformation("The private key of the client certificate is kept in the TPM ({Platform})", platform);
                    return certificate;
                }
            }

            ConnectLog.Logger.LogWarning("The TPM ({Platform}) cannot keep the private key of the client certificate, it is kept by Windows on disk", platform);
            return null;
        }

        internal static X509Certificate2? TryCreateCertificate(byte[] pkcs12, string? passphrase, string provider, ImportMethod method)
        {
            if (!IsWindows)
            {
                return null;
            }

            string? keyName = null;
            var stored = false;

            try
            {
                // Exportable, to hand the key to the provider. Without PersistKeySet Windows removes
                // this copy of the key when the certificate is disposed.
                using var source = new X509Certificate2(pkcs12, passphrase, X509KeyStorageFlags.Exportable);
                using var privateKey = source.GetRSAPrivateKey();
                using var publicKey = source.GetRSAPublicKey();

                if (privateKey == null || publicKey == null)
                {
                    ConnectLog.Logger.LogInformation("The client certificate has no RSA key, which is the only kind that is moved to the TPM");
                    return null;
                }

                keyName = KeyNamePrefix + source.Thumbprint;
                var parameters = privateKey.ExportParameters(includePrivateParameters: true);
                var blob = CreateBlob(parameters);

                try
                {
                    var error = Store(provider, keyName, blob, method);
                    if (error != 0)
                    {
                        ConnectLog.Logger.LogDebug("{Provider} does not take the key ({Method}): 0x{Error:X8}", provider, method, error);
                        return null;
                    }

                    stored = true;
                }
                finally
                {
                    Array.Clear(blob, 0, blob.Length);
                    Clear(parameters);
                }

                // The certificate alone, with a reference to the key instead of the key
                var certificate = new X509Certificate2(source.RawData);
                try
                {
                    SetKey(certificate, provider, keyName);

                    certificate.FriendlyName = string.IsNullOrEmpty(source.FriendlyName)
                        ? source.GetNameInfo(X509NameType.SimpleName, forIssuer: false)
                        : source.FriendlyName;

                    if (!SignsCorrectly(certificate, publicKey))
                    {
                        ConnectLog.Logger.LogWarning("{Provider} keeps the key ({Method}), but does not sign correctly with it", provider, method);
                        certificate.Dispose();
                        Delete(provider, keyName);
                        return null;
                    }

                    return certificate;
                }
                catch
                {
                    certificate.Dispose();
                    throw;
                }
            }
            catch (Exception e) when (e is CryptographicException || e is IOException || e is InvalidOperationException
                || e is NotSupportedException || e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                // Among which: a wrong passphrase, a key that may not be exported, a provider that is not there
                ConnectLog.Logger.LogDebug(e, "{Provider} cannot keep the key ({Method})", provider, method);

                if (stored && keyName != null)
                {
                    Delete(provider, keyName);
                }

                return null;
            }
        }

        /// <summary>
        /// The network login signs with the key. Some TPMs make signatures (with PSS padding) that servers
        /// refuse; the user would have a certificate that never works. So both kinds of signature are made
        /// once and verified with the public key of the certificate, outside the TPM.
        /// </summary>
        private static bool SignsCorrectly(X509Certificate2 certificate, RSA publicKey)
        {
            using var key = certificate.GetRSAPrivateKey();
            if (key == null)
            {
                return false;
            }

            var data = Encoding.ASCII.GetBytes("The network login signs its handshake with this key");

            foreach (var padding in new[] { RSASignaturePadding.Pkcs1, RSASignaturePadding.Pss })
            {
                var signature = key.SignData(data, HashAlgorithmName.SHA256, padding);
                if (!publicKey.VerifyData(data, signature, HashAlgorithmName.SHA256, padding))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The key storage provider that keeps the private key of a certificate, null when it has none or it is not known
        /// </summary>
        public static string? ProviderOf(X509Certificate2 certificate) => GetKey(certificate)?.Provider;

        /// <summary>
        /// True when the private key of the certificate is kept in the TPM
        /// </summary>
        public static bool IsInPlatform(X509Certificate2 certificate)
            => string.Equals(ProviderOf(certificate), PlatformProvider, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Removes the private key of a certificate that is removed, when this class stored it.
        /// Windows does not remove a key with its certificate.
        /// </summary>
        public static void DeleteKeyOf(X509Certificate2 certificate)
        {
            try
            {
                if (GetKey(certificate) is { } key && key.Name.StartsWith(KeyNamePrefix, StringComparison.Ordinal))
                {
                    Delete(key.Provider, key.Name);
                }
            }
            catch (Exception e) when (e is CryptographicException || e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                ConnectLog.Logger.LogWarning(e, "Cannot remove the private key of certificate {Thumbprint}", certificate.Thumbprint);
            }
        }

        #region Key storage (CNG)

        /// <summary>
        /// The key as a BCRYPT_RSAKEY_BLOB with the private primes (BCRYPT_RSAPRIVATE_BLOB)
        /// </summary>
        internal static byte[] CreateBlob(RSAParameters key)
        {
            const int RsaPrivateMagic = 0x32415352; // "RSA2"

            if (key.Exponent == null || key.Modulus == null || key.P == null || key.Q == null)
            {
                throw new CryptographicException("The key is not complete");
            }

            using var blob = new MemoryStream();
            using var writer = new BinaryWriter(blob);

            writer.Write(RsaPrivateMagic);
            writer.Write(key.Modulus.Length * 8);
            writer.Write(key.Exponent.Length);
            writer.Write(key.Modulus.Length);
            writer.Write(key.P.Length);
            writer.Write(key.Q.Length);
            writer.Write(key.Exponent);
            writer.Write(key.Modulus);
            writer.Write(key.P);
            writer.Write(key.Q);
            writer.Flush();

            return blob.ToArray();
        }

        private static void Clear(RSAParameters key)
        {
            foreach (var part in new[] { key.D, key.DP, key.DQ, key.InverseQ, key.P, key.Q })
            {
                if (part != null)
                {
                    Array.Clear(part, 0, part.Length);
                }
            }
        }

        private const string RsaPrivateBlob = "RSAPRIVATEBLOB";
        private const int NCRYPT_OVERWRITE_KEY_FLAG = 0x80;
        private const int NCRYPT_SILENT_FLAG = 0x40;
        private const int NCRYPTBUFFER_PKCS_KEY_NAME = 45;

        /// <summary>
        /// Stores the key under the name, for the user
        /// </summary>
        /// <returns>0, or the error of Windows</returns>
        private static int Store(string providerName, string keyName, byte[] blob, ImportMethod method)
        {
            var error = NCryptOpenStorageProvider(out var provider, providerName, 0);
            if (error != 0)
            {
                return error;
            }

            try
            {
                IntPtr key;

                if (method == ImportMethod.CreateAndSet)
                {
                    error = NCryptCreatePersistedKey(provider, out key, "RSA", keyName, 0, NCRYPT_OVERWRITE_KEY_FLAG);
                    if (error != 0)
                    {
                        return error;
                    }

                    error = NCryptSetProperty(key, RsaPrivateBlob, blob, blob.Length, 0);
                    if (error == 0)
                    {
                        // Sign (the network login) and decrypt; never export
                        _ = NCryptSetProperty(key, "Key Usage", BitConverter.GetBytes(3), sizeof(int), 0);
                        _ = NCryptSetProperty(key, "Export Policy", BitConverter.GetBytes(0), sizeof(int), 0);
                        error = NCryptFinalizeKey(key, NCRYPT_SILENT_FLAG);
                    }

                    // A key that is not finalized is not kept
                    _ = NCryptFreeObject(key);
                    return error;
                }

                var name = Marshal.StringToHGlobalUni(keyName);
                var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<NCryptBuffer>());
                try
                {
                    Marshal.StructureToPtr(
                        new NCryptBuffer { cbBuffer = (keyName.Length + 1) * 2, BufferType = NCRYPTBUFFER_PKCS_KEY_NAME, pvBuffer = name },
                        buffer,
                        fDeleteOld: false);

                    var parameters = new NCryptBufferDesc { ulVersion = 0, cBuffers = 1, pBuffers = buffer };

                    error = NCryptImportKey(provider, IntPtr.Zero, RsaPrivateBlob, ref parameters, out key, blob, blob.Length, NCRYPT_OVERWRITE_KEY_FLAG | NCRYPT_SILENT_FLAG);
                    if (error == 0)
                    {
                        _ = NCryptFreeObject(key);
                    }

                    return error;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                    Marshal.FreeHGlobal(name);
                }
            }
            finally
            {
                _ = NCryptFreeObject(provider);
            }
        }

        private static void Delete(string providerName, string keyName)
        {
            if (NCryptOpenStorageProvider(out var provider, providerName, 0) != 0)
            {
                return;
            }

            try
            {
                if (NCryptOpenKey(provider, out var key, keyName, 0, NCRYPT_SILENT_FLAG) == 0)
                {
                    // Deleting also closes the key; only when it fails the handle is still ours
                    if (NCryptDeleteKey(key, NCRYPT_SILENT_FLAG) != 0)
                    {
                        _ = NCryptFreeObject(key);
                    }
                    else
                    {
                        ConnectLog.Logger.LogDebug("Removed the key {Key} from {Provider}", keyName, providerName);
                    }
                }
            }
            finally
            {
                _ = NCryptFreeObject(provider);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NCryptBuffer
        {
            public int cbBuffer;
            public int BufferType;
            public IntPtr pvBuffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NCryptBufferDesc
        {
            public int ulVersion;
            public int cBuffers;
            public IntPtr pBuffers;
        }

        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptOpenStorageProvider(out IntPtr phProvider, string pszProviderName, int dwFlags);

        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptCreatePersistedKey(IntPtr hProvider, out IntPtr phKey, string pszAlgId, string pszKeyName, int dwLegacyKeySpec, int dwFlags);

        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptSetProperty(IntPtr hObject, string pszProperty, byte[] pbInput, int cbInput, int dwFlags);

        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptGetProperty(IntPtr hObject, string pszProperty, byte[] pbOutput, int cbOutput, out int pcbResult, int dwFlags);

        [DllImport("ncrypt.dll")]
        private static extern int NCryptFinalizeKey(IntPtr hKey, int dwFlags);

        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptImportKey(IntPtr hProvider, IntPtr hImportKey, string pszBlobType, ref NCryptBufferDesc pParameterList, out IntPtr phKey, byte[] pbData, int cbData, int dwFlags);

        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptOpenKey(IntPtr hProvider, out IntPtr phKey, string pszKeyName, int dwLegacyKeySpec, int dwFlags);

        [DllImport("ncrypt.dll")]
        private static extern int NCryptDeleteKey(IntPtr hKey, int dwFlags);

        [DllImport("ncrypt.dll")]
        private static extern int NCryptFreeObject(IntPtr hObject);

        #endregion

        #region The key of a certificate (CryptoAPI)

        private const int CERT_KEY_PROV_INFO_PROP_ID = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CRYPT_KEY_PROV_INFO
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string pwszContainerName;
            [MarshalAs(UnmanagedType.LPWStr)] public string pwszProvName;
            public int dwProvType;
            public int dwFlags;
            public int cProvParam;
            public IntPtr rgProvParam;
            public int dwKeySpec;
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CertSetCertificateContextProperty(IntPtr pCertContext, int dwPropId, int dwFlags, ref CRYPT_KEY_PROV_INFO pvData);

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CertGetCertificateContextProperty(IntPtr pCertContext, int dwPropId, IntPtr pvData, ref int pcbData);

        /// <summary>
        /// Tells Windows which key belongs to the certificate. Added to a certificate store, the certificate keeps this.
        /// </summary>
        private static void SetKey(X509Certificate2 certificate, string provider, string keyName)
        {
            // Type 0: a key storage provider (CNG), which has no key specification either
            var info = new CRYPT_KEY_PROV_INFO { pwszContainerName = keyName, pwszProvName = provider };

            if (!CertSetCertificateContextProperty(certificate.Handle, CERT_KEY_PROV_INFO_PROP_ID, 0, ref info))
            {
                throw new CryptographicException(Marshal.GetLastWin32Error());
            }
        }

        private static (string Provider, string Name)? GetKey(X509Certificate2 certificate)
        {
            if (!IsWindows || certificate.Handle == IntPtr.Zero)
            {
                return null;
            }

            var size = 0;
            if (!CertGetCertificateContextProperty(certificate.Handle, CERT_KEY_PROV_INFO_PROP_ID, IntPtr.Zero, ref size) || size <= 0)
            {
                return null;
            }

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!CertGetCertificateContextProperty(certificate.Handle, CERT_KEY_PROV_INFO_PROP_ID, buffer, ref size))
                {
                    return null;
                }

                var info = Marshal.PtrToStructure<CRYPT_KEY_PROV_INFO>(buffer);
                return string.IsNullOrEmpty(info.pwszProvName) || string.IsNullOrEmpty(info.pwszContainerName)
                    ? null
                    : (info.pwszProvName, info.pwszContainerName);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        #endregion
    }
}
