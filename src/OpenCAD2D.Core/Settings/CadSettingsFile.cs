using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using GeometryHelper;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D
{
    /// <summary>
    /// How the app's own small files (the settings, the plugin startup list and trusted folders, the tool palettes) and the files a user saves or exports are
    /// written and kept: a write goes to a temporary file in the same folder and replaces the file only when whole, so a crash
    /// or a power cut inside a write leaves the old file; and a file that does not read is copied aside before the defaults
    /// are used, so that the next save never writes them over what the user had.
    /// </summary>
    internal static class CadSettingsFile
    {
        /// <summary>The most copies of unreadable files kept beside one file: <c>.bad</c>, <c>.bad2</c> up to <c>.bad9</c>.</summary>
        private const int MostCopies = 9;

        /// <summary>The length a path must stay under to be written without the long form (<c>\\?\</c>) on .NET Framework.</summary>
        private const int MaxPlainPath = 260;

        /// <summary>The length of the suffix <see cref="TempName"/> appends (<c>.&lt;32-hex&gt;.tmp</c>).</summary>
        private const int MaxTempSuffix = 37;

        /// <summary>How many times a settings file is read before it is given up (<see cref="ReadWithRetry{T}"/>), and the pause between the tries in milliseconds.</summary>
        private const int ReadTries = 4;

        private const int ReadPause = 150;

        /// <summary>How long <see cref="WithLock"/> waits for another thread or process holding the lock file before giving up.</summary>
        private const int LockWaitMilliseconds = 3000;

        /// <summary>
        /// Runs <paramref name="work"/> while holding an exclusive lock file (<c>&lt;path&gt;.lock</c>) beside
        /// <paramref name="path"/>, so concurrent saves from two threads or two copies of the app are serialized and never lose
        /// each other's changes. The lock file uses <see cref="FileOptions.DeleteOnClose"/> so no stale lock file stays behind.
        /// Where the folder denies creating new files but <paramref name="path"/> already exists, falls back after a short
        /// retry to a path-keyed named mutex (<see cref="FallbackMutexName"/>) so saves still serialize without creating a lock
        /// file in the folder.
        /// </summary>
        /// <param name="path">The settings file being updated.</param>
        /// <param name="work">The work to run under the lock.</param>
        internal static void WithLock(string path, Action work) => WithLockCore(path, work, null, null);

        internal static void WithLockCore(
            string path,
            Action work,
            Func<string, IDisposable> openLock,
            Func<long> elapsedMilliseconds
        )
        {
            string full = ResolveLink(Path.GetFullPath(path));
            string folder = Path.GetDirectoryName(full);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            string lockPath = LongIfNeeded(full + ".lock");
            System.Diagnostics.Stopwatch watch =
                elapsedMilliseconds == null ? System.Diagnostics.Stopwatch.StartNew() : null;
            Func<long> elapsed = elapsedMilliseconds ?? (() => watch.ElapsedMilliseconds);
            Func<string, IDisposable> acquire = openLock
                ?? (
                    p => new FileStream(
                        p,
                        FileMode.OpenOrCreate,
                        FileAccess.ReadWrite,
                        FileShare.None,
                        1,
                        FileOptions.DeleteOnClose
                    )
                );
            long firstDeniedAt = -1;
            int pause = 5;

            while (true)
            {
                try
                {
                    using (acquire(lockPath))
                    {
                        work();
                        return;
                    }
                }
                catch (UnauthorizedAccessException exception)
                {
                    // DeleteOnClose briefly leaves the lock file in delete-pending state (ERROR_ACCESS_DENIED) as another holder
                    // closes it; retry briefly from the first denial rather than from the start of lock contention.
                    long now = elapsed();

                    if (firstDeniedAt < 0)
                    {
                        firstDeniedAt = now;
                        pause = 5;
                    }

                    if (now - firstDeniedAt < 150 && now < LockWaitMilliseconds)
                    {
                        if (elapsedMilliseconds == null)
                        {
                            Thread.Sleep(pause);
                        }

                        pause = Math.Min(pause * 2, 25);
                        continue;
                    }

                    // A folder where the file may be changed but no new file may be created (a share's ACL): serialize through a
                    // path-keyed named mutex instead of failing or running unlocked.
                    if (!File.Exists(lockPath) && File.Exists(full))
                    {
                        GeometryHelperLog.Debug(
                            "CadSettingsFile: lock file cannot be created beside "
                                + full
                                + "; falling back to named mutex: "
                                + exception.Message
                        );
                        WithNamedMutex(full, work);
                        return;
                    }

                    throw;
                }
                catch (IOException)
                {
                    firstDeniedAt = -1;

                    if (elapsed() >= LockWaitMilliseconds)
                    {
                        throw;
                    }

                    if (elapsedMilliseconds == null)
                    {
                        Thread.Sleep(pause);
                    }

                    pause = Math.Min(pause * 2, 30);
                }
            }
        }

        /// <summary>
        /// The named-mutex key used by <see cref="WithLock"/> when the lock file cannot be created in the target folder:
        /// <c>Local\OpenCAD2D.Settings.&lt;hex SHA-256 of the upper-cased resolved full path&gt;</c>.
        /// </summary>
        /// <param name="path">The settings file path.</param>
        /// <returns>The named-mutex key.</returns>
        internal static string FallbackMutexName(string path)
        {
            string full = ResolveLink(Path.GetFullPath(path));

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(full.ToUpperInvariant()));
                return "Local\\OpenCAD2D.Settings."
                    + BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static void WithNamedMutex(string full, Action work)
        {
            using (var mutex = new Mutex(false, FallbackMutexName(full)))
            {
                bool acquired = false;

                try
                {
                    try
                    {
                        acquired = mutex.WaitOne(LockWaitMilliseconds);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }

                    if (!acquired)
                    {
                        throw new IOException("Timed out waiting for the settings lock for " + full + ".");
                    }

                    work();
                }
                finally
                {
                    if (acquired)
                    {
                        mutex.ReleaseMutex();
                    }
                }
            }
        }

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
            string folder = Path.GetDirectoryName(ResolveLink(Path.GetFullPath(path)));

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            ReplacingText(path, text, encoding);
        }

        /// <summary>
        /// Writes a file in one piece as <see cref="Write"/> does, for a file the caller's own code writes: <paramref name="fill"/>
        /// is given the name of a temporary file beside the file and writes the whole content there, and the file is replaced
        /// only when it returns. A fault inside it, an XML character a text cannot hold, a full disk, leaves the old file as it
        /// was. The folder is not made: a missing one is a <see cref="DirectoryNotFoundException"/>, as a plain write gives. Where no
        /// file may be made in the folder but the file may be changed (a share's access list), <paramref name="fill"/> is given a
        /// temporary file in the system's temporary folder instead, and the bytes it wrote are copied over the file when it returns, as a
        /// plain write does; a fault inside it leaves the old file there too.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="fill">Writes the content to the file it is given; it must not leave the file open.</param>
        /// <exception cref="IOException">Thrown when the file cannot be written; the old file is as it was.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written; the old file is as it was.</exception>
        internal static void Replacing(string path, Action<string> fill)
        {
            string full = ResolveLink(Path.GetFullPath(path));
            string temp = TempName(full);

            try
            {
                try
                {
                    fill(temp);
                }
                catch (UnauthorizedAccessException exception) when (!File.Exists(temp) && File.Exists(full))
                {
                    // A folder where the file may be changed but no file made (a share's ACL): written elsewhere, then copied over the file, as a plain write was.
                    GeometryHelperLog.Debug(
                        "CadSettingsFile: no file may be made beside "
                            + full
                            + "; it is written elsewhere and copied over: "
                            + exception.Message
                    );
                    string elsewhere = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".tmp");

                    try
                    {
                        fill(elsewhere);
                        File.Copy(elsewhere, full, true);
                    }
                    finally
                    {
                        Discard(elsewhere);
                    }

                    return;
                }

                Replace(temp, full);
            }
            finally
            {
                Discard(temp);
            }
        }

        /// <summary>Writes a file in one piece as <see cref="Replacing"/> does, from its bytes.</summary>
        /// <param name="path">The file.</param>
        /// <param name="bytes">The content.</param>
        /// <exception cref="IOException">Thrown when the file cannot be written; the old file is as it was.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written; the old file is as it was.</exception>
        internal static void ReplacingBytes(string path, byte[] bytes) =>
            Replacing(path, temp => File.WriteAllBytes(temp, bytes));

        /// <summary>Writes a file in one piece as <see cref="Replacing"/> does, from its text.</summary>
        /// <param name="path">The file.</param>
        /// <param name="text">The text.</param>
        /// <param name="encoding">The encoding.</param>
        /// <exception cref="IOException">Thrown when the file cannot be written; the old file is as it was.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written; the old file is as it was.</exception>
        internal static void ReplacingText(string path, string text, Encoding encoding) =>
            Replacing(path, temp => File.WriteAllText(temp, text, encoding));

        /// <summary>The name of a temporary file beside a file.</summary>
        /// <param name="full">The file.</param>
        /// <returns>The temporary file's path, in the file's folder.</returns>
        internal static string TempName(string full) =>
            LongIfNeeded(full + "." + Guid.NewGuid().ToString("N") + ".tmp");

        /// <summary>Adds the Windows extended-length prefix (<c>\\?\</c> or <c>\\?\UNC\</c>) when <paramref name="full"/> reaches <see cref="MaxPlainPath"/>.</summary>
        internal static string LongIfNeeded(string full)
        {
            if (
                string.IsNullOrEmpty(full)
                || full.Length < MaxPlainPath
                || full.StartsWith(@"\\?\", StringComparison.Ordinal)
            )
            {
                return full;
            }

            return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
        }

        /// <summary>
        /// Whether a Windows path is fully qualified (a drive letter followed by a separator, a UNC path with server and share,
        /// or a <c>\\?\</c> extended-length path), rejecting drive-relative (<c>C:temp</c>) and root-relative (<c>\temp</c>) paths.
        /// </summary>
        internal static bool IsFullyQualifiedPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 3)
            {
                return false;
            }

            if (char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'))
            {
                return true;
            }

            if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                return path.Length > 4;
            }

            if ((path[0] == '\\' || path[0] == '/') && (path[1] == '\\' || path[1] == '/'))
            {
                // UNC path: \\server\share (non-empty server and non-empty share).
                int sep = path.IndexOfAny(new[] { '\\', '/' }, 2);
                return sep > 2 && sep + 1 < path.Length && path[sep + 1] != '\\' && path[sep + 1] != '/';
            }

            return false;
        }

        /// <summary>
        /// Puts a finished temporary file in the place of a file: replaced, or moved in where there is none; where that is
        /// refused, its bytes are copied over the file. The temporary file is left for <see cref="Discard"/>.
        /// </summary>
        /// <param name="temp">The finished file, beside the target.</param>
        /// <param name="target">The file to replace, not a link.</param>
        internal static void Replace(string temp, string target)
        {
            int pause = 15;

            for (int attempt = 1; ; attempt++)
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

                    return;
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    if (attempt < 5 && (exception is IOException || !IsReadOnly(target)))
                    {
                        Thread.Sleep(pause);
                        pause *= 2;
                        continue;
                    }

                    GeometryHelperLog.Debug(
                        "CadSettingsFile: "
                            + target
                            + " could not be replaced; it is written over: "
                            + exception.Message
                    );
                    File.Copy(temp, target, true);
                    return;
                }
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

        private const uint FileFlagBackupSemantics = 0x02000000;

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
                    return FinalPath(handle, path, reserveTempSuffix: true);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return path;
            }
        }

        /// <summary>
        /// Resolves a directory path (including junctions and symbolic links) to its canonical target path on disk;
        /// returns null when the directory cannot be opened or resolved.
        /// </summary>
        /// <param name="folder">The directory path.</param>
        /// <returns>The resolved target directory path, or null.</returns>
        internal static string ResolveDirectory(string folder)
        {
            try
            {
                using (
                    SafeFileHandle handle = CreateFile(
                        folder,
                        0,
                        7,
                        IntPtr.Zero,
                        3,
                        FileFlagBackupSemantics,
                        IntPtr.Zero
                    )
                )
                {
                    return FinalPath(handle, null, reserveTempSuffix: false);
                }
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

        private static string FinalPath(SafeFileHandle handle, string fallback, bool reserveTempSuffix)
        {
            if (handle.IsInvalid)
            {
                return fallback;
            }

            var name = new StringBuilder(1024);
            uint length = GetFinalPathNameByHandle(handle, name, (uint)name.Capacity, 0);

            // A path longer than the buffer is answered with the size it needs, not with the path.
            if (length >= name.Capacity)
            {
                name = new StringBuilder((int)length + 1);
                length = GetFinalPathNameByHandle(handle, name, (uint)name.Capacity, 0);
            }

            if (length == 0 || length >= name.Capacity)
            {
                return fallback;
            }

            // The final path comes in the long form, \\?\C:\folder or \\?\UNC\server\share: the plain form is given back where
            // it fits a plain path, as the caller wrote it, and the long form where it does not.
            string final = name.ToString();
            string plain =
                final.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + final.Substring(8)
                : final.StartsWith(@"\\?\", StringComparison.Ordinal) ? final.Substring(4)
                : final;
            int margin = reserveTempSuffix ? MaxTempSuffix : 0;
            return plain.Length + margin < MaxPlainPath ? plain : final;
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
        /// <param name="json">The text as bytes: UTF-8, or UTF-16 of either order, with or without a byte order mark (the JSON reader takes all of them).</param>
        /// <returns>False where an object or array is still open, or a string, at the end.</returns>
        internal static bool IsWhole(byte[] json)
        {
            json = AsUtf8(json);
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
        /// The bytes of a JSON text as UTF-8: a text in UTF-16 is told by its byte order mark, or by a first character of
        /// plain ASCII, whose other byte is a NUL (<c>7B 00</c> for <c>{</c> in little endian, <c>00 7B</c> in big endian), and
        /// is decoded, so that the scan of <see cref="IsWhole"/> meets one byte per structural character and a backslash is
        /// followed by the character it escapes, not by half of it.
        /// </summary>
        /// <param name="bytes">The text's bytes.</param>
        /// <returns>The same array where the text is not UTF-16; its UTF-8 bytes where it is.</returns>
        private static byte[] AsUtf8(byte[] bytes)
        {
            Encoding utf16 = null;

            if (bytes.Length >= 2)
            {
                if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                {
                    utf16 = Encoding.Unicode;
                }
                else if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                {
                    utf16 = Encoding.BigEndianUnicode;
                }
                else if (bytes[0] != 0 && bytes[1] == 0)
                {
                    utf16 = Encoding.Unicode;
                }
                else if (bytes[0] == 0 && bytes[1] != 0)
                {
                    utf16 = Encoding.BigEndianUnicode;
                }
            }

            return utf16 == null ? bytes : Encoding.UTF8.GetBytes(utf16.GetString(bytes));
        }

        /// <summary>
        /// Reads a file the app's own settings sit in, trying again a few times where another program holds it for a moment (an
        /// antivirus scan, a sync client, a second copy of the app writing): four tries 150 ms apart at most, 450 ms. A file that is
        /// not there is not tried again.
        /// </summary>
        /// <typeparam name="T">What is read.</typeparam>
        /// <param name="read">Reads the file.</param>
        /// <returns>What <paramref name="read"/> gave.</returns>
        /// <exception cref="IOException">Thrown when the file could not be read at the last try.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file might not be read at the last try.</exception>
        internal static T ReadWithRetry<T>(Func<T> read)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return read();
                }
                catch (Exception exception)
                    when (attempt < ReadTries
                        && (exception is IOException || exception is UnauthorizedAccessException)
                        && !(exception is FileNotFoundException)
                        && !(exception is DirectoryNotFoundException)
                    )
                {
                    System.Threading.Thread.Sleep(ReadPause);
                }
            }
        }

        /// <summary>
        /// Tells whether a save must leave a file alone because the file could not be opened when it was read: what the caller holds
        /// is its defaults, not what is in the file, and writing them would lose the file's content, which no copy was made of.
        /// A file that is gone is no longer left alone. Said in the log when it is.
        /// </summary>
        /// <param name="notRead">The path of the file that could not be opened, or null where it was read.</param>
        /// <param name="path">The path about to be written.</param>
        /// <returns>True when the write is to be skipped.</returns>
        internal static bool IsLeftAlone(string notRead, string path)
        {
            if (
                notRead == null
                || path == null
                || !string.Equals(Path.GetFullPath(notRead), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path)
            )
            {
                return false;
            }

            GeometryHelperLog.Warn(
                "CadSettingsFile: "
                    + path
                    + " could not be opened when it was read, so it is not written over with the defaults."
            );
            return true;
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

                    if (FilesEqual(target, path))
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

        /// <summary>Whether a file exists and carries the read-only attribute.</summary>
        /// <param name="path">The file.</param>
        /// <returns>True when the file is there and marked read-only.</returns>
        internal static bool IsReadOnly(string path)
        {
            try
            {
                return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;
            }
            catch (Exception exception)
                when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return false;
            }
        }

        /// <summary>Whether two files exist and hold the same bytes, read in chunks so large drawings are not buffered whole.</summary>
        /// <param name="first">The first file.</param>
        /// <param name="second">The second file.</param>
        /// <returns>True when both files exist and have identical contents.</returns>
        internal static bool FilesEqual(string first, string second)
        {
            try
            {
                if (!File.Exists(first) || !File.Exists(second))
                {
                    return false;
                }

                using (var a = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var b = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (a.Length != b.Length)
                    {
                        return false;
                    }

                    var bufferA = new byte[8192];
                    var bufferB = new byte[8192];

                    while (true)
                    {
                        int readA = ReadChunk(a, bufferA);
                        int readB = ReadChunk(b, bufferB);

                        if (readA != readB)
                        {
                            return false;
                        }

                        if (readA == 0)
                        {
                            return true;
                        }

                        for (int i = 0; i < readA; i++)
                        {
                            if (bufferA[i] != bufferB[i])
                            {
                                return false;
                            }
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static int ReadChunk(Stream stream, byte[] buffer)
        {
            int total = 0;

            while (total < buffer.Length)
            {
                int got = stream.Read(buffer, total, buffer.Length - total);

                if (got == 0)
                {
                    break;
                }

                total += got;
            }

            return total;
        }
    }
}
