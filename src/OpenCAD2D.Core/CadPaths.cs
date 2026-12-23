using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D
{
    /// <summary>The three-way answer when two paths are compared as files.</summary>
    internal enum CadFileComparison
    {
        /// <summary>Both paths name the same file (by spelled path or by Windows file identity).</summary>
        Same,

        /// <summary>The two paths do not name the same file.</summary>
        Different,

        /// <summary>The file identity could not be read, so sameness could not be verified.</summary>
        Unknown,
    }

    /// <summary>The three-way answer when probing whether a file path exists on disk.</summary>
    internal enum CadFileProbe
    {
        /// <summary>The file exists on disk.</summary>
        Exists,

        /// <summary>The file or its parent folder is confirmed missing on a reachable volume or share.</summary>
        Missing,

        /// <summary>The file could not be verified (access denied, offline network share, unmounted drive, or transient I/O error).</summary>
        Inaccessible,
    }

    /// <summary>The questions the core asks of two full paths.</summary>
    internal static class CadPaths
    {
        private static readonly string[] ReservedDeviceNames =
        {
            "CON",
            "PRN",
            "AUX",
            "NUL",
            "COM1",
            "COM2",
            "COM3",
            "COM4",
            "COM5",
            "COM6",
            "COM7",
            "COM8",
            "COM9",
            "LPT1",
            "LPT2",
            "LPT3",
            "LPT4",
            "LPT5",
            "LPT6",
            "LPT7",
            "LPT8",
            "LPT9",
        };
        private const uint FileShareAll = 7;
        private const uint OpenExisting = 3;
        private const uint FileAttributeDirectory = 0x10;
        private const uint FileAttributeReparsePoint = 0x0400;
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
        /// Gets the directory name of <paramref name="path"/>, or empty where <paramref name="path"/> is null, empty,
        /// root-only, contains invalid path characters, or is refused by <see cref="Path.GetDirectoryName"/>.
        /// </summary>
        internal static string SafeDirectoryName(string path)
        {
            if (string.IsNullOrEmpty(path) || CadTrueTypeFonts.HasInvalidPathChars(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetDirectoryName(path) ?? string.Empty;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is PathTooLongException)
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Gets the full path of <paramref name="path"/>, or null where <paramref name="path"/> is null, empty,
        /// contains invalid path characters, or is refused by <see cref="Path.GetFullPath"/>.
        /// </summary>
        internal static string TryFullPath(string path)
        {
            if (string.IsNullOrEmpty(path) || CadTrueTypeFonts.HasInvalidPathChars(path))
            {
                return null;
            }

            try
            {
                return Path.GetFullPath(path);
            }
            catch (Exception ex)
                when (ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is PathTooLongException
                    || ex is SecurityException
                )
            {
                return null;
            }
        }

        /// <summary>
        /// Whether two full paths are on one root, a drive or a server and share, the letter case ignored: <c>D:\Plans</c> and
        /// <c>d:\Plans\a\x.dwg</c> are, <c>\\serverA\share\a</c> and <c>\\serverA\shareB\a</c> are not, nor are
        /// <c>\\serverA\share</c> and <c>\\serverB\share</c>. A path is only relative to a folder within one root.
        /// </summary>
        /// <param name="a">The first full path, with or without a closing separator.</param>
        /// <param name="b">The second full path.</param>
        /// <returns>True where both have the same root.</returns>
        internal static bool SameRoot(string a, string b)
        {
            string plainA = CadLoadSecurity.StripExtendedPrefix(a);
            string plainB = CadLoadSecurity.StripExtendedPrefix(b);
            return string.Equals(
                Path.GetPathRoot(plainA.TrimEnd('\\', '/') + "\\"),
                Path.GetPathRoot(plainB.TrimEnd('\\', '/') + "\\"),
                StringComparison.OrdinalIgnoreCase
            );
        }

        /// <summary>
        /// Compares an existing file path (such as an open drawing's file) against a target path three ways:
        /// <see cref="CadFileComparison.Same"/> when they match by spelled path or Windows file identity (volume serial number
        /// and file index through the <c>\\?\</c> / <c>\\?\UNC\</c> form, covering >260-character paths, junctions, links,
        /// 8.3 short names and administrative shares); <see cref="CadFileComparison.Different"/> when both identities differ,
        /// when the target does not exist on disk, or when <paramref name="existing"/> is unreadable while the readable
        /// <paramref name="target"/> cannot alias it; and <see cref="CadFileComparison.Unknown"/> when the target cannot be
        /// verified (for example a self-referencing junction or deny ACL) or when an unreadable <paramref name="existing"/>
        /// could alias the readable target.
        /// </summary>
        /// <param name="existing">The open drawing's file path.</param>
        /// <param name="target">The candidate output path.</param>
        /// <returns><see cref="CadFileComparison.Same"/>, <see cref="CadFileComparison.Different"/> or <see cref="CadFileComparison.Unknown"/>.</returns>
        internal static CadFileComparison CompareFiles(string existing, string target)
        {
            if (string.IsNullOrEmpty(existing) || string.IsNullOrEmpty(target))
            {
                return CadFileComparison.Different;
            }

            if (string.Equals(existing, target, StringComparison.OrdinalIgnoreCase))
            {
                return CadFileComparison.Same;
            }

            string plainA = CadLoadSecurity.StripExtendedPrefix(existing);
            string plainB = CadLoadSecurity.StripExtendedPrefix(target);

            if (string.Equals(plainA, plainB, StringComparison.OrdinalIgnoreCase))
            {
                return CadFileComparison.Same;
            }

            string extA = ToExtendedPath(existing);
            string extB = ToExtendedPath(target);

            if (string.Equals(extA, extB, StringComparison.OrdinalIgnoreCase))
            {
                return CadFileComparison.Same;
            }

            try
            {
                IdentityLookup resA = LookupIdentity(extA, out FileIdentity idA, out _);
                IdentityLookup resB = LookupIdentity(extB, out FileIdentity idB, out ByHandleInformation infoB);

                if (resA == IdentityLookup.Ok && resB == IdentityLookup.Ok)
                {
                    return idA.Equals(idB) ? CadFileComparison.Same : CadFileComparison.Different;
                }

                if (resB == IdentityLookup.Missing)
                {
                    if (resA != IdentityLookup.Missing)
                    {
                        return CadFileComparison.Different;
                    }

                    // Neither path exists on disk yet: expand any 8.3 names in existing parent folders on normalized paths.
                    string normA = CadLoadSecurity.StripExtendedPrefix(extA);
                    string normB = CadLoadSecurity.StripExtendedPrefix(extB);
                    string longA = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(normA));
                    string longB = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(normB));
                    return string.Equals(longA, longB, StringComparison.OrdinalIgnoreCase)
                        ? CadFileComparison.Same
                        : CadFileComparison.Different;
                }

                if (resA == IdentityLookup.Missing && resB == IdentityLookup.Ok)
                {
                    return CadFileComparison.Different;
                }

                if (resA == IdentityLookup.Unreadable && resB == IdentityLookup.Ok)
                {
                    return CouldTargetAliasUnreadableExisting(existing, extA, target, infoB)
                        ? CadFileComparison.Unknown
                        : CadFileComparison.Different;
                }

                // Target itself is unreadable (for example a self-referencing junction or deny ACL): never guess.
                return CadFileComparison.Unknown;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is DllNotFoundException
                    || exception is EntryPointNotFoundException
                )
            {
                return CadFileComparison.Unknown;
            }
        }

        private static bool CouldTargetAliasUnreadableExisting(
            string existing,
            string extendedExisting,
            string target,
            ByHandleInformation targetInfo
        )
        {
            // A target with hard links can alias a file of a different name; LookupIdentity opens without
            // FILE_FLAG_OPEN_REPARSE_POINT, so a symbolic link reports its target's attributes rather than
            // FILE_ATTRIBUTE_REPARSE_POINT.
            if (targetInfo.NumberOfLinks > 1)
            {
                return true;
            }

            // A symbolic link with a different file name does not increment targetInfo.NumberOfLinks; inspect the
            // parent directory entry for existing to confirm it is not a reparse point (if the parent folder itself
            // is unreadable, we cannot rule out a symlink).
            if (!IsKnownNonReparseEntry(extendedExisting))
            {
                return true;
            }

            string existingName = Path.GetFileName(CadLoadSecurity.StripExtendedPrefix(existing));
            string targetName = Path.GetFileName(CadLoadSecurity.StripExtendedPrefix(target));

            if (string.IsNullOrEmpty(existingName) || string.IsNullOrEmpty(targetName))
            {
                return true;
            }

            // Directory junctions, subst drives and shares preserve the final file name (modulo case or 8.3 '~' short form).
            return string.Equals(existingName, targetName, StringComparison.OrdinalIgnoreCase)
                || existingName.IndexOf('~') >= 0
                || targetName.IndexOf('~') >= 0;
        }

        /// <summary>
        /// Returns true only when <paramref name="extendedPath"/>'s directory entry can be read via
        /// <c>FindFirstFileW</c> and does not carry <c>FILE_ATTRIBUTE_REPARSE_POINT</c>.
        /// </summary>
        private static bool IsKnownNonReparseEntry(string extendedPath)
        {
            IntPtr find = FindFirstFile(extendedPath, out Win32FindData data);

            if (find == InvalidHandleValue)
            {
                return false;
            }

            FindClose(find);
            return (data.FileAttributes & FileAttributeReparsePoint) == 0;
        }

        /// <summary>Adds the Win32 extended-length prefix (<c>\\?\</c> or <c>\\?\UNC\</c>) to an already-normalized full path.</summary>
        internal static string AddExtendedPrefix(string normalized)
        {
            if (string.IsNullOrEmpty(normalized) || normalized.StartsWith(@"\\?\", StringComparison.Ordinal))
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

        /// <summary>Opens an existing file or directory with zero access (metadata only) and full sharing.</summary>
        internal static SafeFileHandle OpenExistingHandle(string path, uint flags = 0) =>
            CreateFile(path, 0, FileShareAll, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);

        /// <summary>
        /// Whether an existing file can be opened with <c>DELETE</c> access (required by atomic <see cref="File.Replace(string, string, string)"/>),
        /// e.g. when another reader holds the file with <see cref="FileShare.Delete"/>.
        /// </summary>
        internal static bool CanDelete(string path)
        {
            const uint deleteAccess = 0x00010000;

            try
            {
                using (
                    SafeFileHandle handle = CreateFile(
                        ToExtendedPath(path),
                        deleteAccess,
                        FileShareAll,
                        IntPtr.Zero,
                        OpenExisting,
                        0,
                        IntPtr.Zero
                    )
                )
                {
                    return !handle.IsInvalid;
                }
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

            return AddExtendedPrefix(normalized);
        }

        /// <summary>
        /// Whether a single path segment is a Windows reserved DOS device name (<c>CON</c>, <c>PRN</c>, <c>AUX</c>,
        /// <c>NUL</c>, <c>COM1</c>–<c>COM9</c>, <c>LPT1</c>–<c>LPT9</c>), regardless of extension or trailing spaces.
        /// </summary>
        internal static bool IsReservedDeviceName(string segment)
        {
            if (string.IsNullOrEmpty(segment))
            {
                return false;
            }

            int dot = segment.IndexOf('.');
            string stem = (dot < 0 ? segment : segment.Substring(0, dot)).TrimEnd(' ');

            for (int i = 0; i < ReservedDeviceNames.Length; i++)
            {
                if (string.Equals(stem, ReservedDeviceNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether any segment of <paramref name="path"/> names a Windows reserved DOS device (such as <c>CON.dwg</c>,
        /// <c>C:\tmp\NUL.svg</c> or <c>\\.\NUL</c>).
        /// </summary>
        internal static bool HasReservedDeviceName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string work = CadLoadSecurity.StripExtendedPrefix(path.Trim());

            if (work.StartsWith(@"\\.\", StringComparison.Ordinal) || work.StartsWith("//./", StringComparison.Ordinal))
            {
                work = work.Substring(4);
            }

            string[] parts = work.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            int start = 0;

            if (
                parts.Length > 0
                && parts[0].Length == 2
                && parts[0][1] == ':'
                && CadLoadSecurity.IsAsciiLetter(parts[0][0])
            )
            {
                start = 1;
            }
            else if (
                (work.StartsWith(@"\\", StringComparison.Ordinal) || work.StartsWith("//", StringComparison.Ordinal))
                && parts.Length >= 2
            )
            {
                // Skip UNC server and share name.
                start = 2;
            }

            for (int i = start; i < parts.Length; i++)
            {
                if (IsReservedDeviceName(parts[i]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Throws <see cref="ArgumentException"/> when <paramref name="path"/> contains a Windows reserved device name.</summary>
        internal static void ThrowIfReservedDeviceName(string path)
        {
            if (HasReservedDeviceName(path))
            {
                throw new ArgumentException(
                    "'" + path + "' uses a file name reserved by Windows and cannot be opened or saved.",
                    nameof(path)
                );
            }
        }

        /// <summary>
        /// Throws <see cref="ArgumentException"/> when <paramref name="path"/> contains a Windows reserved device name
        /// and does not resolve to an existing ordinary disk file (Windows 11 permits ordinary files such as
        /// <c>aux.dwg</c> or <c>CON.csv</c> on disk).
        /// </summary>
        internal static void ThrowIfReservedDeviceForOpen(string path)
        {
            if (HasReservedDeviceName(path) && !IsExistingDiskFile(path))
            {
                throw new ArgumentException(
                    "'" + path + "' uses a file name reserved by Windows and cannot be opened.",
                    nameof(path)
                );
            }
        }

        /// <summary>
        /// Whether <paramref name="path"/> resolves to an existing ordinary disk file (neither a directory nor a Windows
        /// character device such as <c>CON</c> or <c>NUL</c>), probed with zero access so device names never block.
        /// </summary>
        internal static bool IsExistingDiskFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            try
            {
                string extended = ToExtendedPath(path);

                using (SafeFileHandle handle = OpenExistingHandle(extended))
                {
                    if (handle.IsInvalid || GetFileType(handle) != FileTypeDisk)
                    {
                        return false;
                    }

                    if (!GetFileInformationByHandle(handle, out ByHandleInformation info))
                    {
                        return false;
                    }

                    return (info.FileAttributes & FileAttributeDirectory) == 0;
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is DllNotFoundException
                    || exception is EntryPointNotFoundException
                )
            {
                return false;
            }
        }

        /// <summary>
        /// Probes whether <paramref name="path"/> exists on disk, distinguishing a confirmed missing file on a reachable
        /// volume/share (<see cref="CadFileProbe.Missing"/>) from an inaccessible file such as an offline UNC share,
        /// unmounted drive, or denied permission (<see cref="CadFileProbe.Inaccessible"/>). Supports paths over 260 characters.
        /// </summary>
        internal static CadFileProbe ProbeFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return CadFileProbe.Missing;
            }

            if (HasReservedDeviceName(path))
            {
                return IsExistingDiskFile(path) ? CadFileProbe.Exists : CadFileProbe.Missing;
            }

            try
            {
                string extended = ToExtendedPath(path);

                using (SafeFileHandle handle = OpenExistingHandle(extended))
                {
                    if (!handle.IsInvalid)
                    {
                        if (!GetFileInformationByHandle(handle, out ByHandleInformation info))
                        {
                            return CadFileProbe.Inaccessible;
                        }

                        return (info.FileAttributes & FileAttributeDirectory) != 0
                            ? CadFileProbe.Missing
                            : CadFileProbe.Exists;
                    }

                    int error = Marshal.GetLastWin32Error();

                    if (error == ErrorFileNotFound)
                    {
                        return CadFileProbe.Missing;
                    }

                    if (
                        error == ErrorPathNotFound
                        || error == ErrorInvalidName
                        || error == ErrorBadPathname
                        || error == ErrorDirectory
                    )
                    {
                        // On an unmounted drive or offline share, ErrorPathNotFound can occur because the root itself is away.
                        string plain = CadLoadSecurity.StripExtendedPrefix(path.Trim());
                        string root = GetRootSafe(plain);

                        if (!string.IsNullOrEmpty(root) && !Directory.Exists(root))
                        {
                            return CadFileProbe.Inaccessible;
                        }

                        return CadFileProbe.Missing;
                    }

                    return CadFileProbe.Inaccessible;
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is DllNotFoundException
                    || exception is EntryPointNotFoundException
                )
            {
                return CadFileProbe.Inaccessible;
            }
        }

        private static string GetRootSafe(string plain)
        {
            if (string.IsNullOrEmpty(plain))
            {
                return null;
            }

            if (
                plain.Length >= 3
                && CadLoadSecurity.IsAsciiLetter(plain[0])
                && plain[1] == ':'
                && CadLoadSecurity.IsSlash(plain[2])
            )
            {
                return plain.Substring(0, 2) + "\\";
            }

            if (plain.Length >= 2 && CadLoadSecurity.IsSlash(plain[0]) && CadLoadSecurity.IsSlash(plain[1]))
            {
                int first = plain.IndexOfAny(new[] { '\\', '/' }, 2);

                if (first > 2)
                {
                    int second = plain.IndexOfAny(new[] { '\\', '/' }, first + 1);
                    string share = second > first ? plain.Substring(0, second) : plain;
                    return share.Replace('/', '\\') + "\\";
                }
            }

            return null;
        }

        /// <summary>
        /// The time a file was last written and its size, those of the file a link leads to (the listing of its folder tells
        /// the link's own); null where it is not there or cannot be asked. One held exclusively is told all the same.
        /// </summary>
        internal static (long Written, long Size, ulong Index)? WrittenAndSize(string path)
        {
            try
            {
                if (LookupIdentity(ToExtendedPath(path), out _, out ByHandleInformation info) != IdentityLookup.Ok)
                {
                    return null;
                }

                long written =
                    ((long)(uint)info.LastWriteTime.dwHighDateTime << 32) | (uint)info.LastWriteTime.dwLowDateTime;
                return (
                    written,
                    ((long)info.FileSizeHigh << 32) | info.FileSizeLow,
                    ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return null;
            }
        }

        private static bool IsNotFoundError(int error) =>
            error == ErrorFileNotFound
            || error == ErrorPathNotFound
            || error == ErrorBadNetPath
            || error == ErrorBadNetName
            || error == ErrorInvalidName
            || error == ErrorBadPathname
            || error == ErrorDirectory;

        private static IdentityLookup LookupIdentity(
            string extendedPath,
            out FileIdentity identity,
            out ByHandleInformation info
        )
        {
            identity = default;
            info = default;

            // Open with zero desired access so metadata can be read even for files locked exclusively by another process,
            // using the \\?\ extended form so paths over 260 characters work on hosts without a longPathAware manifest.
            using (SafeFileHandle handle = OpenExistingHandle(extendedPath))
            {
                if (handle.IsInvalid)
                {
                    return IsNotFoundError(Marshal.GetLastWin32Error())
                        ? IdentityLookup.Missing
                        : IdentityLookup.Unreadable;
                }

                if (!GetFileInformationByHandle(handle, out info))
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

        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Win32FindData
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint Reserved0;
            public uint Reserved1;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string FileName;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string AlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFile(string fileName, out Win32FindData findFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr findFile);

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

        private const uint FileTypeDisk = 0x0001;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetFileType(SafeFileHandle file);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleInformation information);
    }
}
