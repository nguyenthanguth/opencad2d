using System;
using System.Globalization;
using OpenCAD2D.Updates;

namespace OpenCAD2D
{
    // The settings of the update check: whether the app looks for a newer release when it starts, when it last looked, and
    // the release the user chose Skip This Version for.
    public sealed partial class GlobalSettings
    {
        private DateTime? _lastUpdateCheck;
        private string _skippedUpdateVersion = string.Empty;

        /// <summary>
        /// Gets or sets whether OpenCAD2D looks for a newer release when it starts, at most once in 24 hours: on by default. It asks
        /// GitHub, and tells the user in a notice by the status bar when it finds one; it never downloads or installs by itself.
        /// Help, Check for Updates (CHECKUPDATES) looks whatever this is.
        /// </summary>
        public bool CheckForUpdates { get; set; } = true;

        /// <summary>
        /// Gets or sets when the app last got an answer about the latest release, from the start-up check or from Check for
        /// Updates, in UTC; null where it never has. The start-up check waits until 24 hours after it. The app keeps this, as it keeps
        /// the recent files: Global settings' Reset to defaults and Import do not touch it.
        /// </summary>
        public DateTime? LastUpdateCheck
        {
            get => _lastUpdateCheck;
            set => _lastUpdateCheck = value?.ToUniversalTime();
        }

        /// <summary>
        /// Gets or sets the version the user chose Skip This Version for, as <c>3.2.0</c>; empty for none. The start-up notice is not
        /// shown for it, and is shown again for a later release; Check for Updates shows it as any other. Kept as the recent files are.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is neither empty nor a version such as 3.2.0.</exception>
        public string SkippedUpdateVersion
        {
            get => _skippedUpdateVersion;
            set =>
                _skippedUpdateVersion =
                    string.IsNullOrWhiteSpace(value) ? string.Empty
                    : UpdateVersion.TryParse(value, out UpdateVersion version) ? version.ToString()
                    : throw new ArgumentException(
                        "The value has to be a version such as 3.2.0.",
                        nameof(SkippedUpdateVersion)
                    );
        }

        private void WriteUpdates(JsonText w)
        {
            w.Open("updates");
            w.Value("checkAtStart", CheckForUpdates);
            w.Value(
                "lastChecked",
                _lastUpdateCheck == null
                    ? string.Empty
                    : _lastUpdateCheck.Value.ToString("o", CultureInfo.InvariantCulture)
            );
            w.Value("skippedVersion", _skippedUpdateVersion);
            w.Close();
        }

        private static DateTime? ReadUpdateCheck(string text) =>
            string.IsNullOrWhiteSpace(text)
                ? (DateTime?)null
                : DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }
}
