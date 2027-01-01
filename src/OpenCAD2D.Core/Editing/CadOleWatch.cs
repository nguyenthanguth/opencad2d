using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The documents OLEOPEN wrote to a folder for the application of an embedded object, followed while it edits them: when
    /// the file is saved the workbook it holds is put back into the OLE2FRAME it came from, one undo step, as AutoCAD 2021
    /// brings the edit of an opened object back into the drawing. The files are polled on a timer of the system's pool, not
    /// watched by the file system, since Excel saves through a temporary file and a rename: a file counts as saved when its
    /// time and size are the same on two polls in a row and it can be read (an application that still holds it with no share
    /// for reading makes it wait), and as a change when its bytes are not those the frame holds (compared when it is put in,
    /// so that an undo of the step leaves the next save of the same bytes to be put in again). A change is held until
    /// <see cref="Apply"/> puts it into the drawing, which the window's thread does after <see cref="Changed"/> (raised on a
    /// thread of the pool); where a command is running, at a prompt or in a dialog of its own, which would take the step into
    /// its own, or the frame is erased (an undo can bring it back, and <see cref="Changed"/> is raised again then), it waits.
    /// The files are followed until the document is closed (<see cref="Dispose"/>), which deletes those the application does
    /// not hold open.
    /// </summary>
    /// <remarks>
    /// The picture the frame draws is the presentation the object kept, which the write-back leaves as it was: the drawing shows
    /// the old sheet until AutoCAD's OLE server draws a new one when the object is activated.
    /// </remarks>
    internal sealed class CadOleWatch : IDisposable
    {
        /// <summary>The time between polls, in milliseconds; the tests make it short.</summary>
        internal static int PollMilliseconds { get; set; } = 500;

        /// <summary>
        /// Gets or sets whether no timer polls: a test turns the polls itself with <see cref="PollNow"/>. Set it before the
        /// first file is followed.
        /// </summary>
        internal bool PolledByHand { get; set; }

        /// <summary>One poll now, on the caller's thread.</summary>
        internal void PollNow() => Poll(null);

        private sealed class Followed
        {
            internal string Handle;
            internal string File;

            // The time and size of the file when it was last read.
            internal DateTime Stamp;
            internal long Length;

            // The time and size seen on the last poll, and the bytes read once they stood still: waiting to be put in.
            internal DateTime SeenStamp;
            internal long SeenLength;
            internal byte[] Pending;
        }

        private readonly CadDocument _document;
        private readonly object _lock = new object();
        private readonly Dictionary<string, Followed> _followed = new Dictionary<string, Followed>(
            StringComparer.OrdinalIgnoreCase
        );
        private Timer _timer;
        private bool _polling;
        private bool _applying;
        private bool _blocked;
        private CadCommandSession _session;
        private bool _disposed;

        internal CadOleWatch(CadDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
        }

        /// <summary>Raised when a saved change waits to be put into the drawing, on a thread of the pool, or on the window's after an edit that may have brought an erased frame back: <see cref="Apply"/> on the window's thread puts it in.</summary>
        internal event EventHandler Changed;

        /// <summary>Gets how many frames are followed.</summary>
        internal int Count
        {
            get
            {
                lock (_lock)
                {
                    return _followed.Count;
                }
            }
        }

        /// <summary>Gets whether a saved change waits to be put in, by <see cref="Apply"/>.</summary>
        internal bool HasPending
        {
            get
            {
                lock (_lock)
                {
                    return _followed.Values.Any(f => f.Pending != null);
                }
            }
        }

        /// <summary>Gets whether the last <see cref="Apply"/> left a change waiting because a command was running or a group of edits was open, which is to be tried again later.</summary>
        internal bool Blocked
        {
            get
            {
                lock (_lock)
                {
                    return _blocked;
                }
            }
        }

        /// <summary>
        /// Follows the file written for a frame. A frame followed already by this file is left as it is; followed by another (the
        /// object was updated since, and its document is another file) the other is let go and deleted.
        /// </summary>
        /// <param name="handle">The handle of the OLE2FRAME.</param>
        /// <param name="file">The path of the file.</param>
        /// <param name="session">The session that opened it: while it runs a command, nothing is put in.</param>
        internal void Watch(string handle, string file, CadCommandSession session)
        {
            if (string.IsNullOrEmpty(handle))
            {
                throw new ArgumentException("The handle is empty.", nameof(handle));
            }

            if (string.IsNullOrEmpty(file))
            {
                throw new ArgumentException("The file is empty.", nameof(file));
            }

            string let = null;

            if (!Stamped(file, out DateTime stamp, out long length))
            {
                return;
            }

            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _session = session ?? _session;

                if (_followed.TryGetValue(handle, out Followed was))
                {
                    if (string.Equals(was.File, file, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    let = was.File;
                }

                _followed[handle] = new Followed
                {
                    Handle = handle,
                    File = file,
                    Stamp = stamp,
                    Length = length,
                    SeenStamp = stamp,
                    SeenLength = length,
                };

                if (_timer == null)
                {
                    int every = PolledByHand ? Timeout.Infinite : Math.Max(1, PollMilliseconds);
                    _timer = new Timer(Poll, null, every, every);
                    _document.Changed += OnDocumentChanged;
                }
            }

            Delete(let);
        }

        /// <summary>
        /// Puts the changes saved into their frames, on the window's thread: each frame's package (or compound file) replaced by
        /// the bytes of the file where they are not those it holds, one undo step for each frame, named OLEOPEN, which marks the
        /// drawing modified. A frame erased keeps its change for when it is back. Where a command is running or a group of edits is
        /// open the changes stay held, for a later call (<see cref="Blocked"/>).
        /// </summary>
        /// <returns>What to tell the user, one line for each frame put in or refused, by handle.</returns>
        internal IReadOnlyList<string> Apply()
        {
            var told = new List<string>();
            List<Followed> ready;

            lock (_lock)
            {
                _blocked = false;
                ready = _followed
                    .Values.Where(f => f.Pending != null)
                    .OrderBy(f => f.Handle, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            foreach (Followed followed in ready)
            {
                string handle = followed.Handle;

                if (!(_document.FindEntity(handle) is DxfOle2Frame frame))
                {
                    continue;
                }

                if (_document.IsInGroup || (_session != null && _session.IsRunning))
                {
                    lock (_lock)
                    {
                        _blocked = true;
                    }

                    continue;
                }

                byte[] bytes;

                lock (_lock)
                {
                    bytes = followed.Pending;
                }

                byte[] now = frame.GetEmbeddedDocument(out _);

                if (now != null && bytes.SequenceEqual(now))
                {
                    Settle(followed, bytes);
                    continue;
                }

                CadEditResult result;
                _applying = true;

                try
                {
                    result = _document.ApplyEdit(
                        "OLEOPEN",
                        new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Embedded document") }, // not translated: the name of an edit, read by programs
                        s => ((DxfOle2Frame)s.Document.FindEntity(handle)).SetEmbeddedDocument(bytes)
                    );
                }
                finally
                {
                    _applying = false;
                }

                Settle(followed, bytes);
                told.Add(
                    result.Succeeded
                        ? CadTexts.Format(
                            "cmd.ole-watch.the-ole-object-was-updated-from",
                            handle,
                            Path.GetFileName(followed.File)
                        )
                        : CadTexts.Format(
                            "cmd.ole-watch.the-ole-object-was-not-updated",
                            handle,
                            Path.GetFileName(followed.File),
                            result.Message
                        )
                );
            }

            return told;
        }

        /// <summary>Takes the bytes put in (or found already in the frame) off a frame's waiting; a newer save that came meanwhile stays.</summary>
        private void Settle(Followed followed, byte[] bytes)
        {
            lock (_lock)
            {
                if (ReferenceEquals(followed.Pending, bytes))
                {
                    followed.Pending = null;
                }
            }
        }

        /// <summary>Lets every frame go, stops the timer, which no poll outlives, and deletes the files.</summary>
        public void Dispose()
        {
            Timer timer;
            List<string> files;

            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                timer = _timer;
                _timer = null;
                files = _followed.Values.Select(f => f.File).ToList();
                _followed.Clear();
            }

            _document.Changed -= OnDocumentChanged;

            if (timer != null)
            {
                using (var done = new ManualResetEvent(false))
                {
                    if (timer.Dispose(done))
                    {
                        done.WaitOne(5000);
                    }
                }
            }

            foreach (string file in files)
            {
                Delete(file);
            }
        }

        /// <summary>Raises <see cref="Changed"/> one handler at a time: one that throws is written to the log and the next is called, since this runs on a thread of the pool, where a fault would end the app; an out of memory is logged too and not rethrown there, since the window's thread meets the next one and runs the crash autosave.</summary>
        private void RaiseChanged()
        {
            EventHandler handlers = Changed;

            if (handlers == null)
            {
                return;
            }

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((EventHandler)handler)(this, EventArgs.Empty);
                }
                catch (Exception exception)
                {
                    GeometryHelperLog.Warn("CadOleWatch: a handler of Changed threw.", exception);
                }
            }
        }

        /// <summary>After an edit of the drawing, on its thread: a change held for a frame that is back (an erase undone) is announced again.</summary>
        private void OnDocumentChanged(object sender, CadDocumentChangedEventArgs e)
        {
            if (_applying)
            {
                return;
            }

            List<string> held;

            lock (_lock)
            {
                held = _followed.Values.Where(f => f.Pending != null).Select(f => f.Handle).ToList();
            }

            if (held.Any(h => _document.FindEntity(h) is DxfOle2Frame))
            {
                RaiseChanged();
            }
        }

        /// <summary>One poll, on a thread of the pool: each file whose time and size stood still since the last poll is read.</summary>
        private void Poll(object state)
        {
            List<Followed> all;
            bool raised = false;

            lock (_lock)
            {
                if (_disposed || _polling)
                {
                    return;
                }

                _polling = true;
                all = _followed.Values.OrderBy(f => f.Handle, StringComparer.OrdinalIgnoreCase).ToList();
            }

            try
            {
                foreach (Followed followed in all)
                {
                    if (!Stamped(followed.File, out DateTime stamp, out long length))
                    {
                        continue;
                    }

                    bool settled;

                    lock (_lock)
                    {
                        bool moved = stamp != followed.SeenStamp || length != followed.SeenLength;
                        settled = !moved && (stamp != followed.Stamp || length != followed.Length);
                        followed.SeenStamp = stamp;
                        followed.SeenLength = length;
                    }

                    if (!settled)
                    {
                        continue;
                    }

                    byte[] bytes = Read(followed.File, out DateTime readStamp, out long readLength);

                    if (bytes == null)
                    {
                        // Held by the application with no share for reading: it waits, and is read again on the next poll.
                        continue;
                    }

                    lock (_lock)
                    {
                        if (_disposed)
                        {
                            return;
                        }

                        followed.Stamp = readStamp;
                        followed.Length = readLength;
                        followed.SeenStamp = readStamp;
                        followed.SeenLength = readLength;
                        followed.Pending = bytes;
                        raised = true;
                    }
                }
            }
            finally
            {
                lock (_lock)
                {
                    _polling = false;
                }
            }

            if (raised)
            {
                RaiseChanged();
            }
        }

        /// <summary>The time and size of a file; false where it is not there or cannot be asked.</summary>
        private static bool Stamped(string file, out DateTime stamp, out long length)
        {
            stamp = default(DateTime);
            length = 0;

            try
            {
                var info = new FileInfo(file);

                if (!info.Exists)
                {
                    return false;
                }

                stamp = info.LastWriteTimeUtc;
                length = info.Length;
                return true;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                )
            {
                return false;
            }
        }

        /// <summary>The bytes of a file and its time and size, read with the share a writer of it is let; null where it is not there or is held with none.</summary>
        private static byte[] Read(string file, out DateTime stamp, out long length)
        {
            stamp = default(DateTime);
            length = 0;

            try
            {
                using (
                    var stream = new FileStream(
                        file,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete
                    )
                )
                {
                    var bytes = new byte[stream.Length];
                    int done = 0;

                    while (done < bytes.Length)
                    {
                        int got = stream.Read(bytes, done, bytes.Length - done);

                        if (got <= 0)
                        {
                            return null;
                        }

                        done += got;
                    }

                    length = bytes.Length;
                    stamp = File.GetLastWriteTimeUtc(file);
                    return bytes;
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Deletes a file; left where the application holds it open, or where it is not there.</summary>
        private static void Delete(string file)
        {
            if (file == null)
            {
                return;
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Debug("CadOleWatch: the file " + file + " was left: " + exception.Message);
            }
        }
    }
}
