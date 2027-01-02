using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// What says that a drawing is open, as AutoCAD 2021 says it: the drawing file held, others let read it but not write it,
    /// and beside it <c>plan.dwl</c> (user, machine and time, a line each) and <c>plan.dwl2</c> (the same as XML), hidden and
    /// held while the drawing is open and removed when it is closed. AutoCAD asks of a file that is held and only reads the
    /// two notes for the names, so a note left by an app that was killed bars nobody.
    /// </summary>
    internal sealed class CadDrawingLock : IDisposable
    {
        /// <summary>What AutoCAD 2021 says of a save of a drawing that may not be written.</summary>
        internal static readonly string WriteProtected = CadTexts.Get(
            "cmd.drawing-lock.drawing-file-is-write-protected"
        );

        /// <summary>What a person is shown in a box at a save that is refused: AutoCAD's sentence, then what keeps the changes.</summary>
        internal static string WriteProtectedNotice =>
            CadTexts.Format(
                "cmd.drawing-lock.use-save-as-to-keep-your",
                WriteProtected + Environment.NewLine + Environment.NewLine
            );

        // A note is a few lines: one of another size is no note.
        private const int NoteLimit = 4096;

        private FileStream _drawing;
        private FileStream _dwl;
        private FileStream _dwl2;
        private bool _closed;

        // The time, size and index of the file as the lock last knew them: as it was taken, held or not, then as each save of
        // the drawing left it.
        private (long Written, long Size, ulong Index)? _held;

        private CadDrawingLock(string path) => Path = path;

        /// <summary>The full path of the drawing held.</summary>
        internal string Path { get; }

        /// <summary>The handle that holds the drawing's file; null where it is not held. A test closes it, as a lost connection does.</summary>
        internal Microsoft.Win32.SafeHandles.SafeFileHandle Handle => _drawing?.SafeFileHandle;

        /// <summary>
        /// Says why a drawing file cannot be opened to be written, in AutoCAD 2021's words, or null where it can or is not
        /// there: "D:\plan.dwg is currently in use by an.tran, OTHER-PC." where another holds it and its note names them,
        /// else "D:\plan.dwg is currently in use or is read-only.", a file on a write-protected medium among them. A file
        /// held is asked about a second time 100 ms later, so that a virus scanner that had it for a moment is not "in use".
        /// </summary>
        /// <param name="path">The full path of the drawing.</param>
        /// <param name="open">What opens the file to read and write it, others let read; a test answers for the disk.</param>
        internal static string TakenBy(string path, Func<string, FileStream> open = null)
        {
            string why = Probe(path, open ?? OpenToWrite, out FileStream probe);
            probe?.Dispose();
            return why;
        }

        /// <summary>
        /// Takes the hold of a drawing about to be opened, before it is read, with its two notes beside a DWG: nobody can then
        /// take or write it between the read and its showing, and of two programs that ask at once one at most gets it. Null
        /// with <paramref name="taken"/> saying why, as <see cref="TakenBy"/>; null with no reason where the file is not there
        /// or cannot be asked about, which the opening then says.
        /// </summary>
        /// <param name="path">The full path of the drawing.</param>
        /// <param name="taken">Why the drawing may only be opened read-only; null where it may be written.</param>
        internal static CadDrawingLock TryTake(string path, out string taken)
        {
            // Programs that ask at once can stand in each other's way, each finding the other's question in the file, so that
            // none gets the hold and none a reason: asked again then, each after its own wait of 5 to 45 ms.
            var wait = new Random(Guid.NewGuid().GetHashCode());

            for (int attempt = 1; ; attempt++)
            {
                taken = Probe(path, OpenToWrite, out FileStream probe);

                if (probe == null)
                {
                    return null;
                }

                probe.Dispose();
                CadDrawingLock held = Take(path, !path.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase));

                if (held._drawing != null)
                {
                    return held;
                }

                // Another got it between the question and the hold.
                held.Dispose();
                taken = TakenBy(path);

                if (taken != null || attempt == 8)
                {
                    return null;
                }

                Thread.Sleep(wait.Next(5, 46));
            }
        }

        private static FileStream OpenToWrite(string file) =>
            new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        /// <summary>Asks for a file as AutoCAD does, to read and write it and let others read only; gives why not, else the handle.</summary>
        private static string Probe(string path, Func<string, FileStream> open, out FileStream probe)
        {
            probe = null;
            string file = CadSettingsFile.LongIfNeeded(path);
            string unnamed = CadTexts.Format("cmd.drawing-lock.is-currently-in-use-or-is", path);

            for (bool again = false; ; again = true)
            {
                try
                {
                    if (!File.Exists(file))
                    {
                        return null;
                    }

                    if ((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0)
                    {
                        return unnamed;
                    }

                    probe = open(file);
                    return null;
                }
                catch (UnauthorizedAccessException)
                {
                    return unnamed;
                }
                catch (IOException ex) when (IsHeld(ex))
                {
                    if (again)
                    {
                        string holder = Holder(path);
                        return holder == null
                            ? unnamed
                            : CadTexts.Format("cmd.drawing-lock.is-currently-in-use-by", path, holder);
                    }

                    Thread.Sleep(100);
                }
                catch (IOException ex) when (ex.HResult == unchecked((int)0x80070013))
                {
                    // ERROR_WRITE_PROTECT: nothing can be saved over it.
                    return unnamed;
                }
                catch (IOException)
                {
                    // A file gone or a share that does not answer: the opening says what is wrong.
                    return null;
                }
            }
        }

        /// <summary>
        /// The time a file was last written, its size and its index on its volume, those of the file a link leads to; null
        /// where it is not there or cannot be asked, as on a share that does not answer. Asked of the server itself.
        /// </summary>
        internal static (long Written, long Size, ulong Index)? Stamp(string path) => CadPaths.WrittenAndSize(path);

        /// <summary>
        /// Whether another has written the file since the lock last knew it (<see cref="Changed"/>). False where the file
        /// cannot be asked about: the save then says what is wrong itself.
        /// </summary>
        internal bool IsOverwritten()
        {
            if (_held == null)
            {
                return false;
            }

            (long Written, long Size, ulong Index)? now = Stamp(Path);
            return now != null && Changed(_held.Value, now.Value, Answers);
        }

        /// <summary>
        /// Whether a file is not the one that was held. Another size, or both another time and another index, is another's
        /// writing whatever the handle says: a file really held can be neither resized nor replaced, and Windows answers for a
        /// handle whose connection to a share is gone out of what it kept. The time alone is so only where the handle no longer
        /// answers: a sync client sets the time of a file held. The index alone is not: a share may number its files anew as
        /// it starts again. An index of 0 is none to go by.
        /// </summary>
        internal static bool Changed(
            (long Written, long Size, ulong Index) held,
            (long Written, long Size, ulong Index) now,
            Func<bool> answers
        )
        {
            bool touched = now.Written != held.Written;
            bool replaced = held.Index != 0 && now.Index != 0 && now.Index != held.Index;

            if (now.Size != held.Size || (touched && replaced))
            {
                return true;
            }

            return touched && !answers();
        }

        /// <summary>
        /// The stamp to go by of one asked twice: its index none where the two differ, as a file system that makes the index up
        /// at each opening gives, so that it never tells a file replaced that was not.
        /// </summary>
        internal static (long Written, long Size, ulong Index)? Steady(
            (long Written, long Size, ulong Index)? first,
            (long Written, long Size, ulong Index)? again
        ) =>
            first == null || again == null || first.Value.Index == again.Value.Index
                ? first
                : (first.Value.Written, first.Value.Size, 0UL);

        /// <summary>Takes the file as it is now for the drawing's own: it is being taken, or a save of the drawing has just written it.</summary>
        internal void Wrote() => _held = Steady(Stamp(Path), Stamp(Path)) ?? _held;

        /// <summary>What a test answers for the handle, as Windows answers for a share out of what it kept; null asks the handle.</summary>
        internal Func<bool> Answering { get; set; }

        /// <summary>Whether the file is held and the handle that holds it still reaches it.</summary>
        internal bool Answers()
        {
            if (Answering != null)
            {
                return Answering();
            }

            if (_drawing == null)
            {
                return false;
            }

            try
            {
                // A byte read where the handle leads: the length alone may be answered from what Windows kept of it.
                _drawing.Position = 0;
                _drawing.ReadByte();
                return true;
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ObjectDisposedException
                    || ex is NotSupportedException
                )
            {
                return false;
            }
        }

        /// <summary>Whether a file could not be opened because another has it open in a way that does not let it.</summary>
        internal static bool IsHeld(IOException exception) =>
            exception.HResult == unchecked((int)0x80070020) || exception.HResult == unchecked((int)0x80070021);

        /// <summary>
        /// Holds a drawing that is open: the file, and its two notes where <paramref name="notes"/> is set (AutoCAD writes
        /// none beside a DXF it has only opened). What cannot be had, a folder that may not be written or a file another holds,
        /// is left alone: the drawing opens all the same.
        /// </summary>
        internal static CadDrawingLock Take(string path, bool notes)
        {
            var taken = new CadDrawingLock(path);
            taken.Hold();

            // Known even where it could not be held, so that a later save notices another's writing.
            taken.Wrote();

            // Notes are written only beside a file this holds: those of another that holds it are theirs.
            if (notes && taken._drawing != null)
            {
                string user = Environment.UserName;
                string machine = Environment.MachineName;
                DateTime now = DateTime.Now;

                // AutoCAD's own form: the long date, two spaces and the long time, and a space after the machine's name.
                string when = now.ToString("D") + "  " + now.ToString("T");
                taken._dwl = Note(Beside(path, ".dwl"), user + "\n" + machine + " \n" + when);
                taken._dwl2 = Note(
                    Beside(path, ".dwl2"),
                    "<?xml version=\"1.0\" encoding=\"UTF-8\">\n<whprops>\n<username>"
                        + user
                        + "</username>\n<machinename>"
                        + machine
                        + " </machinename>\n<fullname></fullname>\n<datetime>"
                        + when
                        + "</datetime>\n</whprops>"
                );
            }

            return taken;
        }

        /// <summary>Lets the drawing file go, its notes kept, so that a save can put the new file in its place.</summary>
        internal void Release()
        {
            _drawing?.Dispose();
            _drawing = null;
        }

        /// <summary>Holds the drawing file again after <see cref="Release"/>; not once the drawing is closed, as it may be during its own save.</summary>
        internal void Hold()
        {
            if (_drawing != null || _closed)
            {
                return;
            }

            try
            {
                // Read, others let read: enough for AutoCAD, which asks to write, and no bar to what only reads the drawing.
                _drawing = new FileStream(
                    CadSettingsFile.LongIfNeeded(Path),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 1
                );

                if (!HoldsAlone(_drawing))
                {
                    Release();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("CadDrawingLock: " + Path + " could not be held.", ex);
            }
        }

        // Two programs may both be let read a file and share reading only, so the hold has one thing more that one alone can
        // have: an exclusive lock on a byte far past the end of any drawing, which no reader asks for and which goes with the
        // handle, a killed program's too. A file system that keeps no byte locks holds all the same.
        private static bool HoldsAlone(FileStream drawing)
        {
            const uint failImmediately = 1;
            const uint exclusive = 2;
            const int lockViolation = 33;
            var far = new System.Threading.NativeOverlapped { OffsetHigh = 0x40000000 };
            return LockFileEx(drawing.SafeFileHandle, failImmediately | exclusive, 0, 1, 0, ref far)
                || Marshal.GetLastWin32Error() != lockViolation;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool LockFileEx(
            Microsoft.Win32.SafeHandles.SafeFileHandle file,
            uint flags,
            uint reserved,
            uint lengthLow,
            uint lengthHigh,
            ref System.Threading.NativeOverlapped overlapped
        );

        /// <summary>Lets the drawing go and removes the notes written for it.</summary>
        public void Dispose()
        {
            _closed = true;
            Release();
            Remove(ref _dwl);
            Remove(ref _dwl2);
        }

        private static string Beside(string path, string extension) =>
            CadSettingsFile.LongIfNeeded(System.IO.Path.ChangeExtension(path, extension));

        /// <summary>Writes a note and holds it, over one an app that was killed left; null where it cannot be had.</summary>
        private static FileStream Note(string path, string text)
        {
            FileStream stream = null;

            try
            {
                // Not FileMode.Create, which refuses a file that is hidden.
                stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                stream.SetLength(0);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
                File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.Archive);
                return stream;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Info("CadDrawingLock: " + path + " was not written: " + ex.Message);
                stream?.Dispose();
                return null;
            }
        }

        private static void Remove(ref FileStream note)
        {
            if (note == null)
            {
                return;
            }

            string path = note.Name;
            note.Dispose();
            note = null;

            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Info("CadDrawingLock: " + path + " was not removed: " + ex.Message);
            }
        }

        /// <summary>"an.tran, OTHER-PC" from the .dwl2 beside a drawing, or from the .dwl; null where neither names both.</summary>
        private static string Holder(string path)
        {
            string xml = ReadNote(Beside(path, ".dwl2"));

            if (xml != null)
            {
                string named = Named(
                    Regex.Match(xml, "<username>([^<]*)</username>").Groups[1].Value,
                    Regex.Match(xml, "<machinename>([^<]*)</machinename>").Groups[1].Value
                );

                if (named != null)
                {
                    return named;
                }
            }

            string[] lines = ReadNote(Beside(path, ".dwl"))?.Split('\n');
            return lines != null && lines.Length > 1 ? Named(lines[0], lines[1]) : null;
        }

        private static string Named(string user, string machine) =>
            user.Trim().Length > 0 && machine.Trim().Length > 0 ? user.Trim() + ", " + machine.Trim() : null;

        private static string ReadNote(string path)
        {
            try
            {
                // Its holder writes it: everything is shared.
                using (
                    var stream = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete
                    )
                )
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return stream.Length > NoteLimit ? null : reader.ReadToEnd();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
