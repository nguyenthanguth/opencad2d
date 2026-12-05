using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What ZOOM, PAN and REGEN do to a view, in the pieces the commands and <see cref="CadEditor"/> both call: the extents of
    /// a space, the box of some objects, the move of a view or of the view of a viewport, and the REGEN itself. The commands
    /// keep their prompts and the editor its checks; the arithmetic is here once, so that a zoom made through the editor shows
    /// what the typed one shows.
    /// </summary>
    internal static class CadZoom
    {
        /// <summary>Default pixel width of a headless console view, matching AutoCAD 2021's console SCREENSIZE.</summary>
        internal const double ConsoleWidth = 942.0;

        /// <summary>Default pixel height of a headless console view, matching AutoCAD 2021's console SCREENSIZE.</summary>
        internal const double ConsoleHeight = 534.0;

        /// <summary>
        /// Margin multiplier AutoCAD 2021 applies to a layout's full sheet size on first view (measured in
        /// <c>accoreconsole.exe</c>: 8.5 × 1.058 = 8.993 on Letter landscape, 11.0 × 1.058 = 11.638 on Letter portrait,
        /// 210 × 1.058 = 222.18 on ISO A4 landscape, 297.011 × 1.058 = 314.237 on ISO A3 landscape, 419.989 × 1.058 =
        /// 444.348 on ISO A3 portrait, and width-limited wide sheets scaled by the same 1.058 factor).
        /// </summary>
        internal const double LayoutSheetFitFactor = 1.058;

        // Synthesized default sheets AutoCAD 2021 applies when an unconfigured layout (PlotPaperSize = 0x0) is first
        // opened: Letter landscape 11 x 8.5 in with 0.25 in margins ($MEASUREMENT = 0) and ISO A4 landscape 297 x 210 mm
        // with 20 mm side and 7.5 mm top/bottom margins ($MEASUREMENT = 1).
        private static readonly DisplayBox DefaultImperialSheet = new DisplayBox(-0.25, -0.25, 10.75, 8.25);
        private static readonly DisplayBox DefaultMetricSheet = new DisplayBox(-20.0, -7.5, 277.0, 202.5);

        /// <summary>Whether a saved tiled viewport carries a finite centre and positive height that a view can start from.</summary>
        internal static bool HasValidTile(CadTiledViewport tile) =>
            tile != null
            && tile.Height > 0.0
            && Guard.IsFinite(tile.Height)
            && Guard.IsFinite(tile.Center.X)
            && Guard.IsFinite(tile.Center.Y);

        /// <summary>
        /// Fits a newly created view of <paramref name="space"/> in one place for both the window and headless sessions:
        /// model space outside the Block Editor starts from the drawing's saved <c>*Active</c> tile when valid (in the
        /// window only when tiled, else extents; headless falling back to 10 units high about the origin); a paper-space
        /// layout uses <see cref="FitLayoutInitialView"/> (restoring a saved viewport 1 when valid or fitting
        /// <see cref="CadSpace.PaperBounds"/>, order-independent of entities drawn later) in both headless sessions and
        /// the window; a Block Editor space fits its extents (falling back to 10 units high about the origin headless when
        /// empty) rather than reading model space's <c>*Active</c> tile. Returns the saved model tile applied, or null.
        /// </summary>
        internal static CadTiledViewport FitInitialView(
            CadDocument document,
            CadSpace space,
            CadView view,
            bool headless
        )
        {
            if (space == document.ModelSpace && !space.IsBlockEditor)
            {
                CadTiledViewports tiles = document.TiledViewports;
                CadTiledViewport current = tiles?.Current;

                if (HasValidTile(current) && (headless || tiles.IsTiled))
                {
                    view.ZoomToHeight(current.Center.X, current.Center.Y, current.Height);
                    return current;
                }

                if (headless)
                {
                    view.ZoomToHeight(0.0, 0.0, 10.0);
                }
                else
                {
                    view.ZoomTo(Extents(document, space));
                }

                return null;
            }

            if (!space.IsModel)
            {
                FitLayoutInitialView(space, view);
                return null;
            }

            DisplayBox extents = Extents(document, space);

            if (headless && extents.IsEmpty)
            {
                view.ZoomToHeight(0.0, 0.0, 10.0);
            }
            else
            {
                view.ZoomTo(extents);
            }

            return null;
        }

        /// <summary>
        /// Fits a paper-space layout's initial view in one place for both headless sessions and the window: restores the
        /// paper-space viewport 1 that was already present when the layout was opened or created, else fits the layout's
        /// full paper sheet (its configured <see cref="CadSpace.PaperBounds"/>, or AutoCAD 2021's synthesized default
        /// sheet for <c>$MEASUREMENT</c> when <see cref="DxfPlotSettings.PlotPaperSize"/> is unset) with
        /// <see cref="LayoutSheetFitFactor"/> (1.058) against <paramref name="view"/>'s aspect ratio (falling back to 10
        /// units high about the origin when empty).
        /// </summary>
        internal static void FitLayoutInitialView(CadSpace space, CadView view)
        {
            if (
                space.HadSavedSheetView
                && CadCommands.TrySavedLayoutView(space, out GeoPoint2 center, out double height, out _)
            )
            {
                view.ZoomToHeight(center.X, center.Y, height);
                return;
            }

            DisplayBox sheet = InitialLayoutSheet(space);

            if (!sheet.IsEmpty && sheet.Width > 0.0 && sheet.Height > 0.0)
            {
                double aspect = view.Width / view.Height;
                double fitHeight = Math.Max(sheet.Height, sheet.Width / aspect) * LayoutSheetFitFactor;
                view.ZoomToHeight((sheet.MinX + sheet.MaxX) / 2.0, (sheet.MinY + sheet.MaxY) / 2.0, fitHeight);
            }
            else
            {
                view.ZoomToHeight(0.0, 0.0, 10.0);
            }
        }

        private static DisplayBox InitialLayoutSheet(CadSpace space)
        {
            DxfLayout layout = space.Layout;

            if (layout != null)
            {
                GeoPoint2 size = layout.PlotPaperSize;

                if (size.X > 0.0 && size.Y > 0.0 && Guard.IsFinite(size.X) && Guard.IsFinite(size.Y))
                {
                    return space.PaperBounds;
                }

                DxfDatabase database = layout.Item?.File?.Database ?? space.Block?.Item?.File?.Database;
                bool metric =
                    database?.GetHeader("$MEASUREMENT") != null && database.Measurement == DxfMeasurementValue.Metric;
                return metric ? DefaultMetricSheet : DefaultImperialSheet;
            }

            return space.PaperBounds;
        }

        /// <summary>
        /// Applies a named view waiting in <see cref="CadSpace.PendingView"/> (from a cross-space <c>-VIEW Restore</c>) to
        /// <paramref name="view"/> once, clears it, and records the move on <paramref name="document"/> so it joins the
        /// restore's undo step and pushes <paramref name="space"/>'s previous view onto its <c>ZOOM Previous</c> list;
        /// returns true when applied.
        /// </summary>
        internal static bool ApplyPendingView(
            CadDocument document,
            CadSpace space,
            CadView view,
            string commandName = null
        )
        {
            if (space?.PendingView == null)
            {
                return false;
            }

            DisplayBox before = view.VisibleBox;
            view.ZoomTo(space.PendingView.Value, 0.0);
            space.PendingView = null;

            if (document != null)
            {
                document.RecordSpaceView(space, view, before, commandName ?? "-VIEW", false);
            }

            return true;
        }

        /// <summary>What a space draws and, in a layout, its sheet, as a double click of the middle button shows them: what ZOOM Extents fits.</summary>
        internal static DisplayBox Extents(CadDocument document, CadSpace shown) =>
            CadBlockAuthoring.WithGlyphs(document, shown, document.GetDisplay(shown).Bounds.Union(shown.PaperBounds));

        /// <summary>What model space draws: what ZOOM Extents fits through a viewport.</summary>
        internal static DisplayBox ModelExtents(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).Bounds;

        /// <summary>The box of the objects as the space draws them, the box <see cref="DisplayBox.Empty"/> where none of them is drawn in it.</summary>
        internal static DisplayBox ObjectsBox(CadDocument document, CadSpace shown, IEnumerable<string> handles)
        {
            PickIndex index = document.GetPickIndex(shown);
            DisplayBox box = DisplayBox.Empty;

            foreach (string handle in handles)
            {
                foreach (int i in index.IndicesOf(handle))
                {
                    box = box.Union(index.List.Items[i].Bounds);
                }

                box = box.Union(index.List.HiddenBoundsOf(handle));
            }

            return box;
        }

        /// <summary>
        /// Scales the view: nX scales it as it is about its centre; n alone scales the view of the extents, as AutoCAD's n scales
        /// that of the limits.
        /// </summary>
        internal static void Scaled(CadView view, DisplayBox extents, double factor, bool relative)
        {
            if (!relative)
            {
                view.ZoomTo(extents);
            }

            view.ZoomAt(view.Width / 2.0, view.Height / 2.0, factor);
        }

        /// <summary>The box two corners make, whichever corner comes first.</summary>
        internal static DisplayBox Window(GeoPoint2 first, GeoPoint2 second) =>
            new DisplayBox(
                Math.Min(first.X, second.X),
                Math.Min(first.Y, second.Y),
                Math.Max(first.X, second.X),
                Math.Max(first.Y, second.Y)
            );

        /// <summary>Whether a window has no width or no height: ZOOM Window's "*Invalid window*".</summary>
        internal static bool IsFlat(DisplayBox box) => box.Width <= 0.0 || box.Height <= 0.0;

        /// <summary>Takes the view a space showed last off its ZOOM Previous list and shows it, one undo step; false where the list is empty.</summary>
        internal static bool PreviousOfSpace(CadCommandSession session, CadSpace shown, CadView view, DisplayBox before)
        {
            if (!session.Views.TryTake(shown, out DisplayBox previous))
            {
                return false;
            }

            view.ZoomTo(previous, 0.0);
            session.RecordSpaceView(shown, view, before, "ZOOM", false, previous);
            return true;
        }

        /// <summary>Pans a view so that the drawing moves by the displacement.</summary>
        internal static void Pan(CadView view, GeoVector2 move) =>
            view.Pan(move.X * view.PixelsPerUnit, -move.Y * view.PixelsPerUnit);

        /// <summary>A displacement of model space through a locked viewport, the paper moving by it at the viewport's scale.</summary>
        internal static GeoVector2 OnPaper(DxfViewport through, GeoVector2 move) =>
            move * (through.Height / through.ViewHeight);

        // ---- through a viewport ----

        /// <summary>ZOOM All and Extents through a viewport: its view fitted to model space's extents, as they are where there are some.</summary>
        internal static void FitViewport(
            DxfViewport viewport,
            DisplayBox extents,
            ref GeoPoint2 center,
            ref double height
        )
        {
            if (!extents.IsEmpty)
            {
                CadViewports.Fit(viewport, extents, out center, out height);
            }
        }

        /// <summary>
        /// ZOOM through a viewport by a scale factor: nXP sets the viewport's scale, n paper units to the model unit; nX scales
        /// its view as it is; n alone scales the view of the extents.
        /// </summary>
        internal static void ScaleViewport(
            DxfViewport viewport,
            DisplayBox extents,
            double factor,
            bool paper,
            bool relative,
            ref GeoPoint2 center,
            ref double height
        )
        {
            if (paper)
            {
                height = viewport.Height / factor;
            }
            else
            {
                if (!relative && !extents.IsEmpty)
                {
                    CadViewports.Fit(viewport, extents, out center, out height);
                }

                height /= factor;
            }
        }

        /// <summary>The view centre a viewport has once model space is panned by a shift, kept turned by its twist.</summary>
        internal static GeoPoint2 PannedCenter(DxfViewport viewport, GeoVector2 shift)
        {
            if (viewport.TwistAngle != 0.0)
            {
                double cos = Math.Cos(viewport.TwistAngle);
                double sin = Math.Sin(viewport.TwistAngle);
                shift = new GeoVector2(cos * shift.X - sin * shift.Y, sin * shift.X + cos * shift.Y);
            }

            return viewport.ViewCenter - shift;
        }

        /// <summary>
        /// Gives a viewport a view, one undo step named <paramref name="step"/>, and keeps the view it showed on its ZOOM
        /// Previous list.
        /// </summary>
        internal static CadEditResult SetViewport(
            CadCommandSession session,
            string step,
            string handle,
            GeoPoint2 center,
            double height,
            GeoPoint2 wasCenter,
            double wasHeight
        )
        {
            CadDocument document = session.Document;
            CadEditResult moved = session.Apply(
                step,
                document.ViewRecord(handle, center, height),
                CadDocument.ViewWriter(handle, center, height)
            );

            if (moved.Succeeded)
            {
                document.KeepViewportView(moved, handle, wasCenter, wasHeight);
            }

            return moved;
        }

        /// <summary>ZOOM Previous through a viewport: each viewport goes back through views of its own, as AutoCAD's; false where its list is empty.</summary>
        internal static bool PreviousOfViewport(CadCommandSession session, string step, string handle)
        {
            if (!session.Views.TryTake(handle, out GeoPoint2 center, out double height))
            {
                return false;
            }

            CadDocument document = session.Document;
            CadEditResult taken = session.Apply(
                step,
                document.ViewRecord(handle, center, height),
                CadDocument.ViewWriter(handle, center, height)
            );

            if (taken.Succeeded)
            {
                document.TookViewportView(taken, handle, center, height);
            }

            return true;
        }

        // ---- REGEN ----

        /// <summary>What REGEN does, without its line: the size of a point taken from the view, the fields of a regeneration evaluated again, the temporary graphics cleared, the display lists made again.</summary>
        internal static void Regen(CadCommandSession session)
        {
            // Points of a relative size take the size of the view regenerated in, as AutoCAD's.
            if (session.View != null)
            {
                session.Document.PointViewHeight = session.WorkView.VisibleBox.Height;
            }

            // The fields are evaluated again where FIELDEVAL has the regen bit.
            session.Document.UpdateFields(CadFieldContexts.Regen, CadCommands.VariableLookup(session));
            session.ClearTemporaryGraphics();
            session.Document.Regen();
        }
    }
}
