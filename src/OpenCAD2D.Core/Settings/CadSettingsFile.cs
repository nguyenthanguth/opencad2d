using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using GeometryHelper;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D
{
    /// <summary>
    /// How the app's own small files (the settings, the plugin startup list and trusted folders, the tool palettes) are
    /// written and kept: a write goes to a temporary file in the same folder and replaces the file only when whole, so a crash
    /// or a power cut inside a write leaves the old file; and a file that does not read is copied aside before the defaults
    /// are used, so that the next save never writes them over what the user had.
    /// </summary>
    internal static class CadSettingsFile
    {
        /// <summary>The most copies of unreadable files kept beside one file: <c>.bad</c>, <c>.bad2</c> up to <c>.bad9</c>.</summary>
        private const int MostCopies = 9;

        /// <summary>
        /// Writes a file in one piece: a temporary file beside it, then the file replaced by it, or moved in where there is none
        /// yet. A file that is a symbolic link is written where the link leads (the link stays). Where the replace is refused (the
        /// file is held open by another program that does not let it be replaced) the finished temporary file is copied over
        /// the file instead, as a plain write would, so a save is never lost.
        /// </summary>
        /// <param name="path">The file; its folder is made where it is missing.</param>
        /// <param name="text">The text.</param>
        /// <param name="encoding">The encoding.</param>
        /// <exception cref="IOException">Thrown when the file cannot be written; the old file is as it was.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written; the old file is as it was.</exception>
        internal static void Write(string path, string text, Encoding encoding)
        {
            string full = ResolveLink(Path.GetFullPath(path));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            string temp = TempName(full);

            try
            {
                File.WriteAllText(temp, text, encoding);
                Replace(temp, full);
            }
            finally
            {
                Discard(temp);
            }
        }

        /// <summary>The name of a temporary file beside a file.</summary>
        /// <param name="full">The file.</param>
        /// <returns>The temporary file's path, in the file's folder.</returns>
        internal static string TempName(string full) => full + "." + Guid.NewGuid().ToString("N") + ".tmp";

        /// <summary>
        /// Puts a finished temporary file in the place of a file: replaced, or moved in where there is none; where that is
        /// refused, its bytes are copied over the file. The temporary file is left for <see cref="Discard"/>.
        /// </summary>
        /// <param name="temp">The finished file, beside the target.</param>
        /// <param name="target">The file to replace, not a link.</param>
        internal static void Replace(string temp, string target)
        {
            try
            {
                if (File.Exists(target))
                {
                    File.Replace(temp, target, null);
                }
                else
                {
                    File.Move(temp, target);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Debug(
                    "CadSettingsFile: " + target + " could not be replaced; it is written over: " + exception.Message
                );
                File.Copy(temp, target, true);
            }
        }

        /// <summary>Deletes a temporary file, clearing a read-only mark a copy of a read-only file carries; a file already gone or one that cannot be deleted is passed over.</summary>
        /// <param name="temp">The temporary file.</param>
        internal static void Discard(string temp)
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.SetAttributes(temp, FileAttributes.Normal);
                    File.Delete(temp);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Where a symbolic link leads, for the file at the end of any chain of links; the path itself where it is no link, is
        /// missing, or cannot be resolved.
        /// </summary>
        /// <param name="path">The full path.</param>
        /// <returns>The full path of the file to write.</returns>
        internal static string ResolveLink(string path)
        {
            try
            {
                if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                {
                    return path;
                }

                using (SafeFileHandle handle = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    var name = new StringBuilder(1024);

                    if (handle.IsInvalid || GetFinalPathNameByHandle(handle, name, (uint)name.Capacity, 0) == 0)
                    {
                        return path;
                    }

                    string final = name.ToString();
                    return final.StartsWith(@"\?\UNC\", StringComparison.Ordinal) ? @"\\" + final.Substring(8)
                        : final.StartsWith(@"\?\", StringComparison.Ordinal) ? final.Substring(4)
                        : final;
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return path;
            }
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(
            SafeFileHandle handle,
            StringBuilder path,
            uint length,
            uint flags
        );

        /// <summary>
        /// Whether JSON text closes every object and array it opens. The JSON reader of the framework takes a file cut off just
        /// after a value as a whole document (<c>{"units":{"decimal":"Point"</c> reads, with the rest left at its defaults), so a
        /// file cut short by a crash is told by this instead.
        /// </summary>
        /// <param name="json">The text as UTF-8 bytes.</param>
        /// <returns>False where an object or array is still open, or a string, at the end.</returns>
        internal static bool IsWhole(byte[] json)
        {
            int depth = 0;
            bool inString = false;

            for (int i = 0; i < json.Length; i++)
            {
                byte b = json[i];

                if (inString)
                {
                    if (b == (byte)'\\')
                    {
                        i++;
                    }
                    else if (b == (byte)'"')
                    {
                        inString = false;
                    }
                }
                else if (b == (byte)'"')
                {
                    inString = true;
                }
                else if (b == (byte)'{' || b == (byte)'[')
                {
                    depth++;
                }
                else if (b == (byte)'}' || b == (byte)']')
                {
                    depth--;
                }
            }

            return depth == 0 && !inString;
        }

        /// <summary>
        /// Copies a file that did not read to <c>name.bad</c> beside it (<c>name.bad2</c> where that holds other bytes, and so
        /// on), unless a copy of the same bytes is there already or the file is empty. It never throws: a copy that cannot be made is said in the log.
        /// </summary>
        /// <param name="path">The file that did not read.</param>
        internal static void KeepAside(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);

                if (bytes.Length == 0)
                {
                    return;
                }
                string target = null;

                for (int i = 1; i <= MostCopies; i++)
                {
                    target = path + (i == 1 ? ".bad" : ".bad" + i);

                    if (!File.Exists(target))
                    {
                        break;
                    }

                    if (File.ReadAllBytes(target).SequenceEqual(bytes))
                    {
                        return;
                    }
                }

                File.WriteAllBytes(target, bytes);
                GeometryHelperLog.Warn(
                    "CadSettingsFile: " + path + " does not read; a copy is kept as " + target + "."
                );
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadSettingsFile: " + path + " does not read and no copy of it could be kept.",
                    exception
                );
            }
        }
    }
}
