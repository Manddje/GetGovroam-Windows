using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using EduRoam.Connect.Install;

using Xunit;
using Xunit.Abstractions;

namespace EduRoam.Connect.Tests;

public class PlatformKeyTests(ITestOutputHelper output)
{
    private const string Passphrase = "passphrase of the test";

    /// <summary>
    /// A client certificate with its key, as the server sends it
    /// </summary>
    private static byte[] CreateBundle(out string thumbprint)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=user of the test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddMinutes(-5), DateTimeOffset.Now.AddDays(1));

        thumbprint = certificate.Thumbprint;
        return certificate.Export(X509ContentType.Pkcs12, Passphrase);
    }

    [Fact]
    public void The_key_is_written_the_way_Windows_reads_it()
    {
        using var key = RSA.Create(2048);
        var parameters = key.ExportParameters(includePrivateParameters: true);

        var blob = PlatformKey.CreateBlob(parameters);

        // BCRYPT_RSAKEY_BLOB: "RSA2", the size in bits, and the lengths of the exponent, modulus and both primes
        Assert.Equal(0x32415352, BitConverter.ToInt32(blob, 0));
        Assert.Equal(2048, BitConverter.ToInt32(blob, 4));
        Assert.Equal(parameters.Exponent!.Length, BitConverter.ToInt32(blob, 8));
        Assert.Equal(256, BitConverter.ToInt32(blob, 12));
        Assert.Equal(128, BitConverter.ToInt32(blob, 16));
        Assert.Equal(128, BitConverter.ToInt32(blob, 20));
        Assert.Equal(24 + parameters.Exponent.Length + 256 + 128 + 128, blob.Length);
        Assert.Equal(parameters.Q, blob[^128..]);
    }

    [Fact]
    public void A_key_without_its_primes_is_refused()
    {
        using var key = RSA.Create(2048);

        Assert.Throws<CryptographicException>(() => PlatformKey.CreateBlob(key.ExportParameters(includePrivateParameters: false)));
    }

    /// <summary>
    /// The whole route (store the key under a name, bind the certificate to it, sign with it, remove it),
    /// with the provider of Windows that every computer has. The TPM is reached the same way, by another name.
    /// </summary>
    [WindowsTheory]
    [InlineData(PlatformKey.ImportMethod.CreateAndSet)]
    [InlineData(PlatformKey.ImportMethod.Import)]
    public void A_certificate_is_bound_to_a_key_that_is_stored_by_name(PlatformKey.ImportMethod method)
    {
        var bundle = CreateBundle(out var thumbprint);

        using var certificate = PlatformKey.TryCreateCertificate(bundle, Passphrase, PlatformKey.SoftwareProvider, method);

        Assert.NotNull(certificate);
        try
        {
            Assert.Equal(thumbprint, certificate.Thumbprint);
            Assert.True(certificate.HasPrivateKey);
            Assert.Equal(PlatformKey.SoftwareProvider, PlatformKey.ProviderOf(certificate));
            Assert.False(PlatformKey.IsInPlatform(certificate));

            // What the network login does: sign with the key, which the server verifies with the certificate
            var data = new byte[] { 1, 2, 3 };
            using (var privateKey = certificate.GetRSAPrivateKey()!)
            using (var publicKey = certificate.GetRSAPublicKey()!)
            {
                var signature = privateKey.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
                Assert.True(publicKey.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
            }

            // The certificate keeps its key in the certificate store, as when it is installed
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            store.Add(certificate);
            try
            {
                using var installed = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false)[0];
                Assert.True(installed.HasPrivateKey);
                Assert.Equal(PlatformKey.SoftwareProvider, PlatformKey.ProviderOf(installed));
            }
            finally
            {
                store.Remove(certificate);
            }
        }
        finally
        {
            PlatformKey.DeleteKeyOf(certificate);
        }

        // The key is gone with the certificate
        using var key = certificate.HasPrivateKey ? TryGetKey(certificate) : null;
        Assert.Null(key);
    }

    private static RSA? TryGetKey(X509Certificate2 certificate)
    {
        try
        {
            return certificate.GetRSAPrivateKey();
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    [WindowsFact]
    public void A_wrong_passphrase_gives_no_certificate()
    {
        var bundle = CreateBundle(out _);

        Assert.Null(PlatformKey.TryCreateCertificate(bundle, "another passphrase", PlatformKey.SoftwareProvider, PlatformKey.ImportMethod.CreateAndSet));
    }

    /// <summary>
    /// With a TPM the key goes there, without one the caller is told to keep the key as before.
    /// Which of the two is tested depends on the computer that runs the test; the output says which.
    /// </summary>
    [WindowsFact]
    public void The_TPM_is_used_when_the_computer_has_one()
    {
        var platform = PlatformKey.Describe();
        output.WriteLine($"TPM: {platform ?? "none"}");

        var bundle = CreateBundle(out var thumbprint);
        using var certificate = PlatformKey.TryCreateCertificate(bundle, Passphrase);

        if (platform == null)
        {
            Assert.Null(certificate);
            return;
        }

        // A TPM may refuse a key (some do not sign the way servers accept): then there is no certificate either
        output.WriteLine(certificate == null ? "The TPM does not keep the key" : "The key is kept in the TPM");
        if (certificate != null)
        {
            try
            {
                Assert.Equal(thumbprint, certificate.Thumbprint);
                Assert.True(PlatformKey.IsInPlatform(certificate));
            }
            finally
            {
                PlatformKey.DeleteKeyOf(certificate);
            }
        }
    }

    [Fact]
    public void Elsewhere_than_on_Windows_there_is_no_TPM_to_use()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(PlatformKey.Describe());
            Assert.Null(PlatformKey.TryCreateCertificate(CreateBundle(out _), Passphrase));
        }
    }
}
