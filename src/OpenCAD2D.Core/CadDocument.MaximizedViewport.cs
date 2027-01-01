using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What a layout remembers of the viewport VPMAX maximized, so that VPMIN can put it and its neighbours back: the frame and
    /// view the viewport had, the frame it was given, and the viewports that were on and were turned off.
    /// </summary>
    internal sealed class CadMaximizedViewport
    {
        internal CadMaximizedViewport(string handle)
        {
            Handle = handle;
        }

        /// <summary>The handle of the viewport maximized.</summary>
        internal string Handle { get; }

        /// <summary>The centre of the viewport's frame on the sheet before it was maximized.</summary>
        internal GeoPoint3 Center { get; set; }

        /// <summary>The width of the frame before.</summary>
        internal double Width { get; set; }

        /// <summary>The height of the frame before.</summary>
        internal double Height { get; set; }

        /// <summary>The view's centre, as the viewport keeps it, before.</summary>
        internal GeoPoint2 ViewCenter { get; set; }

        /// <summary>The height of model space the viewport showed before.</summary>
        internal double ViewHeight { get; set; }

        /// <summary>The centre of the frame the viewport was given.</summary>
        internal GeoPoint3 MaximizedCenter { get; set; }

        /// <summary>The width of the frame the viewport was given.</summary>
        internal double MaximizedWidth { get; set; }

        /// <summary>The height of the frame the viewport was given.</summary>
        internal double MaximizedHeight { get; set; }

        /// <summary>The handles of the other viewports of the layout that were on and were turned off, in the order of the layout.</summary>
        internal List<string> TurnedOff { get; } = new List<string>();
    }

    /// <summary>
    /// A viewport of a layout maximized into a temporary model view, as AutoCAD 2021's VPMAX does it and VPMIN takes it back.
    /// </summary>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// Gets the handle of the viewport of the layout shown that VPMAX has maximized and VPMIN has not yet taken back; null
        /// where none is, and where an undo has taken the maximizing back.
        /// </summary>
        public string MaximizedViewportHandle => MaximizedOf(CurrentSpace)?.Handle;

        /// <summary>Gets whether a viewport of the layout shown is maximized (<see cref="MaximizedViewportHandle"/>).</summary>
        public bool IsViewportMaximized => MaximizedViewportHandle != null;

        /// <summary>
        /// The outline a viewport is shown through: its clip boundary's (<see cref="CadViewportClips.OutlineOf"/>), but null, the
        /// rectangle of its frame, while VPMAX has it maximized, as AutoCAD 2021 shows the whole area a clipped viewport is given.
        /// The display, the cursor, the snaps, the clicks and the grid all take the outline from here.
        /// </summary>
        internal DisplayClip2 ShownClipOutline(DxfViewport viewport)
        {
            DisplayClip2 outline = CadViewportClips.OutlineOf(viewport);
            return outline != null && IsMaximizedViewport(viewport.Handle) ? null : outline;
        }

        /// <summary>Gets whether a record is the VPMAX edit of a viewport's frame, not the VPMIN one that takes it back.</summary>
        internal bool IsMaximizing(CadEditRecord record)
        {
            lock (_maximizedCacheLock)
            {
                return _maximizedRecords != null
                    && _maximizedRecords.TryGetValue(record, out MaximizedChange change)
                    && change.After != null;
            }
        }

        /// <summary>
        /// Gets whether the view of a viewport is locked: its display is locked and VPMAX has not maximized it. AutoCAD 2021 lets
        /// the view of a locked viewport be panned and zoomed while it is maximized (the view it had comes back at VPMIN), so a
        /// locked viewport of 1:50 maximized takes ZOOM Extents in model space, with no switch to Paper space.
        /// </summary>
        internal bool IsViewLocked(DxfViewport viewport) => viewport.Locked && !IsMaximizedViewport(viewport.Handle);

        /// <summary>Gets whether the viewport of the handle is the one VPMAX has maximized in its layout and VPMIN has not yet taken back.</summary>
        internal bool IsMaximizedViewport(string handle) =>
            handle != null
            && AllSpaces.Any(s => string.Equals(MaximizedOf(s)?.Handle, handle, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// The handles of the other viewports of <paramref name="space"/> that VPMAX turned off while a viewport of that
        /// layout is maximized; null when no viewport of the space is currently maximized.
        /// </summary>
        internal IReadOnlyList<string> MaximizedTurnedOff(DxfBlockTableRecord space)
        {
            if (space == null)
            {
                return null;
            }

            foreach (CadSpace candidate in Spaces)
            {
                if (ReferenceEquals(candidate.Block, space))
                {
                    return MaximizedOf(candidate)?.TurnedOff;
                }
            }

            return null;
        }

        /// <summary>The maximized state before and after a VPMAX or VPMIN edit record, kept per undo record.</summary>
        private sealed class MaximizedChange
        {
            internal MaximizedChange(string spaceKey, CadMaximizedViewport before, CadMaximizedViewport after)
            {
                SpaceKey = spaceKey;
                Before = before;
                After = after;
            }

            internal string SpaceKey { get; }

            internal CadMaximizedViewport Before { get; }

            internal CadMaximizedViewport After { get; }
        }

        private readonly object _maximizedCacheLock = new object();
        private ConditionalWeakTable<CadEditRecord, MaximizedChange> _maximizedRecords;
        private ConditionalWeakTable<CadUndoStep, List<MaximizedChange>> _maximizedSteps;
        private Dictionary<string, CadMaximizedViewport> _resolvedMaximized;
        private bool _hasPendingGroupMaximized;
        private int _maximizedChangeCount;
        private int _cachePosition = -1;
        private int _cacheStepCount = -1;
        private CadUndoStep _cacheCurrentStep;
        private int _cacheCurrentStepRecordCount;
        private CadUndoStep _cacheFirstRedoStep;
        private int _cacheGroupDepth;
        private bool _cacheGroupFailed;
        private int _cacheGroupRecordCount;
        private int _cacheMaximizedChangeCount = -1;

        /// <summary>Stable key for a paper space that survives layout renames and delete+undo reloads.</summary>
        private static string MaximizedSpaceKey(CadSpace space)
        {
            if (space == null || space.IsModel)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(space.Layout?.Handle))
            {
                return space.Layout.Handle;
            }

            return !string.IsNullOrEmpty(space.Block?.Handle) ? space.Block.Handle : space.Name;
        }

        private void RecordMaximized(
            CadEditRecord record,
            CadSpace space,
            CadMaximizedViewport before,
            CadMaximizedViewport after
        )
        {
            string spaceKey = MaximizedSpaceKey(space);

            if (spaceKey == null)
            {
                return;
            }

            lock (_maximizedCacheLock)
            {
                (
                    _maximizedRecords
                    ?? (_maximizedRecords = new ConditionalWeakTable<CadEditRecord, MaximizedChange>())
                ).Add(record, new MaximizedChange(spaceKey, before, after));
            }
        }

        private void OnMaximizedStepApplied()
        {
            lock (_maximizedCacheLock)
            {
                _maximizedChangeCount++;

                if (_groupDepth > 0)
                {
                    _hasPendingGroupMaximized = true;
                }
                else if (_position > 0 && _position <= _steps.Count)
                {
                    IndexStepMaximized(_steps[_position - 1]);
                }

                // Invalidate snapshot so the next query updates the cache cleanly.
                _cachePosition = -1;
            }
        }

        private List<MaximizedChange> IndexStepMaximized(CadUndoStep step)
        {
            if (step == null || _maximizedRecords == null)
            {
                return null;
            }

            List<MaximizedChange> found = null;
            IReadOnlyList<CadEditRecord> records = step.Records;

            for (int k = 0; k < records.Count; k++)
            {
                if (_maximizedRecords.TryGetValue(records[k], out MaximizedChange change))
                {
                    (found ?? (found = new List<MaximizedChange>())).Add(change);
                }
            }

            if (_maximizedSteps == null)
            {
                _maximizedSteps = new ConditionalWeakTable<CadUndoStep, List<MaximizedChange>>();
            }
            else
            {
                _maximizedSteps.Remove(step);
            }

            if (found != null)
            {
                _maximizedSteps.Add(step, found);
            }

            return found;
        }

        private bool HasMaximizedInCurrentGroup()
        {
            if (_groupDepth <= 0 || _groupFailed || _groupRecords == null || _maximizedRecords == null)
            {
                return false;
            }

            for (int k = 0; k < _groupRecords.Count; k++)
            {
                if (_maximizedRecords.TryGetValue(_groupRecords[k], out _))
                {
                    return true;
                }
            }

            return false;
        }

        private void FlushPendingGroupMaximized()
        {
            if (!_hasPendingGroupMaximized)
            {
                return;
            }

            for (int i = 0; i < _steps.Count; i++)
            {
                CadUndoStep step = _steps[i];

                if (_maximizedSteps == null || !_maximizedSteps.TryGetValue(step, out _))
                {
                    IndexStepMaximized(step);
                }
            }

            // Keep the flag set only while the currently open group itself holds an uncommitted VPMAX/VPMIN record.
            _hasPendingGroupMaximized = HasMaximizedInCurrentGroup();
        }

        /// <summary>
        /// Resolves a space's maximized record at the current undo position using a snapshot cache and per-step index,
        /// avoiding walking the undo history on queries.
        /// </summary>
        private CadMaximizedViewport ResolveMaximized(CadSpace space)
        {
            string spaceKey = MaximizedSpaceKey(space);

            if (spaceKey == null)
            {
                return null;
            }

            lock (_maximizedCacheLock)
            {
                if (_maximizedRecords == null)
                {
                    return null;
                }

                int pos = _position;
                int count = _steps.Count;
                CadUndoStep curStep = pos > 0 && pos <= count ? _steps[pos - 1] : null;
                int curStepRecs = curStep != null ? curStep.Records.Count : 0;
                CadUndoStep redoStep = pos >= 0 && pos < count ? _steps[pos] : null;
                int gDepth = _groupDepth;
                bool gFailed = _groupFailed;
                int gRecs = gDepth > 0 && !gFailed && _groupRecords != null ? _groupRecords.Count : 0;

                // O(1) cache hit when undo position, active steps, group state and VPMAX/VPMIN count are unchanged.
                if (
                    _resolvedMaximized != null
                    && pos == _cachePosition
                    && count == _cacheStepCount
                    && ReferenceEquals(curStep, _cacheCurrentStep)
                    && curStepRecs == _cacheCurrentStepRecordCount
                    && ReferenceEquals(redoStep, _cacheFirstRedoStep)
                    && gDepth == _cacheGroupDepth
                    && gFailed == _cacheGroupFailed
                    && gRecs == _cacheGroupRecordCount
                    && _maximizedChangeCount == _cacheMaximizedChangeCount
                )
                {
                    return _resolvedMaximized.TryGetValue(spaceKey, out CadMaximizedViewport cached) ? cached : null;
                }

                if (_hasPendingGroupMaximized)
                {
                    FlushPendingGroupMaximized();
                }

                bool updatedIncrementally = false;

                // O(1) incremental step forward (one edit or redo) or backward (one undo) outside a group.
                if (
                    _resolvedMaximized != null
                    && _cachePosition >= 0
                    && gDepth == 0
                    && _cacheGroupDepth == 0
                    && _maximizedChangeCount == _cacheMaximizedChangeCount
                    && count > 0
                )
                {
                    if (
                        pos == _cachePosition + 1
                        && (_cachePosition == 0 || ReferenceEquals(_steps[_cachePosition - 1], _cacheCurrentStep))
                    )
                    {
                        if (
                            _maximizedSteps != null
                            && curStep != null
                            && _maximizedSteps.TryGetValue(curStep, out List<MaximizedChange> changes)
                        )
                        {
                            for (int k = 0; k < changes.Count; k++)
                            {
                                _resolvedMaximized[changes[k].SpaceKey] = changes[k].After;
                            }
                        }

                        updatedIncrementally = true;
                    }
                    else if (pos == _cachePosition - 1 && ReferenceEquals(redoStep, _cacheCurrentStep))
                    {
                        if (
                            _maximizedSteps != null
                            && redoStep != null
                            && _maximizedSteps.TryGetValue(redoStep, out List<MaximizedChange> changes)
                        )
                        {
                            for (int k = changes.Count - 1; k >= 0; k--)
                            {
                                _resolvedMaximized[changes[k].SpaceKey] = changes[k].Before;
                            }
                        }

                        updatedIncrementally = true;
                    }
                    else if (
                        pos == _cachePosition
                        && ReferenceEquals(curStep, _cacheCurrentStep)
                        && curStepRecs > _cacheCurrentStepRecordCount
                    )
                    {
                        List<MaximizedChange> changes = IndexStepMaximized(curStep);

                        if (changes != null)
                        {
                            for (int k = 0; k < changes.Count; k++)
                            {
                                _resolvedMaximized[changes[k].SpaceKey] = changes[k].After;
                            }
                        }

                        updatedIncrementally = true;
                    }
                }

                if (!updatedIncrementally)
                {
                    if (_resolvedMaximized == null)
                    {
                        _resolvedMaximized = new Dictionary<string, CadMaximizedViewport>(
                            StringComparer.OrdinalIgnoreCase
                        );
                    }
                    else
                    {
                        _resolvedMaximized.Clear();
                    }

                    if (_maximizedSteps != null)
                    {
                        for (int i = 0; i < pos && i < count; i++)
                        {
                            if (_maximizedSteps.TryGetValue(_steps[i], out List<MaximizedChange> changes))
                            {
                                for (int k = 0; k < changes.Count; k++)
                                {
                                    _resolvedMaximized[changes[k].SpaceKey] = changes[k].After;
                                }
                            }
                        }

                        // For any space whose only remaining VPMAX/VPMIN step sits on the redo stack (for example
                        // after VPMAX was undone or trimmed from history), the first redo change's Before state holds
                        // the exact state at _position.
                        for (int i = pos; i < count; i++)
                        {
                            if (_maximizedSteps.TryGetValue(_steps[i], out List<MaximizedChange> changes))
                            {
                                for (int k = 0; k < changes.Count; k++)
                                {
                                    if (!_resolvedMaximized.ContainsKey(changes[k].SpaceKey))
                                    {
                                        _resolvedMaximized[changes[k].SpaceKey] = changes[k].Before;
                                    }
                                }
                            }
                        }
                    }

                    if (gRecs > 0)
                    {
                        for (int k = 0; k < gRecs; k++)
                        {
                            if (_maximizedRecords.TryGetValue(_groupRecords[k], out MaximizedChange change))
                            {
                                _resolvedMaximized[change.SpaceKey] = change.After;
                            }
                        }
                    }
                }

                _cachePosition = pos;
                _cacheStepCount = count;
                _cacheCurrentStep = curStep;
                _cacheCurrentStepRecordCount = curStepRecs;
                _cacheFirstRedoStep = redoStep;
                _cacheGroupDepth = gDepth;
                _cacheGroupFailed = gFailed;
                _cacheGroupRecordCount = gRecs;
                _cacheMaximizedChangeCount = _maximizedChangeCount;

                return _resolvedMaximized.TryGetValue(spaceKey, out CadMaximizedViewport resolved) ? resolved : null;
            }
        }

        /// <summary>What a space remembers of its maximized viewport, null where there is none or the viewport no longer stands as it was left.</summary>
        private CadMaximizedViewport MaximizedOf(CadSpace space)
        {
            CadMaximizedViewport state = ResolveMaximized(space);

            if (state == null || !(FindEntity(state.Handle) is DxfViewport viewport) || viewport.IsErased)
            {
                return null;
            }

            Tolerance tolerance = Tolerance.Default;
            GeoPoint3 centre = viewport.CenterPoint;
            return
                Math.Abs(centre.X - state.MaximizedCenter.X) <= tolerance.EqualPoint
                && Math.Abs(centre.Y - state.MaximizedCenter.Y) <= tolerance.EqualPoint
                && Math.Abs(viewport.Width - state.MaximizedWidth) <= tolerance.EqualPoint
                && Math.Abs(viewport.Height - state.MaximizedHeight) <= tolerance.EqualPoint
                ? state
                : null;
        }

        /// <summary>
        /// Maximizes a viewport of the layout shown, as VPMAX: its frame made the box given and its view moved so that it shows
        /// the part of model space it showed under the middle of that box at the scale it had, the other viewports of the layout
        /// that are on turned off, and the viewport worked through. A box 1 000 wide and 600 high over a viewport 100 by 60 at
        /// 1:20 gives a frame of 1 000 by 600 showing model space at 1:20, 20 000 by 12 000 of it. One undo step.
        /// </summary>
        /// <param name="handle">The handle of the viewport.</param>
        /// <param name="window">The box of the sheet the viewport is given, the sheet's own area the canvas shows less a margin.</param>
        /// <returns>What came of it; refused for a viewport that cannot be worked through or a box of no size.</returns>
        internal CadEditResult MaximizeViewport(string handle, DisplayBox window)
        {
            CadSpace space = CurrentSpace;
            DxfViewport viewport = WorkedThrough(space, handle);

            if (viewport == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.document.the-layout-shown-has-no-viewport", handle));
            }

            if (
                !window.IsFinite
                || !Guard.IsFinite(window.Width)
                || !(window.Width > 0.0)
                || !Guard.IsFinite(window.Height)
                || !(window.Height > 0.0)
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.there-is-no-area-to-maximize"));
            }

            double scale = viewport.Height / viewport.ViewHeight;
            double viewHeight = Guard.IsFinite(scale) && scale > 0.0 ? window.Height / scale : double.NaN;
            var maximizedCenter = new GeoPoint3(window.MidX, window.MidY, viewport.CenterPoint.Z);
            GeoPoint2 underMiddle = CadViewports.ToModel(viewport, new GeoPoint2(maximizedCenter.X, maximizedCenter.Y));
            GeoPoint2 viewCenter = CadViewports.ToView(viewport, underMiddle);

            if (
                !Guard.IsFinite(viewHeight)
                || !(viewHeight > 0.0)
                || !Guard.IsFinite(viewCenter.X)
                || !Guard.IsFinite(viewCenter.Y)
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.there-is-no-area-to-maximize"));
            }

            var state = new CadMaximizedViewport(viewport.Handle)
            {
                Center = viewport.CenterPoint,
                Width = viewport.Width,
                Height = viewport.Height,
                ViewCenter = viewport.ViewCenter,
                ViewHeight = viewport.ViewHeight,
                MaximizedCenter = maximizedCenter,
                MaximizedWidth = window.Width,
                MaximizedHeight = window.Height,
            };
            CadMaximizedViewport previous = MaximizedOf(space);
            var maximizedRecord = new CadEditRecord(
                CadEditRecordKind.PropertyChanged,
                viewport.Handle,
                "Maximized", // not translated: what an edit record names, which plugins read
                CadCommands.Values(state.Center.X, state.Center.Y, state.Width, state.Height),
                CadCommands.Values(
                    state.MaximizedCenter.X,
                    state.MaximizedCenter.Y,
                    state.MaximizedWidth,
                    state.MaximizedHeight
                )
            );
            RecordMaximized(maximizedRecord, space, previous, state);
            var records = new List<CadEditRecord> { maximizedRecord };

            foreach (DxfEntity entity in space.Block)
            {
                if (
                    entity is DxfViewport other
                    && !other.IsErased
                    && other.Number > 1
                    && !ReferenceEquals(other, viewport)
                )
                {
                    state.TurnedOff.Add(other.Handle);
                    records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, other.Handle, "On", "Yes", "No")); // not translated: what an edit record names, which plugins read
                }
            }

            CadEditResult result = ApplyEdit("VPMAX", records, s =>
            {
                var target = (DxfViewport)s.Document.FindEntity(state.Handle);
                target.CenterPoint = state.MaximizedCenter;
                target.Width = state.MaximizedWidth;
                target.Height = state.MaximizedHeight;
                target.ViewCenter = viewCenter;
                target.ViewHeight = viewHeight;

                foreach (string off in state.TurnedOff)
                {
                    ((DxfViewport)s.Document.FindEntity(off)).On = false;
                }
            });

            if (result.Succeeded)
            {
                OnMaximizedStepApplied();
            }

            return result;
        }

        /// <summary>Gets whether any layout has a viewport maximized that VPMIN has not taken back.</summary>
        internal bool HasMaximizedLayout => AllSpaces.Any(s => MaximizedOf(s) != null);

        /// <summary>How many outputs hold the layouts minimized now; the layouts are maximized again when the last lets go.</summary>
        private int _minimizedHolds;

        /// <summary>Guards the hold count and what the first and the last hold do, which a publish on a worker thread reaches too.</summary>
        private readonly object _minimizedLock = new object();

        /// <summary>The ways back from the viewports <see cref="MinimizedForOutput"/> put as they were before VPMAX.</summary>
        private readonly List<Action> _maximizedAgain = new List<Action>();

        /// <summary>
        /// Puts every layout that VPMAX has maximized as it stands once VPMIN takes the maximizing back, for a file or a plot to
        /// be written from: each maximized viewport has its frame and view of before and the viewports VPMAX turned off are on,
        /// as AutoCAD's VPMAX is a temporary view and its saved drawing and its plot show the layout as it was. Nothing is
        /// recorded, no undo step is made and <see cref="Changed"/> is not raised; disposing the hold, the last of those open,
        /// maximizes the layouts again as they were, VPMIN still taking them back. The display lists of the layouts are made
        /// again for the output and once more after it. A layout with no viewport maximized is not touched.
        /// </summary>
        /// <returns>The hold, to dispose when the output is written.</returns>
        internal IDisposable MinimizedForOutput()
        {
            lock (_minimizedLock)
            {
                if (_minimizedHolds == 0)
                {
                    try
                    {
                        foreach (CadSpace space in AllSpaces)
                        {
                            CadMaximizedViewport state = MaximizedOf(space);

                            if (state != null)
                            {
                                MinimizeRaw(space, state);
                            }
                        }
                    }
                    catch
                    {
                        RestoreMaximizedRaw();
                        throw;
                    }
                }

                _minimizedHolds++;
            }

            return new MinimizedHold(this);
        }

        /// <summary>Puts the viewport and its neighbours of a maximized layout as VPMIN does and keeps the way to put them back.</summary>
        private void MinimizeRaw(CadSpace space, CadMaximizedViewport state)
        {
            var target = (DxfViewport)FindEntity(state.Handle);
            GeoPoint3 center = target.CenterPoint;
            double width = target.Width;
            double height = target.Height;
            GeoPoint2 viewCenter = target.ViewCenter;
            double viewHeight = target.ViewHeight;
            List<DxfViewport> turnedOn = PutAsBeforeMaximized(target, state, FindEntity);
            _maximizedAgain.Add(() =>
            {
                target.CenterPoint = center;
                target.Width = width;
                target.Height = height;
                target.ViewCenter = viewCenter;
                target.ViewHeight = viewHeight;

                foreach (DxfViewport other in turnedOn)
                {
                    other.On = false;
                }

                DropDisplay(space);
            });
            DropDisplay(space);
        }

        /// <summary>Gives a maximized viewport its frame and view of before and turns on those VPMAX turned off, which are returned.</summary>
        private static List<DxfViewport> PutAsBeforeMaximized(
            DxfViewport target,
            CadMaximizedViewport state,
            Func<string, DxfEntity> find
        )
        {
            target.CenterPoint = state.Center;
            target.Width = state.Width;
            target.Height = state.Height;
            target.ViewCenter = state.ViewCenter;
            target.ViewHeight = state.ViewHeight;
            var turnedOn = new List<DxfViewport>();

            foreach (string handle in state.TurnedOff)
            {
                if (find(handle) is DxfViewport other && !other.IsErased && !other.On)
                {
                    other.On = true;
                    turnedOn.Add(other);
                }
            }

            return turnedOn;
        }

        /// <summary>Puts the maximized layouts of a copy of the drawing as they were before VPMAX, the drawing shown left alone.</summary>
        private void MinimizeCopy(DxfDatabase copy)
        {
            List<DxfViewport> viewports = null;

            foreach (CadSpace space in AllSpaces)
            {
                CadMaximizedViewport state = MaximizedOf(space);

                if (state == null)
                {
                    continue;
                }

                viewports = viewports
                    ?? copy.Layouts.Where(l => l.BlockTableRecord != null)
                        .SelectMany(l => l.BlockTableRecord.OfType<DxfViewport>())
                        .ToList();
                DxfViewport Find(string handle) =>
                    viewports.FirstOrDefault(v => string.Equals(v.Handle, handle, StringComparison.OrdinalIgnoreCase));
                DxfViewport target = Find(state.Handle);

                if (target != null)
                {
                    PutAsBeforeMaximized(target, state, Find);
                }
            }
        }

        /// <summary>Drops the display list, pick index and stale list of a space, so that they are made again from the entities.</summary>
        private void DropDisplay(CadSpace space)
        {
            _displays.Remove(space);
            ForgetEarlierDisplays(space);
            _stale.Remove(space);
            _indexes.Remove(space);
            ForgetPreviewDisplay();
        }

        /// <summary>Lets go of one <see cref="MinimizedForOutput"/>; the last maximizes the layouts again.</summary>
        private void MaximizeAgain()
        {
            lock (_minimizedLock)
            {
                if (_minimizedHolds <= 0)
                {
                    return;
                }

                if (--_minimizedHolds > 0)
                {
                    return;
                }

                RestoreMaximizedRaw();
            }
        }

        private void RestoreMaximizedRaw()
        {
            for (int i = _maximizedAgain.Count - 1; i >= 0; i--)
            {
                _maximizedAgain[i]();
            }

            _maximizedAgain.Clear();
        }

        /// <summary>One hold of the layouts minimized for an output; disposed once.</summary>
        private sealed class MinimizedHold : IDisposable
        {
            private CadDocument _document;

            internal MinimizedHold(CadDocument document)
            {
                _document = document;
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _document, null)?.MaximizeAgain();
            }
        }

        /// <summary>
        /// Takes the maximizing of the layout shown back, as VPMIN: the viewport's frame and view as they were before VPMAX, what
        /// was done to the view while it was maximized (a zoom, a pan) given up, the viewports VPMAX turned off turned on again,
        /// and the paper worked on. One undo step.
        /// </summary>
        /// <returns>What came of it; refused where no viewport is maximized.</returns>
        internal CadEditResult MinimizeViewport()
        {
            CadSpace space = CurrentSpace;
            CadMaximizedViewport state = MaximizedOf(space);

            if (state == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.no-viewport-is-currently-maximized"));
            }

            var minimizedRecord = new CadEditRecord(
                CadEditRecordKind.PropertyChanged,
                state.Handle,
                "Maximized", // not translated: what an edit record names, which plugins read
                CadCommands.Values(
                    state.MaximizedCenter.X,
                    state.MaximizedCenter.Y,
                    state.MaximizedWidth,
                    state.MaximizedHeight
                ),
                CadCommands.Values(state.Center.X, state.Center.Y, state.Width, state.Height)
            );
            RecordMaximized(minimizedRecord, space, state, null);
            var records = new List<CadEditRecord> { minimizedRecord };

            foreach (string handle in state.TurnedOff)
            {
                if (FindEntity(handle) is DxfViewport other && !other.IsErased)
                {
                    records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "On", "No", "Yes")); // not translated: what an edit record names, which plugins read
                }
            }

            CadEditResult result = ApplyEdit("VPMIN", records, s =>
            {
                var target = (DxfViewport)s.Document.FindEntity(state.Handle);
                target.CenterPoint = state.Center;
                target.Width = state.Width;
                target.Height = state.Height;
                target.ViewCenter = state.ViewCenter;
                target.ViewHeight = state.ViewHeight;

                foreach (string handle in state.TurnedOff)
                {
                    if (s.Document.FindEntity(handle) is DxfViewport other && !other.IsErased)
                    {
                        other.On = true;
                    }
                }
            });

            if (result.Succeeded)
            {
                OnMaximizedStepApplied();
            }

            return result;
        }
    }
}
