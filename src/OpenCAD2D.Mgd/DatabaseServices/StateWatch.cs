using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;

namespace OpenCAD2D.DatabaseServices
{
    // Where the events of LayoutManager and LayerStateManager come from (M29). OpenCAD2D.Core tells what every writer does
    // to a layout or a state, in the middle of the edit: what is about to be done is raised there, what was done once the
    // step is in the drawing, and as aborted where the step is taken back first.
    internal static class StateWatch
    {
        // The drawings shown that are watched, held weakly: a drawing closed goes.
        private static readonly List<WeakReference<Database>> Watched = new List<WeakReference<Database>>();

        private static bool _hooked;
        private static bool _all;

        // The drawing a tool's own call writes on this thread, which raises what is about to be done itself.
        [ThreadStatic]
        private static Database _acting;

        private static void Hook()
        {
            lock (Watched)
            {
                if (!_hooked)
                {
                    _hooked = true;
                    CadNotices.Told += (s, e) => Told(e);
                }
            }
        }

        // Every drawing shown, and those opened from now on: AutoCAD's layout events are of one manager for them all.
        internal static void All()
        {
            Hook();

            if (!_all)
            {
                _all = true;
                Application.DocumentManager.DocumentCreated += (s, e) => Watch(e.Document.Database);
            }

            Watch(HostApplicationServices.WorkingDatabase);

            foreach (Document document in Application.DocumentManager)
            {
                Watch(document.Database);
            }
        }

        internal static void Watch(Database database)
        {
            Hook();

            if (database == null || !database.IsShown || database.StatesWatched)
            {
                return;
            }

            database.StatesWatched = true;

            lock (Watched)
            {
                Watched.RemoveAll(w => !w.TryGetTarget(out _));
                Watched.Add(new WeakReference<Database>(database));
            }

            database.WatchStates();
        }

        // Makes a tool's change of the layouts or the states, and raises what it did.
        internal static void Act(Database database, Action write)
        {
            Hook();
            Database outer = _acting;
            _acting = database;

            try
            {
                write();
            }
            finally
            {
                _acting = outer;
            }

            database.FlushStates(false);
        }

        private static Database Of(DxfDatabase drawing)
        {
            if (_acting != null && ReferenceEquals(_acting.Current, drawing))
            {
                return _acting;
            }

            lock (Watched)
            {
                return Watched
                    .Select(w => w.TryGetTarget(out Database database) ? database : null)
                    .FirstOrDefault(d => d != null && ReferenceEquals(d.Current, drawing));
            }
        }

        private static void Told(CadNoticeEventArgs e)
        {
            Database database = Of(e.Database);

            if (database == null)
            {
                return;
            }

            bool before =
                e.Kind == CadNotice.LayoutToBeRenamed
                || e.Kind == CadNotice.LayoutToBeCopied
                || e.Kind == CadNotice.LayoutToBeRemoved
                || e.Kind == CadNotice.StateToBeRenamed
                || e.Kind == CadNotice.StateToBeRestored
                || e.Kind == CadNotice.StateToBeDeleted;

            if (!before)
            {
                database.QueueState(e);
            }
            else if (!ReferenceEquals(database, _acting))
            {
                database.RaiseState(e, false);
            }
        }
    }

    public sealed partial class Database
    {
        private LayerStateEvents _states;
        private List<CadNoticeEventArgs> _queuedStates;
        private string _shownLayout;

        internal LayerStateEvents States => _states ??= new LayerStateEvents();

        internal bool StatesWatched { get; set; }

        internal void WatchStates()
        {
            _shownLayout = new LayoutManager(this).CurrentLayout;
            _document.StepTold += kind =>
            {
                TellSwitched();
                FlushStates(kind == CadChangeKind.Rollback);
            };
        }

        // Raises LayoutSwitched where another space is shown than at the last look.
        internal void TellSwitched()
        {
            var layouts = new LayoutManager(this);
            string name = layouts.CurrentLayout;

            if (string.Equals(name, _shownLayout, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _shownLayout = name;

            if (layouts.GetLayoutId(name) is ObjectId id && !id.IsNull && Find(id.Number) is DxfLayout layout)
            {
                ObjectId block = IdOf(layout.BlockTableRecord);
                Tell(() => LayoutManager.Switched(this, block, name));
            }
        }

        internal void QueueState(CadNoticeEventArgs e) => (_queuedStates ??= new List<CadNoticeEventArgs>()).Add(e);

        internal void FlushStates(bool aborted)
        {
            List<CadNoticeEventArgs> queued = _queuedStates;
            _queuedStates = null;

            foreach (CadNoticeEventArgs e in queued ?? new List<CadNoticeEventArgs>())
            {
                RaiseState(e, aborted);
            }
        }

        internal void RaiseState(CadNoticeEventArgs e, bool aborted) =>
            Tell(() =>
            {
                if (e.Kind < CadNotice.StateCreated)
                {
                    LayoutManager.Tell(e.Kind, new LayoutManager(this), e, aborted);
                }
                else
                {
                    LayerStateManager.Tell(e.Kind, new LayerStateManager(this), e, aborted);
                }
            });
    }
}
