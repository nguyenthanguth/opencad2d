using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Correctness and scale guards for selection, dashed rendering, highlight gathering, grid redraws, and drag ghosts:
    /// <see cref="CadCanvas"/> grip selection without sorting every selected handle (SPD-02), per-render dash effect reuse
    /// in <see cref="SkiaCanvasRenderer"/> (SPD-03), highlight item gathering without per-handle arrays (SPD-05), grid pixel
    /// buffer reuse in <see cref="CadCanvas"/> (SPD-10), and indexed <see cref="CadGhost"/> lookup for small selections
    /// (SPD-01).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class SelectionAndRenderScaleSpeedTests
    {
        private static CadDocument MakeLines(int count, out List<string> handles, bool dashed = false)
        {
            var db = new DxfDatabase("AC1027");

            if (dashed)
            {
                var lt = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
                lt.SetDashLengthAt(0, 10.0);
                lt.SetDashLengthAt(1, -5.0);
                db.LinetypeTable.Add(lt);
            }

            handles = new List<string>(count);

            for (int i = 0; i < count; i++)
            {
                double x = (i % 100) * 15.0;
                double y = (i / 100) * 1.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 14.0, y, 0));

                if (dashed)
                {
                    line.Linetype = "DASHED";
                }

                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            return CadDocument.From(db, dashed ? "scale-dashed.dxf" : "scale-lines.dxf");
        }

        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                throw new InvalidOperationException(failure.Message, failure);
            }
        }

        private static long AllocatedBytes(Action work)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            work();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Fact]
        public void FindGrips_WithAHundredThousandSelected_MatchesFullSortWithoutCopyingAllHandles()
        {
            const int count = 100_000;
            CadDocument document = MakeLines(count, out List<string> handles);
            document.GetDisplay(document.ModelSpace);
            document.Selection.Set(handles);

            var expectedHandles = new List<string>(document.Selection.Handles);
            expectedHandles.Sort(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, CadGrip>> expected = CadCanvas.ShownGrips(document, expectedHandles, 0.0);

            OnSta(() =>
            {
                var canvas = new CadCanvas { Document = document, Space = document.ModelSpace };

                try
                {
                    MethodInfo findGrips = typeof(CadCanvas).GetMethod(
                        "FindGrips",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    FieldInfo gripsField = typeof(CadCanvas).GetField(
                        "_grips",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(findGrips);
                    Assert.NotNull(gripsField);

                    // Warmup before measuring allocations.
                    findGrips.Invoke(canvas, null);

                    long allocated = AllocatedBytes(() => findGrips.Invoke(canvas, null));
                    var actualList = (IList)gripsField.GetValue(canvas);
                    Assert.NotNull(actualList);
                    Assert.Equal(expected.Count, actualList.Count);

                    PropertyInfo handleProp = actualList[0].GetType().GetProperty("Handle");
                    PropertyInfo gripProp = actualList[0].GetType().GetProperty("Grip");

                    for (int i = 0; i < expected.Count; i++)
                    {
                        string gotHandle = (string)handleProp.GetValue(actualList[i]);
                        var gotGrip = (CadGrip)gripProp.GetValue(actualList[i]);
                        Assert.Equal(expected[i].Key, gotHandle);
                        Assert.Equal(expected[i].Value.Point.X, gotGrip.Point.X, 12);
                        Assert.Equal(expected[i].Value.Point.Y, gotGrip.Point.Y, 12);
                        Assert.Equal(expected[i].Value.Kind, gotGrip.Kind);
                    }

                    // Copying and sorting 100 000 handles takes ~950 KB; keeping only the first 100 stays well under 256 KB.
                    Assert.True(
                        allocated < 256 * 1024,
                        "FindGrips allocated "
                            + (allocated / 1024.0).ToString("F1", CultureInfo.InvariantCulture)
                            + " KB for 100 000 selected handles."
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void FindGrips_OnALayoutWithOverAHundredSelected_StillKeepsViewportTagsPastTheLimit()
        {
            var db = new DxfDatabase("AC1027");
            CadTemplate.UseMillimetreSheet(db);
            DxfLayout layout = db.Layouts.Single(l => l.LayoutName == "Layout1");
            layout.Initialize();
            var handles = new List<string>();

            for (int i = 0; i < 150; i++)
            {
                var line = new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0));
                layout.BlockTableRecord.AppendEntity(line);
                handles.Add(line.Handle);
            }

            // Added after 150 lines so its handle sorts after the first 100 selected handles.
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(120, 100, 0),
                Width = 80,
                Height = 60,
                ViewHeight = 600,
                ViewCenter = new GeoPoint2(0, 0),
                On = true,
            };
            layout.BlockTableRecord.AppendEntity(viewport);
            handles.Add(viewport.Handle);

            CadDocument document = CadDocument.From(db, "layout-grips.dxf");
            CadSpace paper = document.Spaces.Single(s => !s.IsModel);
            document.GetDisplay(paper);
            document.Selection.Set(handles);

            OnSta(() =>
            {
                var canvas = new CadCanvas { Document = document, Space = paper };

                try
                {
                    MethodInfo findGrips = typeof(CadCanvas).GetMethod(
                        "FindGrips",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    FieldInfo tagsField = typeof(CadCanvas).GetField(
                        "_tags",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    findGrips.Invoke(canvas, null);
                    var tags = (IList)tagsField.GetValue(canvas);
                    Assert.NotNull(tags);
                    Assert.Single(tags);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void DashedLinesRender_CachesPathEffectPerRender_WithIdenticalPixelsAcrossZoomsPhasesAndPlotPens()
        {
            // Part 1: pixel-for-pixel equality across zooms, patterns, phases, and text on dashed layers.
            var db = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 10.0);
            dashed.SetDashLengthAt(1, -5.0);
            db.LinetypeTable.Add(dashed);
            var center = new DxfLinetypeTableRecord { Name = "CENTER", NumDashes = 4 };
            center.SetDashLengthAt(0, 16.0);
            center.SetDashLengthAt(1, -3.0);
            center.SetDashLengthAt(2, 4.0);
            center.SetDashLengthAt(3, -3.0);
            db.LinetypeTable.Add(center);
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";

            var items = new List<DisplayItem2>();
            double[] dashPattern = { 10.0, 5.0 };
            double[] centerPattern = { 16.0, 3.0, 4.0, 3.0 };

            // Lines sharing pattern/phase and lines with distinct phases and scales.
            for (int i = 0; i < 12; i++)
            {
                double y = 10.0 + i * 12.0;
                double[] pattern = i % 3 == 0 ? (double[])centerPattern.Clone() : (double[])dashPattern.Clone();
                double phase = (i % 4) * 3.25;
                var style = new DisplayStyle(0xFFFFFF, 0.0, pattern, phase);
                items.Add(new DisplayPolyline2(new[] { 10.0, y, 240.0, y }, false, style, "H" + i, "0"));
            }

            // Include a real document with SHX text and quick text on dashed linetype to verify non-dashed text does not dispose cached effects.
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(240, 10, 0)) { Linetype = "DASHED" }
            );
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(20, 40, 0),
                    Height = 14.0,
                    TextString = "SHX DASH",
                    Linetype = "DASHED",
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(240, 80, 0))
                {
                    Linetype = "DASHED",
                    LinetypeScale = 2.0,
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(10, 110, 0), new GeoPoint3(240, 110, 0)) { Linetype = "CENTER" }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(10, 140, 0), new GeoPoint3(240, 140, 0)) { Linetype = "DASHED" }
            );

            CadDocument sampleDoc = CadDocument.From(db, "dash-pixels.dxf");
            DisplayList2 sampleList = sampleDoc.GetDisplay(sampleDoc.ModelSpace);
            var options = new CanvasOptions();

            foreach (double zoomFactor in new[] { 0.12, 1.0, 3.5 })
            {
                var view = new CadView(320, 220);
                view.ZoomTo(new DisplayBox(0, 0, 260, 180));
                view.ZoomAt(160, 110, zoomFactor);

                using (var batched = new SKBitmap(320, 220))
                using (var single = new SKBitmap(320, 220))
                using (var cBatched = new SKCanvas(batched))
                using (var cSingle = new SKCanvas(single))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    // Custom items with varied DashPhases: all in one RenderItems vs one item per RenderItems.
                    cBatched.Clear(SKColors.Black);
                    renderer.RenderItems(cBatched, sampleDoc, sampleDoc.ModelSpace, view, options, items);

                    cSingle.Clear(SKColors.Black);

                    foreach (DisplayItem2 item in items)
                    {
                        renderer.RenderItems(cSingle, sampleDoc, sampleDoc.ModelSpace, view, options, new[] { item });
                    }

                    Assert.Equal(single.Bytes, batched.Bytes);

                    // Full document (lines + SHX text on DASHED): Render vs one item per RenderItems.
                    renderer.Render(cBatched, sampleDoc, sampleDoc.ModelSpace, view, options);
                    cSingle.Clear(SKColors.Black);

                    foreach (DisplayItem2 item in sampleList.Items)
                    {
                        if (item.Bounds.Intersects(view.VisibleBox))
                        {
                            renderer.RenderItems(
                                cSingle,
                                sampleDoc,
                                sampleDoc.ModelSpace,
                                view,
                                options,
                                new[] { item }
                            );
                        }
                    }

                    Assert.Equal(single.Bytes, batched.Bytes);
                }
            }

            // Plot pen linetype override: color 1 overrides dashes with pen linetype 1, color 3 overrides to solid (0),
            // while color 7 keeps the object's DASHED linetype from the cache.
            using (var folder = new TestFolder())
            {
                CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
                sheet.StyleForColorIndex(1).Linetype = 1;
                sheet.StyleForColorIndex(3).Linetype = 0;
                sheet.Save(Path.Combine(folder.FullPath, "dash-pen.ctb"));

                var plotDb = new DxfDatabase("AC1027");
                var plotDash = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
                plotDash.SetDashLengthAt(0, 10.0);
                plotDash.SetDashLengthAt(1, -5.0);
                plotDb.LinetypeTable.Add(plotDash);
                plotDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(190, 20, 0))
                    {
                        Linetype = "DASHED",
                        ColorIndex = 7,
                    }
                );
                plotDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 40, 0), new GeoPoint3(190, 40, 0))
                    {
                        Linetype = "DASHED",
                        ColorIndex = 1,
                    }
                );
                plotDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 60, 0), new GeoPoint3(190, 60, 0))
                    {
                        Linetype = "DASHED",
                        ColorIndex = 3,
                    }
                );
                plotDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(190, 80, 0))
                    {
                        Linetype = "DASHED",
                        ColorIndex = 7,
                    }
                );

                CadDocument plotDoc = CadDocument.From(plotDb, "dash-plot.dxf");
                plotDoc.PlotStyleFolder = folder.FullPath;
                var settings = new CadPlotSettings
                {
                    Area = CadPlotArea.Extents,
                    StyleSheet = "dash-pen.ctb",
                    PlotLineweights = false,
                };
                CadPlotPage page = CadPlotPage.Compute(plotDoc, plotDoc.ModelSpace, settings, DisplayBox.Empty);
                var sheetToCanvas = new Affine2(1.0, 0.0, 0.0, -1.0, 0.0, page.SheetHeight);

                using (var bmp = new SKBitmap((int)Math.Ceiling(page.SheetWidth), (int)Math.Ceiling(page.SheetHeight)))
                using (var skc = new SKCanvas(bmp))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    skc.Clear(SKColors.White);
                    renderer.RenderPlot(skc, plotDoc, plotDoc.ModelSpace, page, settings, sheetToCanvas);
                    byte[] firstPlot = bmp.Bytes;

                    // Rendering a second time proves no cached or owned path effect was double-disposed or leaked.
                    skc.Clear(SKColors.White);
                    renderer.RenderPlot(skc, plotDoc, plotDoc.ModelSpace, page, settings, sheetToCanvas);
                    Assert.Equal(firstPlot, bmp.Bytes);
                }
            }

            // Part 2: 20 000 visible dashed lines in one Render must reuse the cached SKPathEffect rather than allocating per line.
            CadDocument bigDash = MakeLines(20_000, out _, dashed: true);
            DisplayList2 bigList = bigDash.GetDisplay(bigDash.ModelSpace);
            var bigView = new CadView(1600, 1000);
            bigView.ZoomTo(bigList.Bounds);

            using (var bitmap = new SKBitmap(1600, 1000))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                // Warmup.
                renderer.Render(canvas, bigDash, bigDash.ModelSpace, bigView, options);

                long allocated = AllocatedBytes(() =>
                    renderer.Render(canvas, bigDash, bigDash.ModelSpace, bigView, options)
                );

                // Without caching, 20 000 dashed lines allocate ~2.8 MB of float[] and SKPathEffect wrappers per render.
                Assert.True(
                    allocated < 800 * 1024,
                    "Render of 20 000 dashed lines allocated "
                        + (allocated / 1024.0).ToString("F1", CultureInfo.InvariantCulture)
                        + " KB."
                );
            }
        }

        [Fact]
        public void RenderHighlight_VisibleItems_MatchesFullScanAndAvoidsPerHandleArrays()
        {
            const int count = 50_000;
            CadDocument document = MakeLines(count, out List<string> handles, dashed: true);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
            document.Selection.Set(handles);

            var viewOut = new CadView(1600, 1000);
            viewOut.ZoomTo(list.Bounds);
            var viewIn = new CadView(1600, 1000);
            viewIn.ZoomTo(list.Bounds);
            viewIn.ZoomAt(800, 500, 20.0);

            MethodInfo visibleItems = typeof(SkiaCanvasRenderer).GetMethod(
                "VisibleItems",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(visibleItems);

            List<DisplayItem2> ReferenceVisible(CadView view, IEnumerable<string> wantedHandles)
            {
                var wanted = new HashSet<string>(wantedHandles, StringComparer.OrdinalIgnoreCase);
                DisplayBox box = view.VisibleBox;
                var expected = new List<DisplayItem2>();

                foreach (DisplayItem2 item in list.Items)
                {
                    if (
                        !string.IsNullOrEmpty(item.Handle)
                        && wanted.Contains(item.Handle)
                        && item.Bounds.Intersects(box)
                    )
                    {
                        expected.Add(item);
                    }
                }

                return expected;
            }

            // Correctness across small selection, full HashSet selection, List selection, duplicates/case, zoomed out and zoomed in.
            var smallHandles = new[]
            {
                handles[40_000].ToLowerInvariant(),
                handles[10],
                handles[10].ToUpperInvariant(),
                "NOSUCH",
                handles[25_000],
            };

            foreach (CadView view in new[] { viewOut, viewIn })
            {
                var gotSmall =
                    (List<DisplayItem2>)
                        visibleItems.Invoke(null, new object[] { document, document.ModelSpace, view, smallHandles });
                Assert.Equal(ReferenceVisible(view, smallHandles), gotSmall);

                var gotSet =
                    (List<DisplayItem2>)
                        visibleItems.Invoke(
                            null,
                            new object[] { document, document.ModelSpace, view, document.Selection.Handles }
                        );
                Assert.Equal(ReferenceVisible(view, document.Selection.Handles), gotSet);

                var gotList =
                    (List<DisplayItem2>)
                        visibleItems.Invoke(null, new object[] { document, document.ModelSpace, view, handles });
                Assert.Equal(ReferenceVisible(view, handles), gotList);
            }

            // Pixel-for-pixel equality of single-threaded vs multi-threaded RenderHighlight on dashed selected lines.
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(800, 500))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                var view = new CadView(800, 500);
                view.ZoomTo(list.Bounds);
                renderer.RenderScene(canvas, document, document.ModelSpace, view, options);
                byte[] scene = bitmap.Bytes;

                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    options,
                    document.Selection.Handles,
                    false
                );
                byte[] singleThread = bitmap.Bytes;

                Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    options,
                    document.Selection.Handles,
                    false,
                    pixels
                );
                byte[] multiThread = bitmap.Bytes;

                Assert.NotEqual(scene, singleThread);
                Assert.Equal(singleThread, multiThread);
            }

            // Allocation guard: VisibleItems for 50 000 selected handles via Selection.Handles must not allocate 50 000 int[] arrays (~2.4 MB).
            visibleItems.Invoke(
                null,
                new object[] { document, document.ModelSpace, viewOut, document.Selection.Handles }
            );
            long allocated = AllocatedBytes(() =>
                visibleItems.Invoke(
                    null,
                    new object[] { document, document.ModelSpace, viewOut, document.Selection.Handles }
                )
            );

            Assert.True(
                allocated < 900 * 1024,
                "VisibleItems allocated "
                    + (allocated / 1024.0).ToString("F1", CultureInfo.InvariantCulture)
                    + " KB for 50 000 selected handles."
            );
        }

        [Fact]
        public void DrawGrid_ReusesPixelBuffersAcrossRedrawsAndResizes_WithIdenticalPixels()
        {
            OnSta(() =>
            {
                var db = new DxfDatabase("AC1027");
                CadDocument document = CadDocument.From(db, "grid-reuse.dxf");
                var canvas = new CadCanvas
                {
                    Document = document,
                    Space = document.ModelSpace,
                    ShowGrid = true,
                };
                var referenceCanvas = new CadCanvas
                {
                    Document = document,
                    Space = document.ModelSpace,
                    ShowGrid = true,
                };

                try
                {
                    MethodInfo drawGrid = typeof(CadCanvas).GetMethod(
                        "DrawGrid",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(drawGrid);
                    CadUcs ucs = document.Ucs.WorkingOf(document.ModelSpace);

                    // Check both unlimited (GridDisplay = 3) and limited within LIMMIN..LIMMAX (GridDisplay = 2, which also uses `before`).
                    foreach (int display in new[] { 3, 2 })
                    {
                        canvas.GridDisplay = display;
                        referenceCanvas.GridDisplay = display;

                        using (var bmp = new SKBitmap(1600, 1200, SKColorType.Bgra8888, SKAlphaType.Premul))
                        using (var skc = new SKCanvas(bmp))
                        {
                            var view = new CadView(1600, 1200);
                            view.ZoomTo(new DisplayBox(0, 0, 400, 300));

                            // Warmup sizes the reusable buffer(s).
                            skc.Clear(SKColors.Black);
                            drawGrid.Invoke(canvas, new object[] { bmp, view, 1.0, ucs, document.ModelSpace, null });

                            // Subsequent redraw at the same size must not allocate 7.3 MB / 14.6 MB LOH arrays.
                            long allocated = AllocatedBytes(() =>
                            {
                                skc.Clear(SKColors.Black);
                                drawGrid.Invoke(
                                    canvas,
                                    new object[] { bmp, view, 1.0, ucs, document.ModelSpace, null }
                                );
                            });
                            byte[] reusedBytes = bmp.Bytes;

                            Assert.True(
                                allocated < 256 * 1024,
                                "DrawGrid (GridDisplay="
                                    + display
                                    + ") allocated "
                                    + (allocated / 1024.0).ToString("F1", CultureInfo.InvariantCulture)
                                    + " KB on redraw."
                            );

                            // Shrink to 800x600 after 1600x1200 and verify no overflow and identical pixels to a fresh canvas.
                            using (var small = new SKBitmap(800, 600, SKColorType.Bgra8888, SKAlphaType.Premul))
                            using (var smallRef = new SKBitmap(800, 600, SKColorType.Bgra8888, SKAlphaType.Premul))
                            using (var cSmall = new SKCanvas(small))
                            using (var cSmallRef = new SKCanvas(smallRef))
                            {
                                var smallView = new CadView(800, 600);
                                smallView.ZoomTo(new DisplayBox(0, 0, 400, 300));
                                cSmall.Clear(SKColors.Black);
                                drawGrid.Invoke(
                                    canvas,
                                    new object[] { small, smallView, 1.0, ucs, document.ModelSpace, null }
                                );
                                cSmallRef.Clear(SKColors.Black);
                                drawGrid.Invoke(
                                    referenceCanvas,
                                    new object[] { smallRef, smallView, 1.0, ucs, document.ModelSpace, null }
                                );
                                Assert.Equal(smallRef.Bytes, small.Bytes);
                            }

                            // Verify 1600x1200 matches reference canvas pixel for pixel.
                            skc.Clear(SKColors.Black);
                            drawGrid.Invoke(
                                referenceCanvas,
                                new object[] { bmp, view, 1.0, ucs, document.ModelSpace, null }
                            );
                            Assert.Equal(bmp.Bytes, reusedBytes);
                        }
                    }
                }
                finally
                {
                    canvas.Dispose();
                    referenceCanvas.Dispose();
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void CadGhost_PathsForFewHandlesOnLargeDrawing_MatchesOrderAndSkipsFullScan()
        {
            const int count = 100_000;
            CadDocument document = MakeLines(count, out List<string> handles);
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);

            // Reversed, duplicated and mixed-case handles: output must stay in ascending display order, each once.
            string[] target =
            {
                handles[90_000],
                handles[10].ToLowerInvariant(),
                handles[50_000],
                handles[10].ToUpperInvariant(),
            };
            var ghost = new CadGhost();
            IReadOnlyList<double[]> got = ghost.Paths(document, document.ModelSpace, target, 0.5);

            Assert.Equal(3, got.Count);
            Assert.Equal((10 % 100) * 15.0, got[0][0], 9);
            Assert.Equal((50_000 % 100) * 15.0, got[1][0], 9);
            Assert.Equal((90_000 % 100) * 15.0, got[2][0], 9);
            Assert.Equal(10 / 100 * 1.0, got[0][1], 9);
            Assert.Equal(50_000 / 100 * 1.0, got[1][1], 9);
            Assert.Equal(90_000 / 100 * 1.0, got[2][1], 9);

            // 200 gathers of 1 handle out of 100 000 lines take ~450 ms with a linear scan and ~2 ms via PickIndex.IndicesOf.
            string[] one = { handles[50_000] };
            SpeedGuard.AssertWithin(0.15, () =>
            {
                for (int i = 0; i < 200; i++)
                {
                    var fresh = new CadGhost();
                    IReadOnlyList<double[]> paths = fresh.Paths(document, document.ModelSpace, one, 0.5);
                    Assert.Single(paths);
                }
            });
        }
    }
}
