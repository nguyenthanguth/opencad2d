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
        /// Margin fraction AutoCAD 2021 applies on each side of <c>ZOOM Extents</c>, <c>ZOOM All</c> and <c>ZOOM Object</c>:
        /// <c>1 / 180</c> leaves <c>89 / 90</c> of the canvas usable, matching AutoCAD 2021's <c>VIEWSIZE = height * 90 / 89</c>
        /// (measured in <c>accoreconsole.exe</c>: <c>9.0 -&gt; 9.101124</c>, <c>510.0 -&gt; 515.730337</c>,
        /// <c>1000.0 -&gt; 1011.235955</c>, <c>6.4 -&gt; 6.471910</c>).
        /// </summary>
        internal const double ExtentsMarginFraction = 1.0 / 180.0;

        /// <summary>AutoCAD's sentinel lower-left corner when a space holds no finite extents.</summary>
        internal static readonly GeoPoint3 EmptyExtentsMin = new GeoPoint3(1E+20, 1E+20, 1E+20);

        /// <summary>AutoCAD's sentinel upper-right corner when a space holds no finite extents.</summary>
        internal static readonly GeoPoint3 EmptyExtentsMax = new GeoPoint3(-1E+20, -1E+20, -1E+20);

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

                int before = layout.GetViewports().Count;
                DxfViewport sheetViewport = layout.Initialize();
                FitSheetViewport(sheetViewport, sheet, ConsoleAspect);

                if (layout.GetViewports().Count > before && snapshot != null)
                {
                    snapshot.CreatedViewport1Handle = sheetViewport.Handle;
                }
            }

            space.InitializedDefaultPageSetup = true;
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

        /// <summary>The limits box of a space: model limits for model space, paper limits for a layout, empty for the Block Editor.</summary>
        internal static DisplayBox SpaceLimits(CadDocument document, CadSpace space)
        {
            if (space == null || space.IsBlockEditor)
            {
                return DisplayBox.Empty;
            }

            if (space.IsModel)
            {
                return CadLimits.ModelBox(document);
            }

            DisplayBox paper = CadLimits.PaperBox(document, space);
            return !paper.IsEmpty ? paper : space.PaperBounds;
        }

        /// <summary>What finite objects in a space occupy (including entities on Off non-frozen layers, excluding Frozen layers, invisible entities, and XLINE/RAY).</summary>
        internal static DisplayBox ObjectsExtents(CadDocument document, CadSpace shown)
        {
            DisplayList2 list = document.GetDisplay(shown);
            OffLayerBounds offLayers = OffLayerExtents(document, shown, list);
            return CadBlockAuthoring.WithGlyphs(document, shown, list.ExtentsBounds.Union(offLayers.Box));
        }

        /// <summary>What ZOOM Extents fits for a space: its objects' extents, falling back to its limits when empty.</summary>
        internal static DisplayBox Extents(CadDocument document, CadSpace shown)
        {
            DisplayBox objects = ObjectsExtents(document, shown);
            return !objects.IsEmpty ? objects : SpaceLimits(document, shown);
        }

        /// <summary>What ZOOM All fits for a space: the union of its limits and its objects' extents.</summary>
        internal static DisplayBox AllBox(CadDocument document, CadSpace shown) =>
            SpaceLimits(document, shown).Union(ObjectsExtents(document, shown));

        /// <summary>What ZOOM Extents fits through a viewport: model space's objects' extents, falling back to model limits when empty.</summary>
        internal static DisplayBox ModelExtents(CadDocument document)
        {
            DisplayBox objects = ObjectsExtents(document, document.ModelSpace);
            return !objects.IsEmpty ? objects : CadLimits.ModelBox(document);
        }

        /// <summary>What ZOOM All fits through a viewport: model limits union model space's objects' extents.</summary>
        internal static DisplayBox ModelAllBox(CadDocument document) =>
            CadLimits.ModelBox(document).Union(ObjectsExtents(document, document.ModelSpace));

        /// <summary>The box of the objects as the space draws them (plus Off non-frozen layer objects, excluding XLINE/RAY), empty where none contributes finite bounds.</summary>
        internal static DisplayBox ObjectsBox(CadDocument document, CadSpace shown, IEnumerable<string> handles)
        {
            PickIndex index = document.GetPickIndex(shown);
            DisplayBox box = DisplayBox.Empty;

            foreach (string handle in handles)
            {
                DisplayBox entityBox = DisplayBox.Empty;

                foreach (int i in index.IndicesOf(handle))
                {
                    DisplayItem2 item = index.List.Items[i];

                    if (item is DisplayRay2)
                    {
                        continue;
                    }

                    // A text by its letters, as the extents take it.
                    entityBox = entityBox.Union(CadTextExtents.Of(item));
                }

                entityBox = entityBox.Union(index.List.HiddenBoundsOf(handle));

                if (entityBox.IsEmpty)
                {
                    DxfEntity entity = document.FindEntity(handle);

                    if (
                        entity != null
                        && document.FindSpace(handle) == shown
                        && TryEntityBounds3(
                            document.Database,
                            entity,
                            !shown.IsModel,
                            out GeoPoint3 min,
                            out GeoPoint3 max
                        )
                    )
                    {
                        entityBox = new DisplayBox(min.X, min.Y, max.X, max.Y);
                    }
                }

                box = box.Union(entityBox);
            }

            return box;
        }

        /// <summary>
        /// Recomputes and writes <c>EXTMIN</c>/<c>EXTMAX</c> (model space) or <c>PEXTMIN</c>/<c>PEXTMAX</c> and
        /// <c>AcDbLayout</c> extents (paper space) for <paramref name="space"/> from the cached display list and
        /// Off-layer bounds (no full entity walk per ZOOM), recorded through <see cref="CadDocument.ApplySetting"/>
        /// so undo restores the exact prior extents without taking a drawing snapshot.
        /// </summary>
        internal static void UpdateSpaceExtents(CadDocument document, CadSpace space, bool joinsPrevious = true)
        {
            if (document == null || space == null || space.IsBlockEditor || space.Block == null)
            {
                return;
            }

            DxfDatabase database = document.Database;
            bool isPaper = !space.IsModel;
            DisplayList2 list = document.GetDisplay(space);
            OffLayerBounds off = OffLayerExtents(document, space, list);
            DisplayBox objects = list.ExtentsBounds.Union(off.Box);
            GeoPoint3 extMin;
            GeoPoint3 extMax;

            if (objects.IsEmpty)
            {
                extMin = EmptyExtentsMin;
                extMax = EmptyExtentsMax;
            }
            else
            {
                bool hasZ = list.TryGetZRange(out double minZ, out double maxZ);

                if (off.HasZ)
                {
                    if (!hasZ)
                    {
                        minZ = off.MinZ;
                        maxZ = off.MaxZ;
                        hasZ = true;
                    }
                    else
                    {
                        if (off.MinZ < minZ)
                        {
                            minZ = off.MinZ;
                        }

                        if (off.MaxZ > maxZ)
                        {
                            maxZ = off.MaxZ;
                        }
                    }
                }

                extMin = new GeoPoint3(objects.MinX, objects.MinY, hasZ ? minZ : 0.0);
                extMax = new GeoPoint3(objects.MaxX, objects.MaxY, hasZ ? maxZ : 0.0);
            }

            if (space == document.ModelSpace)
            {
                DxfTypedValue[] oldMinGroups = CopyHeaderGroups(database.File, "$EXTMIN");
                DxfTypedValue[] oldMaxGroups = CopyHeaderGroups(database.File, "$EXTMAX");
                bool hadMin = oldMinGroups != null;
                bool hadMax = oldMaxGroups != null;
                GeoPoint3 oldMin = database.Extmin;
                GeoPoint3 oldMax = database.Extmax;

                if (hadMin && hadMax && SamePoint3(oldMin, extMin) && SamePoint3(oldMax, extMax))
                {
                    return;
                }

                string state = (hadMin ? "1:" : "0:") + FormatExtentsPair(oldMin, oldMax);
                document.ApplySetting(
                    "ZOOM",
                    "EXTENTS",
                    () => state,
                    () =>
                    {
                        database.Extmin = extMin;
                        database.Extmax = extMax;
                        state = "1:" + FormatExtentsPair(extMin, extMax);
                    },
                    (doc, redo) =>
                    {
                        if (redo)
                        {
                            doc.Database.Extmin = extMin;
                            doc.Database.Extmax = extMax;
                        }
                        else
                        {
                            RestoreHeaderGroups(doc.Database, "$EXTMIN", oldMinGroups);
                            RestoreHeaderGroups(doc.Database, "$EXTMAX", oldMaxGroups);
                        }
                    },
                    joinsPrevious
                );
                return;
            }

            if (isPaper)
            {
                string spaceName = space.Name;
                bool isPrimary = CadLimits.IsPrimaryPaperSpace(space.Layout);
                DxfTypedValue[] oldPminGroups = isPrimary ? CopyHeaderGroups(database.File, "$PEXTMIN") : null;
                DxfTypedValue[] oldPmaxGroups = isPrimary ? CopyHeaderGroups(database.File, "$PEXTMAX") : null;
                GeoPoint3 oldPmin = isPrimary ? database.Pextmin : default;
                GeoPoint3 oldPmax = isPrimary ? database.Pextmax : default;
                bool hadPmin = oldPminGroups != null;
                bool hadPmax = oldPmaxGroups != null;
                GeoPoint3 oldLmin = ReadLayoutExtents(space.Layout, false);
                GeoPoint3 oldLmax = ReadLayoutExtents(space.Layout, true);

                if (
                    (!isPrimary || (hadPmin && hadPmax && SamePoint3(oldPmin, extMin) && SamePoint3(oldPmax, extMax)))
                    && SamePoint3(oldLmin, extMin)
                    && SamePoint3(oldLmax, extMax)
                )
                {
                    return;
                }

                DxfItem layoutItem = space.Layout?.Item;
                DxfFile layoutFile = layoutItem?.File;
                int tailStart = -1;
                List<KeyValuePair<int, string>> tailBefore = null;

                if (layoutFile != null)
                {
                    IReadOnlyList<DxfTypedValue> groups = layoutFile.GroupsOf(layoutItem);
                    CadLayouts.SubclassGroups(groups, "AcDbLayout", out tailStart);

                    if (tailStart >= 0)
                    {
                        List<DxfTypedValue> tail = layoutFile.TailOf(layoutItem, tailStart);
                        tailBefore = new List<KeyValuePair<int, string>>(tail.Count);

                        for (int i = 0; i < tail.Count; i++)
                        {
                            tailBefore.Add(new KeyValuePair<int, string>(tail[i].TypeCode, tail[i].Value));
                        }
                    }
                }

                string state = (hadPmin ? "1:" : "0:") + FormatExtentsPair(oldLmin, oldLmax);
                document.ApplySetting(
                    "ZOOM",
                    "EXTENTS",
                    () => state,
                    () =>
                    {
                        ApplyPaperExtents(document, spaceName, isPrimary, extMin, extMax, -1, null);
                        state = "1:" + FormatExtentsPair(extMin, extMax);
                    },
                    (doc, redo) =>
                    {
                        if (redo)
                        {
                            ApplyPaperExtents(doc, spaceName, isPrimary, extMin, extMax, -1, null);
                        }
                        else
                        {
                            if (isPrimary)
                            {
                                RestoreHeaderGroups(doc.Database, "$PEXTMIN", oldPminGroups);
                                RestoreHeaderGroups(doc.Database, "$PEXTMAX", oldPmaxGroups);
                            }

                            ApplyPaperExtents(doc, spaceName, false, oldPmin, oldPmax, tailStart, tailBefore);
                        }
                    },
                    joinsPrevious
                );
            }
        }

        private static readonly KeyValuePair<string, IReadOnlyList<DxfTypedValue>>[] EmptyHeaderRun = Array.Empty<
            KeyValuePair<string, IReadOnlyList<DxfTypedValue>>
        >();

        private static DxfTypedValue[] CopyHeaderGroups(DxfFile file, string name)
        {
            IReadOnlyList<DxfTypedValue> groups = file?.HeaderOf(name);

            if (groups == null)
            {
                return null;
            }

            var copy = new DxfTypedValue[groups.Count];

            for (int i = 0; i < groups.Count; i++)
            {
                copy[i] = groups[i];
            }

            return copy;
        }

        private static void RestoreHeaderGroups(DxfDatabase database, string name, DxfTypedValue[] groups)
        {
            DxfFile file = database?.File;

            if (file == null)
            {
                return;
            }

            if (groups != null)
            {
                file.SetHeader(name, groups);
            }
            else
            {
                file.SetHeaderRun(new[] { name }, EmptyHeaderRun, Array.Empty<string>());
            }
        }

        private static void ApplyPaperExtents(
            CadDocument document,
            string spaceName,
            bool isPrimary,
            GeoPoint3 min,
            GeoPoint3 max,
            int restoreTailStart,
            List<KeyValuePair<int, string>> restoreTail
        )
        {
            if (isPrimary)
            {
                document.Database.Pextmin = min;
                document.Database.Pextmax = max;
            }

            CadSpace target = document.Spaces.FirstOrDefault(s =>
                string.Equals(s.Name, spaceName, StringComparison.OrdinalIgnoreCase)
            );
            DxfLayout layout = target?.Layout;

            if (layout == null)
            {
                return;
            }

            if (restoreTailStart >= 0 && restoreTail != null && layout.Item?.File != null)
            {
                layout.Item.File.ReplaceTail(layout.Item, restoreTailStart, restoreTail);
            }
            else
            {
                WriteLayoutExtents(layout, min, max);
            }
        }

        private static bool SamePoint3(GeoPoint3 a, GeoPoint3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

        private static string FormatExtentsPair(GeoPoint3 min, GeoPoint3 max) =>
            string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0:R},{1:R},{2:R};{3:R},{4:R},{5:R}",
                min.X,
                min.Y,
                min.Z,
                max.X,
                max.Y,
                max.Z
            );

        /// <summary>Reads <c>EXTMIN</c> or <c>EXTMAX</c> for the active working space (model space, primary paper space, or secondary layout).</summary>
        internal static GeoPoint3 ReadSpaceExtents(CadDocument document, bool upper)
        {
            CadSpace space = document.WorkingSpace;

            if (space == null || space.IsModel)
            {
                return upper ? document.Database.Extmax : document.Database.Extmin;
            }

            if (CadLimits.IsPrimaryPaperSpace(space.Layout))
            {
                string header = upper ? "$PEXTMAX" : "$PEXTMIN";

                if (document.Database.GetHeader(header) != null)
                {
                    return upper ? document.Database.Pextmax : document.Database.Pextmin;
                }
            }

            return ReadLayoutExtents(space.Layout, upper);
        }

        private static GeoPoint3 ReadLayoutExtents(DxfLayout layout, bool upper)
        {
            GeoPoint3 fallback = upper ? EmptyExtentsMax : EmptyExtentsMin;
            DxfItem item = layout?.Item;

            if (item?.File == null)
            {
                return fallback;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);
            List<int> indices = CadLayouts.SubclassGroups(groups, "AcDbLayout", out int markerIndex);

            if (markerIndex < 0)
            {
                return fallback;
            }

            int cx = upper ? 15 : 14;
            int cy = upper ? 25 : 24;
            int cz = upper ? 35 : 34;
            double x = fallback.X;
            double y = fallback.Y;
            double z = fallback.Z;
            bool found = false;

            foreach (int i in indices)
            {
                int code = groups[i].TypeCode;

                if (
                    code == cx
                    && double.TryParse(
                        groups[i].Value.Trim(),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double vx
                    )
                )
                {
                    x = vx;
                    found = true;
                }
                else if (
                    code == cy
                    && double.TryParse(
                        groups[i].Value.Trim(),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double vy
                    )
                )
                {
                    y = vy;
                    found = true;
                }
                else if (
                    code == cz
                    && double.TryParse(
                        groups[i].Value.Trim(),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double vz
                    )
                )
                {
                    z = vz;
                    found = true;
                }
            }

            return found ? new GeoPoint3(x, y, z) : fallback;
        }

        private static void WriteLayoutExtents(DxfLayout layout, GeoPoint3 min, GeoPoint3 max)
        {
            if (layout?.Item?.File == null)
            {
                return;
            }

            string Format(double value) =>
                (value + 0.0).ToString("R", System.Globalization.CultureInfo.InvariantCulture);

            var updates = new List<KeyValuePair<int, string>>(6)
            {
                new KeyValuePair<int, string>(14, Format(min.X)),
                new KeyValuePair<int, string>(24, Format(min.Y)),
                new KeyValuePair<int, string>(34, Format(min.Z)),
                new KeyValuePair<int, string>(15, Format(max.X)),
                new KeyValuePair<int, string>(25, Format(max.Y)),
                new KeyValuePair<int, string>(35, Format(max.Z)),
            };
            CadLayouts.SetLayoutSubclassGroups(layout, updates, 1, 70, 71, 10, 20, 11, 21, 12, 22, 32);
        }

        private const byte BlockFlagHasOff = 1;
        private const byte BlockFlagHasZero = 2;
        private const byte BlockFlagHasOnNonZero = 4;
        private const int MaxBlockDepth = 12;

        private struct OffLayerBounds
        {
            public static readonly OffLayerBounds Empty = new OffLayerBounds { Box = DisplayBox.Empty };

            public DisplayBox Box;
            public bool HasZ;
            public double MinZ;
            public double MaxZ;

            public void Union(DisplayBox box, double minZ, double maxZ)
            {
                Box = Box.Union(box);

                if (!HasZ)
                {
                    HasZ = true;
                    MinZ = minZ;
                    MaxZ = maxZ;
                }
                else
                {
                    if (minZ < MinZ)
                    {
                        MinZ = minZ;
                    }

                    if (maxZ > MaxZ)
                    {
                        MaxZ = maxZ;
                    }
                }
            }
        }

        /// <summary>
        /// 3D bounds of visible finite entities on Off (non-frozen) layers in <paramref name="space"/>, cached on
        /// <paramref name="list"/> per display build/regen under the exact sorted Off/Frozen layer names: O(layers)
        /// fast path when no layer is Off, O(1) cache hit on repeat ZOOMs, and filtered via
        /// <see cref="DisplayList2.Runs"/> layer bitmasks on first miss. For block references, follows AutoCAD 2021
        /// (<c>probe3-blk</c>): excludes frozen-layer inserts and frozen nested entities, and only walks blocks that
        /// hold Off-layer content (or layer 0 / non-frozen content when the insert itself sits on an Off layer).
        /// </summary>
        private static OffLayerBounds OffLayerExtents(CadDocument document, CadSpace space, DisplayList2 list)
        {
            if (document == null || space?.Block == null)
            {
                return OffLayerBounds.Empty;
            }

            DxfDatabase database = document.Database;
            HashSet<string> offLayers = null;
            HashSet<string> frozenLayers = null;
            List<string> offNames = null;
            List<string> frozenNames = null;

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                if (layer.IsFrozen)
                {
                    if (frozenLayers == null)
                    {
                        frozenLayers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        frozenNames = new List<string>();
                    }

                    if (frozenLayers.Add(layer.Name))
                    {
                        frozenNames.Add(layer.Name.ToUpperInvariant());
                    }
                }
                else if (layer.IsOff)
                {
                    if (offLayers == null)
                    {
                        offLayers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        offNames = new List<string>();
                    }

                    if (offLayers.Add(layer.Name))
                    {
                        offNames.Add(layer.Name.ToUpperInvariant());
                    }
                }
            }

            if (offLayers == null)
            {
                return OffLayerBounds.Empty;
            }

            offNames.Sort(StringComparer.Ordinal);
            string key;

            if (frozenNames == null)
            {
                key = string.Join("\0", offNames);
            }
            else
            {
                frozenNames.Sort(StringComparer.Ordinal);
                key = string.Join("\0", offNames) + "\x01" + string.Join("\0", frozenNames);
            }

            if (
                list != null
                && list.TryGetOffLayerBounds(
                    key,
                    out DisplayBox cachedBox,
                    out bool cachedHasZ,
                    out double cachedMinZ,
                    out double cachedMaxZ
                )
            )
            {
                return new OffLayerBounds
                {
                    Box = cachedBox,
                    HasZ = cachedHasZ,
                    MinZ = cachedMinZ,
                    MaxZ = cachedMaxZ,
                };
            }

            bool isPaper = !space.IsModel;
            OffLayerBounds result = OffLayerBounds.Empty;
            Dictionary<string, byte> blockFlags = null;

            if (list != null && !list.HasUnnamedRuns)
            {
                ulong offMask = list.LayerMask(offLayers);

                if (offMask == 0)
                {
                    list.SetOffLayerBounds(key, DisplayBox.Empty, false, 0.0, 0.0);
                    return OffLayerBounds.Empty;
                }

                bool[] overflowOff = list.OverflowLayerSet(offLayers);
                IReadOnlyList<DisplayRun> runs = list.Runs;
                DxfSpace entities = space.Block.EntitySpace;
                bool indexedByRun =
                    entities != null
                    && list.DrawOrder == null
                    && ReferenceEquals(list.SourceSpace, entities)
                    && entities.Version == list.SourceVersion
                    && entities.Count == runs.Count;

                for (int i = 0; i < runs.Count; i++)
                {
                    if (!list.RunReadsLayer(i, offMask, overflowOff))
                    {
                        continue;
                    }

                    DxfEntity entity;

                    if (indexedByRun)
                    {
                        entity = DxfEntity.Of(entities[i]);
                    }
                    else if (document.TryPeekKept(runs[i].Handle, out DxfItem peeked))
                    {
                        entity = peeked != null && !peeked.IsRemoved ? DxfEntity.Of(peeked) : null;
                    }
                    else
                    {
                        entity = document.FindEntity(runs[i].Handle);
                    }

                    if (entity != null)
                    {
                        AccumulateOffLayerEntity(
                            document,
                            entity,
                            isPaper,
                            offLayers,
                            frozenLayers,
                            ref blockFlags,
                            ref result
                        );
                    }
                }
            }
            else
            {
                foreach (DxfEntity entity in space.Block)
                {
                    AccumulateOffLayerEntity(
                        document,
                        entity,
                        isPaper,
                        offLayers,
                        frozenLayers,
                        ref blockFlags,
                        ref result
                    );
                }
            }

            list?.SetOffLayerBounds(key, result.Box, result.HasZ, result.MinZ, result.MaxZ);
            return result;
        }

        private static bool IsLayerZero(string layerName) =>
            string.IsNullOrEmpty(layerName) || string.Equals(layerName, "0", StringComparison.OrdinalIgnoreCase);

        private static void AccumulateOffLayerEntity(
            CadDocument document,
            DxfEntity entity,
            bool isPaper,
            HashSet<string> offLayers,
            HashSet<string> frozenLayers,
            ref Dictionary<string, byte> blockFlags,
            ref OffLayerBounds result
        )
        {
            if (
                entity == null
                || entity.IsErased
                || !entity.Visible
                || entity is DxfXline
                || entity is DxfRay
                || (isPaper && entity is DxfViewport vp && vp.Number <= 1)
            )
            {
                return;
            }

            string layer = entity.Layer ?? "0";

            if (frozenLayers != null && frozenLayers.Contains(layer))
            {
                return;
            }

            if (entity is DxfBlockReference insert)
            {
                bool insertIsOff = offLayers.Contains(layer);

                // Attributes carry their own world coordinates and layers; DisplayBuilder skips them when the insert's layer is Off.
                if (insert.HasFollowers)
                {
                    foreach (DxfAttributeReference attrib in insert.Attributes())
                    {
                        if (attrib == null || attrib.IsErased || !attrib.Visible)
                        {
                            continue;
                        }

                        string attribLayer = attrib.Layer ?? "0";

                        if (frozenLayers != null && frozenLayers.Contains(attribLayer))
                        {
                            continue;
                        }

                        if (
                            (insertIsOff || offLayers.Contains(attribLayer))
                            && TryFastEntityBounds3(
                                document,
                                attrib,
                                out DisplayBox ab,
                                out double aminZ,
                                out double amaxZ
                            )
                        )
                        {
                            result.Union(ab, aminZ, amaxZ);
                        }
                    }
                }

                DxfBlockTableRecord block = insert.BlockTableRecord;

                if (block == null)
                {
                    return;
                }

                if (blockFlags == null)
                {
                    blockFlags = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
                }

                byte flags = GetBlockOffFlags(block, offLayers, frozenLayers, blockFlags, null);

                // Only walk blocks that actually contain Off-layer content (or any non-frozen content when the insert itself is Off).
                if (!insertIsOff ? (flags & BlockFlagHasOff) == 0 : flags == 0)
                {
                    return;
                }

                AccumulateInsertOffBounds(
                    document,
                    insert,
                    GeoTransform3.Identity,
                    layer,
                    insertIsOff,
                    offLayers,
                    frozenLayers,
                    blockFlags,
                    0,
                    ref result
                );
                return;
            }

            if (
                offLayers.Contains(layer)
                && TryFastEntityBounds3(document, entity, out DisplayBox eb, out double minZ, out double maxZ)
            )
            {
                result.Union(eb, minZ, maxZ);
            }
        }

        private static byte GetBlockOffFlags(
            DxfBlockTableRecord block,
            HashSet<string> offLayers,
            HashSet<string> frozenLayers,
            Dictionary<string, byte> cache,
            HashSet<string> visiting
        )
        {
            if (block == null)
            {
                return 0;
            }

            string key = block.Name ?? block.Handle ?? string.Empty;

            if (key.Length > 0 && cache.TryGetValue(key, out byte cached))
            {
                return cached;
            }

            if (visiting != null && key.Length > 0 && visiting.Contains(key))
            {
                return 0;
            }

            if (key.Length > 0)
            {
                if (visiting == null)
                {
                    visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }

                visiting.Add(key);
            }

            byte flags = 0;

            foreach (DxfEntity child in block)
            {
                if (
                    child == null
                    || child.IsErased
                    || !child.Visible
                    || child is DxfXline
                    || child is DxfRay
                    || (child is DxfAttributeDefinition attdef && !attdef.Constant)
                )
                {
                    continue;
                }

                string childLayer = child.Layer ?? "0";

                if (frozenLayers != null && frozenLayers.Contains(childLayer))
                {
                    continue;
                }

                if (child is DxfBlockReference nested)
                {
                    byte nestedFlags = GetBlockOffFlags(
                        nested.BlockTableRecord,
                        offLayers,
                        frozenLayers,
                        cache,
                        visiting
                    );

                    if (nestedFlags == 0)
                    {
                        continue;
                    }

                    flags |= (byte)(nestedFlags & BlockFlagHasOff);

                    if (IsLayerZero(childLayer))
                    {
                        flags |= (byte)(nestedFlags & (BlockFlagHasZero | BlockFlagHasOnNonZero));
                    }
                    else if (offLayers.Contains(childLayer))
                    {
                        // A nested insert on an Off layer maps its layer-0 children to Off and hides its non-frozen children in DisplayBuilder.
                        flags |= BlockFlagHasOff;
                    }
                    else
                    {
                        flags |= BlockFlagHasOnNonZero;
                    }

                    continue;
                }

                if (IsLayerZero(childLayer))
                {
                    flags |= BlockFlagHasZero;
                }
                else if (offLayers.Contains(childLayer))
                {
                    flags |= BlockFlagHasOff;
                }
                else
                {
                    flags |= BlockFlagHasOnNonZero;
                }
            }

            if (visiting != null && key.Length > 0)
            {
                visiting.Remove(key);
            }

            if (key.Length > 0)
            {
                cache[key] = flags;
            }

            return flags;
        }

        private static void AccumulateInsertOffBounds(
            CadDocument document,
            DxfBlockReference insert,
            GeoTransform3 parentTransform,
            string effectiveLayer,
            bool ancestorOff,
            HashSet<string> offLayers,
            HashSet<string> frozenLayers,
            Dictionary<string, byte> blockFlags,
            int depth,
            ref OffLayerBounds result
        )
        {
            DxfBlockTableRecord block = insert?.BlockTableRecord;

            if (block == null || depth > MaxBlockDepth)
            {
                return;
            }

            GeoTransform3 own = insert.BlockTransform;

            if (insert is DxfMInsertBlock array && (array.Rows > 1 || array.Columns > 1))
            {
                int rows = Math.Max(1, (int)array.Rows);
                int cols = Math.Max(1, (int)array.Columns);
                double cos = Math.Cos(array.Rotation);
                double sin = Math.Sin(array.Rotation);

                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        double dx = c * array.ColumnSpacing;
                        double dy = r * array.RowSpacing;
                        double shiftX = dx * cos - dy * sin;
                        double shiftY = dx * sin + dy * cos;
                        GeoTransform3 cell = parentTransform.Multiply(
                            GeoTransform3.Translation(new GeoVector3(shiftX, shiftY, 0.0)).Multiply(own)
                        );
                        AccumulateBlockEntitiesOffBounds(
                            document,
                            block,
                            cell,
                            effectiveLayer,
                            ancestorOff,
                            offLayers,
                            frozenLayers,
                            blockFlags,
                            depth,
                            ref result
                        );
                    }
                }

                return;
            }

            GeoTransform3 world = parentTransform.Multiply(own);
            AccumulateBlockEntitiesOffBounds(
                document,
                block,
                world,
                effectiveLayer,
                ancestorOff,
                offLayers,
                frozenLayers,
                blockFlags,
                depth,
                ref result
            );
        }

        private static void AccumulateBlockEntitiesOffBounds(
            CadDocument document,
            DxfBlockTableRecord block,
            GeoTransform3 worldTransform,
            string insertLayer,
            bool ancestorOff,
            HashSet<string> offLayers,
            HashSet<string> frozenLayers,
            Dictionary<string, byte> blockFlags,
            int depth,
            ref OffLayerBounds result
        )
        {
            foreach (DxfEntity child in block)
            {
                if (
                    child == null
                    || child.IsErased
                    || !child.Visible
                    || child is DxfXline
                    || child is DxfRay
                    || (child is DxfAttributeDefinition attdef && !attdef.Constant)
                )
                {
                    continue;
                }

                string childLayer = IsLayerZero(child.Layer) ? insertLayer : child.Layer;

                if (frozenLayers != null && frozenLayers.Contains(childLayer))
                {
                    continue;
                }

                bool childIsOff = ancestorOff || offLayers.Contains(childLayer);

                if (child is DxfBlockReference nested)
                {
                    DxfBlockTableRecord nestedBlock = nested.BlockTableRecord;

                    if (nestedBlock == null)
                    {
                        continue;
                    }

                    byte nestedFlags = GetBlockOffFlags(nestedBlock, offLayers, frozenLayers, blockFlags, null);

                    if (!childIsOff ? (nestedFlags & BlockFlagHasOff) == 0 : nestedFlags == 0)
                    {
                        continue;
                    }

                    AccumulateInsertOffBounds(
                        document,
                        nested,
                        worldTransform,
                        childLayer,
                        childIsOff,
                        offLayers,
                        frozenLayers,
                        blockFlags,
                        depth + 1,
                        ref result
                    );
                    continue;
                }

                if (
                    childIsOff
                    && TryTransformedEntityBounds3(
                        document,
                        child,
                        worldTransform,
                        out DisplayBox tb,
                        out double minZ,
                        out double maxZ
                    )
                )
                {
                    result.Union(tb, minZ, maxZ);
                }
            }
        }

        // The extents of an object on a layer that is off. The library gives a text the point it is placed at, so a text is
        // drawn and taken by its letters, as one on a layer that is on: a constant definition of a block's INSERT by its value.
        // A multileader is drawn too, its words being measured by the display alone.
        private static GeoAabb3 OffLayerEntityExtents(CadDocument document, DxfEntity entity, bool inserted = false)
        {
            if (!(entity is DxfDBText) && !(entity is DxfMText) && !(entity is DxfMLeader))
            {
                return CadSolids.ExtentsOf(entity);
            }

            string handle = entity.Handle;

            if (!string.IsNullOrEmpty(handle) && document.TryGetOffTextExtents(handle, out GeoAabb3 kept))
            {
                return kept;
            }

            // The library gives an ATTRIB and an ATTDEF no extents at all: each counts by its letters, or not where it has none.
            bool shapeless = entity is DxfAttributeReference || entity is DxfAttributeDefinition;
            GeoAabb3 extents = shapeless
                ? new GeoAabb3(((DxfDBText)entity).Position, ((DxfDBText)entity).Position)
                : CadSolids.ExtentsOf(entity);
            DisplayBox letters = DisplayBox.Empty;

            foreach (DisplayItem2 item in document.BuildLoose(entity, onOffLayer: true, inserted))
            {
                letters = letters.Union(CadTextExtents.Of(item));
            }

            if (letters.IsEmpty && shapeless)
            {
                return CadSolids.ExtentsOf(entity);
            }

            if (!letters.IsEmpty)
            {
                extents = new GeoAabb3(
                    new GeoPoint3(letters.MinX, letters.MinY, extents.Min.Z),
                    new GeoPoint3(letters.MaxX, letters.MaxY, extents.Max.Z)
                );
            }

            if (!string.IsNullOrEmpty(handle))
            {
                document.KeepOffTextExtents(handle, extents);
            }

            return extents;
        }

        private static bool TryFastEntityBounds3(
            CadDocument document,
            DxfEntity entity,
            out DisplayBox box,
            out double minZ,
            out double maxZ
        )
        {
            if (entity is DxfLine line)
            {
                GeoPoint3 s = line.StartPoint;
                GeoPoint3 e = line.EndPoint;

                if (
                    Guard.IsFinite(s.X)
                    && Guard.IsFinite(s.Y)
                    && Guard.IsFinite(s.Z)
                    && Guard.IsFinite(e.X)
                    && Guard.IsFinite(e.Y)
                    && Guard.IsFinite(e.Z)
                )
                {
                    box = new DisplayBox(
                        Math.Min(s.X, e.X),
                        Math.Min(s.Y, e.Y),
                        Math.Max(s.X, e.X),
                        Math.Max(s.Y, e.Y)
                    );
                    minZ = Math.Min(s.Z, e.Z);
                    maxZ = Math.Max(s.Z, e.Z);
                    return true;
                }

                box = DisplayBox.Empty;
                minZ = 0.0;
                maxZ = 0.0;
                return false;
            }

            try
            {
                GeoAabb3 extents = OffLayerEntityExtents(document, CadDefinitionWords.Shown(entity));

                if (
                    !Guard.IsFinite(extents.Min.X)
                    || !Guard.IsFinite(extents.Min.Y)
                    || !Guard.IsFinite(extents.Min.Z)
                    || !Guard.IsFinite(extents.Max.X)
                    || !Guard.IsFinite(extents.Max.Y)
                    || !Guard.IsFinite(extents.Max.Z)
                    || extents.Min.X > extents.Max.X
                    || extents.Min.Y > extents.Max.Y
                    || extents.Min.Z > extents.Max.Z
                )
                {
                    box = DisplayBox.Empty;
                    minZ = 0.0;
                    maxZ = 0.0;
                    return false;
                }

                box = new DisplayBox(extents.Min.X, extents.Min.Y, extents.Max.X, extents.Max.Y);
                minZ = extents.Min.Z;
                maxZ = extents.Max.Z;
                return true;
            }
            catch (InvalidOperationException)
            {
                box = DisplayBox.Empty;
                minZ = 0.0;
                maxZ = 0.0;
                return false;
            }
        }

        private static bool TryTransformedEntityBounds3(
            CadDocument document,
            DxfEntity entity,
            GeoTransform3 transform,
            out DisplayBox box,
            out double minZ,
            out double maxZ
        )
        {
            if (entity is DxfLine line)
            {
                GeoPoint3 s = transform.Transform(line.StartPoint);
                GeoPoint3 e = transform.Transform(line.EndPoint);

                if (
                    Guard.IsFinite(s.X)
                    && Guard.IsFinite(s.Y)
                    && Guard.IsFinite(s.Z)
                    && Guard.IsFinite(e.X)
                    && Guard.IsFinite(e.Y)
                    && Guard.IsFinite(e.Z)
                )
                {
                    box = new DisplayBox(
                        Math.Min(s.X, e.X),
                        Math.Min(s.Y, e.Y),
                        Math.Max(s.X, e.X),
                        Math.Max(s.Y, e.Y)
                    );
                    minZ = Math.Min(s.Z, e.Z);
                    maxZ = Math.Max(s.Z, e.Z);
                    return true;
                }

                box = DisplayBox.Empty;
                minZ = 0.0;
                maxZ = 0.0;
                return false;
            }

            try
            {
                // Only a block's objects come here: each is drawn as its INSERT shows it.
                GeoAabb3 extents = OffLayerEntityExtents(document, entity, inserted: true);

                if (
                    !Guard.IsFinite(extents.Min.X)
                    || !Guard.IsFinite(extents.Min.Y)
                    || !Guard.IsFinite(extents.Min.Z)
                    || !Guard.IsFinite(extents.Max.X)
                    || !Guard.IsFinite(extents.Max.Y)
                    || !Guard.IsFinite(extents.Max.Z)
                    || extents.Min.X > extents.Max.X
                    || extents.Min.Y > extents.Max.Y
                    || extents.Min.Z > extents.Max.Z
                )
                {
                    box = DisplayBox.Empty;
                    minZ = 0.0;
                    maxZ = 0.0;
                    return false;
                }

                double minX = double.PositiveInfinity;
                double minY = double.PositiveInfinity;
                double loZ = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double maxY = double.NegativeInfinity;
                double hiZ = double.NegativeInfinity;

                for (int ix = 0; ix < 2; ix++)
                {
                    double x = ix == 0 ? extents.Min.X : extents.Max.X;

                    for (int iy = 0; iy < 2; iy++)
                    {
                        double y = iy == 0 ? extents.Min.Y : extents.Max.Y;

                        for (int iz = 0; iz < 2; iz++)
                        {
                            double z = iz == 0 ? extents.Min.Z : extents.Max.Z;
                            GeoPoint3 p = transform.Transform(new GeoPoint3(x, y, z));

                            if (!Guard.IsFinite(p.X) || !Guard.IsFinite(p.Y) || !Guard.IsFinite(p.Z))
                            {
                                box = DisplayBox.Empty;
                                minZ = 0.0;
                                maxZ = 0.0;
                                return false;
                            }

                            if (p.X < minX)
                            {
                                minX = p.X;
                            }

                            if (p.Y < minY)
                            {
                                minY = p.Y;
                            }

                            if (p.Z < loZ)
                            {
                                loZ = p.Z;
                            }

                            if (p.X > maxX)
                            {
                                maxX = p.X;
                            }

                            if (p.Y > maxY)
                            {
                                maxY = p.Y;
                            }

                            if (p.Z > hiZ)
                            {
                                hiZ = p.Z;
                            }
                        }
                    }
                }

                box = new DisplayBox(minX, minY, maxX, maxY);
                minZ = loZ;
                maxZ = hiZ;
                return true;
            }
            catch (InvalidOperationException)
            {
                box = DisplayBox.Empty;
                minZ = 0.0;
                maxZ = 0.0;
                return false;
            }
        }

        /// <summary>Whether <paramref name="layerName"/> is frozen in <paramref name="database"/>.</summary>
        internal static bool IsLayerFrozen(DxfDatabase database, string layerName)
        {
            if (database == null || string.IsNullOrEmpty(layerName))
            {
                return false;
            }

            return database.LayerTable.Has(layerName) && database.LayerTable[layerName].IsFrozen;
        }

        /// <summary>Computes finite 3D extents for an entity as AutoCAD's ZOOM Extents / EXTMIN counts it.</summary>
        private static bool TryEntityBounds3(
            DxfDatabase database,
            DxfEntity entity,
            bool isPaper,
            out GeoPoint3 min,
            out GeoPoint3 max
        )
        {
            min = default;
            max = default;

            if (
                entity == null
                || entity.IsErased
                || !entity.Visible
                || entity is DxfXline
                || entity is DxfRay
                || (isPaper && entity is DxfViewport vp && vp.Number == 1)
                || IsLayerFrozen(database, entity.Layer)
            )
            {
                return false;
            }

            try
            {
                GeoAabb3 extents = entity is DxfMInsertBlock array
                    ? array.EveryCellExtents
                    : CadSolids.ExtentsOf(CadDefinitionWords.Shown(entity));

                if (
                    !Guard.IsFinite(extents.Min.X)
                    || !Guard.IsFinite(extents.Min.Y)
                    || !Guard.IsFinite(extents.Min.Z)
                    || !Guard.IsFinite(extents.Max.X)
                    || !Guard.IsFinite(extents.Max.Y)
                    || !Guard.IsFinite(extents.Max.Z)
                    || extents.Min.X > extents.Max.X
                    || extents.Min.Y > extents.Max.Y
                    || extents.Min.Z > extents.Max.Z
                )
                {
                    return false;
                }

                min = extents.Min;
                max = extents.Max;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>
        /// Scales the view: nX scales it as it is about its centre; n alone keeps the current centre and sets
        /// <c>VIEWSIZE</c> from the space's limits fitted to the view aspect divided by n, matching AutoCAD 2021.
        /// </summary>
        internal static void Scaled(CadView view, DisplayBox limits, DisplayBox extents, double factor, bool relative)
        {
            if (relative)
            {
                view.ZoomAt(view.Width / 2.0, view.Height / 2.0, factor);
                return;
            }

            DisplayBox basis = !limits.IsEmpty ? limits : extents;

            if (basis.IsEmpty)
            {
                view.ZoomAt(view.Width / 2.0, view.Height / 2.0, factor);
                return;
            }

            double aspect = LayoutViewAspect(view);
            double baseHeight = Math.Max(basis.Height, basis.Width / aspect);
            view.ZoomToHeight(view.CenterX, view.CenterY, baseHeight / factor);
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
        /// its view as it is; n alone keeps the current centre and sets view height from model limits fitted to the viewport aspect divided by n.
        /// </summary>
        internal static void ScaleViewport(
            DxfViewport viewport,
            DisplayBox limits,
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
            else if (relative)
            {
                height /= factor;
            }
            else
            {
                DisplayBox basis = !limits.IsEmpty ? limits : extents;

                if (!basis.IsEmpty && viewport.Width > 0.0 && viewport.Height > 0.0)
                {
                    double aspect = viewport.Width / viewport.Height;
                    double baseHeight = Math.Max(basis.Height, basis.Width / aspect);
                    height = baseHeight / factor;
                }
                else
                {
                    height /= factor;
                }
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
        internal static void Regen(CadCommandSession session, bool stoppable = false)
        {
            // Points of a relative size take the size of the view regenerated in, as AutoCAD's.
            if (session.View != null)
            {
                session.Document.PointViewHeight = session.WorkView.VisibleBox.Height;
            }

            // The fields are evaluated again where FIELDEVAL has the regen bit.
            session.Document.UpdateFields(CadFieldContexts.Regen, CadCommands.VariableLookup(session));
            session.ClearTemporaryGraphics();

            // Only REGEN itself may be stopped: VIEWRES, Options and a plugin's Editor.Regen have nothing to cancel. With no window
            // to hear Esc the lists are made as they are asked for.
            if (!stoppable || session.Progress.CancelPoll == null)
            {
                session.Document.Regen();
                return;
            }

            using (
                CadProgressMeter meter = session.Progress.Start(
                    CadTexts.Get("cmd.zoom.regenerating-model"),
                    "objects",
                    true
                )
            )
            {
                session.Document.RegenHeard(meter, session.Document.WorkingSpace);
            }
        }
    }
}
