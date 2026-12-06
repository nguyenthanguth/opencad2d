using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>A drawing kept as it stands and put back to it, asked from outside: for a program that runs episodes of edits in the app.</summary>
    public sealed partial class CadRemoteServer
    {
        // The snapshots taken for outside programs, by the number given them: touched only on the dispatcher's thread.
        private readonly Dictionary<long, CadSnapshot> _snapshots = new Dictionary<long, CadSnapshot>();
        private long _lastSnapshot;

        /// <summary>
        /// Answers a <c>snapshot</c>: keeps the drawing as it stands (<see cref="CadDocument.TakeSnapshot"/>) and gives the number
        /// to reset it with. The snapshots of drawings closed since are forgotten here.
        /// </summary>
        private JsonObject TakeSnapshot(CadDocument document)
        {
            RefuseIfBusy(document, _host.SessionOf(document), "No snapshot was taken.");
            ForgetClosedSnapshots();
            CadSnapshot snapshot;

            try
            {
                snapshot = document.TakeSnapshot();
            }
            catch (InvalidOperationException exception)
            {
                throw new Refusal(exception.Message);
            }

            long id;

            lock (_snapshots)
            {
                id = ++_lastSnapshot;
                _snapshots[id] = snapshot;
            }

            return new JsonObject().Set("snapshot", id);
        }

        /// <summary>The number of snapshots the server keeps, for the tests.</summary>
        internal int SnapshotsKept
        {
            get
            {
                lock (_snapshots)
                {
                    return _snapshots.Count;
                }
            }
        }

        /// <summary>Forgets the snapshots of drawings that are closed: they hold the drawing, and the memory of its undo list, for nothing.</summary>
        private void ForgetClosedSnapshots()
        {
            List<CadSnapshot> released = null;

            lock (_snapshots)
            {
                if (_snapshots.Count == 0)
                {
                    return;
                }

                foreach (
                    KeyValuePair<long, CadSnapshot> gone in _snapshots
                        .Where(p => !_host.Documents.Contains(p.Value.Document))
                        .ToList()
                )
                {
                    _snapshots.Remove(gone.Key);
                    (released ?? (released = new List<CadSnapshot>())).Add(gone.Value);
                }
            }

            if (released != null)
            {
                foreach (CadSnapshot snapshot in released)
                {
                    snapshot.Document.ReleaseSnapshot(snapshot);
                }
            }
        }

        /// <summary>Releases every snapshot held by the server when the server stops.</summary>
        private void ReleaseAllSnapshots()
        {
            List<CadSnapshot> held;

            lock (_snapshots)
            {
                if (_snapshots.Count == 0)
                {
                    return;
                }

                held = _snapshots.Values.ToList();
                _snapshots.Clear();
            }

            foreach (CadSnapshot snapshot in held)
            {
                snapshot.Document.ReleaseSnapshot(snapshot);
            }
        }

        /// <summary>
        /// Answers a <c>reset</c>: puts the drawing back as the snapshot kept it (<see cref="CadDocument.Reset"/>). The steps made
        /// since are forgotten, not made one more step, so that a thousand resets leave the app's memory where one does: what the
        /// user did before the snapshot stays undoable while the undo list holds the point of the snapshot (see <see cref="CadDocument.Reset"/>). Refused while a command runs in the drawing, or for a snapshot of another
        /// drawing or one released.
        /// </summary>
        private JsonObject ResetToSnapshot(CadDocument document, JsonObject request)
        {
            RefuseIfBusy(document, _host.SessionOf(document), "Nothing was reset.");
            ForgetClosedSnapshots();

            long number = request.GetLong("snapshot", -1);
            CadSnapshot snapshot;

            lock (_snapshots)
            {
                _snapshots.TryGetValue(number, out snapshot);
            }

            if (snapshot == null)
            {
                throw new Refusal("OpenCAD2D has no snapshot " + number + ": it was released, or its drawing closed.");
            }

            try
            {
                document.Reset(snapshot);
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                throw new Refusal(FirstLine(exception));
            }

            return new JsonObject();
        }

        /// <summary>Answers a <c>releaseSnapshot</c>: the app forgets the snapshot, and the memory it held; one already forgotten is no error.</summary>
        private JsonObject ReleaseSnapshot(JsonObject request)
        {
            long number = request.GetLong("snapshot", -1);
            CadSnapshot snapshot;

            lock (_snapshots)
            {
                if (_snapshots.TryGetValue(number, out snapshot))
                {
                    _snapshots.Remove(number);
                }
            }

            if (snapshot != null)
            {
                snapshot.Document.ReleaseSnapshot(snapshot);
            }

            ForgetClosedSnapshots();

            return new JsonObject();
        }
    }
}
