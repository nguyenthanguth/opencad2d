using System;
using System.Collections.Generic;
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

        /// <summary>The length a directory path must stay under to be created without the long form (<c>\\?\</c>) on Win32 (<c>MAX_PATH - 12</c>).</summary>
        private const int MaxPlainDirectory = 248;

        /// <summary>The deepest JSON object/array nesting accepted by <see cref="IsWhole"/> and settings readers.</summary>
        internal const int MaxJsonDepth = 64;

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
            string full = ResolveLink(FullPath(path));
            EnsureDirectory(DirectoryOf(full));

            string lockPath = LongIfNeeded(full + ".lock");
            string fullTarget = LongIfNeeded(full);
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
            bool? canCreateInFolder = null;
            IDisposable handle;

            while (true)
            {
                try
                {
                    handle = acquire(lockPath);
                    break;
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

                    // A stale read-only .lock file is a permanent denial: report it after 150 ms rather than waiting 3 s.
                    // Otherwise probe once whether the folder allows creating files: if it does, lockPath is transiently
                    // delete-pending (held by AV/indexer), so keep retrying lockPath up to LockWaitMilliseconds instead of
                    // falling back to a separate mutex (note: if delete-pending outlives LockWaitMilliseconds and File.Exists
                    // reports false, the fallback below still runs, so a >3 s delete-pending only delays rather than removes it).
                    if (
                        openLock == null
                        && now < LockWaitMilliseconds
                        && !IsReadOnly(lockPath)
                        && (canCreateInFolder ?? (canCreateInFolder = CanCreateSiblingFile(full))).Value
                    )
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
                    if (!File.Exists(lockPath) && File.Exists(fullTarget))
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

            // Run work outside the lock-acquisition retry loop so IOException/UnauthorizedAccessException thrown by work()
            // propagates once instead of re-running work() or falling back to a named mutex.
            using (handle)
            {
                work();
            }
        }

        private static bool CanCreateSiblingFile(string full)
        {
            string probe = LongIfNeeded(full + "." + Guid.NewGuid().ToString("N") + ".probe");

            try
            {
                using (
                    new FileStream(
                        probe,
                        FileMode.CreateNew,
                        FileAccess.ReadWrite,
                        FileShare.None,
                        1,
                        FileOptions.DeleteOnClose
                    )
                )
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException || exception is IOException)
            {
                return false;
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
            string full = CadLoadSecurity.StripExtendedPrefix(ResolveLink(FullPath(path)));
            return "Local\\OpenCAD2D.Settings." + Sha256Hex(Encoding.UTF8.GetBytes(full.ToUpperInvariant()));
        }

        /// <summary>Computes the SHA-256 of bytes as 64 lower-case hexadecimal digits.</summary>
        internal static string Sha256Hex(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToLowerHex(sha.ComputeHash(bytes));
            }
        }

        /// <summary>Computes the SHA-256 of a file as 64 lower-case hexadecimal digits.</summary>
        internal static string Sha256OfFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(LongIfNeeded(path)))
            {
                return ToLowerHex(sha.ComputeHash(stream));
            }
        }

        /// <summary>Formats bytes as lower-case hexadecimal digits.</summary>
        internal static string ToLowerHex(byte[] bytes)
        {
            var chars = new char[bytes.Length * 2];
            const string hex = "0123456789abcdef";

            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i * 2] = hex[b >> 4];
                chars[i * 2 + 1] = hex[b & 0xF];
            }

            return new string(chars);
        }

        /// <summary>Whether the first <paramref name="count"/> characters of <paramref name="text"/> are ASCII hexadecimal digits.</summary>
        internal static bool IsHex(string text, int count)
        {
            if (text == null || text.Length < count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                char c = text[i];

                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether <paramref name="text"/> is 64 hexadecimal digits (a SHA-256 digest).</summary>
        internal static bool IsSha256(string text) => text != null && text.Length == 64 && IsHex(text, 64);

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
                        throw new IOException(
                            CadTexts.Format("cmd.settings-file.timed-out-waiting-for-the-settings", full)
                        );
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
            EnsureDirectory(DirectoryOf(ResolveLink(FullPath(path))));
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
        internal static void Replacing(string path, Action<string> fill) => ReplacingWithCopyOver(path, fill, null);

        /// <summary>As <see cref="Replacing"/>, with the copy-over fallback supplied for testing.</summary>
        internal static void ReplacingWithCopyOver(string path, Action<string> fill, Action<string, string> copyOver)
        {
            CadPaths.ThrowIfReservedDeviceName(path);
            string full = ResolveLink(FullPath(path));
            string target = LongIfNeeded(full);
            string temp = TempName(full);

            try
            {
                try
                {
                    fill(temp);
                }
                catch (UnauthorizedAccessException exception) when (!File.Exists(temp) && File.Exists(target))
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

                        if (File.Exists(elsewhere))
                        {
                            using (
                                var written = new FileStream(elsewhere, FileMode.Open, FileAccess.Write, FileShare.None)
                            )
                            {
                                written.Flush(true);
                            }
                        }

                        CopyOverOrKeepTemp(elsewhere, target, copyOver);
                    }
                    finally
                    {
                        Discard(elsewhere);
                    }

                    return;
                }

                if (File.Exists(temp))
                {
                    using (var written = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.None))
                    {
                        written.Flush(true);
                    }
                }

                Replace(temp, target, null, copyOver);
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
        internal static string LongIfNeeded(string full) => LongIfNeeded(full, MaxPlainPath);

        /// <summary>Adds the Windows extended-length prefix when a directory path reaches <see cref="MaxPlainDirectory"/> (248 characters).</summary>
        internal static string LongDirectoryIfNeeded(string folder) => LongIfNeeded(folder, MaxPlainDirectory);

        private static string LongIfNeeded(string full, int threshold)
        {
            if (
                string.IsNullOrEmpty(full)
                || full.Length < threshold
                || full.StartsWith(@"\\?\", StringComparison.Ordinal)
            )
            {
                return full;
            }

            return CadPaths.ToExtendedPath(full);
        }

        /// <summary>Creates a directory (if non-empty), using the Win32 extended-length prefix when needed.</summary>
        internal static void EnsureDirectory(string folder)
        {
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(LongDirectoryIfNeeded(folder));
            }
        }

        /// <summary>
        /// Returns the parent directory of <paramref name="path"/> without throwing on <c>\\?\</c> extended prefixes
        /// or paths over 260 characters on .NET Framework 4.8.
        /// </summary>
        internal static string DirectoryOf(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            string plain = CadLoadSecurity.StripExtendedPrefix(path);
            int length = plain.Length;

            while (length > 0 && (plain[length - 1] == '\\' || plain[length - 1] == '/'))
            {
                if (length == 3 && plain[1] == ':' && CadLoadSecurity.IsAsciiLetter(plain[0]))
                {
                    return null;
                }

                length--;
            }

            int slash = plain.LastIndexOfAny(new[] { '\\', '/' }, length - 1);

            if (slash < 0)
            {
                return string.Empty;
            }

            if (slash == 2 && plain[1] == ':' && CadLoadSecurity.IsAsciiLetter(plain[0]))
            {
                return plain.Substring(0, 3);
            }

            if (plain.StartsWith(@"\\", StringComparison.Ordinal) || plain.StartsWith("//", StringComparison.Ordinal))
            {
                int serverEnd = plain.IndexOfAny(new[] { '\\', '/' }, 2);

                if (serverEnd < 0 || slash <= serverEnd)
                {
                    return null;
                }
            }

            return plain.Substring(0, slash);
        }

        /// <summary>
        /// Replaces the file extension of <paramref name="path"/> with <paramref name="extension"/> without throwing
        /// on <c>\\?\</c> extended prefixes or paths over 260 characters on .NET Framework 4.8, reapplying the extended
        /// prefix when needed.
        /// </summary>
        internal static string ChangeExtension(string path, string extension)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }

            bool wasExtended = path.StartsWith(@"\\?\", StringComparison.Ordinal);
            string plain = CadLoadSecurity.StripExtendedPrefix(path);
            int slash = plain.LastIndexOfAny(new[] { '\\', '/' });
            int dot = plain.LastIndexOf('.');
            string stem = dot > slash ? plain.Substring(0, dot) : plain;
            string changed = string.IsNullOrEmpty(extension)
                ? stem
                : stem + (extension[0] == '.' ? extension : "." + extension);
            return wasExtended || changed.Length >= MaxPlainPath ? CadPaths.ToExtendedPath(changed) : changed;
        }

        /// <summary>
        /// Returns the file name portion of <paramref name="path"/> without throwing on invalid characters or paths over
        /// 260 characters on .NET Framework 4.8.
        /// </summary>
        internal static string FileNameOf(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            string plain = CadLoadSecurity.StripExtendedPrefix(path);
            int slash = plain.LastIndexOfAny(new[] { '\\', '/' });
            return slash >= 0 ? plain.Substring(slash + 1) : plain;
        }

        /// <summary>Returns the full path without throwing <see cref="PathTooLongException"/> on .NET Framework for paths at or above <see cref="MaxPlainPath"/>.</summary>
        internal static string FullPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }

            try
            {
                return Path.GetFullPath(path);
            }
            catch (PathTooLongException)
            {
                return CadPaths.ToExtendedPath(path);
            }
        }

        /// <summary>
        /// Whether a Windows path is fully qualified (an ASCII drive letter followed by a separator, a UNC path with non-blank
        /// server and share, or a <c>\\?\</c> extended-length drive/UNC path), rejecting drive-relative (<c>C:temp</c>),
        /// root-relative (<c>\temp</c>), device (<c>\\.\</c>) and malformed <c>\\?\</c> paths.
        /// </summary>
        internal static bool IsFullyQualifiedPath(string path) =>
            !string.IsNullOrWhiteSpace(path) && CadLoadSecurity.IsFullRoot(CadLoadSecurity.StripExtendedPrefix(path));

        /// <summary>
        /// Puts a finished temporary file in the place of a file: replaced, or moved in where there is none; where that is
        /// refused, its bytes are copied over the file. The temporary file is left for <see cref="Discard"/>.
        /// </summary>
        /// <param name="temp">The finished file, beside the target.</param>
        /// <param name="target">The file to replace, not a link.</param>
        internal static void Replace(string temp, string target) => Replace(temp, target, null);

        private static readonly HashSet<string> KeptTemporaries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static void Replace(string temp, string target, Action onRetry) =>
            Replace(temp, target, onRetry, null);

        private static void Replace(string temp, string target, Action onRetry, Action<string, string> copyOver)
        {
            temp = LongIfNeeded(temp);
            target = LongIfNeeded(target);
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
                        if (onRetry != null)
                        {
                            onRetry();
                        }
                        else
                        {
                            Thread.Sleep(pause);
                        }

                        pause *= 2;
                        continue;
                    }

                    GeometryHelperLog.Debug(
                        "CadSettingsFile: "
                            + target
                            + " could not be replaced; it is written over: "
                            + exception.Message
                    );
                    CopyOverOrKeepTemp(temp, target, copyOver);
                    return;
                }
            }
        }

        private static void DefaultCopyOver(string source, string target, out bool targetUntouched)
        {
            targetUntouched = true;

            if (!File.Exists(target))
            {
                targetUntouched = false;
                File.Copy(source, target, true);
                return;
            }

            // Open the existing target without truncating first and lock only 0..max(oldLength, newLength) before writing
            // any byte, so another process's overlapping byte-range lock fails cleanly without modifying the target while
            // locks past the written/truncated range still allow the save to succeed.
            using (
                var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)
            )
            using (
                var dst = new FileStream(
                    target,
                    FileMode.Open,
                    FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                long lockLength = Math.Max(dst.Length, src.Length);
                bool locked = false;

                if (lockLength > 0)
                {
                    dst.Lock(0, lockLength);
                    locked = true;
                }

                try
                {
                    targetUntouched = false;
                    dst.Position = 0;
                    src.CopyTo(dst);
                    dst.SetLength(dst.Position);
                    dst.Flush(true);
                }
                finally
                {
                    if (locked)
                    {
                        try
                        {
                            dst.Unlock(0, lockLength);
                        }
                        catch (IOException) { }
                    }
                }
            }
        }

        /// <summary>
        /// Copies <paramref name="source"/> over <paramref name="target"/>; if the copy throws and <paramref name="target"/>
        /// cannot be proven unchanged (or failed due to an overlapping lock where <paramref name="target"/> could not be
        /// hashed), keeps <paramref name="source"/> (protected against subsequent <see cref="Discard"/>) and names it in
        /// the thrown <see cref="IOException"/>.
        /// </summary>
        private static void CopyOverOrKeepTemp(string source, string target, Action<string, string> copyOver)
        {
            bool targetExisted = File.Exists(target);
            string beforeHash = targetExisted ? TrySha256(target) : null;
            bool targetWasWritable = targetExisted && CanOpenForWrite(target);
            bool targetUntouched = false;

            try
            {
                if (copyOver != null)
                {
                    copyOver(source, target);
                }
                else
                {
                    DefaultCopyOver(source, target, out targetUntouched);
                }
            }
            catch (Exception exception)
                when ((exception is IOException || exception is UnauthorizedAccessException)
                    && File.Exists(source)
                    && !IsTargetProvenUnchanged(target, targetExisted, beforeHash, targetWasWritable)
                )
            {
                MarkKept(source);
                string status = targetUntouched
                    ? CadTexts.Get("cmd.settings-file.the-target-file-was-left-unchanged")
                    : CadTexts.Get("cmd.settings-file.the-target-file-may-be-damaged");
                throw new IOException(exception.Message + status + source + ".", exception);
            }
        }

        internal static bool CanOpenForWrite(string path)
        {
            try
            {
                using (
                    new FileStream(
                        LongIfNeeded(path),
                        FileMode.Open,
                        FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete
                    )
                ) { }

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        internal static bool IsTargetProvenUnchanged(
            string target,
            bool targetExisted,
            string beforeHash,
            bool targetWasWritable
        )
        {
            if (!targetExisted)
            {
                return !File.Exists(target);
            }

            if (!File.Exists(target))
            {
                return false;
            }

            if (beforeHash != null)
            {
                return string.Equals(TrySha256(target), beforeHash, StringComparison.Ordinal);
            }

            // Target could not be hashed before the copy: only safe to assume untouched when it could not be opened for write (e.g. FileShare.None).
            return !targetWasWritable;
        }

        internal static void MarkKept(string temp)
        {
            if (string.IsNullOrEmpty(temp))
            {
                return;
            }

            string key = LongIfNeeded(temp);

            lock (KeptTemporaries)
            {
                KeptTemporaries.Add(key);
            }
        }

        internal static bool IsKept(string temp)
        {
            if (string.IsNullOrEmpty(temp))
            {
                return false;
            }

            string key = LongIfNeeded(temp);

            lock (KeptTemporaries)
            {
                return KeptTemporaries.Contains(key);
            }
        }

        /// <summary>Computes the SHA-256 digest of a file opened with write sharing, or null when it cannot be read.</summary>
        internal static string TrySha256(string path)
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (
                    var stream = new FileStream(
                        LongIfNeeded(path),
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete
                    )
                )
                {
                    return ToLowerHex(sha.ComputeHash(stream));
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Deletes a temporary file, clearing a read-only mark a copy of a read-only file carries; a file kept after a failed replace, already gone, or one that cannot be deleted is passed over.</summary>
        /// <param name="temp">The temporary file.</param>
        internal static void Discard(string temp)
        {
            try
            {
                temp = LongIfNeeded(temp);

                lock (KeptTemporaries)
                {
                    // A kept copy stays kept: a later Discard of the same path must not delete it either.
                    if (KeptTemporaries.Contains(temp))
                    {
                        return;
                    }
                }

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
        /// Where a symbolic link or parent directory junction leads, for the file at the end of any chain of links; the path
        /// itself where neither the file nor any existing ancestor folder is a reparse point, or cannot be resolved.
        /// </summary>
        /// <param name="path">The full path.</param>
        /// <returns>The full path of the file to write.</returns>
        internal static string ResolveLink(string path)
        {
            try
            {
                string target = LongIfNeeded(path);

                if (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                {
                    using (SafeFileHandle handle = CadPaths.OpenExistingHandle(target))
                    {
                        return FinalPath(handle, path, reserveTempSuffix: true);
                    }
                }

                // Resolve directory junctions / symbolic links on any existing ancestor folder so paths through a junction
                // and their canonical target agree on lock files, mutex keys and IsLeftAlone.
                string plain = CadLoadSecurity.StripExtendedPrefix(path);
                string current = Path.GetDirectoryName(plain);
                string tail = Path.GetFileName(plain);

                while (!string.IsNullOrEmpty(current))
                {
                    string longCurrent = LongDirectoryIfNeeded(current);

                    if (
                        Directory.Exists(longCurrent)
                        && (File.GetAttributes(longCurrent) & FileAttributes.ReparsePoint) != 0
                    )
                    {
                        string resolvedDir = ResolveDirectory(current);

                        if (!string.IsNullOrEmpty(resolvedDir))
                        {
                            string combined = string.IsNullOrEmpty(tail)
                                ? resolvedDir
                                : Path.Combine(resolvedDir, tail);
                            string combinedPlain = CadLoadSecurity.StripExtendedPrefix(combined);
                            return combinedPlain.Length + MaxTempSuffix < MaxPlainPath
                                ? combinedPlain
                                : CadPaths.ToExtendedPath(combinedPlain);
                        }

                        break;
                    }

                    string parent = Path.GetDirectoryName(current);

                    if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.Ordinal))
                    {
                        break;
                    }

                    string segment = Path.GetFileName(current);
                    tail = string.IsNullOrEmpty(tail) ? segment : Path.Combine(segment, tail);
                    current = parent;
                }

                return path;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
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
                    SafeFileHandle handle = CadPaths.OpenExistingHandle(
                        LongDirectoryIfNeeded(folder),
                        FileFlagBackupSemantics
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
            if (json == null || json.Length == 0)
            {
                return false;
            }

            json = AsUtf8(json);
            int start = json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF ? 3 : 0;
            int depth = 0;
            bool inString = false;
            bool closedRoot = false;

            for (int i = start; i < json.Length; i++)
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
                else if (closedRoot)
                {
                    if (b != (byte)' ' && b != (byte)'\t' && b != (byte)'\r' && b != (byte)'\n')
                    {
                        return false;
                    }
                }
                else if (b == (byte)'"')
                {
                    inString = true;
                }
                else if (b == (byte)'{' || b == (byte)'[')
                {
                    depth++;

                    if (depth > MaxJsonDepth)
                    {
                        return false;
                    }
                }
                else if (b == (byte)'}' || b == (byte)']')
                {
                    depth--;

                    if (depth < 0)
                    {
                        return false;
                    }

                    if (depth == 0)
                    {
                        closedRoot = true;
                    }
                }
            }

            return depth == 0 && !inString && closedRoot;
        }

        /// <summary>
        /// Decodes JSON bytes written in UTF-8 or UTF-16 (either byte order, with or without BOM) to a string, stripping any
        /// leading BOM and rejecting invalid UTF-8 byte sequences.
        /// </summary>
        internal static string DecodeText(byte[] bytes)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return new UTF8Encoding(false, true).GetString(bytes, 3, bytes.Length - 3);
            }

            if (bytes.Length >= 2)
            {
                if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                {
                    return new UnicodeEncoding(false, false, true).GetString(bytes, 2, bytes.Length - 2);
                }

                if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                {
                    return new UnicodeEncoding(true, false, true).GetString(bytes, 2, bytes.Length - 2);
                }

                if (bytes[0] != 0 && bytes[1] == 0)
                {
                    return new UnicodeEncoding(false, false, true).GetString(bytes);
                }

                if (bytes[0] == 0 && bytes[1] != 0)
                {
                    return new UnicodeEncoding(true, false, true).GetString(bytes);
                }
            }

            return new UTF8Encoding(false, true).GetString(bytes);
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
        /// not there is not tried again. A file that reads but not yet whole (another program is writing it) is read again too where
        /// <paramref name="alsoRetry"/> says so of the exception its parsing gave.
        /// </summary>
        /// <typeparam name="T">What is read.</typeparam>
        /// <param name="read">Reads the file.</param>
        /// <param name="onRetry">Optional callback run instead of sleeping between retries (for deterministic tests).</param>
        /// <param name="alsoRetry">Which other exceptions are tried again; none where it is null.</param>
        /// <returns>What <paramref name="read"/> gave.</returns>
        /// <exception cref="IOException">Thrown when the file could not be read at the last try.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file might not be read at the last try.</exception>
        internal static T ReadWithRetry<T>(Func<T> read, Action onRetry = null, Func<Exception, bool> alsoRetry = null)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return read();
                }
                catch (Exception exception)
                    when (attempt < ReadTries
                        && (
                            (
                                (exception is IOException || exception is UnauthorizedAccessException)
                                && !(exception is FileNotFoundException)
                                && !(exception is DirectoryNotFoundException)
                            )
                            || alsoRetry?.Invoke(exception) == true
                        )
                    )
                {
                    if (onRetry != null)
                    {
                        onRetry();
                    }
                    else
                    {
                        System.Threading.Thread.Sleep(ReadPause);
                    }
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
            if (notRead == null || path == null)
            {
                return false;
            }

            string resolvedNotRead = CadLoadSecurity.StripExtendedPrefix(ResolveLink(FullPath(notRead)));
            string resolvedPath = CadLoadSecurity.StripExtendedPrefix(ResolveLink(FullPath(path)));

            if (
                !string.Equals(resolvedNotRead, resolvedPath, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(LongIfNeeded(path))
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
        /// on), unless a copy of the same bytes is there already or the file is empty; with all nine taken the oldest is written over. It never throws: a copy that cannot be made is said in the log.
        /// </summary>
        /// <param name="path">The file that did not read.</param>
        /// <returns>The copy that holds the file's bytes, or null where the file is empty or no copy could be made.</returns>
        internal static string KeepAside(string path)
        {
            try
            {
                string source = LongIfNeeded(path);
                byte[] bytes = File.ReadAllBytes(source);

                if (bytes.Length == 0)
                {
                    return null;
                }

                string target = null;
                string oldest = null;

                for (int i = 1; i <= MostCopies; i++)
                {
                    target = LongIfNeeded(path + (i == 1 ? ".bad" : ".bad" + i));

                    if (!File.Exists(target))
                    {
                        oldest = null;
                        break;
                    }

                    if (FilesEqual(target, source))
                    {
                        return CadLoadSecurity.StripExtendedPrefix(target);
                    }

                    if (oldest == null || File.GetLastWriteTimeUtc(target) < File.GetLastWriteTimeUtc(oldest))
                    {
                        oldest = target;
                    }
                }

                target = oldest ?? target;
                File.WriteAllBytes(target, bytes);
                GeometryHelperLog.Warn(
                    "CadSettingsFile: " + path + " does not read; a copy is kept as " + target + "."
                );
                return CadLoadSecurity.StripExtendedPrefix(target);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadSettingsFile: " + path + " does not read and no copy of it could be kept.",
                    exception
                );
                return null;
            }
        }

        /// <summary>Whether a file exists and carries the read-only attribute.</summary>
        /// <param name="path">The file.</param>
        /// <returns>True when the file is there and marked read-only.</returns>
        internal static bool IsReadOnly(string path)
        {
            try
            {
                string target = LongIfNeeded(path);
                return File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReadOnly) != 0;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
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
                first = LongIfNeeded(first);
                second = LongIfNeeded(second);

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
