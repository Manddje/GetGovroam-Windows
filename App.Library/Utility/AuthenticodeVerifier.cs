using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace App.Library.Utility;

/// <summary>
/// Verifies the Authenticode signature of an executable before it is trusted,
/// for example before a downloaded update is installed and started.
/// </summary>
public static class AuthenticodeVerifier
{
    // WINTRUST_ACTION_GENERIC_VERIFY_V2
    private static readonly Guid ActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private static readonly IntPtr InvalidHandleValue = new(-1);

    private const uint WTD_UI_NONE = 2;
    private const uint WTD_REVOKE_NONE = 0;
    private const uint WTD_CHOICE_FILE = 1;
    private const uint WTD_STATEACTION_IGNORE = 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid pgActionID, ref WINTRUST_DATA pWVTData);

    /// <summary>
    /// Checks that the file carries an Authenticode signature that is intact
    /// and chains to a root that Windows trusts for code signing.
    /// </summary>
    public static bool HasValidSignature(string path)
    {
        var fileInfo = new WINTRUST_FILE_INFO
        {
            cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
            pcwszFilePath = path,
            hFile = IntPtr.Zero,
            pgKnownSubject = IntPtr.Zero,
        };

        var fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
        try
        {
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);
            try
            {
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = WTD_UI_NONE,
                    fdwRevocationChecks = WTD_REVOKE_NONE,
                    dwUnionChoice = WTD_CHOICE_FILE,
                    pFile = fileInfoPtr,
                    dwStateAction = WTD_STATEACTION_IGNORE,
                };
                var action = ActionGenericVerifyV2;

                // 0 (ERROR_SUCCESS) is the only result that means "signed and trusted"
                return WinVerifyTrust(InvalidHandleValue, ref action, ref data) == 0;
            }
            finally
            {
                Marshal.DestroyStructure(fileInfoPtr, typeof(WINTRUST_FILE_INFO));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(fileInfoPtr);
        }
    }

    /// <summary>
    /// The name (CN) of the party that signed the file, or null if the file is not signed.
    /// This does not validate the signature; combine with <see cref="HasValidSignature"/>.
    /// </summary>
    public static string? GetSignerName(string path)
    {
        try
        {
            // Reading the signer of an executable has no replacement: X509CertificateLoader only reads certificate files
#pragma warning disable SYSLIB0057
            using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            var name = signer.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Decides whether <paramref name="candidatePath"/> may replace the application
    /// that is running from <paramref name="runningPath"/>.
    /// The candidate must have a valid signature, and when the running application
    /// is signed, the candidate must be signed by the same publisher.
    /// </summary>
    /// <param name="reason">Why the candidate was rejected, for logging</param>
    public static bool IsTrustedUpdate(string candidatePath, string runningPath, out string? reason)
    {
        if (!HasValidSignature(candidatePath))
        {
            reason = "the downloaded file has no valid Authenticode signature";
            return false;
        }

        var candidateSigner = GetSignerName(candidatePath);
        if (candidateSigner == null)
        {
            reason = "the signer of the downloaded file cannot be determined";
            return false;
        }

        // An unsigned running application (a development build) has no publisher to pin to
        var runningSigner = HasValidSignature(runningPath) ? GetSignerName(runningPath) : null;
        if (runningSigner != null && !string.Equals(runningSigner, candidateSigner, StringComparison.Ordinal))
        {
            reason = $"the downloaded file is signed by '{candidateSigner}', expected '{runningSigner}'";
            return false;
        }

        reason = null;
        return true;
    }
}
