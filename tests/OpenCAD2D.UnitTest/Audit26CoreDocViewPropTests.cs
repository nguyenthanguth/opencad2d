using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit26 findings #16, #37, #38, #39, #55, #56, #67, #68.</summary>
    public sealed class Audit26CoreDocViewPropTests
    {
        private sealed class SyncProgress : IProgress<double>
        {
            private readonly Action<double> _report;

            public SyncProgress(Action<double> report) => _report = report;

            public void Report(double value) => _report(value);
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static string RowValue(CadSelectionInfo info, string label) =>
            info.Groups.SelectMany(g => g.Rows).Single(r => r.Label == label).Value;

        // Audit26 #16: CaseInsensitiveLabels must cover Arrow, Arrowhead, Leader linetype, Source block, Plot style.
        [Fact]
        public void Properties_Merge_ComparesArrowArrowheadLeaderLinetypeSourceBlockAndPlotStyleCaseInsensitively()
        {
            System.Reflection.MethodInfo merge = typeof(CadProperties).GetMethod(
                "Merge",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic
            );
            Assert.NotNull(merge);

            string[] labels = { "Arrow", "Arrowhead", "Leader linetype", "Source block", "Plot style" };

            foreach (string label in labels)
            {
                var first = new List<CadPropertyGroup>
                {
                    new CadPropertyGroup("G", new[] { new CadPropertyRow(label, "MyName", false) }),
                };
                var second = new List<CadPropertyGroup>
                {
                    new CadPropertyGroup("G", new[] { new CadPropertyRow(label, "MYNAME", false) }),
                };

                var merged = (List<CadPropertyGroup>)merge.Invoke(null, new object[] { first, second });
                Assert.Equal("MyName", merged[0].Rows[0].Value);
            }
        }

        // Audit26 #37: CadDocument.Open must not re-open path for IsDwg after CadDrawingFile.Open has finished reading.
        [Fact]
        public void CadDocument_Open_DoesNotReopenFileAfterReading()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "oc2d-a26-open-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string dxfPath = Path.Combine(tempDir, "sample.dxf");

            try
            {
                var db = new DxfDatabase("AC1032");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                db.Save(dxfPath);

                bool deleted = false;
                var progress = new SyncProgress(v =>
                {
                    if (v >= 1.0 && !deleted && File.Exists(dxfPath))
                    {
                        deleted = true;
                        File.Delete(dxfPath);
                    }
                });

                CadDocument doc = CadDocument.Open(dxfPath, progress, CancellationToken.None);
                Assert.NotNull(doc);
                Assert.True(deleted);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        // Audit26 #38: Concurrent CadDocument.From(sharedDb) must not throw ArgumentException on ShownBy.
        [Fact]
        public async Task CadDocument_From_SameDatabaseConcurrently_DoesNotThrowDuplicateKey()
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var errors = new ConcurrentBag<Exception>();
            const int threads = 8;

            using (var barrier = new Barrier(threads))
            {
                Task[] tasks = Enumerable
                    .Range(0, threads)
                    .Select(_ =>
                        Task.Run(() =>
                        {
                            barrier.SignalAndWait();
                            for (int i = 0; i < 1500; i++)
                            {
                                try
                                {
                                    CadDocument.From(db);
                                }
                                catch (Exception ex)
                                {
                                    errors.Add(ex);
                                    return;
                                }
                            }
                        })
                    )
                    .ToArray();
                await Task.WhenAll(tasks);
            }

            Assert.Empty(errors);
        }

        // Audit26 #39: PrepareDisplay on a layout must report monotonic non-decreasing progress across ModelSpace + layout.
        [Fact]
        public void PrepareDisplay_OnLayoutWithLargeModelAndLayout_ReportsMonotonicProgress()
        {
            var db = new DxfDatabase("AC1032");
            for (int i = 0; i < 9000; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            CadDocument doc = CadDocument.From(db);
            CadSpace layout = doc.Spaces[1];
            for (int i = 0; i < 9000; i++)
            {
                layout.Block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            var reported = new List<double>();
            doc.PrepareDisplay(layout, new SyncProgress(v => reported.Add(v)), CancellationToken.None);

            Assert.True(reported.Count >= 3, "Expected multiple progress reports across ModelSpace and layout.");
            for (int i = 1; i < reported.Count; i++)
            {
                Assert.True(
                    reported[i] >= reported[i - 1],
                    $"Progress went backwards at index {i}: {reported[i - 1]} -> {reported[i]}"
                );
            }
        }

        // Audit26 #55: Extreme finite inputs must not produce NaN or Infinity in CadView, CadViewports, MaximizeViewport, SheetBox.
        [Fact]
        public void ExtremeFiniteInputs_DoNotProduceNonFiniteViewOrSheetBounds()
        {
            var view = new CadView(800, 600);
            view.Set(0.0, 0.0, 1E-9);
            view.ZoomAt(1E308, 0.0, 2.0);
            Assert.True(IsFinite(view.CenterX) && IsFinite(view.CenterY));

            view.Set(0.0, 0.0, 1E-9);
            view.Pan(1E308, 0.0);
            Assert.True(IsFinite(view.CenterX) && IsFinite(view.CenterY));

            var hugeBox = new DisplayBox(1E308, 0.0, 1.5E308, 100.0);
            view.ZoomTo(hugeBox);
            Assert.True(IsFinite(view.CenterX) && IsFinite(view.CenterY));

            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.CurrentSpace = doc.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport vp = All<DxfViewport>(doc.CurrentSpace).Last();

            CadViewports.Fit(vp, hugeBox, out GeoPoint2 fitCenter, out double fitHeight);
            Assert.True(IsFinite(fitCenter.X) && IsFinite(fitCenter.Y) && IsFinite(fitHeight));

            // Degenerate viewport scale (underflows to 0.0): MaximizeViewport must refuse instead of storing +Infinity.
            vp.Height = 1E-200;
            vp.ViewHeight = 1E200;
            CadEditResult refused = doc.MaximizeViewport(vp.Handle, new DisplayBox(0, 0, 100, 100));
            Assert.False(refused.Succeeded);

            // Valid extreme finite PlotOrigin stays finite in SheetBox.
            DxfLayout layout = doc.Spaces[1].Layout;
            layout.CanonicalMediaName = "ISO_A4_(210.00_x_297.00_MM)";
            layout.PlotOrigin = new GeoPoint2(1E300, 0.0);
            DisplayBox sheet = CadSpace.SheetBox(layout);
            Assert.True(sheet.IsFinite);
        }

        // Audit26 #56: Formats.Degrees must not print "-0" / "-0.00" when negative angle rounds to zero at $AUPREC.
        [Fact]
        public void Properties_ObliqueSmallNegativeAngle_DoesNotDisplayNegativeZero()
        {
            var db = new DxfDatabase("AC1032") { Auprec = 0 };
            var text = new DxfDBText
            {
                TextString = "A",
                Height = 10.0,
                Oblique = -0.001, // -0.0573 deg, rounds to 0 at AUPREC=0
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db);

            CadSelectionInfo info = CadProperties.Describe(doc, doc.ModelSpace, new[] { text.Handle });
            Assert.Equal("0", RowValue(info, "Obliquing"));

            db.Auprec = 2;
            text.Oblique = -0.00001; // -0.000573 deg, rounds to 0.00 at AUPREC=2
            CadSelectionInfo info2 = CadProperties.Describe(doc, doc.ModelSpace, new[] { text.Handle });
            Assert.Equal("0.00", RowValue(info2, "Obliquing"));
        }

        // Audit26 #67: CadDocument.Title handles angle brackets/pipes on net48 and trailing-slash roots without empty string.
        [Fact]
        public void CadDocument_Title_HandlesSpecialDisplayNamesAndTrailingSlashRoots()
        {
            var db = new DxfDatabase("AC1032");
            Assert.Equal("<Current Drawing>", CadDocument.From(db, "<Current Drawing>").Title);
            Assert.Equal("C:", CadDocument.From(db, @"C:\").Title);
            Assert.Equal("plan.dwg", CadDocument.From(db, @"C:\work\plan.dwg").Title);
            Assert.Equal("Drawing", CadDocument.From(db, null).Title);
        }

        // Audit26 #68: CadSpace.Paper must not silently swallow NullReferenceException / unexpected runtime errors.
        [Fact]
        public void CadSpace_PaperBounds_DoesNotSwallowNullReferenceException()
        {
            CadDocument doc = Blank();
            var brokenPaperSpace = new CadSpace(doc, "Broken", false, doc.Spaces[1].Block, null);
            Assert.Throws<NullReferenceException>(() => brokenPaperSpace.PaperBounds);
        }
    }
}
