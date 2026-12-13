using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Updates
{
    /// <summary>
    /// The latest release of OpenCAD2D as GitHub gives it: its version, when it was published, its notes, and the setup it
    /// carries with the address, size and SHA-256 to download it by. A release read from the website's download link alone
    /// (the fallback where GitHub's API cannot be had) knows only its version: it has no setup to download and no notes, and
    /// is shown with a link to the download page.
    /// </summary>
    internal sealed class UpdateRelease
    {
        /// <summary>The most a setup may be, in bytes: 500 MB.</summary>
        internal const long MostSetup = 500L * 1024 * 1024;

        /// <summary>The address of the download page of the website, where a release with no setup of its own is fetched by hand.</summary>
        internal static readonly Uri DownloadPage = new Uri("https://opencad2d.com/download");

        private static readonly Regex SetupName = new Regex(
            @"^OpenCAD2D-Setup-(\d+\.\d+\.\d+)\.exe\z",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex Digest = new Regex(@"^sha256:([0-9A-Fa-f]{64})\z", RegexOptions.CultureInvariant);

        private UpdateRelease(UpdateVersion version) => Version = version;

        /// <summary>Gets the version the release's tag names.</summary>
        public UpdateVersion Version { get; }

        /// <summary>Gets when it was published, in UTC; null where it is not known (the fallback).</summary>
        public DateTime? Published { get; private set; }

        /// <summary>Gets the release notes as GitHub holds them, Markdown; empty where there are none.</summary>
        public string Notes { get; private set; } = string.Empty;

        /// <summary>Gets the file name of the setup, <c>OpenCAD2D-Setup-3.2.0.exe</c>; empty where the release has none to download.</summary>
        public string SetupFile { get; private set; } = string.Empty;

        /// <summary>Gets the address the setup is downloaded from; null where the release has none to download.</summary>
        public Uri SetupUrl { get; private set; }

        /// <summary>Gets the size of the setup in bytes; 0 where it is not known.</summary>
        public long SetupSize { get; private set; }

        /// <summary>Gets the SHA-256 the release published for its setup as 64 lower-case hex digits; empty where it has none.</summary>
        public string Sha256 { get; private set; } = string.Empty;

        /// <summary>Gets whether the release carries a setup the app may download: it has a name, an address on a host allowed and a size within the limit.</summary>
        public bool HasSetup => SetupUrl != null;

        /// <summary>Gets whether the release published a SHA-256 for its setup.</summary>
        public bool HasDigest => Sha256.Length != 0;

        /// <summary>
        /// Reads the answer of <c>GET /repos/{owner}/{repo}/releases/latest</c>: <c>tag_name</c> (<c>v3.2.0</c>), <c>published_at</c>,
        /// <c>body</c>, and among the <c>assets</c> the one named <c>OpenCAD2D-Setup-3.2.0.exe</c>, with its
        /// <c>browser_download_url</c>, <c>size</c> and <c>digest</c> (<c>sha256:...</c>). An asset whose name, address or size is
        /// not allowed is left out, so that the release then has no setup; a missing or odd digest is left empty.
        /// </summary>
        /// <param name="json">The answer.</param>
        /// <returns>The release.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        /// <exception cref="UpdateException">Thrown (<see cref="UpdateFault.Unreadable"/>) when the text is no release this app can read: not JSON, a draft or pre-release, or no tag of the form <c>v3.2.0</c>.</exception>
        public static UpdateRelease Parse(string json)
        {
            if (json == null)
            {
                throw new ArgumentNullException(nameof(json));
            }

            JsonObject root;

            try
            {
                root = RemoteJson.Parse(json) as JsonObject;
            }
            catch (FormatException)
            {
                root = null;
            }

            if (
                root == null
                || root.GetBool("draft")
                || root.GetBool("prerelease")
                || !UpdateVersion.TryParse(root.GetString("tag_name"), out UpdateVersion version)
            )
            {
                throw new UpdateException(
                    UpdateFault.Unreadable,
                    "GitHub's answer is not a release of OpenCAD2D this app can read.",
                    "api.github.com"
                );
            }

            var release = new UpdateRelease(version) { Notes = root.GetString("body") ?? string.Empty };

            if (
                DateTime.TryParse(
                    root.GetString("published_at"),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime published
                )
            )
            {
                release.Published = published;
            }

            foreach (JsonObject asset in root.GetArray("assets").OfType<JsonObject>())
            {
                string name = asset.GetString("name") ?? string.Empty;
                Match nameMatch = SetupName.Match(name);
                long size = asset.GetLong("size");

                if (
                    !nameMatch.Success
                    || nameMatch.Groups[1].Value != version.ToString()
                    || size <= 0
                    || size > MostSetup
                    || !Uri.TryCreate(asset.GetString("browser_download_url"), UriKind.Absolute, out Uri url)
                    || !UpdateClient.IsAllowedAddress(url)
                )
                {
                    continue;
                }

                release.SetupFile = name;
                release.SetupUrl = url;
                release.SetupSize = size;
                Match digest = Digest.Match(asset.GetString("digest") ?? string.Empty);
                release.Sha256 = digest.Success ? digest.Groups[1].Value.ToLowerInvariant() : string.Empty;
                break;
            }

            return release;
        }

        /// <summary>Reads the version a setup's file name names: <c>OpenCAD2D-Setup-3.2.0.exe</c> is 3.2.0.</summary>
        /// <param name="fileName">The file name, with no folder.</param>
        /// <param name="version">The version; the default where the name is no setup's.</param>
        /// <returns>True where the name is that of a setup of OpenCAD2D.</returns>
        internal static bool TryVersionOfSetup(string fileName, out UpdateVersion version)
        {
            version = default;
            Match match = SetupName.Match(fileName ?? string.Empty);
            return match.Success && UpdateVersion.TryParse(match.Groups[1].Value, out version);
        }

        /// <summary>
        /// Makes the release of the fallback: the version only, read from the file name in the address the website's download
        /// link leads to (<c>.../releases/download/v3.2.0/OpenCAD2D-Setup-3.2.0.exe</c>).
        /// </summary>
        /// <param name="address">The address the link leads to.</param>
        /// <returns>The release, with no setup, notes or date.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the address is null.</exception>
        /// <exception cref="UpdateException">Thrown (<see cref="UpdateFault.Unreadable"/>) when the last part of the address is no <c>OpenCAD2D-Setup-3.2.0.exe</c>.</exception>
        public static UpdateRelease FromSetupAddress(Uri address)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            string file = address.Segments.Length == 0 ? string.Empty : Uri.UnescapeDataString(address.Segments.Last());
            Match match = SetupName.Match(file);

            if (!match.Success || !UpdateVersion.TryParse(match.Groups[1].Value, out UpdateVersion version))
            {
                throw new UpdateException(
                    UpdateFault.Unreadable,
                    "The download link of the website does not lead to a setup of OpenCAD2D.",
                    address.Host
                );
            }

            return new UpdateRelease(version);
        }
    }
}
