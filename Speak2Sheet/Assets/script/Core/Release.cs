using System;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    /// <summary>A published version of the app.</summary>
    public sealed class Release
    {
        public string Version;     // "1.2.3"
        public string Page;        // where people can read about it and download it
        public string PackageUrl;  // null when the app cannot install it by itself
        public string Sha256;
        public long Size;

        /// <summary>Reads "v1.2.3". Anything else, such as "v2.0-beta", is not offered to everybody.</summary>
        public static bool TryReadTag(string tag, out string version)
        {
            var match = Regex.Match(tag ?? "", @"^v?(\d{1,5}\.\d{1,5}\.\d{1,5})$");
            version = match.Success ? match.Groups[1].Value : null;
            return match.Success;
        }

        public static bool IsNewer(string version, string installed)
            => System.Version.TryParse(version, out var offered) && System.Version.TryParse(installed, out var current)
                && offered > current;

        /// <summary>Uses a package only if it comes from the expected place and its content can be verified.</summary>
        /// <param name="digest">As GitHub gives it: "sha256:" and 64 hexadecimal digits.</param>
        public void SetPackage(string url, string digest, long size, string expectedPlace)
        {
            var hash = Regex.Match(digest ?? "", "^sha256:([0-9a-fA-F]{64})$");
            if (!hash.Success || size <= 0 || url == null || !url.StartsWith(expectedPlace, StringComparison.Ordinal)) return;
            PackageUrl = url;
            Sha256 = hash.Groups[1].Value;
            Size = size;
        }
    }
}
