using System;
using System.Runtime.InteropServices;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// Tells the Windows shell that a folder changed, so that an Explorer window showing it is redrawn at once. Explorer
    /// follows a folder by the change notices of the file system, and a file put in place with the atomic replace of a save
    /// (a drawing written as <c>plan.dwg</c> with the old one renamed to <c>plan.bak</c>) can leave its view stale: a
    /// save made twice shows <c>plan.bak</c> twice and no <c>plan.dwg</c> until F5, though the folder holds one of each. The
    /// notice is made after the files are in place and never fails a save: where the shell is missing it does nothing.
    /// </summary>
    internal static class ShellNotice
    {
        /// <summary>SHCNE_UPDATEDIR: the contents of a folder changed in ways that are not told one by one, so a view lists it again.</summary>
        private const uint UpdateDirectory = 0x00001000;

        /// <summary>SHCNF_PATHW: the first argument is a wide string holding a full path.</summary>
        private const uint PathWide = 0x0005;

        /// <summary>SHCNF_FLUSHNOWAIT: the notice is sent on at once, and the caller does not wait for the shell to take it.</summary>
        private const uint FlushNoWait = 0x2000;

        /// <summary>
        /// Where a test sees the notices instead of the shell: when set on the calling thread, <see cref="FolderChanged"/> hands
        /// the folder to it and tells the shell nothing. Per thread, so that suites running side by side do not count each
        /// other's saves.
        /// </summary>
        [ThreadStatic]
        internal static Action<string> Observer;

        /// <summary>
        /// Tells the shell that the files in a folder changed. A failure of the call, or a machine with no shell32, is
        /// logged at most and never thrown.
        /// </summary>
        /// <param name="folder">The full path of the folder.</param>
        internal static void FolderChanged(string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            folder = CadLoadSecurity.StripExtendedPrefix(folder);

            Action<string> observer = Observer;

            if (observer != null)
            {
                observer(folder);
                return;
            }

            try
            {
                SHChangeNotify(UpdateDirectory, PathWide | FlushNoWait, folder, null);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn(
                    "ShellNotice: the shell could not be told that " + folder + " changed.",
                    exception
                );
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(uint eventId, uint flags, string item1, string item2);
    }
}
