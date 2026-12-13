using System;

namespace OpenCAD2D.Updates
{
    /// <summary>
    /// When the app asks for updates by itself and what it tells the user: the start-up check runs at most once in 24 hours, and
    /// the notice for a version the user skipped is never shown. Nothing here asks the network or reads the settings; the
    /// caller gives the times and versions.
    /// </summary>
    internal static class UpdatePolicy
    {
        /// <summary>How long after a check the start-up check waits before it asks again.</summary>
        internal static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        /// <summary>
        /// Gets whether the start-up check is due: nothing was checked yet, or the last check was 24 hours ago or more. A last check
        /// that lies in the future (the clock was set back) counts as due, since it cannot be trusted.
        /// </summary>
        /// <param name="lastCheck">When the last check ended, in UTC; null where there was none.</param>
        /// <param name="now">The time now, in UTC.</param>
        /// <returns>True where the check should run.</returns>
        public static bool IsDue(DateTime? lastCheck, DateTime now) =>
            lastCheck == null || lastCheck.Value > now || now - lastCheck.Value >= Interval;

        /// <summary>Gets whether a release is newer than the running app.</summary>
        /// <param name="current">The version of the running app.</param>
        /// <param name="latest">The latest release; null where none was found.</param>
        /// <returns>True where the release is newer.</returns>
        public static bool IsNewer(UpdateVersion current, UpdateRelease latest) =>
            latest != null && latest.Version > current;

        /// <summary>
        /// Gets whether the start-up notice is shown: the release is newer than the running app and is not the version the user chose
        /// Skip This Version for. A later release than the skipped one is shown again.
        /// </summary>
        /// <param name="current">The version of the running app.</param>
        /// <param name="latest">The latest release; null where none was found.</param>
        /// <param name="skipped">The version skipped, as <c>3.2.0</c>; empty for none.</param>
        /// <returns>True where the notice is shown.</returns>
        public static bool ShouldNotify(UpdateVersion current, UpdateRelease latest, string skipped) =>
            IsNewer(current, latest)
            && !(
                UpdateVersion.TryParse(skipped, out UpdateVersion skippedVersion)
                && skippedVersion.Equals(latest.Version)
            );
    }
}
