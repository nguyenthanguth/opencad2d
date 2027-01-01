using System;
using System.IO;
using System.Text;
using System.Threading;
using OpenCAD2D.Lisp;
using IoPath = System.IO.Path;

namespace OpenCAD2D.SheetSets
{
    /// <summary>
    /// The lock file AutoCAD keeps beside a sheet set data file while the set is open for editing: <c>Tower.DBL</c> for
    /// <c>Tower.dst</c>, 58 bytes of text for the user "Engineer" on the machine "STUDIO-PC-07", the lines ended
    /// <c>\r\r\n</c> as AutoCAD's own writer ends them (measured on AutoCAD 2021): <c>[UserInfo]</c>, <c>UserName=Engineer</c>,
    /// <c>Machine=STUDIO-PC-07</c> and an empty line. A set whose lock is another user's opens read-only, with the lock's
    /// words as the tooltip of the palette's lock icon ("Locked for Edit by Engineer"). A lock of this user on this machine is
    /// taken as one's own, so that a lock left by a program that was killed does not shut its user out.
    /// A name with letters outside ASCII ("Thắng") is written as UTF-8 and read back as UTF-8, or as the system's ANSI page
    /// where the bytes are not UTF-8; a lock an older version wrote with "?" for those letters ("Th?ng") is still its
    /// user's own.
    /// </summary>
    public sealed class CadSheetSetLock
    {
        private const string Head = "[UserInfo]";

        private readonly bool _asciiFile;

        private CadSheetSetLock(string userName, string machine, bool asciiFile)
        {
            UserName = userName;
            Machine = machine;
            _asciiFile = asciiFile;
        }

        /// <summary>Gets the user who holds the lock (<c>UserName</c>).</summary>
        public string UserName { get; }

        /// <summary>Gets the machine the lock was taken on (<c>Machine</c>).</summary>
        public string Machine { get; }

        /// <summary>Gets whether the lock is this user's on this machine, the letter case of the names ignored.</summary>
        public bool IsMine => IsOf(Environment.UserName, Environment.MachineName);

        // The names are compared in normalization form C, so a letter stored as a base and its marks (what a lock written in the
        // Vietnamese ANSI page can hold) is the composed one. A lock an older version wrote in ASCII has "?" for each letter it
        // could not write, "Th?ng" for "Th\u1EAFng": where the whole file is ASCII and the name has a "?" in it, it is still its
        // user's own. The machine is compared whole.
        internal bool IsOf(string user, string machine) =>
            string.Equals(Fold(Machine), Fold(machine), StringComparison.OrdinalIgnoreCase)
            && (
                string.Equals(Fold(UserName), Fold(user), StringComparison.OrdinalIgnoreCase)
                || (
                    _asciiFile
                    && UserName.IndexOf('?') >= 0
                    && string.Equals(
                        UserName,
                        Encoding.ASCII.GetString(Encoding.ASCII.GetBytes(Fold(user))),
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            );

        private static string Fold(string name)
        {
            try
            {
                return name.Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                // A string with a lone surrogate has no normal form: it is compared as it is.
                return name;
            }
        }

        // UTF-8 without a mark: the same bytes as ASCII for an ASCII name, and a name with other letters comes back whole.
        internal static byte[] Bytes(string user, string machine) =>
            new UTF8Encoding(false).GetBytes(
                Head + "\r\r\nUserName=" + user + "\r\r\nMachine=" + machine + "\r\r\n\r\n"
            );

        /// <summary>
        /// Gets the words that say who holds the lock, as the lock icon's tooltip shows them: "Locked for Edit by Engineer on
        /// STUDIO-PC-07".
        /// </summary>
        public string Description => CadTexts.Format("cmd.sheet-set-lock.locked-for-edit-by-on", UserName, Machine);

        /// <summary>Gets the path of the lock file of a sheet set data file: the .dst's own path with .DBL in place of .dst.</summary>
        /// <param name="dst">The path of the .dst.</param>
        /// <returns>The path of the lock file.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public static string PathOf(string dst) =>
            IoPath.ChangeExtension(dst ?? throw new ArgumentNullException(nameof(dst)), ".DBL");

        /// <summary>Reads the lock of a sheet set data file.</summary>
        /// <param name="dst">The path of the .dst.</param>
        /// <returns>The lock; null where there is no lock file or it cannot be read. A file of another shape than AutoCAD's is a lock of nobody known ("an unknown user").</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public static CadSheetSetLock Read(string dst) => Read(dst, () => Thread.Sleep(15));

        internal static CadSheetSetLock Read(string dst, Action onRetry)
        {
            string file = PathOf(dst);

            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    if (!File.Exists(file))
                    {
                        return null;
                    }

                    using (
                        var stream = new FileStream(
                            file,
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.ReadWrite | FileShare.Delete
                        )
                    )
                    {
                        return Parse(ReadAll(stream));
                    }
                }
                catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException)
                {
                    return null;
                }
                catch (IOException) when (attempt < 3)
                {
                    // Another process may be creating or updating the .DBL exclusively for a few milliseconds.
                    onRetry();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // A .DBL that exists but is held exclusively (e.g. by AutoCAD) is a lock held by another process, never unlocked.
                    return File.Exists(file)
                        ? new CadSheetSetLock(
                            CadTexts.Get("cmd.sheet-set-lock.an-unknown-user"),
                            CadTexts.Get("cmd.sheet-set-lock.an-unknown-machine"),
                            true
                        )
                        : null;
                }
            }

