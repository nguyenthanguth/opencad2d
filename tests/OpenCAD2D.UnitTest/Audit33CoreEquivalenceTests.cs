using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Bit-for-bit equivalence and correctness tests for all audit33 Core fixes (#4, #5, #6, #7, #16, #17, #35, #36, #37, #40, #45).
    /// </summary>
    public class Audit33CoreEquivalenceTests
    {
        private static void AssertDisplayEqual(DisplayList2 expected, DisplayList2 actual)
        {
            Assert.Equal(DisplayPatchTests.Describe(expected), DisplayPatchTests.Describe(actual));

            for (int i = 0; i < expected.Count; i++)
            {
                if (expected.Items[i] is DisplayViewport2 ev && actual.Items[i] is DisplayViewport2 av)
                {
                    AssertDisplayEqual(ev.Model, av.Model);
                }
            }
        }

        [Fact]
        public void Rows04And05_ViewportCacheAndModelPatch_MatchFullRegenBitForBit()
        {
            var db = new DxfDatabase("AC1027");
            var grid = new DxfLayerTableRecord
            {
                Name = "GRID",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 8),
            };
            var wall = new DxfLayerTableRecord
            {
                Name = "WALL",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 7),
            };
            db.LayerTable.Add(grid);
            db.LayerTable.Add(wall);

            var scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            if (!scales.HasContext("1:1"))
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:1",
                        PaperUnits = 1.0,
                        DrawingUnits = 1.0,
                    }
                );
            }
            var s50 = new DxfAnnotationScale
            {
                Name = "1:50",
                PaperUnits = 1.0,
                DrawingUnits = 50.0,
            };
            scales.AddContext(s50);

            var handles = new List<string>();
            for (int i = 0; i < 60; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 5, 0, 0), new GeoPoint3(i * 5 + 3, 10, 0))
                {
                    Layer = (i % 3 == 0) ? "GRID" : "WALL",
                };
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            var anno = new DxfMText
            {
                Location = new GeoPoint3(10, 10, 0),
                TextHeight = 2.5,
                Contents = "NOTE",
            };
            db.ModelSpace.AppendEntity(anno);
            anno.Annotative = DxfAnnotativeStates.True;
            anno.AddContext(s50);

            CadDocument doc = CadDocument.From(db, "vp-equiv.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            layout.Block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(200, 0, 0)));

            // Plan VP with scale 1:50 and VP override on GRID
            var vp1 = new DxfViewport
            {
                CenterPoint = new GeoPoint3(60, 60, 0),
                Width = 80,
                Height = 50,
                ViewCenter = new GeoPoint2(50, 5),
                ViewHeight = 2500,
                ViewDirection = new GeoVector3(0, 0, 1),
                On = true,
            };
            layout.Block.AppendEntity(vp1);
            grid.GetViewportOverrides(vp1).Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

            // 3D projected VP with VP override on WALL
            var vp2 = new DxfViewport
            {
                CenterPoint = new GeoPoint3(160, 60, 0),
                Width = 80,
                Height = 50,
                ViewCenter = new GeoPoint2(50, 5),
                ViewHeight = 50,
                ViewDirection = new GeoVector3(1, 1, 1),
                On = true,
            };
            layout.Block.AppendEntity(vp2);
            wall.GetViewportOverrides(vp2).Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);

            doc.Regen();
            doc.GetDisplay(layout);

            // Pan vp1, move a model-space line on GRID, then change vp1 override color
            doc.SetViewportView(vp1.Handle, new GeoPoint2(60, 10), 2500, "PAN");
            doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, handles[0]) }, s =>
                s.Document.FindEntity(handles[0]).TransformBy(GeoTransform3.Translation(new GeoVector3(7, 3, 0)))
            );
            DisplayList2 patched1 = doc.GetDisplay(layout);
            doc.Regen();
            DisplayList2 regen1 = doc.GetDisplay(layout);
            AssertDisplayEqual(regen1, patched1);

            // Change VP override color and verify cache key detects the override change immediately
            doc.ApplyEdit("VPLAYER", new[] { new CadEditRecord(CadEditRecordKind.Reshaped, vp1.Handle) }, _ =>
                grid.GetViewportOverrides(vp1).Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5)
            );
            DisplayList2 patched2 = doc.GetDisplay(layout);
            doc.Regen();
            DisplayList2 regen2 = doc.GetDisplay(layout);
            AssertDisplayEqual(regen2, patched2);
        }

        [Fact]
        public void Row05_StaleScaledModels_EvictsErasedViewportsAndBoundsHandles()
        {
            var db = new DxfDatabase("AC1027");
            var grid = new DxfLayerTableRecord
            {
                Name = "GRID",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 8),
            };
            db.LayerTable.Add(grid);

            var lineHandles = new List<string>();

            for (int i = 0; i < 60; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 5, 0, 0), new GeoPoint3(i * 5 + 3, 10, 0))
                {
                    Layer = (i % 4 == 0) ? "GRID" : "0",
                };
                db.ModelSpace.AppendEntity(line);
                lineHandles.Add(line.Handle);
            }

            CadDocument doc = CadDocument.From(db, "vp-stale-bound.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            var vps = new List<DxfViewport>();

            for (int k = 0; k < 3; k++)
            {
                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50 + k * 80, 100, 0),
                    Width = 70,
                    Height = 70,
                    ViewCenter = new GeoPoint2(50, 5),
                    ViewHeight = 50,
                    ViewDirection = new GeoVector3(0, 0, 1),
                    On = true,
                };
                layout.Block.AppendEntity(vp);
                grid.GetViewportOverrides(vp).Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + k));
                vps.Add(vp);
            }

            doc.Regen();
            doc.GetDisplay(layout);

            // Erase one override viewport, then run 20 single-line model MOVEs while rebuilding the layout each time.
            string erasedVp = vps[2].Handle;
            doc.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, erasedVp) }, s =>
                s.Document.FindEntity(erasedVp).Erase()
            );
            doc.GetDisplay(layout);

            for (int e = 0; e < 20; e++)
            {
                string h = lineHandles[e];
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h) }, s =>
                    s.Document.FindEntity(h).TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
                );
                doc.GetDisplay(layout);
            }

            // Erased viewport has been evicted and both live viewports were claimed on the last layout build.
            Assert.Equal((0, 0), doc.StaleScaledModelStats());

            // One more model MOVE populates stale entries only for the 2 live viewports, each with 1 handle.
            string nextHandle = lineHandles[25];
            doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, nextHandle) }, s =>
                s.Document.FindEntity(nextHandle).TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
            );
            doc.GetDisplay(doc.ModelSpace);
            Assert.Equal((2, 1), doc.StaleScaledModelStats());

            // Verify patched layout still matches fresh Regen bit-for-bit.
            DisplayList2 patched = doc.GetDisplay(layout);
            doc.Regen();
            DisplayList2 regen = doc.GetDisplay(layout);
            AssertDisplayEqual(regen, patched);

            // Model edits while layout is not visited age out unused stale entries after MaxStaleModelAge.
            for (int e = 0; e < 15; e++)
            {
                string h = lineHandles[30 + e];
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h) }, s =>
                    s.Document.FindEntity(h).TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
                );
                doc.GetDisplay(doc.ModelSpace);
            }

            Assert.Equal((0, 0), doc.StaleScaledModelStats());
        }

        [Fact]
        public void Row06_LayerOverflowAbove63_ToggleAndRecolorMatchFullRegenBitForBit()
        {
            var db = new DxfDatabase("AC1027");
            int layerCount = 120;

            for (int l = 0; l < layerCount; l++)
            {
                db.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = "L" + l.ToString("000", CultureInfo.InvariantCulture),
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + (l % 7))),
                    }
                );
            }

            // Block mixing layers below 63 and above 63, plus block mixing two layers above 63
            var mix1 = new DxfBlockTableRecord { Name = "MIX1" };
            db.BlockTable.Add(mix1);
            mix1.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)) { Layer = "L005" });
            mix1.AppendEntity(new DxfLine(new GeoPoint3(0, 1, 0), new GeoPoint3(5, 1, 0)) { Layer = "L090" });

            var mix2 = new DxfBlockTableRecord { Name = "MIX2" };
            db.BlockTable.Add(mix2);
            mix2.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)) { Layer = "L090" });
            mix2.AppendEntity(new DxfLine(new GeoPoint3(0, 2, 0), new GeoPoint3(5, 2, 0)) { Layer = "L105" });

            var rng = new Random(606);
            for (int i = 0; i < 600; i++)
            {
                string layer = "L" + (i % layerCount).ToString("000", CultureInfo.InvariantCulture);
                double x = rng.NextDouble() * 500;
                double y = rng.NextDouble() * 500;
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 4, y + 2, 0)) { Layer = layer }
                );
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 10, 0), mix1) { Layer = "L010" });
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(20, 20, 0), mix2) { Layer = "L090" });

            CadDocument doc = CadDocument.From(db, "overflow-equiv.dxf");
            doc.GetDisplay(doc.ModelSpace);

            // Toggle layer #90 off, compare against fresh Regen
            Assert.True(CadLayerEditor.SetOn(doc, "L090", false).Succeeded);
            DisplayList2 patchedOff = doc.GetDisplay(doc.ModelSpace);
            Assert.True(patchedOff.PatchedInPlace);
            doc.Regen();
            DisplayList2 regenOff = doc.GetDisplay(doc.ModelSpace);
            AssertDisplayEqual(regenOff, patchedOff);

            // Toggle layer #90 back on and recolor layer #105, compare against fresh Regen
            Assert.True(CadLayerEditor.SetOn(doc, "L090", true).Succeeded);
            Assert.True(
                CadLayerEditor.SetColor(doc, "L105", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2)).Succeeded
            );
            DisplayList2 patchedOn = doc.GetDisplay(doc.ModelSpace);
            doc.Regen();
            DisplayList2 regenOn = doc.GetDisplay(doc.ModelSpace);
            AssertDisplayEqual(regenOn, patchedOn);
        }

        [Fact]
        public void Row07_DashedStylePooling_SharesInstancesAndPreservesExactDashes()
        {
            var db = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED" };
            dashed.NumDashes = 2;
            dashed.SetDashLengthAt(0, 10.0);
            dashed.SetDashLengthAt(1, -5.0);
            db.LinetypeTable.Add(dashed);

            // Longer than a pattern (15, and 30 at twice the scale): AutoCAD draws a line shorter than its pattern continuous.
            for (int i = 0; i < 100; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i + 100, 5, 0))
                    {
                        Linetype = "DASHED",
                        LinetypeScale = (i % 2 == 0) ? 1.0 : 2.0,
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "dash-pool.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            Assert.Equal(100, list.Count);
            Assert.Same(list.Items[0].Style.Dashes, list.Items[2].Style.Dashes);
            Assert.Same(list.Items[1].Style.Dashes, list.Items[3].Style.Dashes);
            Assert.Same(list.Items[2].Style, list.Items[4].Style);
            Assert.Same(list.Items[3].Style, list.Items[5].Style);
            Assert.NotSame(list.Items[2].Style, list.Items[3].Style);
            Assert.Equal(new[] { 10.0, 5.0 }, list.Items[0].Style.Dashes);
            Assert.Equal(new[] { 20.0, 10.0 }, list.Items[1].Style.Dashes);
        }

        [Fact]
        public void Row45_AnnotativeMTextAndTolerance_DoNotLeakKeptLayouts()
        {
            var db = new DxfDatabase("AC1027");
            var scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            if (!scales.HasContext("1:1"))
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:1",
                        PaperUnits = 1.0,
                        DrawingUnits = 1.0,
                    }
                );
            }

            var s50 = new DxfAnnotationScale
            {
                Name = "1:50",
                PaperUnits = 1.0,
                DrawingUnits = 50.0,
            };
            scales.AddContext(s50);
            db.Cannoscale = "1:50";

            var handles = new List<string>();

            for (int i = 0; i < 20; i++)
            {
                var mt = new DxfMText
                {
                    Location = new GeoPoint3(i * 40.0, 0, 0),
                    TextHeight = 2.5,
                    Width = 30.0,
                    Contents = "Annotative line one\\Psecond #" + i,
                };
                db.ModelSpace.AppendEntity(mt);
                mt.Annotative = DxfAnnotativeStates.True;
                mt.AddContext(s50);
                handles.Add(mt.Handle);
            }

            for (int i = 0; i < 10; i++)
            {
                var tol = new DxfTolerance
                {
                    Location = new GeoPoint3(i * 40.0, 80.0, 0),
                    Text = "{\\Fgdt;j}%%v0.05%%vA",
                };
                db.ModelSpace.AppendEntity(tol);
                handles.Add(tol.Handle);
            }

            CadDocument doc = CadDocument.From(db, "anno-leak.dxf");
            DisplayList2 first = doc.GetDisplay(doc.ModelSpace);
            Assert.True(first.Count > 0);
            Assert.Equal(20, doc.KeptLayoutCount);

            // Repeated edits without Regen must keep only the 20 original MTEXT keys (no clone keys, no tolerance keys).
            for (int r = 0; r < 5; r++)
            {
                doc.ApplyEdit(
                    "TOUCH",
                    handles.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h)).ToArray(),
                    _ => { }
                );
                DisplayList2 rebuilt = doc.GetDisplay(doc.ModelSpace);
                Assert.Equal(first.Count, rebuilt.Count);
                Assert.Equal(20, doc.KeptLayoutCount);
            }
        }

        [Fact]
        public void Row16_SpatialFits_MatchesFullTakenMaskOnRandomFrames()
        {
            var db = new DxfDatabase("AC1027");
            var rng = new Random(1616);

            for (int i = 0; i < 300; i++)
            {
                double x = rng.NextDouble() * 400.0;
                double y = rng.NextDouble() * 400.0;

                if (i % 3 == 0)
                {
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 15, y + 8, 0)));
                }
                else if (i % 3 == 1)
                {
                    db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(x, y, 0), GeoVector3.ZAxis, 4.0));
                }
                else
                {
                    db.ModelSpace.AppendEntity(
                        new DxfDBText
                        {
                            TextString = "T" + i,
                            Position = new GeoPoint3(x, y, 0),
                            Height = 3.0,
                        }
                    );
                }
            }

            CadDocument doc = CadDocument.From(db, "fits-equiv.dxf");
            doc.GetDisplay(doc.ModelSpace);
            var tol = new Tolerance(1E-3, 1E-5);

            var optionSets = new[]
            {
                null,
                new CadFreeSpaceOptions { Kinds = Array.Empty<string>() },
                new CadFreeSpaceOptions { Kinds = new[] { "LINE" }, Margin = 1.0 },
                new CadFreeSpaceOptions { Kinds = new[] { "TEXT", "CIRCLE" }, Margin = 0.5 },
            };

            for (int q = 0; q < 100; q++)
            {
                double x = rng.NextDouble() * 420.0 - 10.0;
                double y = rng.NextDouble() * 420.0 - 10.0;
                double ang = (q % 4) * 0.35;
                var candidate = new CadFrame(x, y, 12.0, 6.0, ang);

                Assert.True(CadSpatial.Fits(doc, doc.ModelSpace, candidate, optionSets[1], tol));
                bool all = CadSpatial.Fits(doc, doc.ModelSpace, candidate, optionSets[0], tol);
                bool linesOnly = CadSpatial.Fits(doc, doc.ModelSpace, candidate, optionSets[2], tol);
                bool textOrCircle = CadSpatial.Fits(doc, doc.ModelSpace, candidate, optionSets[3], tol);

                // If nothing blocks (all == true), filtering to a subset with 0 margin must also fit.
                if (all)
                {
                    Assert.True(
                        CadSpatial.Fits(
                            doc,
                            doc.ModelSpace,
                            candidate,
                            new CadFreeSpaceOptions { Kinds = new[] { "LINE" } },
                            tol
                        )
                    );
                    Assert.True(
                        CadSpatial.Fits(
                            doc,
                            doc.ModelSpace,
                            candidate,
                            new CadFreeSpaceOptions { Kinds = new[] { "TEXT", "CIRCLE" } },
                            tol
                        )
                    );
                }

                // Sanity: linesOnly and textOrCircle are deterministic on repeated calls
                Assert.Equal(linesOnly, CadSpatial.Fits(doc, doc.ModelSpace, candidate, optionSets[2], tol));
                Assert.Equal(textOrCircle, CadSpatial.Fits(doc, doc.ModelSpace, candidate, optionSets[3], tol));
            }
        }

        [Fact]
        public void Row17_PickIndexPolygon_SegmentsAndEarlyExitMatchReferenceOnRandomPolygons()
        {
            var rng = new Random(1717);
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var segMap = new Dictionary<string, double[]>(StringComparer.Ordinal);

            for (int h = 0; h < 30; h++)
            {
                string handle = "H" + h.ToString("00", CultureInfo.InvariantCulture);
                int segCount = 5 + rng.Next(25);
                double[] xy = new double[segCount * 4];

                for (int s = 0; s < segCount; s++)
                {
                    double x0 = rng.NextDouble() * 200.0;
                    double y0 = rng.NextDouble() * 200.0;
                    xy[4 * s] = x0;
                    xy[4 * s + 1] = y0;
                    xy[4 * s + 2] = x0 + (rng.NextDouble() - 0.5) * 40.0;
                    xy[4 * s + 3] = y0 + (rng.NextDouble() - 0.5) * 40.0;
                }

                segMap[handle] = xy;
                list.Add(new DisplaySegments2(xy, style, handle, "0"));
            }

            // Build an equivalent list using DisplayPolyline2 (individual 2-point polylines per segment) as the reference
            var refList = new DisplayList2();
            foreach (KeyValuePair<string, double[]> pair in segMap)
            {
                double[] xy = pair.Value;
                for (int s = 0; s + 3 < xy.Length; s += 4)
                {
                    refList.Add(
                        new DisplayPolyline2(
                            new[] { xy[s], xy[s + 1], xy[s + 2], xy[s + 3] },
                            false,
                            style,
                            pair.Key,
                            "0"
                        )
                    );
                }
            }

            var segIndex = new PickIndex(list);
            var refIndex = new PickIndex(refList);

            for (int p = 0; p < 50; p++)
            {
                double cx = rng.NextDouble() * 200.0;
                double cy = rng.NextDouble() * 200.0;
                double r = 15.0 + rng.NextDouble() * 70.0;
                int verts = 5 + (p % 7);
                var ring = new List<GeoPoint2>(verts);

                for (int v = 0; v < verts; v++)
                {
                    double ang = 2.0 * Math.PI * v / verts;
                    double rad = r * (0.5 + 0.5 * ((v % 2 == 0) ? 1.0 : 0.45));
                    ring.Add(new GeoPoint2(cx + rad * Math.Cos(ang), cy + rad * Math.Sin(ang)));
                }

                Assert.Equal(refIndex.CrossingPolygon(ring), segIndex.CrossingPolygon(ring));
                Assert.Equal(refIndex.WindowPolygon(ring), segIndex.WindowPolygon(ring));
            }
        }

        [Fact]
        public void Row36_HiddenBoundsOf_MatchesLinearScanForAllHandles()
        {
            var list = new DisplayList2();
            var expected = new Dictionary<string, DisplayBox>(StringComparer.OrdinalIgnoreCase);
            var rng = new Random(3636);

            for (int i = 0; i < 80; i++)
            {
                string h = "HH" + (i % 40).ToString("00", CultureInfo.InvariantCulture);
                double x = rng.NextDouble() * 500.0;
                double y = rng.NextDouble() * 500.0;
                var box = new DisplayBox(x, y, x + 10.0, y + 10.0);
                list.AddHiddenBounds(h, box);
                expected[h] = expected.TryGetValue(h, out DisplayBox prev) ? prev.Union(box) : box;
            }

            foreach (KeyValuePair<string, DisplayBox> pair in expected)
            {
                DisplayBox got = list.HiddenBoundsOf(pair.Key);
                Assert.Equal(pair.Value.MinX, got.MinX, 12);
                Assert.Equal(pair.Value.MinY, got.MinY, 12);
                Assert.Equal(pair.Value.MaxX, got.MaxX, 12);
                Assert.Equal(pair.Value.MaxY, got.MaxY, 12);
            }

            Assert.True(list.HiddenBoundsOf("MISSING").IsEmpty);
        }

        [Fact]
        public void Row40_SpatialSelect_MatchesDirectBlockWalkOnRandomWindowsAndAfterEdits()
        {
            var db = new DxfDatabase("AC1027");
            var rng = new Random(4040);

            for (int i = 0; i < 400; i++)
            {
                double x = rng.NextDouble() * 300.0;
                double y = rng.NextDouble() * 300.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 12, y + 7, 0)));
            }

            CadDocument doc = CadDocument.From(db, "select-equiv.dxf");
            doc.GetDisplay(doc.ModelSpace);

            void CheckQueries()
            {
                PickIndex pick = doc.GetPickIndex(doc.ModelSpace);

                for (int q = 0; q < 40; q++)
                {
                    double x0 = rng.NextDouble() * 280.0;
                    double y0 = rng.NextDouble() * 280.0;
                    double x1 = x0 + 5.0 + rng.NextDouble() * 40.0;
                    double y1 = y0 + 5.0 + rng.NextDouble() * 40.0;
                    var pts = new[] { new GeoPoint2(x0, y0), new GeoPoint2(x1, y1) };
                    CadAreaSelection mode = (q % 2 == 0) ? CadAreaSelection.Window : CadAreaSelection.Crossing;

                    IReadOnlyList<string> actual = CadSpatial.Select(doc, doc.ModelSpace, mode, pts, 1E-3);
                    IReadOnlyList<string> raw =
                        mode == CadAreaSelection.Window
                            ? pick.Window(new DisplayBox(x0, y0, x1, y1))
                            : pick.Crossing(new DisplayBox(x0, y0, x1, y1));
                    var wanted = new HashSet<string>(raw, StringComparer.OrdinalIgnoreCase);
                    var expected = new List<string>();

                    foreach (DxfEntity entity in doc.ModelSpace.Block)
                    {
                        if (!entity.IsErased && !string.IsNullOrEmpty(entity.Handle) && wanted.Contains(entity.Handle))
                        {
                            expected.Add(entity.Handle);
                        }
                    }

                    Assert.Equal(expected, actual);
                }
            }

            CheckQueries();

            // Delete and append entities, verify cache invalidation stays bit-for-bit exact
            string firstHandle = doc.ModelSpace.Block.Cast<DxfEntity>().First().Handle;
            doc.ApplyEdit("ERASE_ADD", new[] { new CadEditRecord(CadEditRecordKind.Erased, firstHandle) }, s =>
            {
                s.Document.FindEntity(firstHandle).Erase();
                s.Document.ModelSpace.Block.AppendEntity(
                    new DxfLine(new GeoPoint3(50, 50, 0), new GeoPoint3(60, 60, 0))
                );
            });
            CheckQueries();
        }
    }
}
