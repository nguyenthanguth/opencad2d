using System;
using System.Collections.Generic;
using System.Linq;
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
        /// Margin multiplier AutoCAD 2021 applies to a layout's full sheet size on first view when the layout is
        /// initialized in the session (unconfigured <c>PlotPaperSize = 0×0</c> at load, or configured in the session
        /// before its first visit; measured in <c>accoreconsole.exe</c>: 8.5 × 1.058 = 8.993 on Letter landscape,
        /// 11.0 × 1.058 = 11.638 on Letter portrait, 210 × 1.058 = 222.18 on ISO A4 landscape, 297.011 × 1.058 =
        /// 314.237 on ISO A3 landscape, 419.989 × 1.058 = 444.348 on ISO A3 portrait, and width-limited wide sheets
        /// scaled by the same 1.058 factor).
        /// </summary>
        internal const double LayoutSheetFitFactor = 1.058;

        /// <summary>Whether <paramref name="layout"/> carries a finite, positive <see cref="DxfPlotSettings.PlotPaperSize"/>.</summary>
        internal static bool HasConfiguredPaperSize(DxfLayout layout)
        {
            if (layout == null)
            {
                return false;
            }

            GeoPoint2 size = layout.PlotPaperSize;
            return size.X > 0.0 && size.Y > 0.0 && Guard.IsFinite(size.X) && Guard.IsFinite(size.Y);
        }

        /// <summary>Console layout viewport aspect ratio matching AutoCAD 2021 (<c>(942 - 1) / (534 - 1) = 941 / 533</c>).</summary>
        internal static double ConsoleAspect => (ConsoleWidth - 1.0) / (ConsoleHeight - 1.0);

        /// <summary>
        /// Pixel-span aspect ratio matching AutoCAD 2021's layout viewport fitting: on the 942 × 534 console view,
        /// AutoCAD uses <c>(Width - 1) / (Height - 1) = 941 / 533</c> (verified by <c>ly_a3_pdf_lim12</c> centre X
        /// <c>7.94465</c>, <c>ly_plim_a3</c> centre X <c>257.174</c>, <c>r2_plim_wide</c> height <c>566.418704</c>, and
        /// <c>mspdf_env_wide_land</c> height <c>140.82408</c>).
        /// </summary>
        internal static double LayoutViewAspect(CadView view) =>
            view.Width > 1.0 && view.Height > 1.0 ? (view.Width - 1.0) / (view.Height - 1.0) : view.Width / view.Height;

        /// <summary>
        /// Whether <paramref name="space"/> needs first-visit default page setup, paper-limits sync and paper-space
        /// viewport 1 initialization.
        /// </summary>
        internal static bool NeedsDefaultLayoutPageSetup(CadSpace space) =>
            space != null
            && !space.IsModel
            && !space.HadSavedSheetView
            && !space.HadConfiguredPageSetup
            && !space.InitializedDefaultPageSetup
            && space.Layout != null;

        /// <summary>
        /// Fits a paper-space sheet viewport (<see cref="DxfViewport.Number"/> 1) to <paramref name="sheet"/> on
        /// <paramref name="aspect"/> with <see cref="LayoutSheetFitFactor"/> (1.058), matching AutoCAD 2021's
        /// initialized viewport 1 (<c>r3_imp_save</c>, <c>r3_met_save</c>).
        /// </summary>
        internal static void FitSheetViewport(DxfViewport viewport, DisplayBox sheet, double aspect)
        {
            if (viewport == null || sheet.IsEmpty || !(sheet.Width > 0.0) || !(sheet.Height > 0.0))
            {
                return;
            }

            double fitHeight = Math.Max(sheet.Height, sheet.Width / aspect) * LayoutSheetFitFactor;
            double centerX = (sheet.MinX + sheet.MaxX) / 2.0;
            double centerY = (sheet.MinY + sheet.MaxY) / 2.0;
            viewport.CenterPoint = new GeoPoint3(centerX, centerY, 0.0);
            viewport.Width = fitHeight * aspect;
            viewport.Height = fitHeight;
            viewport.ViewCenter = new GeoPoint2(centerX, centerY);
            viewport.ViewHeight = fitHeight;
        }

        /// <summary>
        /// Pre-visit state of a layout initialized on its first visit (<see cref="EnsureDefaultLayoutPageSetup"/>), so
        /// undoing the first <c>TILEMODE 0</c>/<c>CTAB</c>/<c>LAYOUT Set</c> restores the layout in-place without
        /// reloading the drawing (matching AutoCAD 2021 <c>r3_imp_undo</c>, <c>r3_met_undo</c>).
        /// </summary>
        internal sealed class LayoutInitSnapshot
        {
            internal int TailStart;
            internal List<KeyValuePair<int, string>> LayoutTailBefore;
            internal bool WasPrimary;
            internal GeoPoint2 PlimMinBefore;
            internal GeoPoint2 PlimMaxBefore;
            internal bool HadExistingViewport1;
            internal GeoPoint3 Vp1CenterBefore;
            internal double Vp1WidthBefore;
            internal double Vp1HeightBefore;
            internal GeoPoint2 Vp1ViewCenterBefore;
            internal double Vp1ViewHeightBefore;
            internal string CreatedViewport1Handle;
            internal string CreatedViewport2Handle;
        }

        /// <summary>Captures a layout's pre-visit plot settings, paper limits and viewport 1 before <see cref="EnsureDefaultLayoutPageSetup"/> runs.</summary>
        internal static LayoutInitSnapshot CaptureLayoutInitSnapshot(CadSpace space)
        {
            DxfLayout layout = space?.Layout;
            DxfItem item = layout?.Item;
            DxfFile file = item?.File;
            DxfDatabase database = file?.Database ?? space?.Block?.Item?.File?.Database;

            if (layout == null || file == null)
            {
                return null;
            }

            IReadOnlyList<DxfTypedValue> groups = file.GroupsOf(item);
            CadLayouts.SubclassGroups(groups, "AcDbPlotSettings", out int tailStart);
            List<KeyValuePair<int, string>> tailBefore = null;

            if (tailStart >= 0)
            {
                List<DxfTypedValue> tail = file.TailOf(item, tailStart);
                tailBefore = new List<KeyValuePair<int, string>>(tail.Count);

                for (int i = 0; i < tail.Count; i++)
                {
                    tailBefore.Add(new KeyValuePair<int, string>(tail[i].TypeCode, tail[i].Value));
                }
            }

            bool wasPrimary = CadLimits.IsPrimaryPaperSpace(layout);
            GeoPoint2 plimMin =
                database != null && database.GetHeader("$PLIMMIN") != null ? database.Plimmin : new GeoPoint2(0.0, 0.0);
            GeoPoint2 plimMax =
                database != null && database.GetHeader("$PLIMMAX") != null
                    ? database.Plimmax
                    : new GeoPoint2(12.0, 9.0);
            DxfViewport existing = layout.GetViewports().FirstOrDefault(v => v.Number == 1 && !v.IsErased);

            return new LayoutInitSnapshot
            {
                TailStart = tailStart,
                LayoutTailBefore = tailBefore,
                WasPrimary = wasPrimary,
                PlimMinBefore = plimMin,
                PlimMaxBefore = plimMax,
                HadExistingViewport1 = existing != null,
                Vp1CenterBefore = existing?.CenterPoint ?? default,
                Vp1WidthBefore = existing?.Width ?? 0.0,
                Vp1HeightBefore = existing?.Height ?? 0.0,
                Vp1ViewCenterBefore = existing?.ViewCenter ?? default,
                Vp1ViewHeightBefore = existing?.ViewHeight ?? 0.0,
            };
        }

        /// <summary>Reverts a layout's first-visit initialization in-place on undo using <paramref name="snapshot"/>.</summary>
        internal static void RevertLayoutInit(CadSpace space, LayoutInitSnapshot snapshot)
        {
            DxfLayout layout = space?.Layout;
            DxfItem item = layout?.Item;
            DxfFile file = item?.File;
            DxfDatabase database = file?.Database ?? space?.Block?.Item?.File?.Database;

            if (layout == null || snapshot == null)
            {
                return;
            }

            if (snapshot.CreatedViewport2Handle != null && file != null)
            {
                DxfViewport createdVp2 = layout
                    .GetViewports()
                    .FirstOrDefault(v =>
                        !v.IsErased
                        && string.Equals(v.Handle, snapshot.CreatedViewport2Handle, StringComparison.OrdinalIgnoreCase)
                    );

                if (createdVp2?.Item != null)
                {
                    file.Erase(createdVp2.Item);
                }
            }

            if (!snapshot.HadExistingViewport1)
            {
                DxfViewport created = layout
                    .GetViewports()
                    .FirstOrDefault(v =>
                        !v.IsErased
                        && v.Number == 1
                        && (
                            snapshot.CreatedViewport1Handle == null
                            || string.Equals(
                                v.Handle,
                                snapshot.CreatedViewport1Handle,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                    )
                    ?? layout.GetViewports().FirstOrDefault(v => !v.IsErased && v.Number == 1);
                if (created?.Item != null && file != null)
                {
                    file.Erase(created.Item);
                }
            }
            else
            {
                DxfViewport existing = layout.GetViewports().FirstOrDefault(v => !v.IsErased && v.Number == 1);

                if (existing != null)
                {
                    existing.CenterPoint = snapshot.Vp1CenterBefore;
                    existing.Width = snapshot.Vp1WidthBefore;
                    existing.Height = snapshot.Vp1HeightBefore;
                    existing.ViewCenter = snapshot.Vp1ViewCenterBefore;
                    existing.ViewHeight = snapshot.Vp1ViewHeightBefore;
                }
            }

            if (file != null && snapshot.TailStart >= 0 && snapshot.LayoutTailBefore != null)
            {
                file.ReplaceTail(item, snapshot.TailStart, snapshot.LayoutTailBefore);
            }

            if (snapshot.WasPrimary && database != null)
            {
                CadLimits.SetPrimaryPaperLimits(database, snapshot.PlimMinBefore, snapshot.PlimMaxBefore);
            }

            space.ForgetPaper();
            space.InitializedDefaultPageSetup = false;
        }

        /// <summary>
        /// Initializes an unconfigured layout's default page setup, paper limits and paper-space viewport 1 on its
        /// first visit, matching AutoCAD 2021 (<c>acad.dwt</c>, <c>acadiso.dwt</c>, <c>mspdf_*</c>,
        /// <c>onenote_letter</c>, <c>r3_imp_save</c>, <c>r3_met_save</c>): when a layout had no saved viewport 1 and no
        /// <see cref="DxfPlotSettings.PlotPaperSize"/> at load, assigns Letter landscape (11 × 8.5 in, 0.25 in margins)
        /// when imperial or ISO A4 landscape (297 × 210 mm, 20 / 7.5 mm margins) when <c>$MEASUREMENT = 1</c> if still
        /// unconfigured, resets paper limits (<c>LIMMIN</c>/<c>LIMMAX</c>) to the sheet's
        /// <see cref="CadSpace.PaperBounds"/>, creates/fits paper-space viewport 1 so save and reopen preserve the
        /// initial view, and invalidates cached paper bounds so the drawn sheet, renderer, plotting and initial view
        /// all agree.
        /// </summary>
        internal static void EnsureDefaultLayoutPageSetup(CadSpace space, LayoutInitSnapshot snapshot = null)
        {
            if (!NeedsDefaultLayoutPageSetup(space))
            {
                return;
            }

            DxfLayout layout = space.Layout;
            DxfDatabase database = layout.Item?.File?.Database ?? space.Block?.Item?.File?.Database;

            if (!HasConfiguredPaperSize(layout))
            {
                if (CadHeaderDefaults.IsMetricMeasurement(database))
                {
                    layout.CanonicalMediaName = "ISO_A4_(210.00_x_297.00_MM)";
                    layout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
                    layout.PlotRotation = DxfPlotRotation.Degrees090;
                    layout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(7.5, 20.0), new GeoPoint2(7.5, 20.0));
                    layout.PlotOrigin = new GeoPoint2(0.0, 0.0);
                }
                else
                {
                    layout.CanonicalMediaName = "Letter_(215.90_x_279.40_MM)";
                    layout.PlotPaperUnits = DxfPlotPaperUnit.Inches;
                    layout.PlotRotation = DxfPlotRotation.Degrees090;
                    layout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(6.35, 6.35), new GeoPoint2(6.35, 6.35));
                    layout.PlotOrigin = new GeoPoint2(0.0, 0.0);
                }
            }

            space.ForgetPaper();
            DisplayBox sheet = space.PaperBounds;

            if (!sheet.IsEmpty && sheet.Width > 0.0 && sheet.Height > 0.0)
            {
                var min = new GeoPoint2(sheet.MinX, sheet.MinY);
                var max = new GeoPoint2(sheet.MaxX, sheet.MaxY);
                CadLimits.SetLayoutLimits(layout, min, max);
                CadLimits.SyncPrimaryPaperLimits(database, layout);

                CadDocument document = space.Document;
                // Ensure the UCS manager snapshots pre-visit state before first-visit viewports are appended so
                // CopyModelIconTo on the newly created viewport 2 does not mark Ucs.IsModified.
                CadUcsManager ucs = document?.Ucs;

                int before = layout.GetViewports().Count;
                DxfViewport sheetViewport = layout.Initialize();
                FitSheetViewport(sheetViewport, sheet, ConsoleAspect);

                if (layout.GetViewports().Count > before && snapshot != null)
                {
                    snapshot.CreatedViewport1Handle = sheetViewport.Handle;
                }

                if (snapshot != null)
                {
                    snapshot.CreatedViewport2Handle = null;
                }

                if (
                    document != null
                    && document.LayoutCreateViewport
                    && !layout.GetViewports().Any(v => !v.IsErased && v.Number > 1)
                )
                {
                    DisplayBox printable = CadSpace.PrintableBox(layout);

                    if (printable.IsEmpty || !(printable.Width > 0.0) || !(printable.Height > 0.0))
                    {
                        printable = sheet;
                    }

                    double vpWidth = printable.Width * 0.8;
                    double vpHeight = printable.Height * 0.8;
                    FitModelInViewport(document, vpWidth, vpHeight, out GeoPoint2 viewCenter, out double viewHeight);

                    var viewport = new DxfViewport();
                    viewport.SetDatabaseDefaults(database);
                    space.Block.AppendEntity(viewport);
                    viewport.CenterPoint = new GeoPoint3(
                        (printable.MinX + printable.MaxX) / 2.0,
                        (printable.MinY + printable.MaxY) / 2.0,
                        0.0
                    );
                    viewport.Width = vpWidth;
                    viewport.Height = vpHeight;
                    viewport.ViewCenter = viewCenter;
                    viewport.ViewHeight = viewHeight;
                    viewport.On = true;
                    ucs?.CopyModelIconTo(viewport);

                    if (snapshot != null)
                    {
                        snapshot.CreatedViewport2Handle = viewport.Handle;
                    }
                }
            }

            space.InitializedDefaultPageSetup = true;
        }

        /// <summary>
        /// Computes the model-space view centre and view height that fit all of model space (or model <c>LIMMIN..LIMMAX</c>
        /// when model space is empty) into a floating viewport of paper size <paramref name="frameWidth"/> by
        /// <paramref name="frameHeight"/>. Shared by <c>MVIEW</c> and first-visit layout viewport creation.
        /// </summary>
        internal static void FitModelInViewport(
            CadDocument document,
            double frameWidth,
            double frameHeight,
            out GeoPoint2 viewCenter,
            out double viewHeight
        )
        {
            DisplayBox model = document.GetDisplay(document.ModelSpace).Bounds;

            if (model.IsEmpty)
            {
                model = CadLimits.ModelBox(document);
            }

            viewHeight = 1.0;
            viewCenter = new GeoPoint2(0.0, 0.0);

            if (!model.IsEmpty)
            {
                viewCenter = new GeoPoint2((model.MinX + model.MaxX) / 2.0, (model.MinY + model.MaxY) / 2.0);
                viewHeight = Math.Max(model.Height, model.Width * frameHeight / frameWidth);

                if (viewHeight <= 0.0)
                {
                    viewHeight = 1.0;
                }
            }
        }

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
        /// Fits a paper-space layout's initial view in one place for both headless sessions and the window, matching
        /// AutoCAD 2021:
        /// (1) restores the paper-space viewport 1 already present when the layout was opened or created;
        /// (2) for a layout that already carried a configured page setup at load and no saved viewport 1, fits its paper
        /// limits (<see cref="CadLimits.PaperBox"/>) with the lower-left corner pinned to <c>LIMMIN</c> on
        /// <see cref="LayoutViewAspect"/>;
        /// (3) for a layout unconfigured at load (initializing its default page setup via
        /// <see cref="EnsureDefaultLayoutPageSetup"/>) or configured in the session before its first visit, fits its
        /// full paper sheet (<see cref="CadSpace.PaperBounds"/>) centred with <see cref="LayoutSheetFitFactor"/> (1.058)
        /// on <see cref="LayoutViewAspect"/>.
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

            double aspect = LayoutViewAspect(view);

            if (space.HadConfiguredPageSetup)
            {
                DisplayBox limits = CadLimits.PaperBox(null, space);
                double viewHeight = Math.Max(limits.Height, limits.Width / aspect);
                double viewWidth = viewHeight * aspect;
                view.ZoomToHeight(limits.MinX + viewWidth / 2.0, limits.MinY + viewHeight / 2.0, viewHeight);
                return;
            }

            EnsureDefaultLayoutPageSetup(space);
            DisplayBox sheet = space.PaperBounds;

            if (!sheet.IsEmpty && sheet.Width > 0.0 && sheet.Height > 0.0)
            {
                double fitHeight = Math.Max(sheet.Height, sheet.Width / aspect) * LayoutSheetFitFactor;
                view.ZoomToHeight((sheet.MinX + sheet.MaxX) / 2.0, (sheet.MinY + sheet.MaxY) / 2.0, fitHeight);
            }
            else
            {
                view.ZoomToHeight(0.0, 0.0, 10.0);
            }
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

        /// <summary>A displacement of model space through a locked viewport, the paper moving by it at the viewport's scale and twist.</summary>
        internal static GeoVector2 OnPaper(DxfViewport through, GeoVector2 move)
        {
            if (
                !(through.ViewHeight > 0.0)
                || !Guard.IsFinite(through.ViewHeight)
                || !(through.Height > 0.0)
                || !Guard.IsFinite(through.Height)
            )
            {
                return default;
            }

            GeoVector2 scaled = Turn(through.TwistAngle, move) * (through.Height / through.ViewHeight);
            return Guard.IsFinite(scaled.X) && Guard.IsFinite(scaled.Y) ? scaled : default;
        }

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

        private static GeoVector2 Turn(double twist, GeoVector2 move)
        {
            if (twist == 0.0)
            {
                return move;
            }

            double cos = Math.Cos(twist);
            double sin = Math.Sin(twist);
            return new GeoVector2(cos * move.X - sin * move.Y, sin * move.X + cos * move.Y);
        }

        /// <summary>The view centre a viewport has once model space is panned by a shift, kept turned by its twist.</summary>
        internal static GeoPoint2 PannedCenter(DxfViewport viewport, GeoVector2 shift) =>
            viewport.ViewCenter - Turn(viewport.TwistAngle, shift);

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
            string refused = document.ViewRefused(handle, center, height);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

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
            KeyValuePair<GeoPoint2, double>[] saved = session.Views.Views(handle);

            if (saved.Length == 0)
            {
                return false;
            }

            GeoPoint2 center = saved[saved.Length - 1].Key;
            double height = saved[saved.Length - 1].Value;
            CadDocument document = session.Document;
            CadEditResult taken = session.Apply(
                step,
                document.ViewRecord(handle, center, height),
                CadDocument.ViewWriter(handle, center, height)
            );

            if (taken.Succeeded)
            {
                session.Views.TryTake(handle, out _, out _);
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