            return File.Exists(file)
                ? new CadSheetSetLock(
                    CadTexts.Get("cmd.sheet-set-lock.an-unknown-user"),
                    CadTexts.Get("cmd.sheet-set-lock.an-unknown-machine"),
                    true
                )
                : null;
        }

        private static byte[] ReadAll(Stream stream)
        {
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        private static CadSheetSetLock Parse(byte[] bytes)
        {
            string user = string.Empty;
            string machine = string.Empty;
            Encoding encoding = LispTextEncoding.Detect(bytes, out int skip);
            string text = encoding.GetString(bytes, skip, bytes.Length - skip);

            foreach (string line in text.Split('\r', '\n'))
            {
                if (line.StartsWith("UserName=", StringComparison.OrdinalIgnoreCase))
                {
                    user = line.Substring(9).Trim();
                }
                else if (line.StartsWith("Machine=", StringComparison.OrdinalIgnoreCase))
                {
                    machine = line.Substring(8).Trim();
                }
            }

            return new CadSheetSetLock(
                user.Length == 0 ? CadTexts.Get("cmd.sheet-set-lock.an-unknown-user") : user,
                machine.Length == 0 ? CadTexts.Get("cmd.sheet-set-lock.an-unknown-machine") : machine,
                Array.TrueForAll(bytes, x => x < 0x80)
            );
        }

        /// <summary>
        /// Takes the lock of a sheet set data file for this user on this machine: writes the lock file, in place of one that is
        /// there.
        /// </summary>
        /// <param name="dst">The path of the .dst.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the lock file cannot be written.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the folder may not be written to.</exception>
        public static void Take(string dst)
        {
            byte[] content = Bytes(Environment.UserName, Environment.MachineName);
            using (var stream = new FileStream(PathOf(dst), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(content, 0, content.Length);
            }
        }

        /// <summary>Atomically creates the lock file when absent (FileMode.CreateNew, exclusive until written); returns false when another process created it first.</summary>
        internal static bool TryCreate(string dst)
        {
            byte[] content = Bytes(Environment.UserName, Environment.MachineName);
            string file = PathOf(dst);

            try
            {
                using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(content, 0, content.Length);
                }

                return true;
            }
            catch (IOException) when (File.Exists(file))
            {
                return false;
            }
        }

        /// <summary>
        /// Atomically checks an existing lock file under an exclusive handle and refreshes it only when it belongs to this user
        /// on this machine. Returns true when taken; returns false with <paramref name="held"/> set to another user's lock, or
        /// null when the lock file disappeared and creation may be retried.
        /// </summary>
        internal static bool TryTakeIfMine(string dst, out CadSheetSetLock held)
        {
            string file = PathOf(dst);
            held = null;

            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    CadSheetSetLock existing = Parse(ReadAll(stream));
                    if (!existing.IsMine)
                    {
                        held = existing;
                        return false;
                    }

                    byte[] content = Bytes(Environment.UserName, Environment.MachineName);
                    stream.Seek(0, SeekOrigin.Begin);
                    stream.Write(content, 0, content.Length);
                    stream.SetLength(content.Length);
                    return true;
                }
            }
            catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException)
            {
                return false;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                CadSheetSetLock existing = Read(dst);
                if (existing == null)
                {
                    return false;
                }

                if (!existing.IsMine)
                {
                    held = existing;
                    return false;
                }

                throw;
            }
        }

        /// <summary>Lets go of the lock of a sheet set data file: deletes the lock file where it is this user's on this machine.</summary>
        /// <param name="dst">The path of the .dst.</param>
        /// <returns>True when the lock file was deleted; false where there was none, or it is another user's, which is left.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public static bool Release(string dst)
        {
            string file = PathOf(dst);

            try
            {
                // Hold the file open denying concurrent writers (FileShare.Read | FileShare.Delete) while verifying ownership
                // and unlinking, so another process cannot overwrite the lock between the read and the delete.
                using (
                    var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)
                )
                {
                    CadSheetSetLock held = Parse(ReadAll(stream));
                    if (!held.IsMine)
                    {
                        return false;
                    }

                    File.Delete(file);
                    return true;
                }
            }
            catch (Exception e)
                when (e is FileNotFoundException
                    || e is DirectoryNotFoundException
                    || e is IOException
                    || e is UnauthorizedAccessException
                )
            {
                return false;
            }
        }
    }
}
