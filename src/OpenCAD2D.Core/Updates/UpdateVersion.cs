using System;
using System.Globalization;
using System.Reflection;

namespace OpenCAD2D.Updates
{
    /// <summary>
    /// A version of OpenCAD2D as three whole numbers, <c>3.2.0</c>: the one a release tag names (<c>v3.2.0</c>) and the one
    /// the running app carries. A build's <c>+sha</c> tail is let go; a version with a pre-release part (<c>3.2.0-beta.1</c>),
    /// one with fewer or more than three numbers and one with anything but digits do not read, so that a pre-release is never
    /// offered as an update.
    /// </summary>
    internal readonly struct UpdateVersion : IComparable<UpdateVersion>, IEquatable<UpdateVersion>
    {
        private UpdateVersion(int major, int minor, int patch)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
        }

        /// <summary>Gets the first number.</summary>
        public int Major { get; }

        /// <summary>Gets the second number.</summary>
        public int Minor { get; }

        /// <summary>Gets the third number.</summary>
        public int Patch { get; }

        /// <summary>
        /// Gets the version of the running app: the informational version of this assembly with its <c>+sha</c> tail let go, or
        /// its assembly version where that does not read. All the projects of OpenCAD2D carry one version.
        /// </summary>
        public static UpdateVersion Current
        {
            get
            {
                Assembly assembly = typeof(UpdateVersion).Assembly;
                var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();

                if (informational != null && TryParse(informational.InformationalVersion, out UpdateVersion version))
                {
                    return version;
                }

                Version assemblyVersion = assembly.GetName().Version;
                return new UpdateVersion(
                    assemblyVersion?.Major ?? 0,
                    assemblyVersion?.Minor ?? 0,
                    Math.Max(0, assemblyVersion?.Build ?? 0)
                );
            }
        }

        /// <summary>
        /// Reads a version: <c>3.2.0</c>, <c>v3.2.0</c> (a release tag) or <c>3.2.0+4f1c2ab</c> (a build), spaces around it let go.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="version">The version read; the default where the text does not read.</param>
        /// <returns>True where the text is three whole numbers of nine digits at most, with nothing but a <c>v</c> before and a <c>+</c> tail after.</returns>
        public static bool TryParse(string text, out UpdateVersion version)
        {
            version = default;

            if (text == null)
            {
                return false;
            }

            string s = text.Trim();

            if (s.Length > 0 && (s[0] == 'v' || s[0] == 'V'))
            {
                s = s.Substring(1);
            }

            int plus = s.IndexOf('+');

            if (plus >= 0)
            {
                s = s.Substring(0, plus);
            }

            string[] parts = s.Split('.');

            if (parts.Length != 3)
            {
                return false;
            }

            var numbers = new int[3];

            for (int i = 0; i < 3; i++)
            {
                if (!IsNumber(parts[i]))
                {
                    return false;
                }

                numbers[i] = int.Parse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture);
            }

            version = new UpdateVersion(numbers[0], numbers[1], numbers[2]);
            return true;
        }

        /// <summary>Compares two versions number by number, the first before the second before the third.</summary>
        /// <param name="other">The other version.</param>
        /// <returns>Below zero where this one is older, zero where they are the same, above zero where it is newer.</returns>
        public int CompareTo(UpdateVersion other)
        {
            int byMajor = Major.CompareTo(other.Major);

            if (byMajor != 0)
            {
                return byMajor;
            }

            int byMinor = Minor.CompareTo(other.Minor);
            return byMinor != 0 ? byMinor : Patch.CompareTo(other.Patch);
        }

        /// <inheritdoc/>
        public bool Equals(UpdateVersion other) => CompareTo(other) == 0;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is UpdateVersion other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => (Major * 397 ^ Minor) * 397 ^ Patch;

        /// <summary>Writes the version as <c>3.2.0</c>.</summary>
        /// <returns>The three numbers, joined by dots.</returns>
        public override string ToString() =>
            Major.ToString(CultureInfo.InvariantCulture)
            + "."
            + Minor.ToString(CultureInfo.InvariantCulture)
            + "."
            + Patch.ToString(CultureInfo.InvariantCulture);

        /// <summary>Gets whether the left version is newer than the right.</summary>
        /// <param name="left">The left version.</param>
        /// <param name="right">The right version.</param>
        /// <returns>True where <paramref name="left"/> is newer.</returns>
        public static bool operator >(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) > 0;

        /// <summary>Gets whether the left version is older than the right.</summary>
        /// <param name="left">The left version.</param>
        /// <param name="right">The right version.</param>
        /// <returns>True where <paramref name="left"/> is older.</returns>
        public static bool operator <(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) < 0;

        private static bool IsNumber(string part)
        {
            if (part.Length == 0 || part.Length > 9)
            {
                return false;
            }

            foreach (char c in part)
            {
                if (c < '0' || c > '9')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
