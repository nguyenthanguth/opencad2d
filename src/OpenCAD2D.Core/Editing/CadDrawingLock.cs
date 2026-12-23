using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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
        internal const string WriteProtected = "Drawing file is write protected.";

        /// <summary>What a person is shown in a box at a save that is refused: AutoCAD's sentence, then what keeps the changes.</summary>
        internal static string WriteProtectedNotice =>
            WriteProtected
            + Environment.NewLine
            + Environment.NewLine
            + "Use Save As to keep your changes in another file.";

        // A note is a few lines: one of another size is no note.
        private const int NoteLimit = 4096;

        private FileStream _drawing;
        private FileStream _dwl;
        private FileStream _dwl2;

        private CadDrawingLock(string path) => Path = path;

        /// <summary>The full path of the drawing held.</summary>
        internal string Path { get; }

        /// <summary>
        /// Says why a drawing file cannot be opened to be written, in AutoCAD 2021's words, or null where it can or is not
        /// there: "D:\plan.dwg is currently in use by an.tran, OTHER-PC." where another holds it and its note names them,
        /// else "D:\plan.dwg is currently in use or is read-only.".
        /// </summary>
        internal static string TakenBy(string path)
        {
            string file = CadSettingsFile.LongIfNeeded(path);
            string unnamed = path + " is currently in use or is read-only.";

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

                // What AutoCAD asks for: to read and write, others let read only.
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }

                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return unnamed;
            }
            catch (IOException ex) when (IsHeld(ex))
            {
                string holder = Holder(path);
                return holder == null ? unnamed : path + " is currently in use by " + holder + ".";
            }
            catch (IOException)
            {
                // A file gone or a share that does not answer: the opening says what is wrong.
                return null;
            }
        }

        /// <summary>The time a file was last written and its size; null where it is not there or cannot be asked.</summary>
        internal static (long Written, long Size)? Stamp(string path)
        {
            try
            {
                var file = new FileInfo(CadSettingsFile.LongIfNeeded(path));
                return file.Exists ? (file.LastWriteTimeUtc.Ticks, file.Length) : ((long, long)?)null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Why a drawing just read must not be written over: what <see cref="TakenBy"/> says, or, where <paramref name="read"/>
        /// is the <see cref="Stamp"/> taken before it was read, that the file has been written since. Null where neither.
        /// </summary>
        internal static string TakenSince(string path, (long Written, long Size)? read = null) =>
            TakenBy(path)
            ?? (
                read != null && !read.Equals(Stamp(path))
                    ? path + " was changed by another program while it was opened."
                    : null
            );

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

        /// <summary>Holds the drawing file again after <see cref="Release"/>.</summary>
        internal void Hold()
        {
            if (_drawing != null)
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
                    FileShare.Read
                );
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("CadDrawingLock: " + Path + " could not be held.", ex);
            }
        }

        /// <summary>Lets the drawing go and removes the notes written for it.</summary>
        public void Dispose()
        {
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
