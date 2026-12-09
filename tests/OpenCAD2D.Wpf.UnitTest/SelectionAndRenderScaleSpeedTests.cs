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
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Correctness and scale guards for selection, dashed rendering, highlight gathering, grid redraws, and multi-handle
    /// pick lookups: <see cref="CadCanvas"/> and <see cref="CadTilesView"/> grip selection without sorting every selected
    /// handle (SPD-02), per-render dash effect reuse in <see cref="SkiaCanvasRenderer"/> (SPD-03), highlight item gathering
    /// without per-handle arrays via <see cref="PickIndex.IndicesOfHandles"/> (SPD-05), and grid pixel buffer reuse in
    /// <see cref="CadCanvas"/> (SPD-10).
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

            // Within GRIPOBJLIMIT (100): cover the grip-building path end-to-end against sorted ShownGrips.
            List<string> atLimit = handles.Take(100).ToList();
            var expectedAtLimitHandles = new List<string>(atLimit);
            expectedAtLimitHandles.Sort(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, CadGrip>> expectedAtLimit = CadCanvas.ShownGrips(
                document,
                expectedAtLimitHandles,
                0.0
            );
            Assert.Equal(300, expectedAtLimit.Count);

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

                    // 1. Over GRIPOBJLIMIT (100 000 > 100): returns empty in O(1) well under 256 KB.
                    findGrips.Invoke(canvas, null);
                    long allocated = AllocatedBytes(() => findGrips.Invoke(canvas, null));
                    var actualList = (IList)gripsField.GetValue(canvas);
                    Assert.NotNull(actualList);
                    Assert.Empty(actualList);
                    Assert.True(
                        allocated < 256 * 1024,
                        "FindGrips allocated "
                            + (allocated / 1024.0).ToString("F1", CultureInfo.InvariantCulture)
                            + " KB for 100 000 selected handles."
                    );

                    // 2. At GRIPOBJLIMIT (100): builds all 300 grips in handle order matching ShownGrips.
                    document.Selection.Set(atLimit);
                    findGrips.Invoke(canvas, null);
                    actualList = (IList)gripsField.GetValue(canvas);
                    Assert.Equal(expectedAtLimit.Count, actualList.Count);

                    PropertyInfo handleProp = actualList[0].GetType().GetProperty("Handle");
                    PropertyInfo gripProp = actualList[0].GetType().GetProperty("Grip");

                    for (int i = 0; i < expectedAtLimit.Count; i++)
                    {
                        string gotHandle = (string)handleProp.GetValue(actualList[i]);
                        var gotGrip = (CadGrip)gripProp.GetValue(actualList[i]);
                        Assert.Equal(expectedAtLimit[i].Key, gotHandle);
                        Assert.Equal(expectedAtLimit[i].Value.Point.X, gotGrip.Point.X, 12);
                        Assert.Equal(expectedAtLimit[i].Value.Point.Y, gotGrip.Point.Y, 12);
                        Assert.Equal(expectedAtLimit[i].Value.Kind, gotGrip.Kind);
                    }
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void CadTilesView_Grips_WithAHundredThousandSelected_MatchesFullSortWithoutCopyingAllHandles()
        {
            const int count = 100_000;
            CadDocument document = MakeLines(count, out List<string> handles);
            document.GetDisplay(document.ModelSpace);
            document.Selection.Set(handles);

            List<string> atLimit = handles.Take(100).ToList();
            var expectedAtLimitHandles = new List<string>(atLimit);
            expectedAtLimitHandles.Sort(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, CadGrip>> expectedAtLimit = CadCanvas.ShownGrips(
                document,
                expectedAtLimitHandles,
                0.0
            );
            Assert.Equal(300, expectedAtLimit.Count);

            OnSta(() =>
            {
                var model = new MainViewModel();
                model.OpenDocument(document);
                var options = new CanvasOptions { Selected = document.Selection.Handles };
                var tilesView = new CadTilesView();
                tilesView.Attach(model, options);

                MethodInfo gripsMethod = typeof(CadTilesView).GetMethod(
                    "Grips",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.NotNull(gripsMethod);

                // 1. Over GRIPOBJLIMIT (100 000 > 100): returns empty in O(1) well under 256 KB.
                gripsMethod.Invoke(tilesView, new object[] { 0.0 });
                List<KeyValuePair<string, CadGrip>> actual = null;
                long allocated = AllocatedBytes(() =>
                    actual = (List<KeyValuePair<string, CadGrip>>)gripsMethod.Invoke(tilesView, new object[] { 0.0 })
                );

                Assert.NotNull(actual);
                Assert.Empty(actual);
                Assert.True(
                    allocated < 256 * 1024,
                    "CadTilesView.Grips allocated "
                        + (allocated / 1024.0).ToString("F1", CultureInfo.InvariantCulture)
                        + " KB for 100 000 selected handles."
                );

                // 2. At GRIPOBJLIMIT (100): builds all 300 grips in handle order matching ShownGrips.
                document.Selection.Set(atLimit);
                actual = (List<KeyValuePair<string, CadGrip>>)gripsMethod.Invoke(tilesView, new object[] { 0.0 });
                Assert.Equal(expectedAtLimit.Count, actual.Count);

                for (int i = 0; i < expectedAtLimit.Count; i++)
                {
                    Assert.Equal(expectedAtLimit[i].Key, actual[i].Key);
                    Assert.Equal(expectedAtLimit[i].Value.Point.X, actual[i].Value.Point.X, 12);
                    Assert.Equal(expectedAtLimit[i].Value.Point.Y, actual[i].Value.Point.Y, 12);
                    Assert.Equal(expectedAtLimit[i].Value.Kind, actual[i].Value.Kind);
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

            // QTEXTMODE on: a dashed line, a quick text on the same DASHED linetype (which clears the bound effect without
            // disposing it), and a second dashed line with the identical dash key right after must match uncached rendering
            // pixel for pixel, and the second line must still be drawn dashed.
            {
                var qDb = new DxfDatabase("AC1027") { Qtextmode = true };
                var qDash = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
                qDash.SetDashLengthAt(0, 10.0);
                qDash.SetDashLengthAt(1, -5.0);
                qDb.LinetypeTable.Add(qDash);
                qDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(230, 20, 0)) { Linetype = "DASHED" }
                );
                qDb.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(20, 60, 0),
                        Height = 16.0,
                        TextString = "QUICK TEXT",
                        Linetype = "DASHED",
                    }
                );
                qDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 110, 0), new GeoPoint3(230, 110, 0)) { Linetype = "DASHED" }
                );

                CadDocument qDoc = CadDocument.From(qDb, "qtext-dash.dxf");
                DisplayList2 qList = qDoc.GetDisplay(qDoc.ModelSpace);
                Assert.Contains(qList.Items, i => i is DisplayText2 t && t.IsQuick);

                var qView = new CadView(320, 160);
                qView.ZoomTo(new DisplayBox(0, 0, 240, 130));

                using (var batched = new SKBitmap(320, 160))
                using (var single = new SKBitmap(320, 160))
                using (var cBatched = new SKCanvas(batched))
                using (var cSingle = new SKCanvas(single))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(cBatched, qDoc, qDoc.ModelSpace, qView, options);
                    cSingle.Clear(SKColors.Black);

                    foreach (DisplayItem2 item in qList.Items)
                    {
                        renderer.RenderItems(cSingle, qDoc, qDoc.ModelSpace, qView, options, new[] { item });
                    }

                    Assert.Equal(single.Bytes, batched.Bytes);

                    // Verify the second dashed line (y = 110, drawn right after the quick text) actually has both ink and gaps.
                    qView.DrawingToPixel(10.0, 110.0, out double sx0, out double sy);
                    qView.DrawingToPixel(230.0, 110.0, out double sx1, out _);
                    int py = (int)Math.Round(sy);
                    int xStart = (int)Math.Ceiling(sx0) + 2;
                    int xEnd = (int)Math.Floor(sx1) - 2;
                    int ink = 0;
                    int gaps = 0;

                    for (int x = xStart; x <= xEnd; x++)
                    {
                        if (batched.GetPixel(x, py).Red > 128)
                        {
                            ink++;
                        }
                        else
                        {
                            gaps++;
                        }
                    }

                    Assert.True(
                        ink > 20 && gaps > 10,
                        "Second line after quick text was not dashed: ink=" + ink + ", gaps=" + gaps
                    );
                }
            }

            // Plot pen linetype override: color 1 overrides dashes with pen linetype 1, color 3 overrides to solid (0),
            // while color 7 keeps the object's DASHED linetype from the cache. Compare against rendering each line in its
            // own single-entity RenderPlot call (no cache sharing across items) and check each row's dash pattern.
            using (var folder = new TestFolder())
            {
                CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
                sheet.StyleForColorIndex(1).Linetype = 1;
                sheet.StyleForColorIndex(3).Linetype = 0;
                sheet.Save(Path.Combine(folder.FullPath, "dash-pen.ctb"));

                (double y, short color)[] spec = { (20.0, 7), (40.0, 1), (60.0, 3), (80.0, 7) };

                DxfDatabase NewPlotDb()
                {
                    var pdb = new DxfDatabase("AC1027");
                    var plotDash = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
                    plotDash.SetDashLengthAt(0, 10.0);
                    plotDash.SetDashLengthAt(1, -5.0);
                    pdb.LinetypeTable.Add(plotDash);
                    return pdb;
                }

                DxfDatabase plotDb = NewPlotDb();

                foreach ((double y, short color) in spec)
                {
                    plotDb.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(10, y, 0), new GeoPoint3(190, y, 0))
                        {
                            Linetype = "DASHED",
                            ColorIndex = color,
                        }
                    );
                }

                CadDocument plotDoc = CadDocument.From(plotDb, "dash-plot.dxf");
                plotDoc.PlotStyleFolder = folder.FullPath;
                var settings = new CadPlotSettings
                {
                    Area = CadPlotArea.Window,
                    Window = new DisplayBox(0, 0, 200, 100),
                    FitToPaper = false,
                    PaperUnits = 1,
                    DrawingUnits = 1,
                    StyleSheet = "dash-pen.ctb",
                    PlotLineweights = false,
                };
                CadPlotPage page = CadPlotPage.Compute(plotDoc, plotDoc.ModelSpace, settings, DisplayBox.Empty);
                const double scale = 2.0;
                int bmpWidth = (int)Math.Ceiling(page.SheetWidth * scale);
                int bmpHeight = (int)Math.Ceiling(page.SheetHeight * scale);
                var sheetToCanvas = new Affine2(scale, 0.0, 0.0, -scale, 0.0, bmpHeight);

                using (var batched = new SKBitmap(bmpWidth, bmpHeight))
                using (var single = new SKBitmap(bmpWidth, bmpHeight))
                using (var cBatched = new SKCanvas(batched))
                using (var cSingle = new SKCanvas(single))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    cBatched.Clear(SKColors.White);
                    renderer.RenderPlot(cBatched, plotDoc, plotDoc.ModelSpace, page, settings, sheetToCanvas, scale);

                    // Reference: each line rendered in its own isolated RenderPlot call (zero cross-item dash cache).
                    cSingle.Clear(SKColors.White);

                    foreach ((double y, short color) in spec)
                    {
                        DxfDatabase oneDb = NewPlotDb();
                        oneDb.ModelSpace.AppendEntity(
                            new DxfLine(new GeoPoint3(10, y, 0), new GeoPoint3(190, y, 0))
                            {
                                Linetype = "DASHED",
                                ColorIndex = color,
                            }
                        );
                        CadDocument oneDoc = CadDocument.From(oneDb, "one-plot.dxf");
                        oneDoc.PlotStyleFolder = folder.FullPath;
                        renderer.RenderPlot(cSingle, oneDoc, oneDoc.ModelSpace, page, settings, sheetToCanvas, scale);
                    }

                    Assert.Equal(single.Bytes, batched.Bytes);

                    // Verify actual ink patterns on each plotted row.
                    Affine2 drawToPx = page.DrawingToSheet.Then(sheetToCanvas);
                    bool[] InkMask(double y)
                    {
                        int x0 = (int)Math.Ceiling(drawToPx.X(12.0, y));
                        int x1 = (int)Math.Floor(drawToPx.X(188.0, y));
                        int py = (int)Math.Round(drawToPx.Y(100.0, y));
                        var mask = new bool[x1 - x0 + 1];

                        for (int x = x0; x <= x1; x++)
                        {
                            SKColor px = batched.GetPixel(x, py);
                            mask[x - x0] = px.Red < 240 || px.Green < 240 || px.Blue < 240;
                        }

                        return mask;
                    }

                    bool[] row1ObjDash = InkMask(20.0);
                    bool[] row2PenDash = InkMask(40.0);
                    bool[] row3PenSolid = InkMask(60.0);
                    bool[] row4ObjDash = InkMask(80.0);

                    Assert.Contains(row1ObjDash, b => b);
                    Assert.Contains(row1ObjDash, b => !b);
                    Assert.Equal(row1ObjDash, row4ObjDash);
                    Assert.All(row3PenSolid, b => Assert.True(b));
                    Assert.Contains(row2PenDash, b => b);
                    Assert.Contains(row2PenDash, b => !b);
                    Assert.NotEqual(row1ObjDash, row2PenDash);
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
        public void PickIndex_IndicesOfHandles_ReturnsSortedUniquePlacesAcrossRunsAndFallbackLists()
        {
            // RunsByHandle path (display list built by CadDocument with multi-item block inserts and lines).
            var db = new DxfDatabase("AC1027");
            var blk = new DxfBlockTableRecord { Name = "PAIR" };
            db.BlockTable.Add(blk);
            blk.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            blk.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));

            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0));
            var ins = new DxfBlockReference(new GeoPoint3(20, 0, 0), blk);
            var last = new DxfLine(new GeoPoint3(40, 0, 0), new GeoPoint3(50, 0, 0));
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(ins);
            db.ModelSpace.AppendEntity(last);

            CadDocument document = CadDocument.From(db, "pick-handles.dxf");
            PickIndex runIndex = document.GetPickIndex(document.ModelSpace);

            // Single handle (multi-item insert).
            Assert.Equal(runIndex.IndicesOf(ins.Handle), runIndex.IndicesOfHandles(new[] { ins.Handle }));

            // Out of order, duplicated, mixed-case, null, empty, unknown.
            string[] query =
            {
                last.Handle,
                null,
                string.Empty,
                ins.Handle.ToLowerInvariant(),
                "NOSUCH",
                first.Handle.ToUpperInvariant(),
                ins.Handle.ToUpperInvariant(),
            };
            List<int> expected = query
                .Where(h => !string.IsNullOrEmpty(h))
                .SelectMany(h => runIndex.IndicesOf(h))
                .Distinct()
                .OrderBy(i => i)
                .ToList();
            Assert.Equal(expected, runIndex.IndicesOfHandles(query));
            Assert.Empty(runIndex.IndicesOfHandles(null));
            Assert.Empty(runIndex.IndicesOfHandles(Array.Empty<string>()));

            // ByHandle() fallback path (a loose DisplayList2 with no runs).
            var loose = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            loose.Add(new DisplayPolyline2(new[] { 0.0, 0.0, 1.0, 0.0 }, false, style, "A1", "0"));
            loose.Add(new DisplayPolyline2(new[] { 2.0, 0.0, 3.0, 0.0 }, false, style, "B2", "0"));
            loose.Add(new DisplayPolyline2(new[] { 4.0, 0.0, 5.0, 0.0 }, false, style, "A1", "0"));
            var looseIndex = new PickIndex(loose);

            Assert.Equal(new[] { 0, 2 }, looseIndex.IndicesOfHandles(new[] { "a1" }));
            Assert.Equal(new[] { 0, 1, 2 }, looseIndex.IndicesOfHandles(new[] { "B2", "a1", "A1", "", null, "Z9" }));
        }
    }
}
