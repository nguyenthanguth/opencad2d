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
    /// for reading makes it wait), and as a change when its bytes are not those the object holds. A change is held until
    /// <see cref="Apply"/> puts it into the drawing, which the window's thread does after <see cref="Changed"/> (raised on a
    /// thread of the pool); where a command is running, which would take the step into its own, it waits. A frame erased, or the
    /// document closed (<see cref="Dispose"/>), ends the following and deletes the files not held open by the application.
    /// </summary>
    /// <remarks>
    /// The picture the frame draws is the presentation the object kept, which the write-back leaves as it was: the drawing shows
    /// the old sheet until AutoCAD's OLE server draws a new one when the object is activated.
    /// </remarks>
    internal sealed class CadOleWatch : IDisposable
    {
        /// <summary>The time between polls, in milliseconds; the tests make it short.</summary>
        internal static int PollMilliseconds { get; set; } = 500;

        private sealed class Followed
        {
            internal string Handle;
            internal string File;

            // The bytes the object holds, and the time and size of the file when they were read from it.
            internal byte[] Held;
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
        private bool _disposed;

        internal CadOleWatch(CadDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
        }

        /// <summary>Raised on a thread of the pool when a saved change waits to be put into the drawing: <see cref="Apply"/> on the window's thread puts it in.</summary>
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

        /// <summary>
        /// Follows the file written for a frame, its bytes now the ones the object holds. A frame followed already by this file
        /// is left as it is; followed by another (the object was updated since, and its document is another file) the other
        /// is let go and deleted.
        /// </summary>
        /// <param name="handle">The handle of the OLE2FRAME.</param>
        /// <param name="file">The path of the file.</param>
        internal void Watch(string handle, string file)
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
            byte[] held = Read(file, out DateTime stamp, out long length);

            if (held == null)
            {
                return;
            }

            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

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
                    Held = held,
                    Stamp = stamp,
                    Length = length,
                    SeenStamp = stamp,
                    SeenLength = length,
                };

                if (_timer == null)
                {
                    int every = Math.Max(1, PollMilliseconds);
                    _timer = new Timer(Poll, null, every, every);
                    _document.Changed += OnDocumentChanged;
                }
            }

            Delete(let);
        }

        /// <summary>Lets a frame go, its file deleted where the application does not hold it open.</summary>
        /// <param name="handle">The handle of the OLE2FRAME.</param>
        internal void Unwatch(string handle)
        {
            string file = null;

            lock (_lock)
            {
                if (_followed.TryGetValue(handle, out Followed followed))
                {
                    file = followed.File;
                    _followed.Remove(handle);
                }
            }

            Delete(file);
        }

        /// <summary>
        /// Puts the changes saved into their frames, on the window's thread: each frame's package (or compound file) replaced by
        /// the bytes of the file, one undo step for each frame, named OLEOPEN, which marks the drawing modified. A frame no
        /// longer in the drawing is let go. Where a command is running the changes stay held, for a later call.
        /// </summary>
        /// <returns>What to tell the user, one line for each frame put in or refused, by handle.</returns>
        internal IReadOnlyList<string> Apply()
        {
            var told = new List<string>();
            List<Followed> ready;

            lock (_lock)
            {
                ready = _followed
                    .Values.Where(f => f.Pending != null)
                    .OrderBy(f => f.Handle, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            foreach (Followed followed in ready)
            {
                string handle = followed.Handle;

                if (!(_document.FindEntity(handle) is DxfOle2Frame))
                {
                    Unwatch(handle);
                    continue;
                }

                if (_document.IsInGroup)
                {
                    continue;
                }

                byte[] bytes;

                lock (_lock)
                {
                    bytes = followed.Pending;
                }

                CadEditResult result = _document.ApplyEdit(
                    "OLEOPEN",
                    new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Embedded document") },
                    s => ((DxfOle2Frame)s.Document.FindEntity(handle)).SetEmbeddedDocument(bytes)
                );

                lock (_lock)
                {
                    followed.Pending = null;

                    if (result.Succeeded)
                    {
                        followed.Held = bytes;
                    }
                }

                told.Add(
                    result.Succeeded
                        ? "The OLE object " + handle + " was updated from " + Path.GetFileName(followed.File) + "."
                        : "The OLE object "
                            + handle
                            + " was not updated from "
                            + Path.GetFileName(followed.File)
                            + ": "
                            + result.Message
                );
            }

            return told;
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

        /// <summary>After every edit of the drawing, on its thread: the frames erased are let go.</summary>
        private void OnDocumentChanged(object sender, CadDocumentChangedEventArgs e)
        {
            List<string> handles;

            lock (_lock)
            {
                handles = _followed.Keys.ToList();
            }

            foreach (string handle in handles.OrderBy(h => h, StringComparer.OrdinalIgnoreCase))
            {
                if (!(_document.FindEntity(handle) is DxfOle2Frame))
                {
                    Unwatch(handle);
                }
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
                    DateTime stamp;
                    long length;

                    try
                    {
                        var info = new FileInfo(followed.File);

                        if (!info.Exists)
                        {
                            continue;
                        }

                        stamp = info.LastWriteTimeUtc;
                        length = info.Length;
                    }
                    catch (Exception exception)
                        when (exception is IOException
                            || exception is UnauthorizedAccessException
                            || exception is ArgumentException
                        )
                    {
                        continue;
                    }

                    bool moved;
                    bool settled;

                    lock (_lock)
                    {
                        moved = stamp != followed.SeenStamp || length != followed.SeenLength;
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

                        if (!bytes.SequenceEqual(followed.Held))
                        {
                            followed.Pending = bytes;
                            raised = true;
                        }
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
                Changed?.Invoke(this, EventArgs.Empty);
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
