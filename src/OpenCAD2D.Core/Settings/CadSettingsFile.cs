using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;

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

        /// <summary>Writes a file in one piece: a temporary file beside it, then the file replaced by it, or moved in where there is none yet.</summary>
        /// <param name="path">The file; its folder is made where it is missing.</param>
        /// <param name="text">The text.</param>
        /// <param name="encoding">The encoding.</param>
        /// <exception cref="IOException">Thrown when the file cannot be written; the old file is as it was.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written; the old file is as it was.</exception>
        internal static void Write(string path, string text, Encoding encoding)
        {
            string full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.WriteAllText(temp, text, encoding);

                if (File.Exists(full))
                {
                    File.Replace(temp, full, null);
                }
                else
                {
                    File.Move(temp, full);
                }
            }
            catch
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                { }

                throw;
            }
        }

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
