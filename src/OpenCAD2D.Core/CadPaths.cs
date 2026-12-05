using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D
{
    /// <summary>The questions the core asks of two full paths.</summary>
    internal static class CadPaths
    {
        private const uint FileShareAll = 7;
        private const uint OpenExisting = 3;
        private const uint FileAttributeDirectory = 0x10;
        private const int ErrorFileNotFound = 2;
        private const int ErrorPathNotFound = 3;
        private const int ErrorBadNetPath = 53;
        private const int ErrorBadNetName = 67;
        private const int ErrorInvalidName = 123;
        private const int ErrorBadPathname = 161;
        private const int ErrorDirectory = 267;

        private enum IdentityLookup
        {
            Ok,
            Missing,
            Unreadable,
        }

        /// <summary>
        /// Whether two full paths are on one root, a drive or a server and share, the letter case ignored: <c>D:\Plans</c> and
        /// <c>d:\Plans\a\x.dwg</c> are, <c>\\serverA\share\a</c> and <c>\\serverA\shareB\a</c> are not, nor are
        /// <c>\\serverA\share</c> and <c>\\serverB\share</c>. A path is only relative to a folder within one root.
        /// </summary>
        /// <param name="a">The first full path, with or without a closing separator.</param>
        /// <param name="b">The second full path.</param>
        /// <returns>True where both have the same root.</returns>
        internal static bool SameRoot(string a, string b) =>
            string.Equals(
                Path.GetPathRoot(a.TrimEnd('\\', '/') + "\\"),
                Path.GetPathRoot(b.TrimEnd('\\', '/') + "\\"),
                StringComparison.OrdinalIgnoreCase
            );

        /// <summary>
        /// Whether two paths are one file: the same path in either case (plain or with a <c>\\?\</c> / <c>\\?\UNC\</c> prefix),
        /// or two names of an existing file (a short 8.3 name, a hard link, a directory junction, a symbolic link, a subst drive,
        /// an administrative share, a path over 260 characters, or a <c>\\?\</c> / <c>\\.\</c> spelling), found by the file's
        /// Windows volume serial number and file index. Fails closed (returns true) when the target exists on disk but either
        /// file's identity cannot be read.
        /// </summary>
        /// <param name="a">The existing file's full path (for example, the open drawing's file).</param>
        /// <param name="b">The target full path being checked.</param>
        /// <returns>True where both refer to the same file, or where the target exists and identity cannot be verified.</returns>
        internal static bool SameFile(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return false;
            }

            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string plainA = CadLoadSecurity.StripExtendedPrefix(a);
            string plainB = CadLoadSecurity.StripExtendedPrefix(b);

            if (string.Equals(plainA, plainB, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string extA = ToExtendedPath(a);
            string extB = ToExtendedPath(b);

            try
            {
                IdentityLookup resA = LookupIdentity(extA, out FileIdentity idA);
                IdentityLookup resB = LookupIdentity(extB, out FileIdentity idB);

                if (resA == IdentityLookup.Ok && resB == IdentityLookup.Ok)
                {
                    return idA.Equals(idB);
                }

                if (resB == IdentityLookup.Missing)
                {
                    if (resA != IdentityLookup.Missing)
                    {
                        return false;
                    }

                    // Neither path exists on disk yet: expand any 8.3 names in existing parent folders.
                    string longA = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(a));
                    string longB = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(b));
                    return string.Equals(longA, longB, StringComparison.OrdinalIgnoreCase);
                }

                if (resA == IdentityLookup.Missing && resB == IdentityLookup.Ok)
                {
                    return false;
                }

                // Target exists (or could not be proved missing) and identity could not be read: fail closed.
                return true;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is DllNotFoundException
                    || exception is EntryPointNotFoundException
                )
            {
                return File.Exists(extB);
            }
        }

        /// <summary>
        /// Converts a full path to its Win32 <c>\\?\</c> or <c>\\?\UNC\</c> form so <c>CreateFileW</c> works past
        /// <c>MAX_PATH</c> (260 characters) even in hosts without a <c>longPathAware</c> manifest.
        /// </summary>
        internal static string ToExtendedPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                return path;
            }

            string work = path;

            // Unwrap \\.\<drive>:\ or \\.\UNC\ so normalization and \\?\ conversion also cover >260-char device paths.
            if (
                work.Length >= 4
                && CadLoadSecurity.IsSlash(work[0])
                && CadLoadSecurity.IsSlash(work[1])
                && work[2] == '.'
                && CadLoadSecurity.IsSlash(work[3])
            )
            {
                if (
                    work.Length >= 8
                    && string.Equals(work.Substring(4, 3), "UNC", StringComparison.OrdinalIgnoreCase)
                    && CadLoadSecurity.IsSlash(work[7])
                )
                {
                    work = @"\\" + work.Substring(8);
                }
                else if (
                    work.Length >= 7
                    && CadLoadSecurity.IsAsciiLetter(work[4])
                    && work[5] == ':'
                    && CadLoadSecurity.IsSlash(work[6])
                )
                {
                    work = work.Substring(4);
                }
                else
                {
                    return path;
                }
            }

            string normalized;

            try
            {
                normalized = Path.GetFullPath(work);
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                normalized = work.Replace('/', '\\');
            }

            if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                return normalized;
            }

            if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return @"\\?\UNC\" + normalized.Substring(2);
            }

            if (
                normalized.Length >= 3
                && CadLoadSecurity.IsAsciiLetter(normalized[0])
                && normalized[1] == ':'
                && normalized[2] == '\\'
            )
            {
                return @"\\?\" + normalized;
            }

            return normalized;
        }

        private static bool IsNotFoundError(int error) =>
            error == ErrorFileNotFound
            || error == ErrorPathNotFound
            || error == ErrorBadNetPath
            || error == ErrorBadNetName
            || error == ErrorInvalidName
            || error == ErrorBadPathname
            || error == ErrorDirectory;

        private static IdentityLookup LookupIdentity(string extendedPath, out FileIdentity identity)
        {
            identity = default;

            // Open with zero desired access so metadata can be read even for files locked exclusively by another process,
            // using the \\?\ extended form so paths over 260 characters work on hosts without a longPathAware manifest.
            using (
                SafeFileHandle handle = CreateFile(
                    extendedPath,
                    0,
                    FileShareAll,
                    IntPtr.Zero,
                    OpenExisting,
                    0,
                    IntPtr.Zero
                )
            )
            {
                if (handle.IsInvalid)
                {
                    return IsNotFoundError(Marshal.GetLastWin32Error())
                        ? IdentityLookup.Missing
                        : IdentityLookup.Unreadable;
                }

                if (!GetFileInformationByHandle(handle, out ByHandleInformation info))
                {
                    return IdentityLookup.Unreadable;
                }

                if ((info.FileAttributes & FileAttributeDirectory) != 0)
                {
                    return IdentityLookup.Missing;
                }

                identity = new FileIdentity(info.VolumeSerialNumber, info.FileIndexHigh, info.FileIndexLow);
                return IdentityLookup.Ok;
            }
        }

        private readonly struct FileIdentity : IEquatable<FileIdentity>
        {
            private readonly uint _volume;
            private readonly uint _high;
            private readonly uint _low;

            internal FileIdentity(uint volume, uint high, uint low)
            {
                _volume = volume;
                _high = high;
                _low = low;
            }

            public bool Equals(FileIdentity other) =>
                _volume == other._volume && _high == other._high && _low == other._low;

            public override bool Equals(object obj) => obj is FileIdentity other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = (int)_volume;
                    hash = (hash * 397) ^ (int)_high;
                    return (hash * 397) ^ (int)_low;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(
            string fileName,
            uint access,
            uint share,
            IntPtr security,
            uint disposition,
            uint flags,
            IntPtr template
        );

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleInformation information);
    }
}
