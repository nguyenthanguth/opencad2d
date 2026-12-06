using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit21 findings in <c>src/OpenCAD2D.Core/Display/</c>.
    /// </summary>
    public class DisplayAudit21Tests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static bool Near(double a, double b) => Math.Abs(a - b) <= Tol.EqualPoint;

        // Row #1 (HIGH): DashesOf merges consecutive gaps/dashes instead of Math.Abs flipping polarity,
        // and respects block scale when entity LinetypeScale <= 0 (or continuous when frame scale == 0).
        [Fact]
        public void Row01_GasLineConsecutiveGaps_ProducesEvenOnOffPatternWithoutPhaseInversion()
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "GAS_LINE"),
                CadLinetypeFile.BuiltInName
            );

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Linetype = "GAS_LINE" };
            document.Database.ModelSpace.AppendEntity(line);

            DisplayList2 list = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );
            DisplayPolyline2 drawn = list.Items.OfType<DisplayPolyline2>().Single();

            Assert.NotNull(drawn.Style.Dashes);
            Assert.Equal(2, drawn.Style.Dashes.Length);
            Assert.True(Near(12.7, drawn.Style.Dashes[0]));
            Assert.True(Near(5.08 + 6.35, drawn.Style.Dashes[1]));
        }

        [Fact]
        public void Row01_ZeroEntityLinetypeScaleInsideScaledBlock_UsesBlockScale()
        {
            // A DXF file can carry group 48 = 0.0 (AutoCAD accepts it via entmakex); inside a scaled block
            // the block's scale must still apply rather than forcing the total scale to 1.0.
            string dxf =
                "  0\nSECTION\n  2\nTABLES\n  0\nTABLE\n  2\nLTYPE\n 70\n1\n  0\nLTYPE\n  2\nD2\n 70\n0\n  3\n\n 72\n65\n 73\n2\n 40\n15.0\n 49\n10.0\n 74\n0\n 49\n-5.0\n 74\n0\n  0\nENDTAB\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nBLOCKS\n  0\nBLOCK\n  8\n0\n  2\nB\n 70\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n  3\nB\n  1\n\n"
                + "  0\nLINE\n  8\n0\n  6\nD2\n 48\n0.0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n 11\n50.0\n 21\n0.0\n 31\n0.0\n"
                + "  0\nENDBLK\n  8\n0\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n"
                + "  0\nINSERT\n  8\n0\n  2\nB\n 10\n0.0\n 20\n0.0\n 30\n0.0\n 41\n4.0\n 42\n4.0\n 43\n1.0\n"
                + "  0\nENDSEC\n  0\nEOF\n";
            using (var ms = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(dxf)))
            {
                CadDocument doc = CadDocument.Open(ms, "row01.dxf");
                DisplayList2 list = new DisplayBuilder(doc.Database, doc).Build(doc.Database.ModelSpace, true);
                DisplayPolyline2 drawn = list.Items.OfType<DisplayPolyline2>().Single();

                Assert.NotNull(drawn.Style.Dashes);
                Assert.Equal(2, drawn.Style.Dashes.Length);
                Assert.True(Near(40.0, drawn.Style.Dashes[0]), $"Dash[0] was {drawn.Style.Dashes[0]}");
                Assert.True(Near(20.0, drawn.Style.Dashes[1]), $"Dash[1] was {drawn.Style.Dashes[1]}");
            }
        }

        // Row #2 (HIGH): DrawPdfScene must push clip region before AddPdfItem so items outside PDFCLIP
        // are culled and list.Bounds reflects the clipped extents.
        [Fact]
        public void Row02_PdfUnderlayWithPdfClip_CullsOutsideItemsAndClipsDisplayBounds()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "a21dsp-row02-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string pdfPath = Path.Combine(tempDir, "sheet.pdf");
                // One stroke inside [0, 72]x[0, 72] (0..1 inch) and one far outside at [500, 600] (~7..8.3 inches).
                byte[] pdf = PdfTestFile.OnePage("10 10 m 50 50 l S 500 500 m 600 600 l S", box: "[0 0 720 720]");
                File.WriteAllBytes(pdfPath, pdf);

                CadDocument document = Blank();
                DxfDatabase db = document.Database;
                db.Insunits = DxfUnits.Inches;
                var def = new DxfPdfDefinition(pdfPath, "1");
                DxfPdfDefinition.CreatePdfDictionary(db).SetAt("SHEET", def);

                var underlay = new DxfPdfUnderlay(def)
                {
                    Position = new GeoPoint3(0, 0, 0),
                    ScaleFactors = new GeoVector3(1, 1, 1),
                    IsClipped = true,
                };
                underlay.SetClipBoundary(new[] { new GeoPoint2(0.0, 0.0), new GeoPoint2(1.0, 1.0) });
                db.ModelSpace.AppendEntity(underlay);

                DisplayList2 list = new DisplayBuilder(db, document).Build(db.ModelSpace, true);

                // Bounds must stay within the [0, 1] x [0, 1] PDFCLIP region, not extend to ~8.33.
                Assert.True(list.Bounds.MaxX <= 1.0 + Tol.EqualPoint, $"Bounds.MaxX was {list.Bounds.MaxX}");
                Assert.True(list.Bounds.MaxY <= 1.0 + Tol.EqualPoint, $"Bounds.MaxY was {list.Bounds.MaxY}");

                // The stroke at (500,500)-(600,600) (~6.94..8.33 in) must be culled before adding.
                Assert.DoesNotContain(list.Items, item => item.Bounds.MinX > 2.0);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        // Row #3 (HIGH): Annotative block with non-zero Origin scales around Position (AutoCAD 2021 verified).
        [Fact]
        public void Row03_AnnotativeBlockWithNonZeroOrigin_ScalesAroundInsertPosition()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            var s50 = new DxfAnnotationScale
            {
                Name = "1:50",
                PaperUnits = 1.0,
                DrawingUnits = 50.0,
            };
            var s100 = new DxfAnnotationScale
            {
                Name = "1:100",
                PaperUnits = 1.0,
                DrawingUnits = 100.0,
            };
            scales.AddContext(s50);
            scales.AddContext(s100);
            db.Cannoscale = "1:50";

            var block = new DxfBlockTableRecord { Name = "ANNBLK", Origin = new GeoPoint3(10, 0, 0) };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;

            var insert = new DxfBlockReference(new GeoPoint3(100, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.AddContext(s50);
            insert.AddContext(s100);

            db.Cannoscale = "1:100";
            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            DisplayPolyline2 drawn = list.Items.OfType<DisplayPolyline2>().Single();

            // At 1:100 (2x the default 1:50 context, scale 100), the block scales around Position (100, 0): 100..1100.
            Assert.True(Near(100.0, drawn.Bounds.MinX), $"MinX was {drawn.Bounds.MinX}");
            Assert.True(Near(1100.0, drawn.Bounds.MaxX), $"MaxX was {drawn.Bounds.MaxX}");
        }

        // Row #4 (HIGH): DisplayViewport2.Touches must only select on border/clip edge (AutoCAD 2021 verified).
        [Fact]
        public void Row04_DisplayViewport2Touches_IgnoresInteriorAndOutsideClipCorners()
        {
            var emptyModel = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var rectVp = new DisplayViewport2(100, 100, 100, 80, 0, 0, 1, 0, emptyModel, null, style, "1", "0");

            // Strictly inside [50,60]..[150,140]: AutoCAD PROBE4_RECT_INSIDE=0
            Assert.False(rectVp.Touches(new DisplayBox(90, 90, 110, 110)));
            // Crossing left edge: AutoCAD PROBE4_RECT_EDGE=1
            Assert.True(rectVp.Touches(new DisplayBox(45, 90, 55, 110)));

            // Circular VPCLIP radius 30 at (100, 100)
            var circleClip = new DisplayClip2(new[] { 70.0, 100.0, 130.0, 100.0 }, new[] { 1.0, 1.0 });
            var circVp = new DisplayViewport2(100, 100, 60, 60, 0, 0, 1, 0, emptyModel, null, style, "2", "0")
            {
                Clip = circleClip,
            };

            // Outside circle corner inside AABB: AutoCAD PROBE4_CIRC_OUTCORNER=0
            Assert.False(circVp.Touches(new DisplayBox(71, 71, 75, 75)));
            // Strictly inside circle: AutoCAD PROBE4_CIRC_INSIDE=0
            Assert.False(circVp.Touches(new DisplayBox(95, 95, 105, 105)));
            // Crossing circle edge: AutoCAD PROBE4_CIRC_EDGE=2
            Assert.True(circVp.Touches(new DisplayBox(95, 128, 105, 132)));
        }

        // Row #5 (HIGH): DisplayArc2.Touches must test exact arc-box intersection for large radii.
        [Fact]
        public void Row05_DisplayArc2Touches_LargeRadiusCircleCrossingSmallBox_ReturnsTrue()
        {
            var circle = new DisplayArc2(0, 0, 1000, 0, 2 * Math.PI, null, "1", "0");
            // Circle passes through (999.075, 43) .. (998.987, 45) right inside the box.
            Assert.True(circle.Touches(new DisplayBox(998.5, 43.0, 999.5, 45.0)));

            var huge = new DisplayArc2(0, 0, 1e6, 0, 2 * Math.PI, null, "2", "0");
            // At y = 1000, x = sqrt(1e12 - 1e6) = 999999.5
            Assert.True(huge.Touches(new DisplayBox(999999.0, 999.0, 1000000.0, 1001.0)));
            // Box strictly outside the circle near the 45-degree corner
            Assert.False(huge.Touches(new DisplayBox(800000.0, 800000.0, 800010.0, 800010.0)));
        }

        // Row #6 (HIGH): CadToleranceFrame uses height-scaled tolerance so meter-scale GDT symbols and frames survive.
        [Fact]
        public void Row06_CadToleranceFrameSmallMeterScale_PreservesConcentricityGlyphAndFrame()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var builder = new DisplayBuilder(db);

            // Meter-scale drawing: DIMTXT = 0.0025 (2.5 mm), DIMSCALE = 1.0 -> concentricity glyph r = 0.000486
            var style1 = new DxfDimStyleTableRecord
            {
                Name = "M1",
                Dimtxt = 0.0025,
                Dimscale = 1.0,
            };
            CadToleranceFrame frame1 = CadToleranceFrame.Of(
                @"{\Fgdt;r}%%v0.1",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                GeoVector3.ZAxis,
                style1,
                null,
                t => builder.LayoutOf(t)
            );
            // Concentricity ('r') has 2 closed circular stroke polylines + 1 row outline = 3 polylines.
            int polylines1 = frame1.Parts.OfType<DxfPolyline>().Count();
            Assert.True(polylines1 >= 3, $"Expected >= 3 polylines (outline + 2 circles), got {polylines1}");

            // Even smaller h = 0.0005 -> RowHeight = 0.001 <= Tolerance.Default.EqualPoint
            var style2 = new DxfDimStyleTableRecord
            {
                Name = "M2",
                Dimtxt = 0.0005,
                Dimscale = 1.0,
            };
            CadToleranceFrame frame2 = CadToleranceFrame.Of(
                @"{\Fgdt;j}%%v0.1",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                GeoVector3.ZAxis,
                style2,
                null,
                t => builder.LayoutOf(t)
            );
            Assert.True(frame2.OutlineCount >= 1);
            Assert.Contains(frame2.Parts, p => p is DxfLine);
        }
    }
}
