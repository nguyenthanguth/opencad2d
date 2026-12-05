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

        /// <summary>The maximized state set or cleared by a VPMAX or VPMIN edit record, kept per undo record.</summary>
        private sealed class MaximizedChange
        {
            internal MaximizedChange(CadSpace space, CadMaximizedViewport state)
            {
                Space = space;
                State = state;
            }

            internal CadSpace Space { get; }

            internal CadMaximizedViewport State { get; }
        }

        private ConditionalWeakTable<CadEditRecord, MaximizedChange> _maximizedRecords;

        private void RecordMaximized(CadEditRecord record, CadSpace space, CadMaximizedViewport state)
        {
            (_maximizedRecords ?? (_maximizedRecords = new ConditionalWeakTable<CadEditRecord, MaximizedChange>())).Add(
                record,
                new MaximizedChange(space, state)
            );
        }

        /// <summary>Resolves a space's maximized record at the current undo position, falling back to <see cref="CadSpace.Maximized"/> when undo is off or trimmed.</summary>
        private CadMaximizedViewport ResolveMaximized(CadSpace space)
        {
            if (space == null)
            {
                return null;
            }

            if (_maximizedRecords != null)
            {
                if (_groupDepth > 0 && !_groupFailed && _groupRecords != null)
                {
                    for (int k = _groupRecords.Count - 1; k >= 0; k--)
                    {
                        if (
                            _maximizedRecords.TryGetValue(_groupRecords[k], out MaximizedChange change)
                            && ReferenceEquals(change.Space, space)
                        )
                        {
                            return change.State;
                        }
                    }
                }

                for (int i = _position - 1; i >= 0; i--)
                {
                    IReadOnlyList<CadEditRecord> records = _steps[i].Records;

                    for (int k = records.Count - 1; k >= 0; k--)
                    {
                        if (
                            _maximizedRecords.TryGetValue(records[k], out MaximizedChange change)
                            && ReferenceEquals(change.Space, space)
                        )
                        {
                            space.Maximized = change.State;
                            return change.State;
                        }
                    }
                }

                // If a VPMAX/VPMIN record for this space exists only on the redo stack, VPMAX was undone.
                for (int i = _position; i < _steps.Count; i++)
                {
                    IReadOnlyList<CadEditRecord> records = _steps[i].Records;

                    for (int k = 0; k < records.Count; k++)
                    {
                        if (
                            _maximizedRecords.TryGetValue(records[k], out MaximizedChange change)
                            && ReferenceEquals(change.Space, space)
                        )
                        {
                            space.Maximized = null;
                            return null;
                        }
                    }
                }
            }

            return space.Maximized;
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
                return CadEditResult.Refuse("The layout shown has no viewport " + handle + " to maximize.");
            }

            if (
                window.IsEmpty
                || !Guard.IsFinite(window.MinX)
                || !Guard.IsFinite(window.MinY)
                || !Guard.IsFinite(window.MaxX)
                || !Guard.IsFinite(window.MaxY)
                || !Guard.IsFinite(window.Width)
                || !(window.Width > 0.0)
                || !Guard.IsFinite(window.Height)
                || !(window.Height > 0.0)
            )
            {
                return CadEditResult.Refuse("There is no area to maximize the viewport into.");
            }

            var state = new CadMaximizedViewport(viewport.Handle)
            {
                Center = viewport.CenterPoint,
                Width = viewport.Width,
                Height = viewport.Height,
                ViewCenter = viewport.ViewCenter,
                ViewHeight = viewport.ViewHeight,
                MaximizedCenter = new GeoPoint3(
                    (window.MinX + window.MaxX) / 2.0,
                    (window.MinY + window.MaxY) / 2.0,
                    viewport.CenterPoint.Z
                ),
                MaximizedWidth = window.Width,
                MaximizedHeight = window.Height,
            };
            double scale = viewport.Height / viewport.ViewHeight;
            GeoPoint2 underMiddle = CadViewports.ToModel(
                viewport,
                new GeoPoint2(state.MaximizedCenter.X, state.MaximizedCenter.Y)
            );
            GeoPoint2 viewCenter = CadViewports.ToView(viewport, underMiddle);
            double viewHeight = window.Height / scale;
            var maximizedRecord = new CadEditRecord(
                CadEditRecordKind.PropertyChanged,
                viewport.Handle,
                "Maximized",
                CadCommands.Values(state.Center.X, state.Center.Y, state.Width, state.Height),
                CadCommands.Values(
                    state.MaximizedCenter.X,
                    state.MaximizedCenter.Y,
                    state.MaximizedWidth,
                    state.MaximizedHeight
                )
            );
            RecordMaximized(maximizedRecord, space, state);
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
                    records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, other.Handle, "On", "Yes", "No"));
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

                space.Maximized = state;
            });

            if (!result.Succeeded)
            {
                space.Maximized = null;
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
            target.CenterPoint = state.Center;
            target.Width = state.Width;
            target.Height = state.Height;
            target.ViewCenter = state.ViewCenter;
            target.ViewHeight = state.ViewHeight;
            var turnedOn = new List<DxfViewport>();

            foreach (string handle in state.TurnedOff)
            {
                if (FindEntity(handle) is DxfViewport other && !other.IsErased && !other.On)
                {
                    other.On = true;
                    turnedOn.Add(other);
                }
            }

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

        /// <summary>Drops the display list, pick index and stale list of a space, so that they are made again from the entities.</summary>
        private void DropDisplay(CadSpace space)
        {
            _displays.Remove(space);
            _stale.Remove(space);
            _indexes.Remove(space);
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
                return CadEditResult.Refuse("No viewport is currently maximized.");
            }

            var minimizedRecord = new CadEditRecord(
                CadEditRecordKind.PropertyChanged,
                state.Handle,
                "Maximized",
                CadCommands.Values(
                    state.MaximizedCenter.X,
                    state.MaximizedCenter.Y,
                    state.MaximizedWidth,
                    state.MaximizedHeight
                ),
                CadCommands.Values(state.Center.X, state.Center.Y, state.Width, state.Height)
            );
            RecordMaximized(minimizedRecord, space, null);
            var records = new List<CadEditRecord> { minimizedRecord };

            foreach (string handle in state.TurnedOff)
            {
                if (FindEntity(handle) is DxfViewport other && !other.IsErased)
                {
                    records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "On", "No", "Yes"));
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

                space.Maximized = null;
            });

            if (!result.Succeeded)
            {
                space.Maximized = state;
            }

            return result;
        }
    }
}
