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
        /// an administrative share, or a <c>\\?\</c> / <c>\\.\</c> spelling), found by the file's Windows volume serial number and
        /// file index.
        /// </summary>
        /// <param name="a">The first full path.</param>
        /// <param name="b">The second full path.</param>
        /// <returns>True where both refer to the same file.</returns>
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

            try
            {
                if (TryIdentityOf(a, out FileIdentity idA) && TryIdentityOf(b, out FileIdentity idB))
                {
                    return idA.Equals(idB);
                }

                // Fallback when one path does not exist yet on disk: expand any 8.3 names in existing parent folders.
                string longA = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(a));
                string longB = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(b));
                return string.Equals(longA, longB, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is DllNotFoundException
                    || exception is EntryPointNotFoundException
                )
            {
                return false;
            }
        }

        private static bool TryIdentityOf(string path, out FileIdentity identity)
        {
            identity = default;

            // Open with zero desired access so metadata can be read even for files locked exclusively by another process,
            // and use CreateFileW directly so \\.\ and >260-character \\?\ paths work on .NET Framework 4.8 as well as .NET 8.
            using (SafeFileHandle handle = CreateFile(path, 0, FileShareAll, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
            {
                if (
                    handle.IsInvalid
                    || !GetFileInformationByHandle(handle, out ByHandleInformation info)
                    || (info.FileAttributes & FileAttributeDirectory) != 0
                )
                {
                    return false;
                }

                identity = new FileIdentity(info.VolumeSerialNumber, info.FileIndexHigh, info.FileIndexLow);
                return true;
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
