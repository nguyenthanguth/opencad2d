using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Baseline and post-fix timing probes for audit33 findings in Display, Spatial and PickIndex.
    /// Every test reports the median of 3 runs at two sizes to verify whether the claimed growth is real.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Audit33CoreSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Audit33CoreSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static double MedianMs(Func<double> sample)
        {
            double[] times = new double[3];

            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                times[i] = sample();
            }

            Array.Sort(times);
            return times[1];
        }

        private static CadDocument MakeModelWithLines(int count)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                double x = (i % 200) * 10.0;
                double y = (i / 200) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0)));
            }

            return CadDocument.From(db, "probe.dxf");
        }

        private static (CadDocument doc, CadSpace layout, DxfViewport vp) MakeScaledViewportDoc(int modelCount)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < modelCount; i++)
            {
                double x = (i % 200) * 10.0;
                double y = (i / 200) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0)));
            }

            var anno = new DxfMText
            {
                Location = new GeoPoint3(5, 5, 0),
                TextHeight = 2.5,
                Contents = "ANNO",
            };
            db.ModelSpace.AppendEntity(anno);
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
            anno.Annotative = DxfAnnotativeStates.True;
            anno.AddContext(s50);

            CadDocument doc = CadDocument.From(db, "vp-scale.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 150,
                Height = 100,
                ViewCenter = new GeoPoint2(500, 500),
                ViewHeight = 5000,
                ViewDirection = new GeoVector3(0, 0, 1),
                On = true,
            };
            layout.Block.AppendEntity(vp);
            doc.Regen();
            doc.GetDisplay(layout);
            return (doc, layout, vp);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row04_UseModel_ViewportPanOnAnnotatedModel()
        {
            double Measure(int n)
            {
                var (doc, layout, vp) = MakeScaledViewportDoc(n);
                string h = vp.Handle;
                int step = 0;
                return MedianMs(() =>
                {
                    step++;
                    doc.SetViewportView(h, new GeoPoint2(500 + step * 10, 500), 5000, "PAN");
                    var sw = Stopwatch.StartNew();
                    DisplayList2 list = doc.GetDisplay(layout);
                    sw.Stop();
                    Assert.True(list.Count > 0);
                    return sw.Elapsed.TotalMilliseconds;
                });
            }

            double t1 = Measure(5000);
            var (largeDoc, largeLayout, largeVp) = MakeScaledViewportDoc(20000);
            string largeHandle = largeVp.Handle;
            DisplayList2 beforeModel = largeDoc.GetDisplay(largeLayout).Items.OfType<DisplayViewport2>().Single().Model;
            int panStep = 0;
            DisplayList2 afterPan = null;
            TimeSpan accepted = SpeedGuard.AssertWithin(
                0.003,
                () =>
                {
                    panStep++;
                    largeDoc.SetViewportView(largeHandle, new GeoPoint2(500 + panStep * 10, 500), 5000, "PAN");
                    return largeDoc;
                },
                doc =>
                {
                    afterPan = doc.GetDisplay(largeLayout);
                    Assert.True(afterPan.Count > 0);
                },
                attempts: 5
            );
            DisplayList2 afterModel = afterPan.Items.OfType<DisplayViewport2>().Single().Model;
            _output.WriteLine(
                $"Row #4 UseModel: N=5000 -> {t1:0.00} ms, N=20000 first under the limit -> {accepted.TotalMilliseconds:0.00} ms"
            );
            Assert.Same(beforeModel, afterModel);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row05_ModelSeenThrough_ViewportOverridesAndModelEdit()
        {
            (double panMs, double editMs, double editAfter300Ms) Measure(int n)
            {
                var db = new DxfDatabase("AC1027");
                var grid = new DxfLayerTableRecord
                {
                    Name = "GRID",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 8),
                };
                db.LayerTable.Add(grid);

                for (int i = 0; i < n; i++)
                {
                    double x = (i % 200) * 10.0;
                    double y = (i / 200) * 10.0;
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                        {
                            Layer = (i % 10 == 0) ? "GRID" : "0",
                        }
                    );
                }

                CadDocument doc = CadDocument.From(db, "vp-override.dxf");
                CadSpace layout = doc.Spaces.First(s => !s.IsModel);

                for (int p = 0; p < 1000; p++)
                {
                    layout.Block.AppendEntity(new DxfLine(new GeoPoint3(p, 0, 0), new GeoPoint3(p, 5, 0)));
                }

                var vps = new List<DxfViewport>();

                for (int k = 0; k < 4; k++)
                {
                    var vp = new DxfViewport
                    {
                        CenterPoint = new GeoPoint3(50 + k * 80, 100, 0),
                        Width = 70,
                        Height = 70,
                        ViewCenter = new GeoPoint2(500, 500),
                        ViewHeight = 500,
                        ViewDirection = new GeoVector3(0, 0, 1),
                        On = true,
                    };
                    layout.Block.AppendEntity(vp);
                    grid.GetViewportOverrides(vp).Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + k));
                    vps.Add(vp);
                }

                doc.Regen();
                doc.GetDisplay(layout);

                string vpHandle = vps[0].Handle;
                int step = 0;
                double panMs = MedianMs(() =>
                {
                    step++;
                    doc.SetViewportView(vpHandle, new GeoPoint2(500 + step * 5, 500), 500, "PAN");
                    var sw = Stopwatch.StartNew();
                    DisplayList2 list = doc.GetDisplay(layout);
                    sw.Stop();
                    Assert.True(list.Count > 0);
                    return sw.Elapsed.TotalMilliseconds;
                });

                string[] modelHandles = doc
                    .ModelSpace.Block.Cast<DxfEntity>()
                    .Take(400)
                    .Select(e => e.Handle)
                    .ToArray();
                string lineHandle = modelHandles[0];
                double editMs = MedianMs(() =>
                {
                    step++;
                    doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, lineHandle) }, s =>
                        s.Document.FindEntity(lineHandle)
                            .TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
                    );
                    var sw = Stopwatch.StartNew();
                    DisplayList2 list = doc.GetDisplay(layout);
                    sw.Stop();
                    Assert.True(list.Count > 0);
                    return sw.Elapsed.TotalMilliseconds;
                });

                // Simulate 300 single-line MOVEs on distinct handles (plus one erased viewport) and verify edit cost does not degrade.
                string erasedVp = vps[3].Handle;
                doc.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, erasedVp) }, s =>
                    s.Document.FindEntity(erasedVp).Erase()
                );
                doc.GetDisplay(layout);

                for (int e = 0; e < 300; e++)
                {
                    string h = modelHandles[e % modelHandles.Length];
                    doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h) }, s =>
                        s.Document.FindEntity(h).TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
                    );
                    doc.GetDisplay(layout);
                }

                double editAfter300Ms = MedianMs(() =>
                {
                    step++;
                    string h = modelHandles[step % modelHandles.Length];
                    doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h) }, s =>
                        s.Document.FindEntity(h).TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
                    );
                    var sw = Stopwatch.StartNew();
                    DisplayList2 list = doc.GetDisplay(layout);
                    sw.Stop();
                    Assert.True(list.Count > 0);
                    return sw.Elapsed.TotalMilliseconds;
                });

                return (panMs, editMs, editAfter300Ms);
            }

            var r1 = Measure(5000);
            var r2 = Measure(20000);
            _output.WriteLine(
                $"Row #5 VP overrides: N=5000 -> pan {r1.panMs:0.00} ms, edit1 {r1.editMs:0.00} ms, edit300 {r1.editAfter300Ms:0.00} ms; N=20000 -> pan {r2.panMs:0.00} ms, edit1 {r2.editMs:0.00} ms, edit300 {r2.editAfter300Ms:0.00} ms"
            );
            Assert.True(r2.panMs < 20.0, $"Row #5 pan regressed: N=20000 took {r2.panMs:0.00} ms");
            Assert.True(r2.editMs < 50.0, $"Row #5 modelEdit regressed: N=20000 took {r2.editMs:0.00} ms");
            Assert.True(
                r2.editAfter300Ms < 50.0,
                $"Row #5 modelEdit after 300 edits regressed: N=20000 took {r2.editAfter300Ms:0.00} ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row06_LayerBitOverflow_ToggleLayer120()
        {
            CadDocument BuildLayeredDoc(int n)
            {
                var db = new DxfDatabase("AC1027");
                int layerCount = 150;

                for (int l = 0; l < layerCount; l++)
                {
                    db.LayerTable.Add(
                        new DxfLayerTableRecord { Name = "L" + l.ToString("000", CultureInfo.InvariantCulture) }
                    );
                }

                for (int i = 0; i < n; i++)
                {
                    double x = (i % 200) * 10.0;
                    double y = (i / 200) * 10.0;
                    string layer = "L" + (i % layerCount).ToString("000", CultureInfo.InvariantCulture);
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0)) { Layer = layer }
                    );
                }

                CadDocument doc = CadDocument.From(db, "layers150.dxf");
                doc.GetDisplay(doc.ModelSpace);
                return doc;
            }

            (double offMs, double onMs) Measure(int n)
            {
                CadDocument doc = BuildLayeredDoc(n);
                double[] offs = new double[3];
                double[] ons = new double[3];

                for (int r = 0; r < 3; r++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    Assert.True(CadLayerEditor.SetOn(doc, "L120", false).Succeeded);
                    var sw = Stopwatch.StartNew();
                    DisplayList2 offList = doc.GetDisplay(doc.ModelSpace);
                    sw.Stop();
                    offs[r] = sw.Elapsed.TotalMilliseconds;
                    Assert.True(offList.Count < n);

                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    Assert.True(CadLayerEditor.SetOn(doc, "L120", true).Succeeded);
                    sw.Restart();
                    DisplayList2 onList = doc.GetDisplay(doc.ModelSpace);
                    sw.Stop();
                    ons[r] = sw.Elapsed.TotalMilliseconds;
                    Assert.Equal(n, onList.Count);
                }

                Array.Sort(offs);
                Array.Sort(ons);
                return (offs[1], ons[1]);
            }

            var r1 = Measure(15000);
            const int largeN = 60000;
            CadDocument largeDoc = BuildLayeredDoc(largeN);
            DisplayList2 initial = largeDoc.GetDisplay(largeDoc.ModelSpace);
            DisplayItem2 untouchedBefore = initial.Items.First(item => item.Layer == "L121");
            DisplayList2 lastOff = null;
            DisplayList2 lastOn = null;

            TimeSpan bestOff = SpeedGuard.AssertWithin(
                0.020,
                () =>
                {
                    Assert.True(CadLayerEditor.SetOn(largeDoc, "L120", true).Succeeded);
                    largeDoc.GetDisplay(largeDoc.ModelSpace);
                    Assert.True(CadLayerEditor.SetOn(largeDoc, "L120", false).Succeeded);
                    return largeDoc;
                },
                doc =>
                {
                    lastOff = doc.GetDisplay(doc.ModelSpace);
                    Assert.True(lastOff.Count < largeN);
                },
                attempts: 5
            );
            DisplayItem2 untouchedAfterOff = lastOff.Items.First(item => item.Handle == untouchedBefore.Handle);

            TimeSpan bestOn = SpeedGuard.AssertWithin(
                0.020,
                () =>
                {
                    Assert.True(CadLayerEditor.SetOn(largeDoc, "L120", false).Succeeded);
                    largeDoc.GetDisplay(largeDoc.ModelSpace);
                    Assert.True(CadLayerEditor.SetOn(largeDoc, "L120", true).Succeeded);
                    return largeDoc;
                },
                doc =>
                {
                    lastOn = doc.GetDisplay(doc.ModelSpace);
                    Assert.Equal(largeN, lastOn.Count);
                },
                attempts: 5
            );
            DisplayItem2 untouchedAfterOn = lastOn.Items.First(item => item.Handle == untouchedBefore.Handle);

            _output.WriteLine(
                $"Row #6 LayerBit>=63: N=15000 -> off {r1.offMs:0.00} ms / on {r1.onMs:0.00} ms; N=60000 first under the limit -> off {bestOff.TotalMilliseconds:0.00} ms / on {bestOn.TotalMilliseconds:0.00} ms"
            );
            Assert.Same(untouchedBefore, untouchedAfterOff);
            Assert.Same(untouchedBefore, untouchedAfterOn);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row07_DashedStylePooling_BuildTimeAndStyles()
        {
            (double ms, int distinctStyles) Measure(int n, bool distinctScales)
            {
                var db = new DxfDatabase("AC1027");
                var dashed = new DxfLinetypeTableRecord { Name = "DASHED" };
                dashed.NumDashes = 2;
                dashed.SetDashLengthAt(0, 12.7);
                dashed.SetDashLengthAt(1, -6.35);
                db.LinetypeTable.Add(dashed);

                for (int l = 0; l < 10; l++)
                {
                    db.LayerTable.Add(
                        new DxfLayerTableRecord
                        {
                            Name = "DL" + l,
                            LinetypeName = "DASHED",
                            Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + (l % 7))),
                        }
                    );
                }

                for (int i = 0; i < n; i++)
                {
                    double x = (i % 200) * 10.0;
                    double y = (i / 200) * 10.0;
                    var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                    {
                        Layer = "DL" + (i % 10),
                    };

                    if (distinctScales)
                    {
                        line.LinetypeScale = 1.0 + i * 0.001;
                    }

                    db.ModelSpace.AppendEntity(line);
                }

                CadDocument doc = CadDocument.From(db, "dashed.dxf");
                DisplayList2 last = null;
                double ms = MedianMs(() =>
                {
                    doc.Regen();
                    var sw = Stopwatch.StartNew();
                    last = doc.GetDisplay(doc.ModelSpace);
                    sw.Stop();
                    return sw.Elapsed.TotalMilliseconds;
                });

                var styles = new HashSet<DisplayStyle>(ReferenceEqualityComparer<DisplayStyle>.Instance);
                for (int i = 0; i < last.Count; i++)
                {
                    styles.Add(last.Items[i].Style);
                }

                return (ms, styles.Count);
            }

            var shared10 = Measure(10000, false);
            var shared40 = Measure(40000, false);
            var mixed10 = Measure(10000, true);
            var mixed40 = Measure(40000, true);
            _output.WriteLine(
                $"Row #7 Dashed shared: N=10000 -> {shared10.ms:0.00} ms ({shared10.distinctStyles} styles); N=40000 -> {shared40.ms:0.00} ms ({shared40.distinctStyles} styles)"
            );
            _output.WriteLine(
                $"Row #7 Dashed distinct ltscale: N=10000 -> {mixed10.ms:0.00} ms ({mixed10.distinctStyles} styles); N=40000 -> {mixed40.ms:0.00} ms ({mixed40.distinctStyles} styles)"
            );
            Assert.InRange(shared10.distinctStyles, 1, 10);
            Assert.InRange(shared40.distinctStyles, 1, 10);
            Assert.Equal(10000, mixed10.distinctStyles);
            Assert.Equal(40000, mixed40.distinctStyles);
        }

        private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T>
            where T : class
        {
            public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();

            public bool Equals(T x, T y) => ReferenceEquals(x, y);

            public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row35_ReadAnonymousBlockDeduplication()
        {
            CadDocument BuildAnonDoc(int m)
            {
                var db = new DxfDatabase("AC1027");
                var parent = new DxfBlockTableRecord { Name = "FLOOR" };
                db.BlockTable.Add(parent);

                for (int i = 0; i < m; i++)
                {
                    var anon = new DxfBlockTableRecord { Name = "*U" };
                    db.BlockTable.Add(anon);
                    anon.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
                    parent.AppendEntity(new DxfBlockReference(new GeoPoint3(i * 2.0, 0, 0), anon));
                }

                for (int k = 0; k < 5; k++)
                {
                    db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, k * 10.0, 0), parent));
                }

                return CadDocument.From(db, "anon-reads.dxf");
            }

            CadDocument smallDoc = BuildAnonDoc(500);
            double t1 = MedianMs(() =>
            {
                smallDoc.Regen();
                var sw = Stopwatch.StartNew();
                DisplayList2 list = smallDoc.GetDisplay(smallDoc.ModelSpace);
                sw.Stop();
                Assert.Equal(5 * 500, list.Count);
                return sw.Elapsed.TotalMilliseconds;
            });

            CadDocument largeDoc = BuildAnonDoc(2000);
            TimeSpan best = SpeedGuard.AssertWithin(
                0.40,
                () =>
                {
                    largeDoc.Regen();
                    return largeDoc;
                },
                doc =>
                {
                    DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
                    Assert.Equal(5 * 2000, list.Count);
                },
                attempts: 3
            );
            _output.WriteLine(
                $"Row #35 Anonymous reads: M=500 -> {t1:0.00} ms, M=2000 first under the limit -> {best.TotalMilliseconds:0.00} ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row36_HiddenBoundsOf_ZoomObjectWithFillmode0()
        {
            double Measure(int h)
            {
                var db = new DxfDatabase("AC1027");
                db.Fillmode = false;
                var handles = new List<string>(2 * h);

                for (int i = 0; i < h; i++)
                {
                    double x = (i % 100) * 20.0;
                    double y = (i / 100) * 20.0;
                    var hatch = new DxfHatch();
                    hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                    hatch.AppendLoop(
                        DxfHatchLoopTypes.External,
                        new[]
                        {
                            new GeoPoint2(x, y),
                            new GeoPoint2(x + 10, y),
                            new GeoPoint2(x + 10, y + 10),
                            new GeoPoint2(x, y + 10),
                        },
                        new[] { 0.0, 0.0, 0.0, 0.0 }
                    );
                    db.ModelSpace.AppendEntity(hatch);
                    handles.Add(hatch.Handle);

                    var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y, 0));
                    db.ModelSpace.AppendEntity(line);
                    handles.Add(line.Handle);
                }

                CadDocument doc = CadDocument.From(db, "fill0.dxf");
                doc.GetDisplay(doc.ModelSpace);

                return MedianMs(() =>
                {
                    var sw = Stopwatch.StartNew();
                    DisplayBox box = CadZoom.ObjectsBox(doc, doc.ModelSpace, handles);
                    sw.Stop();
                    Assert.False(box.IsEmpty);
                    return sw.Elapsed.TotalMilliseconds;
                });
            }

            double t1 = Measure(1000);
            double t2 = Measure(4000);
            _output.WriteLine(
                $"Row #36 HiddenBoundsOf: H=1000 (S=2000) -> {t1:0.00} ms, H=4000 (S=8000) -> {t2:0.00} ms"
            );
            Assert.True(t2 < 60.0, $"Row #36 regressed: H=4000 took {t2:0.00} ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row37_PdfUnderlay_StyleKeysAndNestedClipCache()
        {
            (CadDocument doc, string folder) BuildPdfDoc(int p)
            {
                string folder = Path.Combine(
                    Path.GetTempPath(),
                    "opencad2d-a33-pdf-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                Directory.CreateDirectory(folder);

                var sb = new StringBuilder();
                sb.AppendLine("1 w [4 2] 0 d");

                // Two nested clipping scopes alternating so each stroke hits nested clips.
                for (int i = 0; i < p; i++)
                {
                    double x = (i % 100) * 1.5;
                    double y = (i / 100) * 0.5;
                    if (i % 2 == 0)
                    {
                        sb.AppendLine("q 0 0 200 100 re W n q 10 10 180 80 re W n");
                        sb.AppendFormat(
                            CultureInfo.InvariantCulture,
                            "0.2 0.3 0.4 RG {0:0.##} {1:0.##} m {2:0.##} {3:0.##} l S\n",
                            x,
                            y,
                            x + 10.0,
                            y + 10.0
                        );
                        sb.AppendLine("Q Q");
                    }
                    else
                    {
                        sb.AppendLine("q 5 5 190 90 re W n q 10 10 180 80 re W n");
                        sb.AppendFormat(
                            CultureInfo.InvariantCulture,
                            "0.5 0.1 0.2 RG {0:0.##} {1:0.##} m {2:0.##} {3:0.##} l S\n",
                            x,
                            y,
                            x + 10.0,
                            y + 10.0
                        );
                        sb.AppendLine("Q Q");
                    }
                }

                string pdfPath = Path.Combine(folder, "many.pdf");
                File.WriteAllBytes(pdfPath, PdfTestFile.OnePage(sb.ToString(), flate: true));

                var db = new DxfDatabase("AC1027");
                var def = new DxfPdfDefinition(pdfPath, "1");
                DxfPdfDefinition.CreatePdfDictionary(db).SetAt("P", def);
                var underlay = new DxfPdfUnderlay(def) { IsOn = true };
                db.ModelSpace.AppendEntity(underlay);
                CadDocument doc = CadDocument.From(db, "pdf-probe.dxf");
                // Warm up PDF parsing cache
                doc.GetDisplay(doc.ModelSpace);
                return (doc, folder);
            }

            double t1;
            var (smallDoc, smallFolder) = BuildPdfDoc(2000);
            try
            {
                t1 = MedianMs(() =>
                {
                    smallDoc.Regen();
                    var sw = Stopwatch.StartNew();
                    DisplayList2 list = smallDoc.GetDisplay(smallDoc.ModelSpace);
                    sw.Stop();
                    Assert.True(list.Count > 0);
                    return sw.Elapsed.TotalMilliseconds;
                });
            }
            finally
            {
                if (Directory.Exists(smallFolder))
                {
                    Directory.Delete(smallFolder, true);
                }
            }

            var (largeDoc, largeFolder) = BuildPdfDoc(8000);
            try
            {
                TimeSpan accepted = SpeedGuard.AssertWithin(
                    0.015,
                    () =>
                    {
                        largeDoc.Regen();
                        return largeDoc;
                    },
                    doc =>
                    {
                        DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
                        Assert.True(list.Count > 0);
                    },
                    attempts: 5
                );
                _output.WriteLine(
                    $"Row #37 PDF style/clip: P=2000 -> {t1:0.00} ms, P=8000 first under the limit -> {accepted.TotalMilliseconds:0.00} ms"
                );
            }
            finally
            {
                if (Directory.Exists(largeFolder))
                {
                    Directory.Delete(largeFolder, true);
                }
            }

            // Deterministic nested-clip cache invariant: under one outer+inner clip pair, alternating strokes that
            // cross only the inner clip (parent null) and strokes that cross both clips (parent outer) must reuse
            // the same two DisplayClipRegion instances instead of thrashing on every stroke.
            string clipFolder = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-a33-pdf-clip-" + Guid.NewGuid().ToString("N").Substring(0, 8)
            );
            Directory.CreateDirectory(clipFolder);
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("1 w 0.2 0.3 0.4 RG");
                sb.AppendLine("q 10 10 200 100 re W n q 20 20 180 80 re W n");

                for (int i = 0; i < 20; i++)
                {
                    double x0 = i % 2 == 0 ? 15.0 : 5.0;
                    double y = 30.0 + i * 2.0;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} m 50 {1:0.##} l S\n", x0, y);
                }

                sb.AppendLine("Q Q");
                string pdfPath = Path.Combine(clipFolder, "nested-clip.pdf");
                File.WriteAllBytes(pdfPath, PdfTestFile.OnePage(sb.ToString(), flate: true));

                var db = new DxfDatabase("AC1027");
                var def = new DxfPdfDefinition(pdfPath, "1");
                DxfPdfDefinition.CreatePdfDictionary(db).SetAt("P", def);
                db.ModelSpace.AppendEntity(new DxfPdfUnderlay(def) { IsOn = true });
                CadDocument clipDoc = CadDocument.From(db, "pdf-clip-probe.dxf");
                DisplayList2 clipList = clipDoc.GetDisplay(clipDoc.ModelSpace);

                var clippedItems = new List<DisplayItem2>();
                var distinctClips = new HashSet<DisplayClipRegion>(
                    ReferenceEqualityComparer<DisplayClipRegion>.Instance
                );

                for (int i = 0; i < clipList.Count; i++)
                {
                    DisplayClipRegion clip = clipList.Items[i].BlockClip;

                    if (clip != null)
                    {
                        clippedItems.Add(clipList.Items[i]);
                        distinctClips.Add(clip);
                    }
                }

                Assert.Equal(20, clippedItems.Count);
                Assert.Equal(2, distinctClips.Count);
                Assert.Same(clippedItems[0].BlockClip, clippedItems[2].BlockClip);
                Assert.Same(clippedItems[1].BlockClip, clippedItems[3].BlockClip);
            }
            finally
            {
                if (Directory.Exists(clipFolder))
                {
                    Directory.Delete(clipFolder, true);
                }
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row16_CadSpatialFits_RepeatedPlacementChecks()
        {
            (double allMs, double filteredMs) Measure(int n)
            {
                CadDocument doc = MakeModelWithLines(n);
                doc.GetDisplay(doc.ModelSpace);
                var tol = new Tolerance(1E-3, 1E-5);
                var frames = new CadFrame[500];

                for (int q = 0; q < frames.Length; q++)
                {
                    double x = -100.0 - q * 5.0;
                    frames[q] = CadFrame.FromBox(new DisplayBox(x, 0, x + 2.0, 2.0));
                }

                // Warm up R-tree
                CadSpatial.Fits(doc, doc.ModelSpace, frames[0], null, tol);
                var opts = new CadFreeSpaceOptions { Kinds = new[] { "LINE" } };
                CadSpatial.Fits(doc, doc.ModelSpace, frames[0], opts, tol);

                double allMs = MedianMs(() =>
                {
                    var sw = Stopwatch.StartNew();
                    int ok = 0;

                    for (int q = 0; q < frames.Length; q++)
                    {
                        if (CadSpatial.Fits(doc, doc.ModelSpace, frames[q], null, tol))
                        {
                            ok++;
                        }
                    }

                    sw.Stop();
                    Assert.Equal(frames.Length, ok);
                    return sw.Elapsed.TotalMilliseconds;
                });

                double filteredMs = MedianMs(() =>
                {
                    var sw = Stopwatch.StartNew();
                    int ok = 0;

                    for (int q = 0; q < frames.Length; q++)
                    {
                        if (CadSpatial.Fits(doc, doc.ModelSpace, frames[q], opts, tol))
                        {
                            ok++;
                        }
                    }

                    sw.Stop();
                    Assert.Equal(frames.Length, ok);
                    return sw.Elapsed.TotalMilliseconds;
                });

                return (allMs, filteredMs);
            }

            var r1 = Measure(5000);
            var r2 = Measure(20000);
            _output.WriteLine(
                $"Row #16 Spatial.Fits (500x): N=5000 -> all {r1.allMs:0.00} ms / kinds {r1.filteredMs:0.00} ms; N=20000 -> all {r2.allMs:0.00} ms / kinds {r2.filteredMs:0.00} ms"
            );
            Assert.True(
                r2.filteredMs < 40.0,
                $"Row #16 Spatial.Fits regressed: N=20000 kinds took {r2.filteredMs:0.00} ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row40_CadSpatialSelect_SmallWindowsInLargeSpace()
        {
            double Measure(int n)
            {
                CadDocument doc = MakeModelWithLines(n);
                doc.GetDisplay(doc.ModelSpace);
                doc.GetPickIndex(doc.ModelSpace);

                return MedianMs(() =>
                {
                    var sw = Stopwatch.StartNew();
                    int total = 0;

                    for (int q = 0; q < 200; q++)
                    {
                        double x = (q % 20) * 10.0;
                        double y = (q / 20) * 10.0;
                        var pts = new[] { new GeoPoint2(x - 1, y - 1), new GeoPoint2(x + 9, y + 4) };
                        total += CadSpatial.Select(doc, doc.ModelSpace, CadAreaSelection.Window, pts, 1E-3).Count;
                    }

                    sw.Stop();
                    Assert.True(total > 0);
                    return sw.Elapsed.TotalMilliseconds;
                });
            }

            double t1 = Measure(5000);
            double t2 = Measure(20000);
            _output.WriteLine($"Row #40 Spatial.Select (200x): N=5000 -> {t1:0.00} ms, N=20000 -> {t2:0.00} ms");
            Assert.True(t2 < 40.0, $"Row #40 Spatial.Select regressed: N=20000 took {t2:0.00} ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row17_PickIndexPolygon_DenseSegmentsHatch()
        {
            (double crossMs, double winMs) Measure(int segCount)
            {
                double[] xy = new double[segCount * 4];

                for (int i = 0; i < segCount; i++)
                {
                    double y = i * 0.1;
                    xy[4 * i] = 0.0;
                    xy[4 * i + 1] = y;
                    xy[4 * i + 2] = 100.0;
                    xy[4 * i + 3] = y;
                }

                var list = new DisplayList2();
                list.Add(new DisplaySegments2(xy, new DisplayStyle(0xFFFFFF, 0.0, null), "H1", "0"));
                var index = new PickIndex(list);

                // 50-vertex lasso polygon crossing the first segment of the hatch
                var ring = new List<GeoPoint2>(50);

                for (int k = 0; k < 50; k++)
                {
                    double ang = 2.0 * Math.PI * k / 50.0;
                    ring.Add(new GeoPoint2(50.0 + 10.0 * Math.Cos(ang), 5.0 + 5.0 * Math.Sin(ang)));
                }

                double crossMs = MedianMs(() =>
                {
                    var sw = Stopwatch.StartNew();
                    IReadOnlyList<string> found = index.CrossingPolygon(ring);
                    sw.Stop();
                    Assert.Single(found);
                    return sw.Elapsed.TotalMilliseconds;
                });

                double winMs = MedianMs(() =>
                {
                    var sw = Stopwatch.StartNew();
                    IReadOnlyList<string> found = index.WindowPolygon(ring);
                    sw.Stop();
                    Assert.Empty(found);
                    return sw.Elapsed.TotalMilliseconds;
                });

                return (crossMs, winMs);
            }

            var r1 = Measure(5000);
            var r2 = Measure(20000);
            _output.WriteLine(
                $"Row #17 PickIndex.Polygon: S=5000 -> cross {r1.crossMs:0.00} ms / win {r1.winMs:0.00} ms; S=20000 -> cross {r2.crossMs:0.00} ms / win {r2.winMs:0.00} ms"
            );
            Assert.True(r2.crossMs < 25.0, $"Row #17 crossing regressed: S=20000 took {r2.crossMs:0.00} ms");
            Assert.True(r2.winMs < 25.0, $"Row #17 window regressed: S=20000 took {r2.winMs:0.00} ms");
        }
    }
}
