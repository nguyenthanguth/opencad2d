using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit48 md48b modify findings against headless AutoCAD 2021 measurements:
    /// OFFSETGAPTYPE (0/1/2) and LWPOLYLINE per-vertex widths in OFFSET, STRETCH on SPLINE / heavy 2D POLYLINE /
    /// DxfAlignedDimension, classic -ARRAY Polar Rotate=No reference base point and remembered type default, and
    /// confirmation that -OVERKILL suppresses the overlap count line when both Combine options are No.
    /// </summary>
    public sealed class Audit48ModifyParityTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-6, 1E-6, 1E-6);

        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static void AssertPointNear(GeoPoint2 expected, GeoPoint2 actual, double tol = 1E-3)
        {
            Assert.True(
                Math.Abs(expected.X - actual.X) <= tol && Math.Abs(expected.Y - actual.Y) <= tol,
                $"Expected ({expected.X:0.####}, {expected.Y:0.####}), got ({actual.X:0.####}, {actual.Y:0.####})."
            );
        }

        private static void AssertPointNear(GeoPoint3 expected, GeoPoint3 actual, double tol = 1E-3) =>
            AssertPointNear(new GeoPoint2(expected.X, expected.Y), new GeoPoint2(actual.X, actual.Y), tol);

        private static int FindVertex(DxfPolyline polyline, GeoPoint2 expected, double tol = 1E-3)
        {
            for (int i = 0; i < polyline.NumberOfVertices; i++)
            {
                GeoPoint2 at = polyline.GetPoint2dAt(i);
                if (Math.Abs(at.X - expected.X) <= tol && Math.Abs(at.Y - expected.Y) <= tol)
                {
                    return i;
                }
            }

            return -1;
        }

        // ---- Row 7: OFFSETGAPTYPE system variable ----

        [Fact]
        public void Row7_OffsetGapType_VariableRangeRefusalLispAndUndoMatchAutoCad2021()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            CadSystemVariable variable = session.Registry.FindVariable("OFFSETGAPTYPE");
            Assert.NotNull(variable);
            Assert.Equal("0", variable.GetValue(session));
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("OFFSETGAPTYPE")));

            // AutoCAD 2021 probe.utf8.txt:125-136 refuses -1, 3, abc with "Requires an integer between 0 and 2."
            Run(session, "SETVAR", "OFFSETGAPTYPE", "-1");
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "3");
            Assert.Equal(2, session.History.Count(h => h == "Requires an integer between 0 and 2."));
            Run(session, "abc");
            Assert.Equal(3, session.History.Count(h => h == "Requires an integer between 0 and 2."));
            Run(session, "1");
            Assert.False(session.IsRunning);
            Assert.Equal("1", variable.GetValue(session));

            // AutoCAD 2021 probe4.utf8.txt: SETVAR OFFSETGAPTYPE 1 -> U restores 0 -> REDO restores 1.
            Run(session, "U");
            Assert.Equal("0", variable.GetValue(session));
            Run(session, "REDO");
            Assert.Equal("1", variable.GetValue(session));

            // AutoLISP (getvar "OFFSETGAPTYPE") and (setvar "OFFSETGAPTYPE" 2).
            Run(session, "(setvar \"OFFSETGAPTYPE\" 2)");
            Assert.Equal("2", variable.GetValue(session));
        }

        // ---- Row 1: OFFSET honours OFFSETGAPTYPE 0/1/2 and LWPOLYLINE per-vertex widths ----

        [Fact]
        public void Row1_Offset_HonoursOffsetGapType_0_1_2_OnClosedRectangle()
        {
            // AutoCAD 2021 09a-geom-followups.utf8.txt:518-564: RECTANG (0,0)-(10,10), OFFSET 2 outward at (5,-5).
            for (int gapType = 0; gapType <= 2; gapType++)
            {
                CadDocument doc = Blank();
                CadCommandSession session = Start(doc);
                Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString());
                Run(session, "RECTANG", P(0, 0), P(10, 10));
                DxfPolyline rect = Assert.Single(All<DxfPolyline>(doc.ModelSpace));

                Run(session, "OFFSET", "2", new[] { rect.Handle }, P(5, -5), Enter);
                Assert.Contains(
                    "Current settings: Erase source=No  Layer=Source  OFFSETGAPTYPE=" + gapType,
                    session.History
                );

                DxfPolyline offset = All<DxfPolyline>(doc.ModelSpace).Last();
                Assert.True(offset.Closed);

                if (gapType == 0)
                {
                    Assert.Equal(4, offset.NumberOfVertices);
                    Assert.True(FindVertex(offset, new GeoPoint2(-2, -2)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(12, -2)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(12, 12)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(-2, 12)) >= 0);
                }
                else if (gapType == 1)
                {
                    // 8 vertices with four 90-degree fillet arcs (bulge = tan(pi/8) = 0.41421356).
                    Assert.Equal(8, offset.NumberOfVertices);
                    int corner = FindVertex(offset, new GeoPoint2(10, -2));
                    Assert.True(corner >= 0, "Expected fillet arc start at (10,-2).");
                    Assert.Equal(Math.Tan(Math.PI / 8.0), Math.Abs(offset.GetBulgeAt(corner)), 4);
                    Assert.True(FindVertex(offset, new GeoPoint2(12, 0)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(0, 12)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(-2, 0)) >= 0);
                }
                else
                {
                    // 8 vertices chamfered at 10 + 2*(sqrt(2)-1) = 10.828427 and -2*(sqrt(2)-1) = -0.828427.
                    Assert.Equal(8, offset.NumberOfVertices);
                    double cut = 2.0 * (Math.Sqrt(2.0) - 1.0);
                    Assert.True(FindVertex(offset, new GeoPoint2(-cut, -2)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(10 + cut, -2)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(12, -cut)) >= 0);
                    Assert.True(FindVertex(offset, new GeoPoint2(12, 10 + cut)) >= 0);
                    for (int i = 0; i < offset.NumberOfVertices; i++)
                    {
                        Assert.Equal(0.0, offset.GetBulgeAt(i), 6);
                    }
                }
            }
        }

        [Fact]
        public void Row1_Offset_KeepsLwPolylinePerVertexWidths_ForGapType_0_1_2()
        {
            // (a) AutoCAD 2021 09a:751, 771: open polyline with tapered width + semicircle bulge, OFFSETGAPTYPE=0.
            CadDocument docArc = Blank();
            var srcArc = new DxfPolyline();
            srcArc.AddVertexAt(0, new GeoPoint2(80, 0), 0.0, 1.0, 2.0);
            srcArc.AddVertexAt(1, new GeoPoint2(90, 0), 1.0, 2.0, 2.0);
            srcArc.AddVertexAt(2, new GeoPoint2(90, 10), 0.0, 2.0, 2.0);
            srcArc.AddVertexAt(3, new GeoPoint2(80, 10), 0.0, 2.0, 2.0);
            docArc.Database.ModelSpace.AppendEntity(srcArc);

            CadCommandSession sArc = Start(docArc);
            Run(sArc, "OFFSET", "2", new[] { srcArc.Handle }, P(85, -5), Enter);
            DxfPolyline outArc = All<DxfPolyline>(docArc.ModelSpace).Last();
            Assert.Equal(4, outArc.NumberOfVertices);
            AssertPointNear(new GeoPoint2(80, -2), outArc.GetPoint2dAt(0));
            Assert.Equal(1.0, outArc.GetStartWidthAt(0), 6);
            Assert.Equal(2.0, outArc.GetEndWidthAt(0), 6);
            AssertPointNear(new GeoPoint2(90, -2), outArc.GetPoint2dAt(1));
            Assert.Equal(1.0, outArc.GetBulgeAt(1), 4);
            Assert.Equal(2.0, outArc.GetStartWidthAt(1), 6);
            Assert.Equal(2.0, outArc.GetEndWidthAt(1), 6);
            AssertPointNear(new GeoPoint2(90, 12), outArc.GetPoint2dAt(2));
            Assert.Equal(2.0, outArc.GetStartWidthAt(2), 6);
            Assert.Equal(2.0, outArc.GetEndWidthAt(2), 6);
            AssertPointNear(new GeoPoint2(80, 12), outArc.GetPoint2dAt(3));
            Assert.Equal(2.0, outArc.GetStartWidthAt(3), 6);
            Assert.Equal(2.0, outArc.GetEndWidthAt(3), 6);

            // (b) AutoCAD 2021 probe.utf8.txt:192, 219: open L-polyline with distinct tapered widths under GT=1 and GT=2.
            foreach (int gapType in new[] { 1, 2 })
            {
                CadDocument doc = Blank();
                var src = new DxfPolyline();
                src.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 1.0, 2.0);
                src.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 3.0, 4.0);
                src.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 4.0, 4.0);
                doc.Database.ModelSpace.AppendEntity(src);

                CadCommandSession session = Start(doc);
                Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString());
                Run(session, "OFFSET", "2", new[] { src.Handle }, P(5, -5), Enter);

                DxfPolyline result = All<DxfPolyline>(doc.ModelSpace).Last();
                Assert.Equal(4, result.NumberOfVertices);
                Assert.Equal(1.0, result.GetStartWidthAt(0), 6);
                Assert.Equal(2.0, result.GetEndWidthAt(0), 6);
                // Inserted fillet/chamfer corner vertex takes preceding segment's ending width (2, 2).
                Assert.Equal(2.0, result.GetStartWidthAt(1), 6);
                Assert.Equal(2.0, result.GetEndWidthAt(1), 6);
                Assert.Equal(3.0, result.GetStartWidthAt(2), 6);
                Assert.Equal(4.0, result.GetEndWidthAt(2), 6);
                Assert.Equal(4.0, result.GetStartWidthAt(3), 6);
                Assert.Equal(4.0, result.GetEndWidthAt(3), 6);
            }

            // (c) AutoCAD 2021 probe3.utf8.txt:668: segment collapses under GT=1, fillet gets preceding segment's ew=2, next keeps (5,6).
            CadDocument docCollapse = Blank();
            var srcCollapse = new DxfPolyline();
            srcCollapse.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 1.0, 2.0);
            srcCollapse.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 3.0, 4.0);
            srcCollapse.AddVertexAt(2, new GeoPoint2(10, 1), 0.0, 5.0, 6.0);
            srcCollapse.AddVertexAt(3, new GeoPoint2(20, 1), 0.0, 6.0, 6.0);
            docCollapse.Database.ModelSpace.AppendEntity(srcCollapse);

            CadCommandSession sCollapse = Start(docCollapse);
            Run(sCollapse, "SETVAR", "OFFSETGAPTYPE", "1");
            Run(sCollapse, "OFFSET", "2", new[] { srcCollapse.Handle }, P(5, 5), Enter);
            DxfPolyline outCollapse = All<DxfPolyline>(docCollapse.ModelSpace).Last();
            Assert.Equal(4, outCollapse.NumberOfVertices);
            Assert.Equal(1.0, outCollapse.GetStartWidthAt(0), 6);
            Assert.Equal(2.0, outCollapse.GetEndWidthAt(0), 6);
            Assert.Equal(2.0, outCollapse.GetStartWidthAt(1), 6);
            Assert.Equal(2.0, outCollapse.GetEndWidthAt(1), 6);
            Assert.Equal(5.0, outCollapse.GetStartWidthAt(2), 6);
            Assert.Equal(6.0, outCollapse.GetEndWidthAt(2), 6);
            // (d) AutoCAD 2021 probe2.utf8.txt:161, 210: closed polyline with distinct tapered widths (1,2)/(3,4)/(5,6)/(7,8) under GT=1 and GT=2.
            foreach (int gapType in new[] { 1, 2 })
            {
                CadDocument docClosed = Blank();
                var srcClosed = new DxfPolyline { Closed = true };
                srcClosed.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 1.0, 2.0);
                srcClosed.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 3.0, 4.0);
                srcClosed.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 5.0, 6.0);
                srcClosed.AddVertexAt(3, new GeoPoint2(0, 10), 0.0, 7.0, 8.0);
                docClosed.Database.ModelSpace.AppendEntity(srcClosed);

                CadCommandSession sClosed = Start(docClosed);
                Run(sClosed, "SETVAR", "OFFSETGAPTYPE", gapType.ToString());
                Run(sClosed, "OFFSET", "2", new[] { srcClosed.Handle }, P(5, -5), Enter);
                DxfPolyline outClosed = All<DxfPolyline>(docClosed.ModelSpace).Last();
                Assert.True(outClosed.Closed);
                Assert.Equal(8, outClosed.NumberOfVertices);
                double cut = gapType == 1 ? 0.0 : 2.0 * (Math.Sqrt(2.0) - 1.0);
                int bottom = FindVertex(outClosed, new GeoPoint2(-cut, -2));
                Assert.True(bottom >= 0);
                Assert.Equal(1.0, outClosed.GetStartWidthAt(bottom), 6);
                Assert.Equal(2.0, outClosed.GetEndWidthAt(bottom), 6);
                int corner = (bottom + 1) % 8;
                Assert.Equal(2.0, outClosed.GetStartWidthAt(corner), 6);
                Assert.Equal(2.0, outClosed.GetEndWidthAt(corner), 6);
                int right = (bottom + 2) % 8;
                Assert.Equal(3.0, outClosed.GetStartWidthAt(right), 6);
                Assert.Equal(4.0, outClosed.GetEndWidthAt(right), 6);
            }
        }

        // ---- Row 3: STRETCH on SPLINE, heavy 2D POLYLINE, and DxfAlignedDimension ----

        [Fact]
        public void Row3_Stretch_FitPointAndCvSplines_PartlyInCrossingWindow()
        {
            // (a) Fit-point spline: AutoCAD 2021 09a-geom-followups.utf8.txt:1101.
            CadDocument docFit = Blank();
            CadCommandSession sFit = Start(docFit);
            Run(sFit, "SPLINE", P(0, 80), P(5, 85), P(10, 80), Enter);
            DxfSpline fitSpline = Assert.Single(All<DxfSpline>(docFit.ModelSpace));

            Run(sFit, "STRETCH", "C", P(8, -5), P(15, 90), Enter, P(0, 0), P(5, 0));
            AssertPointNear(new GeoPoint3(0, 80, 0), fitSpline.GetFitPointAt(0));
            AssertPointNear(new GeoPoint3(5, 85, 0), fitSpline.GetFitPointAt(1));
            AssertPointNear(new GeoPoint3(15, 80, 0), fitSpline.GetFitPointAt(2));
            AssertPointNear(new GeoPoint3(1.5811, 82.1937, 0), fitSpline.GetControlPointAt(1));
            AssertPointNear(new GeoPoint3(5.6623, 87.8560, 0), fitSpline.GetControlPointAt(2));
            AssertPointNear(new GeoPoint3(11.4528, 82.9843, 0), fitSpline.GetControlPointAt(3));
            AssertPointNear(new GeoPoint3(15, 80, 0), fitSpline.GetControlPointAt(4));

            // (b) Fit-point spline with two fit points inside crossing window: AutoCAD 2021 probe3.utf8.txt:196.
            CadDocument docTwo = Blank();
            CadCommandSession sTwo = Start(docTwo);
            Run(sTwo, "SPLINE", P(0, 0), P(5, 5), P(10, 0), P(15, 5), Enter);
            DxfSpline twoSpline = Assert.Single(All<DxfSpline>(docTwo.ModelSpace));

            Run(sTwo, "STRETCH", "C", P(9, -2), P(17, 7), Enter, P(0, 0), P(5, 0));
            AssertPointNear(new GeoPoint3(0, 0, 0), twoSpline.GetFitPointAt(0));
            AssertPointNear(new GeoPoint3(5, 5, 0), twoSpline.GetFitPointAt(1));
            AssertPointNear(new GeoPoint3(15, 0, 0), twoSpline.GetFitPointAt(2));
            AssertPointNear(new GeoPoint3(20, 5, 0), twoSpline.GetFitPointAt(3));
            AssertPointNear(new GeoPoint3(1.5434, 2.4264, 0), twoSpline.GetControlPointAt(1));
            AssertPointNear(new GeoPoint3(14.4730, -3.6893, 0), twoSpline.GetControlPointAt(3));

            // (c) CV spline (no fit data): AutoCAD 2021 probe3.utf8.txt:142, 160.
            CadDocument docCv = Blank();
            CadCommandSession sCv = Start(docCv);
            Run(sCv, "SPLINE", P(0, 0), P(5, 5), P(10, 0), P(15, 5), Enter);
            DxfSpline cvSpline = Assert.Single(All<DxfSpline>(docCv.ModelSpace));
            cvSpline.PurgeFitData();
            Assert.False(cvSpline.HasFitData);

            Run(sCv, "STRETCH", "C", P(9, -2), P(17, 7), Enter, P(0, 0), P(5, 0));
            AssertPointNear(new GeoPoint3(0, 0, 0), cvSpline.GetControlPointAt(0));
            AssertPointNear(new GeoPoint3(5, 8.3333, 0), cvSpline.GetControlPointAt(2));
            AssertPointNear(new GeoPoint3(10, -3.3333, 0), cvSpline.GetControlPointAt(3));
            AssertPointNear(new GeoPoint3(18.3333, 2.2222, 0), cvSpline.GetControlPointAt(4));
            AssertPointNear(new GeoPoint3(20, 5, 0), cvSpline.GetControlPointAt(5));
        }

        [Fact]
        public void Row3_Stretch_Heavy2dPolyline_SimpleCurveFitAndSplineFit()
        {
            // (a) Simple 2D heavy POLYLINE with bulge: AutoCAD 2021 probe2.utf8.txt:367.
            CadDocument docSimple = Blank();
            var simple = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                },
                0.0,
                false,
                0.0,
                0.0,
                new[] { 0.0, 1.0, 0.0, 0.0 }
            );
            docSimple.Database.ModelSpace.AppendEntity(simple);
            CadCommandSession sSimple = Start(docSimple);

            Run(sSimple, "STRETCH", "C", P(8, -2), P(15, 12), Enter, P(0, 0), P(5, 0));
            List<DxfVertex2d> verts = simple.ToList();
            AssertPointNear(new GeoPoint3(0, 0, 0), verts[0].Position);
            AssertPointNear(new GeoPoint3(15, 0, 0), verts[1].Position);
            Assert.Equal(1.0, verts[1].Bulge, 4);
            AssertPointNear(new GeoPoint3(15, 10, 0), verts[2].Position);
            AssertPointNear(new GeoPoint3(0, 10, 0), verts[3].Position);

            // Also verify sagitta preservation when stretching only ONE endpoint of an arc segment on heavy POLYLINE.
            Run(sSimple, "STRETCH", "C", P(13, 8), P(17, 12), Enter, P(0, 0), P(0, 2));
            verts = simple.ToList();
            AssertPointNear(new GeoPoint3(15, 12, 0), verts[2].Position);
            Assert.Equal(10.0 / 12.0, verts[1].Bulge, 4);

            // (b) Curve-fit 2D heavy POLYLINE: AutoCAD 2021 probe2.utf8.txt:412.
            CadDocument docFit = Blank();
            var fitPoly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                },
                0.0,
                false,
                0.0,
                0.0,
                null
            );
            docFit.Database.ModelSpace.AppendEntity(fitPoly);
            fitPoly.CurveFit();
            CadCommandSession sFit = Start(docFit);

            Run(sFit, "STRETCH", "C", P(8, -2), P(15, 12), Enter, P(0, 0), P(5, 0));
            Assert.Equal(DxfPoly2dType.FitCurvePoly, fitPoly.PolyType);
            List<DxfVertex2d> fitFrame = fitPoly.Where(v => v.VertexType == DxfVertex2dType.SimpleVertex).ToList();
            AssertPointNear(new GeoPoint3(0, 0, 0), fitFrame[0].Position);
            AssertPointNear(new GeoPoint3(15, 0, 0), fitFrame[1].Position);
            AssertPointNear(new GeoPoint3(15, 10, 0), fitFrame[2].Position);
            AssertPointNear(new GeoPoint3(0, 10, 0), fitFrame[3].Position);

            // (c) Spline-fit 2D heavy POLYLINE: AutoCAD 2021 probe3.utf8.txt:246.
            CadDocument docSpline = Blank();
            var splinePoly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                },
                0.0,
                false,
                0.0,
                0.0,
                null
            );
            docSpline.Database.ModelSpace.AppendEntity(splinePoly);
            splinePoly.SplineFit();
            CadCommandSession sSpline = Start(docSpline);

            Run(sSpline, "STRETCH", "C", P(6, -2), P(15, 12), Enter, P(0, 0), P(5, 0));
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, splinePoly.PolyType);
            List<DxfVertex2d> ctrlFrame = splinePoly
                .Where(v => v.VertexType == DxfVertex2dType.SplineControlVertex)
                .ToList();
            AssertPointNear(new GeoPoint3(0, 0, 0), ctrlFrame[0].Position);
            AssertPointNear(new GeoPoint3(15, 0, 0), ctrlFrame[1].Position);
            AssertPointNear(new GeoPoint3(15, 10, 0), ctrlFrame[2].Position);
            AssertPointNear(new GeoPoint3(0, 10, 0), ctrlFrame[3].Position);
        }

        [Fact]
        public void Row3_Stretch_AlignedDimension_PartlyInCrossingWindow_MatchesAutoCad2021()
        {
            // (a) X2 only: AutoCAD 2021 probe2.utf8.txt:503.
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(doc1);
            Run(s1, "DIMALIGNED", P(0, 0), P(10, 0), P(5, 5));
            DxfAlignedDimension d1 = Assert.Single(All<DxfAlignedDimension>(doc1.ModelSpace));
            Run(s1, "STRETCH", "C", P(8, -2), P(12, 2), Enter, P(0, 0), P(5, 5));
            AssertPointNear(new GeoPoint3(0, 0, 0), d1.XLine1Point);
            AssertPointNear(new GeoPoint3(15, 5, 0), d1.XLine2Point);
            AssertPointNear(new GeoPoint3(14.5, 6.5, 0), d1.DimLinePoint);
            Assert.Equal(Math.Sqrt(250.0), d1.Measurement, 3);

            // (b) X2 + DimLine: AutoCAD 2021 probe2.utf8.txt:538.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Start(doc2);
            Run(s2, "DIMALIGNED", P(0, 0), P(10, 0), P(5, 5));
            DxfAlignedDimension d2 = Assert.Single(All<DxfAlignedDimension>(doc2.ModelSpace));
            Run(s2, "STRETCH", "C", P(8, -2), P(12, 7), Enter, P(0, 0), P(5, 5));
            AssertPointNear(new GeoPoint3(0, 0, 0), d2.XLine1Point);
            AssertPointNear(new GeoPoint3(15, 5, 0), d2.XLine2Point);
            AssertPointNear(new GeoPoint3(13.5, 9.5, 0), d2.DimLinePoint);
            Assert.Equal(Math.Sqrt(250.0), d2.Measurement, 3);

            // (c) X1 only: AutoCAD 2021 probe2.utf8.txt:573.
            CadDocument doc3 = Blank();
            CadCommandSession s3 = Start(doc3);
            Run(s3, "DIMALIGNED", P(0, 0), P(10, 0), P(5, 5));
            DxfAlignedDimension d3 = Assert.Single(All<DxfAlignedDimension>(doc3.ModelSpace));
            Run(s3, "STRETCH", "C", P(-2, -2), P(2, 2), Enter, P(0, 0), P(-5, 0));
            AssertPointNear(new GeoPoint3(-5, 0, 0), d3.XLine1Point);
            AssertPointNear(new GeoPoint3(10, 0, 0), d3.XLine2Point);
            AssertPointNear(new GeoPoint3(10, 5, 0), d3.DimLinePoint);
            Assert.Equal(15.0, d3.Measurement, 3);

            // (d) DimLine only: AutoCAD 2021 probe2.utf8.txt:608.
            CadDocument doc4 = Blank();
            CadCommandSession s4 = Start(doc4);
            Run(s4, "DIMALIGNED", P(0, 0), P(10, 0), P(5, 5));
            DxfAlignedDimension d4 = Assert.Single(All<DxfAlignedDimension>(doc4.ModelSpace));
            Run(s4, "STRETCH", "C", P(8, 3), P(12, 7), Enter, P(0, 0), P(0, 4));
            AssertPointNear(new GeoPoint3(0, 0, 0), d4.XLine1Point);
            AssertPointNear(new GeoPoint3(10, 0, 0), d4.XLine2Point);
            AssertPointNear(new GeoPoint3(10, 9, 0), d4.DimLinePoint);
            Assert.Equal(10.0, d4.Measurement, 3);

            // (e) Diagonal 45-degree DIMALIGNED (0,0)-(10,10), DimLine (5,15), X2 moved (+4,0): AutoCAD 2021 probe4.
            CadDocument doc5 = Blank();
            CadCommandSession s5 = Start(doc5);
            Run(s5, "DIMALIGNED", P(0, 0), P(10, 10), P(0, 10));
            DxfAlignedDimension d5 = Assert.Single(All<DxfAlignedDimension>(doc5.ModelSpace));
            Run(s5, "STRETCH", "C", P(8, 8), P(12, 12), Enter, P(0, 0), P(4, 0));
            AssertPointNear(new GeoPoint3(0, 0, 0), d5.XLine1Point);
            AssertPointNear(new GeoPoint3(14, 10, 0), d5.XLine2Point);
            AssertPointNear(new GeoPoint3(8.59459, 17.56757, 0), d5.DimLinePoint);
            Assert.Equal(Math.Sqrt(296.0), d5.Measurement, 3);
        }

        // ---- Row 8: Classic -ARRAY Polar Rotate=No base point and remembered type default ----

        [Fact]
        public void Row8_ClassicArrayPolar_RotateNo_UsesObjectReferencePoint_AndRemembersTypeDefault()
        {
            // (a) Single LINE (10,0)-(15,0), 4 items, 180 deg, Rotate=No: AutoCAD 2021 06-arrays.utf8.txt:204, 216-222.
            CadDocument doc = Blank();
            var line = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(15, 0, 0));
            doc.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Start(doc);

            Run(session, "-ARRAY", new[] { line.Handle }, Enter);
            Assert.Equal("Enter the type of array [Rectangular/Polar] <R>:", session.PromptText);
            Run(session, "P", P(0, 0), "4", "180", "N");

            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(4, lines.Count);
            AssertPointNear(new GeoPoint3(5.0, 8.66025, 0), lines[1].StartPoint);
            AssertPointNear(new GeoPoint3(10.0, 8.66025, 0), lines[1].EndPoint);
            AssertPointNear(new GeoPoint3(-5.0, 8.66025, 0), lines[2].StartPoint);
            AssertPointNear(new GeoPoint3(0.0, 8.66025, 0), lines[2].EndPoint);
            AssertPointNear(new GeoPoint3(-10.0, 0.0, 0), lines[3].StartPoint);
            AssertPointNear(new GeoPoint3(-5.0, 0.0, 0), lines[3].EndPoint);

            // (b) Next -ARRAY remembers <P>, pressing Enter runs Polar; choosing R switches default back to <R>.
            Run(session, "-ARRAY", new[] { line.Handle }, Enter);
            Assert.Equal("Enter the type of array [Rectangular/Polar] <P>:", session.PromptText);
            Run(session, Enter, P(0, 0), "2", "90", "N");
            DxfLine polarDefault = All<DxfLine>(doc.ModelSpace).Last();
            AssertPointNear(new GeoPoint3(0, 10, 0), polarDefault.StartPoint);
            AssertPointNear(new GeoPoint3(5, 10, 0), polarDefault.EndPoint);

            Run(session, "-ARRAY", new[] { line.Handle }, Enter, "R", "1", "2", "10");
            Run(session, "-ARRAY", new[] { line.Handle }, Enter);
            Assert.Equal("Enter the type of array [Rectangular/Polar] <R>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void Row8_ClassicArrayPolar_RotateNo_EntityReferencePointsAndLastSelectedObject()
        {
            // ARC uses Center (probe2:755), LWPOLYLINE uses first vertex (probe2:789), multiple objects use LAST selected object (probe2:1016, probe3:384).
            CadDocument doc = Blank();
            var arc = new DxfArc(new GeoPoint3(10, 0, 0), 5.0, 0.0, Math.PI / 2.0);
            doc.Database.ModelSpace.AppendEntity(arc);
            CadCommandSession s1 = Start(doc);
            Run(s1, "-ARRAY", new[] { arc.Handle }, Enter, "P", P(0, 0), "2", "90", "N");
            DxfArc arcCopy = All<DxfArc>(doc.ModelSpace).Last();
            AssertPointNear(new GeoPoint3(0, 10, 0), arcCopy.Center);

            CadDocument docPoly = Blank();
            var pline = new DxfPolyline();
            pline.AddVertexAt(0, new GeoPoint2(10, 0), 0, 0, 0);
            pline.AddVertexAt(1, new GeoPoint2(15, 0), 0, 0, 0);
            pline.AddVertexAt(2, new GeoPoint2(15, 5), 0, 0, 0);
            docPoly.Database.ModelSpace.AppendEntity(pline);
            CadCommandSession s2 = Start(docPoly);
            Run(s2, "-ARRAY", new[] { pline.Handle }, Enter, "P", P(0, 0), "2", "90", "N");
            DxfPolyline plineCopy = All<DxfPolyline>(docPoly.ModelSpace).Last();
            AssertPointNear(new GeoPoint2(0, 10), plineCopy.GetPoint2dAt(0));
            AssertPointNear(new GeoPoint2(5, 10), plineCopy.GetPoint2dAt(1));
            AssertPointNear(new GeoPoint2(5, 15), plineCopy.GetPoint2dAt(2));

            // Multiple objects: e1=LINE(10,0)-(15,0), e2=CIRCLE(20,0,r=2). Selected [e1, e2] -> base point is e2's center (20,0).
            CadDocument docMulti1 = Blank();
            var l1 = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(15, 0, 0));
            var c1 = new DxfCircle(new GeoPoint3(20, 0, 0), new GeoVector3(0, 0, 1), 2.0);
            docMulti1.Database.ModelSpace.AppendEntity(l1);
            docMulti1.Database.ModelSpace.AppendEntity(c1);
            CadCommandSession s3 = Start(docMulti1);
            Run(s3, "-ARRAY", new[] { l1.Handle, c1.Handle }, Enter, "P", P(0, 0), "2", "90", "N");
            AssertPointNear(new GeoPoint3(0, 20, 0), All<DxfCircle>(docMulti1.ModelSpace).Last().Center);
            AssertPointNear(new GeoPoint3(-10, 20, 0), All<DxfLine>(docMulti1.ModelSpace).Last().StartPoint);

            // Reversed selection order [e2, e1] -> base point is e1's start point (10,0).
            CadDocument docMulti2 = Blank();
            var l2 = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(15, 0, 0));
            var c2 = new DxfCircle(new GeoPoint3(20, 0, 0), new GeoVector3(0, 0, 1), 2.0);
            docMulti2.Database.ModelSpace.AppendEntity(l2);
            docMulti2.Database.ModelSpace.AppendEntity(c2);
            CadCommandSession s4 = Start(docMulti2);
            Run(s4, "-ARRAY", new[] { c2.Handle, l2.Handle }, Enter, "P", P(0, 0), "2", "90", "N");
            AssertPointNear(new GeoPoint3(0, 10, 0), All<DxfLine>(docMulti2.ModelSpace).Last().StartPoint);
            AssertPointNear(new GeoPoint3(10, 10, 0), All<DxfCircle>(docMulti2.ModelSpace).Last().Center);

            // Explicit [Base] option still overrides default reference point.
            CadDocument docBase = Blank();
            var l3 = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(15, 0, 0));
            docBase.Database.ModelSpace.AppendEntity(l3);
            CadCommandSession s5 = Start(docBase);
            Run(s5, "-ARRAY", new[] { l3.Handle }, Enter, "P", "B", P(12, 0), P(0, 0), "2", "90", "N");
            AssertPointNear(new GeoPoint3(-2, 12, 0), All<DxfLine>(docBase.ModelSpace).Last().StartPoint);
            AssertPointNear(new GeoPoint3(3, 12, 0), All<DxfLine>(docBase.ModelSpace).Last().EndPoint);
        }

        // ---- Row 10 (NOT REAL): -OVERKILL with Optimize polylines=Yes and both Combine=No ----

        [Fact]
        public void Row10_NotReal_Overkill_OptimizePolylinesYesWithBothCombineNo_SuppressesOverlapLineAsAutoCad2021()
        {
            // AutoCAD 2021 probe2.utf8.txt:1045-1068: optimizes polyline to 3 vertices, prints ONLY "0 duplicate(s) deleted".
            CadDocument doc = Blank();
            var pline = new DxfPolyline();
            pline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            pline.AddVertexAt(1, new GeoPoint2(5, 0), 0, 0, 0);
            pline.AddVertexAt(2, new GeoPoint2(10, 0), 0, 0, 0);
            pline.AddVertexAt(3, new GeoPoint2(10, 10), 0, 0, 0);
            doc.Database.ModelSpace.AppendEntity(pline);

            CadCommandSession session = Start(doc);
            Run(session, "-OVERKILL", new[] { pline.Handle }, Enter, "P", "Y", "T", "N", "E", "N", "D");

            DxfPolyline after = Assert.Single(All<DxfPolyline>(doc.ModelSpace));
            Assert.Equal(3, after.NumberOfVertices);
            Assert.Contains("0 duplicate(s) deleted", session.History);
            Assert.DoesNotContain(session.History, line =>
                line.Contains("overlapping object(s) or segment(s) deleted")
            );
            Assert.True(Tol.EqualPoint > 0.0);
        }

        [Fact]
        public void Row3_Stretch_TwoPointFitSplineCollapsedToOnePoint_LeavesSplineUnchangedAtomically()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);
            Run(session, "SPLINE", P(0, 0), P(10, 0), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(doc.ModelSpace));

            // Stretching (10,0) directly onto (0,0) collapses all fit points; spline stays intact instead of throwing or half-moving.
            Run(session, "STRETCH", "C", P(8, -2), P(12, 2), Enter, P(0, 0), P(-10, 0));
            AssertPointNear(new GeoPoint3(0, 0, 0), spline.GetFitPointAt(0));
            AssertPointNear(new GeoPoint3(10, 0, 0), spline.GetFitPointAt(1));
        }

        [Fact]
        public void Row1_Offset_ZigzagWithPerVertexWidths_MatchesExpectedWidthsAcrossGapTypes()
        {
            const int count = 40;

            for (int gapType = 0; gapType <= 2; gapType++)
            {
                CadDocument doc = Blank();
                var plain = BuildZigzag(count, false);
                var wide = BuildZigzag(count, true);
                doc.Database.ModelSpace.AppendEntity(plain);
                doc.Database.ModelSpace.AppendEntity(wide);

                CadCommandSession session = Start(doc);
                Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString(CultureInfo.InvariantCulture));

                IReadOnlyList<DxfCurve> plainCurves = CadCommands.OffsetCurves(
                    session,
                    plain.Handle,
                    new GeoPoint2(0.5, -5.0),
                    0.1,
                    true
                );
                IReadOnlyList<DxfCurve> wideCurves = CadCommands.OffsetCurves(
                    session,
                    wide.Handle,
                    new GeoPoint2(0.5, -5.0),
                    0.1,
                    true
                );

                DxfPolyline plainOut = Assert.IsType<DxfPolyline>(Assert.Single(plainCurves));
                DxfPolyline wideOut = Assert.IsType<DxfPolyline>(Assert.Single(wideCurves));
                Assert.Equal(plainOut.NumberOfVertices, wideOut.NumberOfVertices);

                for (int i = 0; i < plainOut.NumberOfVertices; i++)
                {
                    AssertPointNear(plainOut.GetPoint2dAt(i), wideOut.GetPoint2dAt(i));
                }

                // First segment matches source segment 0: (0.25, 0.50).
                Assert.Equal(0.25, wideOut.GetStartWidthAt(0), 6);
                Assert.Equal(0.50, wideOut.GetEndWidthAt(0), 6);

                if (gapType == 0)
                {
                    // Every segment maps 1-to-1 with source segment i.
                    Assert.Equal(count, wideOut.NumberOfVertices);

                    for (int i = 0; i < count - 1; i++)
                    {
                        double expectedSw = 0.25 + (i % 4) * 0.25;
                        double expectedEw = expectedSw + 0.25;
                        Assert.Equal(expectedSw, wideOut.GetStartWidthAt(i), 6);
                        Assert.Equal(expectedEw, wideOut.GetEndWidthAt(i), 6);
                    }

                    double lastEw = 0.50 + ((count - 2) % 4) * 0.25;
                    Assert.Equal(lastEw, wideOut.GetStartWidthAt(count - 1), 6);
                    Assert.Equal(lastEw, wideOut.GetEndWidthAt(count - 1), 6);
                }
                else
                {
                    // Every outward corner inserts a fillet or chamfer whose width equals the preceding segment's end width.
                    Assert.True(wideOut.NumberOfVertices > count);
                    int outCount = wideOut.NumberOfVertices;
                    Assert.Equal(wideOut.GetEndWidthAt(outCount - 2), wideOut.GetStartWidthAt(outCount - 1), 6);
                    Assert.Equal(wideOut.GetEndWidthAt(outCount - 2), wideOut.GetEndWidthAt(outCount - 1), 6);
                }
            }
        }

        [Fact]
        public void Row1_Offset_ShortMiteredFirstSegment_KeepsOwnPerVertexWidthsForGapTypes0And2()
        {
            // Reviewer round-2 repro: short 0.01 mm first segment whose mitered/chamfered offset lies wholly past its
            // shifted endpoints must still match source segment 0 and keep 0.87/0.69 (not wrap 0.24/0.24 from segment 4).
            for (int gapType = 0; gapType <= 2; gapType += 2)
            {
                CadDocument doc = Blank();
                var poly = new DxfPolyline { Closed = true };
                poly.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 0.0, 0.87, 0.69);
                poly.AddVertexAt(1, new GeoPoint2(0.01, 0.0), 0.28, 0.43, 0.60);
                poly.AddVertexAt(2, new GeoPoint2(3.6, 0.0), -0.17, 0.04, 0.28);
                poly.AddVertexAt(3, new GeoPoint2(7.75, 2.7), 0.0, 0.56, 0.45);
                poly.AddVertexAt(4, new GeoPoint2(8.95, 2.7), 0.83, 0.79, 0.24);
                doc.Database.ModelSpace.AppendEntity(poly);

                CadCommandSession session = Start(doc);
                Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString(CultureInfo.InvariantCulture));
                IReadOnlyList<DxfCurve> curves = CadCommands.OffsetCurves(
                    session,
                    poly.Handle,
                    new GeoPoint2(4.0, -3.0),
                    0.7,
                    true
                );

                DxfPolyline actual = Assert.IsType<DxfPolyline>(Assert.Single(curves));
                Assert.Equal(0.87, actual.GetStartWidthAt(0), 6);
                Assert.Equal(0.69, actual.GetEndWidthAt(0), 6);

                AssertWidthsMatchBruteForce(poly, actual, 0.7, Tolerance.Default, $"repro gapType={gapType}");
            }
        }

        [Fact]
        public void Row1_Offset_FuzzPerVertexWidths_MatchesBruteForceReferenceAcrossGapTypes()
        {
            const int seeds = 400;
            double[] distances = { 0.05, 0.7, 2.5 };
            int checkedPieces = 0;

            for (int seed = 1; seed <= seeds; seed++)
            {
                var rng = new Random(seed * 7919 + 17);
                bool closed = (seed & 1) == 0;
                int n = rng.Next(closed ? 3 : 2, 12);
                double shiftX = seed % 25 == 0 ? 100000.0 : 0.0;
                double shiftY = seed % 25 == 0 ? -200000.0 : 0.0;

                var poly = new DxfPolyline { Closed = closed };
                double cx = shiftX;
                double cy = shiftY;

                if (closed)
                {
                    // Build a simple star-shaped loop around (shiftX, shiftY) with occasional very short segments.
                    var angles = new double[n];

                    for (int i = 0; i < n; i++)
                    {
                        angles[i] = (2.0 * Math.PI * i / n) + (rng.NextDouble() - 0.5) * (Math.PI / n) * 0.6;
                    }

                    double prevX = 0.0;
                    double prevY = 0.0;

                    for (int i = 0; i < n; i++)
                    {
                        double x;
                        double y;

                        if (i > 0 && rng.NextDouble() < 0.25)
                        {
                            // Very short 0.01..0.08 mm segment to trigger extreme miters past shifted endpoints.
                            double dir = rng.NextDouble() * 2.0 * Math.PI;
                            double tiny = 0.01 + rng.NextDouble() * 0.07;
                            x = prevX + Math.Cos(dir) * tiny;
                            y = prevY + Math.Sin(dir) * tiny;
                        }
                        else
                        {
                            double r = 2.0 + rng.NextDouble() * 8.0;
                            x = shiftX + Math.Cos(angles[i]) * r;
                            y = shiftY + Math.Sin(angles[i]) * r;
                        }

                        double bulge = rng.NextDouble() < 0.35 ? Math.Round((rng.NextDouble() - 0.5) * 1.4, 2) : 0.0;
                        double sw = Math.Round(0.05 + rng.NextDouble() * 0.95, 2);
                        double ew = Math.Round(0.05 + rng.NextDouble() * 0.95, 2);
                        poly.AddVertexAt(i, new GeoPoint2(x, y), bulge, sw, ew);
                        prevX = x;
                        prevY = y;
                    }
                }
                else
                {
                    double x = shiftX;
                    double y = shiftY;
                    bool horizontalWrapStress = seed % 10 == 1;

                    for (int i = 0; i < n; i++)
                    {
                        if (i > 0)
                        {
                            double step =
                                rng.NextDouble() < 0.25 ? 0.01 + rng.NextDouble() * 0.08 : 1.0 + rng.NextDouble() * 6.0;

                            if (horizontalWrapStress && (i & 1) == 1)
                            {
                                // Exercise the theta = 0 / pi wrap-around seam with tiny +/- dy perturbations.
                                double dirSign = rng.NextDouble() < 0.5 ? 1.0 : -1.0;
                                x += dirSign * step;
                                y += (rng.NextDouble() - 0.5) * 1E-5;
                            }
                            else
                            {
                                double ang = rng.NextDouble() < 0.2 ? 0.0 : (rng.NextDouble() - 0.5) * Math.PI * 1.5;
                                x += Math.Cos(ang) * step;
                                y += Math.Sin(ang) * step;
                            }
                        }

                        double bulge =
                            i < n - 1 && rng.NextDouble() < 0.3 ? Math.Round((rng.NextDouble() - 0.5) * 1.4, 2) : 0.0;
                        double sw = Math.Round(0.05 + rng.NextDouble() * 0.95, 2);
                        double ew = Math.Round(0.05 + rng.NextDouble() * 0.95, 2);
                        poly.AddVertexAt(i, new GeoPoint2(x, y), bulge, sw, ew);
                    }
                }

                CadDocument doc = Blank();
                doc.Database.ModelSpace.AppendEntity(poly);
                CadCommandSession session = Start(doc);
                GeoPoint2[] sides = { new GeoPoint2(cx + 0.37, cy - 25.0), new GeoPoint2(cx + 0.11, cy + 0.13) };

                for (int s = 0; s < sides.Length; s++)
                {
                    GeoPoint2 side = sides[s];

                    // Compute the same signed offset direction that CadCommands.OffsetCurves uses.
                    GeoPoint3 near = poly.GetClosestPointTo(new GeoPoint3(side.X, side.Y, 0.0), false);
                    GeoVector3 way = poly.GetFirstDerivative(near);

                    if (Math.Sqrt(way.X * way.X + way.Y * way.Y) <= Tolerance.Default.EqualPoint)
                    {
                        continue;
                    }

                    // A pick nearest a vertex that joins two segments is decided by both of them, not by the way that leaves it
                    // (OffsetPolylineCornerSideTests), so the sign below does not stand for it; the two ends of an open
                    // polyline have one segment and keep it.
                    double nearParameter = poly.GetParameterAtPoint(near);
                    bool atVertex = Math.Abs(nearParameter - Math.Round(nearParameter)) <= 1E-9;
                    bool atEnd = !closed && (nearParameter <= 1E-9 || nearParameter >= poly.EndParam - 1E-9);

                    if (atVertex && !atEnd)
                    {
                        continue;
                    }

                    double left = way.X * (side.Y - near.Y) - way.Y * (side.X - near.X);
                    double sign = left < 0.0 ? 1.0 : -1.0;

                    for (int gapType = 0; gapType <= 2; gapType++)
                    {
                        Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString(CultureInfo.InvariantCulture));

                        foreach (double dist in distances)
                        {
                            IReadOnlyList<DxfCurve> curves = CadCommands.OffsetCurves(
                                session,
                                poly.Handle,
                                side,
                                dist,
                                true
                            );

                            if (curves == null || curves.Count == 0)
                            {
                                continue;
                            }

                            double offsetDist = sign * dist;

                            for (int c = 0; c < curves.Count; c++)
                            {
                                DxfPolyline actual = Assert.IsType<DxfPolyline>(curves[c]);
                                AssertWidthsMatchBruteForce(
                                    poly,
                                    actual,
                                    offsetDist,
                                    Tolerance.Default,
                                    $"seed={seed} side={s} closed={closed} gap={gapType} dist={dist} piece={c}"
                                );
                                checkedPieces++;
                            }
                        }
                    }
                }
            }

            // Exercise comb polylines with many collinear short tips and bases (> 16 per carrier) across gap types 0/1/2,
            // including axis-aligned, rotated, near-pi wrap-seam, large-coordinate shifted and closed overlapping-base combs.
            var combConfigs = new (int Teeth, double Tip, double Angle, double ShiftX, double ShiftY, bool Closed)[]
            {
                (30, 0.01, 0.0, 0.0, 0.0, false),
                (30, 0.3, 0.0, 0.0, 0.0, false),
                (30, 0.001, 0.0, 0.0, 0.0, false),
                (30, 0.01, 0.645, 0.0, 0.0, false),
                (30, 0.01, Math.PI - 1E-6, 0.0, 0.0, false),
                (30, 0.01, 0.37, 100000.0, -200000.0, false),
                (30, 0.01, 0.0, 0.0, 0.0, true),
            };

            for (int ci = 0; ci < combConfigs.Length; ci++)
            {
                var cfg = combConfigs[ci];
                DxfPolyline comb = BuildComb(cfg.Teeth, cfg.Tip, true, cfg.Angle, cfg.ShiftX, cfg.ShiftY);
                comb.Closed = cfg.Closed;
                CadDocument doc = Blank();
                doc.Database.ModelSpace.AppendEntity(comb);
                CadCommandSession session = Start(doc);

                double cos = Math.Cos(cfg.Angle);
                double sin = Math.Sin(cfg.Angle);
                GeoPoint2[] combSides =
                {
                    new GeoPoint2(cfg.ShiftX + 0.3 * cos - 5.0 * sin, cfg.ShiftY + 0.3 * sin + 5.0 * cos),
                    new GeoPoint2(cfg.ShiftX + 0.3 * cos + 5.0 * sin, cfg.ShiftY + 0.3 * sin - 5.0 * cos),
                };

                for (int s = 0; s < combSides.Length; s++)
                {
                    GeoPoint2 side = combSides[s];
                    GeoPoint3 near = comb.GetClosestPointTo(new GeoPoint3(side.X, side.Y, 0.0), false);
                    GeoVector3 way = comb.GetFirstDerivative(near);

                    if (Math.Sqrt(way.X * way.X + way.Y * way.Y) <= Tolerance.Default.EqualPoint)
                    {
                        continue;
                    }

                    double left = way.X * (side.Y - near.Y) - way.Y * (side.X - near.X);
                    double sign = left < 0.0 ? 1.0 : -1.0;

                    for (int gapType = 0; gapType <= 2; gapType++)
                    {
                        Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString(CultureInfo.InvariantCulture));

                        foreach (double dist in new[] { 0.05, 0.1, 0.25 })
                        {
                            IReadOnlyList<DxfCurve> curves = CadCommands.OffsetCurves(
                                session,
                                comb.Handle,
                                side,
                                dist,
                                true
                            );

                            if (curves == null || curves.Count == 0)
                            {
                                continue;
                            }

                            double offsetDist = sign * dist;

                            for (int c = 0; c < curves.Count; c++)
                            {
                                DxfPolyline actual = Assert.IsType<DxfPolyline>(curves[c]);
                                AssertWidthsMatchBruteForce(
                                    comb,
                                    actual,
                                    offsetDist,
                                    Tolerance.Default,
                                    $"comb={ci} side={s} gap={gapType} dist={dist} piece={c}"
                                );
                                checkedPieces++;
                            }
                        }
                    }
                }
            }

            Assert.True(checkedPieces >= 4000, $"Expected at least 4000 checked offset pieces, got {checkedPieces}.");
        }

        private static void AssertWidthsMatchBruteForce(
            DxfPolyline src,
            DxfPolyline actual,
            double offsetDist,
            Tolerance tolerance,
            string label
        )
        {
            int srcCount = src.NumberOfVertices;
            var srcPts = new GeoPoint2[srcCount];
            var srcBulges = new double[srcCount];
            var srcSw = new double[srcCount];
            var srcEw = new double[srcCount];

            for (int i = 0; i < srcCount; i++)
            {
                srcPts[i] = src.GetPoint2dAt(i);
                srcBulges[i] = src.GetBulgeAt(i);
                srcSw[i] = src.GetStartWidthAt(i);
                srcEw[i] = src.GetEndWidthAt(i);
            }

            int outCount = actual.NumberOfVertices;
            var outPts = new GeoPoint2[outCount];
            var outBulges = new double[outCount];

            for (int i = 0; i < outCount; i++)
            {
                outPts[i] = actual.GetPoint2dAt(i);
                outBulges[i] = actual.GetBulgeAt(i);
            }

            MapOffsetWidthsBruteForce(
                srcPts,
                srcBulges,
                srcSw,
                srcEw,
                src.Closed,
                offsetDist,
                outPts,
                outBulges,
                actual.Closed,
                tolerance,
                out double[] refSw,
                out double[] refEw
            );

            for (int i = 0; i < outCount; i++)
            {
                double actSw = actual.GetStartWidthAt(i);
                double actEw = actual.GetEndWidthAt(i);
                Assert.True(
                    Math.Abs(refSw[i] - actSw) <= 1E-12 && Math.Abs(refEw[i] - actEw) <= 1E-12,
                    $"{label} vertex {i}: expected ({refSw[i]:G17}, {refEw[i]:G17}), got ({actSw:G17}, {actEw:G17})."
                );
            }
        }

        private static void MapOffsetWidthsBruteForce(
            GeoPoint2[] srcPts,
            double[] srcBulges,
            double[] srcSw,
            double[] srcEw,
            bool srcClosed,
            double offsetDist,
            GeoPoint2[] outPts,
            double[] outBulges,
            bool outClosed,
            Tolerance tolerance,
            out double[] outSw,
            out double[] outEw
        )
        {
            int outCount = outPts.Length;
            outSw = new double[outCount];
            outEw = new double[outCount];
            int outSegs = outClosed ? outCount : outCount - 1;
            int srcCount = srcPts.Length;
            int srcSegs = srcClosed ? srcCount : srcCount - 1;
            var matched = new bool[outSegs];
            double matchTol = Math.Max(tolerance.EqualPoint * 10.0, 1E-5);

            for (int j = 0; j < outSegs; j++)
            {
                GeoPoint2 p = outPts[j];
                GeoPoint2 q = outPts[(j + 1) % outCount];
                double ob = outBulges[j];
                bool outArc = TryBulgeArc(
                    p.X,
                    p.Y,
                    q.X,
                    q.Y,
                    ob,
                    out double ocx,
                    out double ocy,
                    out double orad,
                    out double oa0,
                    out double otheta
                );
                GeoVector2 ovec = q - p;
                double olen = ovec.Length;

                if (!outArc && olen <= tolerance.EqualPoint)
                {
                    continue;
                }

                int bestIdx = -1;
                bool bestReversed = false;
                double bestPrimary = double.PositiveInfinity;
                double bestSecondary = double.PositiveInfinity;

                for (int i = 0; i < srcSegs; i++)
                {
                    GeoPoint2 a = srcPts[i];
                    GeoPoint2 b = srcPts[(i + 1) % srcCount];
                    double sb = srcBulges[i];
                    bool srcArc = TryBulgeArc(
                        a.X,
                        a.Y,
                        b.X,
                        b.Y,
                        sb,
                        out double scx,
                        out double scy,
                        out double srad,
                        out double sa0,
                        out double stheta
                    );

                    if (srcArc != outArc)
                    {
                        continue;
                    }

                    if (!srcArc)
                    {
                        GeoVector2 svec = b - a;
                        double slen = svec.Length;

                        if (slen <= tolerance.EqualPoint)
                        {
                            continue;
                        }

                        double ux = svec.X / slen;
                        double uy = svec.Y / slen;
                        double oux = ovec.X / olen;
                        double ouy = ovec.Y / olen;
                        double dot = ux * oux + uy * ouy;

                        if (Math.Abs(dot) < 1.0 - 1E-5)
                        {
                            continue;
                        }

                        double nx = uy;
                        double ny = -ux;
                        double mx = (p.X + q.X) * 0.5;
                        double my = (p.Y + q.Y) * 0.5;
                        double perpErr = Math.Abs((mx - a.X) * nx + (my - a.Y) * ny - offsetDist);

                        if (perpErr > matchTol)
                        {
                            continue;
                        }

                        double along = (mx - a.X) * ux + (my - a.Y) * uy;
                        double excess =
                            along < 0.0 ? -along
                            : along > slen ? along - slen
                            : 0.0;

                        if (
                            excess < bestPrimary - 1E-9
                            || (Math.Abs(excess - bestPrimary) <= 1E-9 && perpErr < bestSecondary - 1E-12)
                        )
                        {
                            bestIdx = i;
                            bestReversed = dot < 0.0;
                            bestPrimary = excess;
                            bestSecondary = perpErr;
                        }
                    }
                    else
                    {
                        double centerErr = Math.Sqrt((ocx - scx) * (ocx - scx) + (ocy - scy) * (ocy - scy));

                        if (centerErr > matchTol)
                        {
                            continue;
                        }

                        double expectedRadius = srad + Math.Sign(sb) * offsetDist;
                        double radErr = Math.Abs(orad - expectedRadius);

                        if (expectedRadius <= tolerance.EqualPoint || radErr > matchTol)
                        {
                            continue;
                        }

                        double omid = oa0 + otheta * 0.5;
                        double smid = sa0 + stheta * 0.5;
                        double dAng = Math.Abs(Math.Atan2(Math.Sin(omid - smid), Math.Cos(omid - smid)));
                        double err = centerErr + radErr;

                        if (
                            dAng < bestPrimary - 1E-9
                            || (Math.Abs(dAng - bestPrimary) <= 1E-9 && err < bestSecondary - 1E-12)
                        )
                        {
                            bestIdx = i;
                            bestReversed = Math.Sign(ob) != Math.Sign(sb);
                            bestPrimary = dAng;
                            bestSecondary = err;
                        }
                    }
                }

                if (bestIdx >= 0)
                {
                    matched[j] = true;
                    outSw[j] = bestReversed ? srcEw[bestIdx] : srcSw[bestIdx];
                    outEw[j] = bestReversed ? srcSw[bestIdx] : srcEw[bestIdx];
                }
            }

            for (int j = 0; j < outSegs; j++)
            {
                if (matched[j])
                {
                    continue;
                }

                double width = 0.0;

                for (int step = 1; step <= outSegs; step++)
                {
                    int prev = j - step;

                    if (prev < 0)
                    {
                        if (!outClosed)
                        {
                            break;
                        }

                        prev += outSegs;
                    }

                    if (matched[prev])
                    {
                        width = outEw[prev];
                        break;
                    }
                }

                outSw[j] = width;
                outEw[j] = width;
            }

            if (!outClosed && outCount > 1)
            {
                double endW = outEw[outCount - 2];
                outSw[outCount - 1] = endW;
                outEw[outCount - 1] = endW;
            }
        }

        private static bool TryBulgeArc(
            double x1,
            double y1,
            double x2,
            double y2,
            double bulge,
            out double cx,
            out double cy,
            out double r,
            out double a0,
            out double theta
        )
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            double c = Math.Sqrt(dx * dx + dy * dy);

            if (!(Math.Abs(bulge) >= 1E-8) || !(c > 0.0))
            {
                cx = cy = r = a0 = theta = 0.0;
                return false;
            }

            theta = 4.0 * Math.Atan(bulge);
            r = c / (2.0 * Math.Sin(Math.Abs(theta) / 2.0));
            double h = c / 2.0 / Math.Tan(theta / 2.0);
            double lx = -dy / c;
            double ly = dx / c;
            cx = (x1 + x2) * 0.5 + lx * h;
            cy = (y1 + y2) * 0.5 + ly * h;

            if (
                double.IsNaN(r)
                || double.IsInfinity(r)
                || double.IsNaN(cx)
                || double.IsInfinity(cx)
                || double.IsNaN(cy)
                || double.IsInfinity(cy)
            )
            {
                cx = cy = r = a0 = theta = 0.0;
                return false;
            }

            a0 = Math.Atan2(y1 - cy, x1 - cx);
            return true;
        }

        internal static DxfPolyline BuildZigzag(int vertices, bool withPerVertexWidths)
        {
            var poly = new DxfPolyline();

            for (int i = 0; i < vertices; i++)
            {
                double x = i * 2.0;
                double y = (i & 1) == 0 ? 0.0 : 2.0;
                double sw = withPerVertexWidths ? 0.25 + (i % 4) * 0.25 : 0.0;
                double ew = withPerVertexWidths ? sw + 0.25 : 0.0;
                poly.AddVertexAt(i, new GeoPoint2(x, y), 0.0, sw, ew);
            }

            return poly;
        }

        internal static DxfPolyline BuildComb(
            int teeth,
            double tip,
            bool withPerVertexWidths,
            double angleRad = 0.0,
            double shiftX = 0.0,
            double shiftY = 0.0
        )
        {
            var poly = new DxfPolyline();
            double cos = Math.Cos(angleRad);
            double sin = Math.Sin(angleRad);
            int idx = 0;

            for (int k = 0; k < teeth; k++)
            {
                double[] xs = { k, k + 0.2, k + 0.2 + tip, k + 0.9 };
                double[] ys = { 0.0, 1.0, 1.0, 0.0 };

                for (int m = 0; m < 4; m++)
                {
                    double rx = xs[m];
                    double ry = ys[m];
                    double x = shiftX + rx * cos - ry * sin;
                    double y = shiftY + rx * sin + ry * cos;
                    double sw = withPerVertexWidths ? 0.25 + (idx % 4) * 0.25 : 0.0;
                    double ew = withPerVertexWidths ? sw + 0.25 : 0.0;
                    poly.AddVertexAt(idx, new GeoPoint2(x, y), 0.0, sw, ew);
                    idx++;
                }
            }

            return poly;
        }
    }

    /// <summary>
    /// Timing guard ensuring OFFSET of a 4000-vertex polyline with per-vertex widths stays within 1.5x of the no-width path
    /// (preventing quadratic width mapping during live OFFSET preview).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Audit48ModifyOffsetSpeedTests
    {
        private const int Runs = 3;
        private const int MostRuns = 5;
        private readonly ITestOutputHelper _output;

        public Audit48ModifyOffsetSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row1_Offset_FourThousandVertexPolylineWithWidths_IsWithinOneAndAHalfTimesNoWidthPath()
        {
            const int vertices = 4000;
            CadDocument warmDoc = Blank();
            DxfPolyline warmPlain = Audit48ModifyParityTests.BuildZigzag(20, false);
            DxfPolyline warmWide = Audit48ModifyParityTests.BuildZigzag(20, true);
            warmDoc.Database.ModelSpace.AppendEntity(warmPlain);
            warmDoc.Database.ModelSpace.AppendEntity(warmWide);
            CadCommandSession warmSession = Session(warmDoc);
            warmSession.Tolerance = Tolerance.Default;
            CadCommands.OffsetCurves(warmSession, warmPlain.Handle, new GeoPoint2(0.5, -5.0), 0.1, true);
            CadCommands.OffsetCurves(warmSession, warmWide.Handle, new GeoPoint2(0.5, -5.0), 0.1, true);

            CadDocument doc = Blank();
            DxfPolyline plain = Audit48ModifyParityTests.BuildZigzag(vertices, false);
            DxfPolyline wide = Audit48ModifyParityTests.BuildZigzag(vertices, true);
            doc.Database.ModelSpace.AppendEntity(plain);
            doc.Database.ModelSpace.AppendEntity(wide);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            var plainMs = new List<double>();
            var wideMs = new List<double>();
            double plainBest = double.MaxValue;
            double wideBest = double.MaxValue;
            DxfPolyline plainOut = null;
            DxfPolyline wideOut = null;

            for (int i = 0; i < MostRuns && (i < Runs || wideBest > 1.5 * plainBest); i++)
            {
                double tPlain = Measure(() =>
                    plainOut = (DxfPolyline)
                        CadCommands.OffsetCurves(session, plain.Handle, new GeoPoint2(0.5, -5.0), 0.1, true)[0]
                );
                plainMs.Add(tPlain);
                plainBest = Math.Min(plainBest, tPlain);

                double tWide = Measure(() =>
                    wideOut = (DxfPolyline)
                        CadCommands.OffsetCurves(session, wide.Handle, new GeoPoint2(0.5, -5.0), 0.1, true)[0]
                );
                wideMs.Add(tWide);
                wideBest = Math.Min(wideBest, tWide);
            }

            _output.WriteLine(
                "OFFSET 4000-vertex zigzag: plain best "
                    + plainBest.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms ("
                    + SpeedGuard.Describe(plainMs)
                    + "), wide best "
                    + wideBest.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms ("
                    + SpeedGuard.Describe(wideMs)
                    + "), ratio "
                    + (wideBest / plainBest).ToString("0.00", CultureInfo.InvariantCulture)
                    + "x"
            );

            Assert.NotNull(plainOut);
            Assert.NotNull(wideOut);
            Assert.Equal(plainOut.NumberOfVertices, wideOut.NumberOfVertices);
            Assert.Equal(vertices, wideOut.NumberOfVertices);

            // Spot-check preserved per-vertex widths at start, middle and end.
            foreach (int idx in new[] { 0, 1, 1999, 2000, vertices - 2 })
            {
                double expectedSw = 0.25 + (idx % 4) * 0.25;
                double expectedEw = expectedSw + 0.25;
                Assert.Equal(expectedSw, wideOut.GetStartWidthAt(idx), 6);
                Assert.Equal(expectedEw, wideOut.GetEndWidthAt(idx), 6);
            }

            double finalEw = 0.50 + ((vertices - 2) % 4) * 0.25;
            Assert.Equal(finalEw, wideOut.GetStartWidthAt(vertices - 1), 6);
            Assert.Equal(finalEw, wideOut.GetEndWidthAt(vertices - 1), 6);

            Assert.True(
                wideBest <= 1.5 * plainBest,
                "OFFSET with widths took "
                    + wideBest.ToString("0", CultureInfo.InvariantCulture)
                    + " ms against "
                    + plainBest.ToString("0", CultureInfo.InvariantCulture)
                    + " ms without widths ("
                    + (wideBest / plainBest).ToString("0.00", CultureInfo.InvariantCulture)
                    + "x, limit 1.50x; plain: "
                    + SpeedGuard.Describe(plainMs)
                    + "; wide: "
                    + SpeedGuard.Describe(wideMs)
                    + ")."
            );
        }

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(4000, 0)]
        [InlineData(4000, 2)]
        [InlineData(16000, 0)]
        [InlineData(16000, 2)]
        public void Row1_Offset_CombPolylineWithWidths_IsWithinOneAndAHalfTimesNoWidthPath(int vertices, int gapType)
        {
            const double tip = 0.01;
            const double dist = 0.1;
            GeoPoint2 side = new GeoPoint2(0.3, 5.0);
            int teeth = vertices / 4;

            CadDocument warmDoc = Blank();
            DxfPolyline warmPlain = Audit48ModifyParityTests.BuildComb(20, tip, false);
            DxfPolyline warmWide = Audit48ModifyParityTests.BuildComb(20, tip, true);
            warmDoc.Database.ModelSpace.AppendEntity(warmPlain);
            warmDoc.Database.ModelSpace.AppendEntity(warmWide);
            CadCommandSession warmSession = Session(warmDoc);
            warmSession.Tolerance = Tolerance.Default;
            Run(warmSession, "SETVAR", "OFFSETGAPTYPE", gapType.ToString(CultureInfo.InvariantCulture));
            CadCommands.OffsetCurves(warmSession, warmPlain.Handle, side, dist, true);
            CadCommands.OffsetCurves(warmSession, warmWide.Handle, side, dist, true);

            CadDocument doc = Blank();
            DxfPolyline plain = Audit48ModifyParityTests.BuildComb(teeth, tip, false);
            DxfPolyline wide = Audit48ModifyParityTests.BuildComb(teeth, tip, true);
            doc.Database.ModelSpace.AppendEntity(plain);
            doc.Database.ModelSpace.AppendEntity(wide);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "SETVAR", "OFFSETGAPTYPE", gapType.ToString(CultureInfo.InvariantCulture));

            var plainMs = new List<double>();
            var wideMs = new List<double>();
            double plainBest = double.MaxValue;
            double wideBest = double.MaxValue;
            DxfPolyline plainOut = null;
            DxfPolyline wideOut = null;

            for (int i = 0; i < MostRuns && (i < Runs || wideBest > 1.5 * plainBest); i++)
            {
                double tPlain = Measure(() =>
                    plainOut = (DxfPolyline)CadCommands.OffsetCurves(session, plain.Handle, side, dist, true)[0]
                );
                plainMs.Add(tPlain);
                plainBest = Math.Min(plainBest, tPlain);

                double tWide = Measure(() =>
                    wideOut = (DxfPolyline)CadCommands.OffsetCurves(session, wide.Handle, side, dist, true)[0]
                );
                wideMs.Add(tWide);
                wideBest = Math.Min(wideBest, tWide);
            }

            _output.WriteLine(
                $"OFFSET {vertices}-vertex comb (gap={gapType}): plain best "
                    + plainBest.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms ("
                    + SpeedGuard.Describe(plainMs)
                    + "), wide best "
                    + wideBest.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms ("
                    + SpeedGuard.Describe(wideMs)
                    + "), ratio "
                    + (wideBest / plainBest).ToString("0.00", CultureInfo.InvariantCulture)
                    + "x"
            );

            Assert.NotNull(plainOut);
            Assert.NotNull(wideOut);
            Assert.Equal(plainOut.NumberOfVertices, wideOut.NumberOfVertices);

            // Spot-check that first segment keeps source segment 0's width (0.25, 0.50).
            Assert.Equal(0.25, wideOut.GetStartWidthAt(0), 6);
            Assert.Equal(0.50, wideOut.GetEndWidthAt(0), 6);

            Assert.True(
                wideBest <= 1.5 * plainBest,
                $"OFFSET comb ({vertices} vertices, gap={gapType}) with widths took "
                    + wideBest.ToString("0", CultureInfo.InvariantCulture)
                    + " ms against "
                    + plainBest.ToString("0", CultureInfo.InvariantCulture)
                    + " ms without widths ("
                    + (wideBest / plainBest).ToString("0.00", CultureInfo.InvariantCulture)
                    + "x, limit 1.50x; plain: "
                    + SpeedGuard.Describe(plainMs)
                    + "; wide: "
                    + SpeedGuard.Describe(wideMs)
                    + ")."
            );
        }

        private static double Measure(Action work)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var watch = Stopwatch.StartNew();
            work();
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds;
        }
    }
}
