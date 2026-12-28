using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Whether one path lies in a folder, however either is spelled: through a junction or another link, by a short name,
    /// with the prefix <c>\\?\</c> or by a share of this machine. The folder on disk is compared, not its name.
    /// </summary>
    internal static class RealPath
    {
        /// <summary>The path without the prefix <c>\\?\</c>, full, with no separator at its end.</summary>
        public static string Plain(string path)
        {
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                path = @"\\" + path.Substring(8);
            }
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                path = path.Substring(4);
            }

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }

        /// <summary>Whether a path, which need not be there yet, is a folder that is there or lies in it.</summary>
        public static bool Lies(string path, string folder)
        {
            if (ToolCopy.IsInside(path, folder))
            {
                return true;
            }

            if (Identity(folder) is not { } wanted)
            {
                return false;
            }

            // Up from the nearest part of the path that is there, by where its links lead.
            string at = Plain(path);
            while (at != null && !Directory.Exists(at) && !File.Exists(at))
            {
                at = Path.GetDirectoryName(at);
            }

            for (at = at == null ? null : Final(at); at != null; at = Path.GetDirectoryName(at))
            {
                if (Identity(at) == wanted)
                {
                    return true;
                }
            }

            return false;
        }

        // The volume and the number of the file, which every spelling of its name gives alike.
        private static (uint, uint, uint)? Identity(string path)
        {
            using SafeFileHandle handle = Open(path);
            return !handle.IsInvalid && GetFileInformationByHandle(handle, out Information information)
                ? (information.Volume, information.IndexHigh, information.IndexLow)
                : null;
        }

        private static string Final(string path)
        {
            using SafeFileHandle handle = Open(path);
            var name = new char[32768];
            uint length = handle.IsInvalid ? 0 : GetFinalPathNameByHandle(handle, name, (uint)name.Length, 0);
            return length == 0 || length >= name.Length ? path : Plain(new string(name, 0, (int)length));
        }

        // No access to the content is asked for; 0x02000000 lets a folder be opened, and a link is followed.
        private static SafeFileHandle Open(string path) =>
            CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct Information
        {
            public uint Attributes;
            public long Created;
            public long Accessed;
            public long Written;
            public uint Volume;
            public uint SizeHigh;
            public uint SizeLow;
            public uint Links;
            public uint IndexHigh;
            public uint IndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(
            string name,
            uint access,
            uint share,
            IntPtr security,
            uint disposition,
            uint flags,
            IntPtr template
        );

        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Information information);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetFinalPathNameByHandleW")]
        private static extern uint GetFinalPathNameByHandle(
            SafeFileHandle handle,
            char[] name,
            uint length,
            uint flags
        );
    }
}
