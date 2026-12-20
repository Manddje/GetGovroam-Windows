using System.Text.RegularExpressions;

namespace EduRoam.Connect
{
    /// <summary>
    /// Removes secrets from texts before they go to the log or to a diagnostics file.
    /// </summary>
    public static class Redaction
    {
        public const string Removed = "(removed)";

        private static readonly Regex SecretElements = new(
            @"<(?<name>(?:\w+:)?(?:keyMaterial|Password|ClientPassword|Passphrase))(?<attributes>\s[^>]*)?>.*?</\k<name>>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

        /// <summary>
        /// The XML of a Wi-Fi profile without the key of the network and without passwords.
        /// The profiles this application installs have neither, but a profile read back from Windows can be any profile.
        /// </summary>
        public static string WlanProfile(string? profileXml)
        {
            return string.IsNullOrEmpty(profileXml)
                ? string.Empty
                : SecretElements.Replace(profileXml, match => $"<{match.Groups["name"].Value}>{Removed}</{match.Groups["name"].Value}>");
        }
    }
}
