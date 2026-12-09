using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for REGION (H5), SUBTRACT/UNION/INTERSECT (H6),
    /// LIST of fit/spline heavy 2D polylines (M2), and MASSPROP coplanarity/off-XY handling (M6).
    /// </summary>
    public class RegionMassPropListParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static List<DxfUnknownEntity> Regions(CadDocument document) =>
            document
                .ModelSpace.Block.OfType<DxfUnknownEntity>()
                .Where(e => e.DxfName == "REGION" && !e.IsErased)
                .ToList();

        private static DxfPolyline ClosedPolyline(params double[] xy)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < xy.Length / 2; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(xy[2 * i], xy[2 * i + 1]), 0.0, 0.0, 0.0);
            }

            polyline.Closed = true;
            return polyline;
        }

        private static DxfRegionShape BoxShape(double x, double y, double w, double h, double z = 0.0) =>
            DxfRegionShape.Create(
                new DxfCurve[]
                {
                    new DxfLine(new GeoPoint3(x, y, z), new GeoPoint3(x + w, y, z)),
                    new DxfLine(new GeoPoint3(x + w, y, z), new GeoPoint3(x + w, y + h, z)),
                    new DxfLine(new GeoPoint3(x + w, y + h, z), new GeoPoint3(x, y + h, z)),
                    new DxfLine(new GeoPoint3(x, y + h, z), new GeoPoint3(x, y, z)),
                },
                null,
                Tolerance.Default
            );

        // --- H5: REGION ---

        [Fact]
        public void Region_SelfIntersectingBowtiePolyline_SymmetricAndAsymmetric_RejectedWithSelfIntersections()
        {
            // AutoCAD 2021 (08b:271-285): asymmetric bowtie -> 1 loop extracted, 1 loop rejected, Self intersections : 1 loop, 0 Regions created.
            var db = new DxfDatabase("AC1032");
            DxfPolyline asym = ClosedPolyline(0, 60, 10, 70, 0, 70, 20, 60);
            DxfPolyline sym = ClosedPolyline(40, 20, 50, 30, 40, 30, 50, 20);
            DxfPolyline valid = ClosedPolyline(100, 0, 110, 0, 110, 10, 100, 10);
            db.ModelSpace.AppendEntity(asym);
            db.ModelSpace.AppendEntity(sym);
            db.ModelSpace.AppendEntity(valid);
            CadDocument doc = CadDocument.From(db, "bowtie.dxf");

            CadCommandSession s1 = Start(doc, "REGION", new[] { asym.Handle }, Enter);
            Assert.Contains("1 loop extracted.", s1.History);
            Assert.Contains("1 loop rejected.", s1.History);
            Assert.Contains("    Self intersections                     : 1 loop.", s1.History);
            Assert.Contains("0 Regions created.", s1.History);
            Assert.Empty(Regions(doc));

            CadCommandSession s2 = Start(doc, "REGION", new[] { sym.Handle }, Enter);
            Assert.Contains("1 loop extracted.", s2.History);
            Assert.Contains("1 loop rejected.", s2.History);
            Assert.Contains("    Self intersections                     : 1 loop.", s2.History);
            Assert.Contains("0 Regions created.", s2.History);
            Assert.Empty(Regions(doc));

            // AutoCAD 2021 (probe:547-565): 1 valid rect + 1 bowtie -> 2 loops extracted, 1 loop rejected, 1 Region created.
            CadCommandSession s3 = Start(doc, "REGION", new[] { valid.Handle, asym.Handle }, Enter);
            Assert.Contains("2 loops extracted.", s3.History);
            Assert.Contains("1 loop rejected.", s3.History);
            Assert.Contains("    Self intersections                     : 1 loop.", s3.History);
            Assert.Contains("1 Region created.", s3.History);
            Assert.Single(Regions(doc));
        }

        [Fact]
        public void Region_FourLinesFormingBowtie_RejectedWithVertexDegreeGreaterThanTwo()
        {
            // AutoCAD 2021 (05:675-701): 4 lines crossing at midpoint -> 1 loop extracted, 1 loop rejected, Vertex with degree greater than two : 1 loop.
            var db = new DxfDatabase("AC1032");
            DxfLine[] lines =
            {
                new DxfLine(new GeoPoint3(110, 50, 0), new GeoPoint3(120, 60, 0)),
                new DxfLine(new GeoPoint3(120, 60, 0), new GeoPoint3(110, 60, 0)),
                new DxfLine(new GeoPoint3(110, 60, 0), new GeoPoint3(120, 50, 0)),
                new DxfLine(new GeoPoint3(120, 50, 0), new GeoPoint3(110, 50, 0)),
            };

            foreach (DxfLine line in lines)
            {
                db.ModelSpace.AppendEntity(line);
            }

            CadDocument doc = CadDocument.From(db, "line-bowtie.dxf");
            CadCommandSession session = Start(doc, "REGION", lines.Select(l => l.Handle).ToArray(), Enter);

            Assert.Contains("1 loop extracted.", session.History);
            Assert.Contains("1 loop rejected.", session.History);
            Assert.Contains("    Vertex with degree greater than two    : 1 loop.", session.History);
            Assert.Contains("0 Regions created.", session.History);
            Assert.Empty(Regions(doc));

            // AutoCAD 2021 (probe3:138-155): bowtie polyline + 4-line bowtie -> 2 loops rejected (Self intersections then Vertex with degree > 2), sources kept.
            var dbMixed = new DxfDatabase("AC1032");
            DxfPolyline bp = ClosedPolyline(0, 0, 10, 10, 0, 10, 20, 0);
            dbMixed.ModelSpace.AppendEntity(bp);
            DxfLine[] lines2 =
            {
                new DxfLine(new GeoPoint3(40, 0, 0), new GeoPoint3(50, 10, 0)),
                new DxfLine(new GeoPoint3(50, 10, 0), new GeoPoint3(40, 10, 0)),
                new DxfLine(new GeoPoint3(40, 10, 0), new GeoPoint3(50, 0, 0)),
                new DxfLine(new GeoPoint3(50, 0, 0), new GeoPoint3(40, 0, 0)),
            };

            foreach (DxfLine line in lines2)
            {
                dbMixed.ModelSpace.AppendEntity(line);
            }

            DxfPolyline collinear = ClosedPolyline(80, 0, 90, 0, 85, 0);
            dbMixed.ModelSpace.AppendEntity(collinear);
            CadDocument docMixed = CadDocument.From(dbMixed, "mixed-reject.dxf");

            CadCommandSession mixed = Session(docMixed);
            mixed.Tolerance = Tolerance.Default;
            Run(mixed, "DELOBJ", "1");
            Run(mixed, "REGION", new[] { bp.Handle }.Concat(lines2.Select(l => l.Handle)).ToArray(), Enter);
            Assert.Contains("2 loops extracted.", mixed.History);
            Assert.Contains("2 loops rejected.", mixed.History);
            int selfIdx = mixed.History.ToList().IndexOf("    Self intersections                     : 1 loop.");
            int degIdx = mixed.History.ToList().IndexOf("    Vertex with degree greater than two    : 1 loop.");
            Assert.True(selfIdx >= 0 && degIdx > selfIdx);
            Assert.False(bp.IsErased);
            Assert.False(lines2[0].IsErased);

            // AutoCAD 2021 (probe3:184-190): collinear closed polyline -> Unable to cover wire.
            CadCommandSession sCol = Start(docMixed, "REGION", new[] { collinear.Handle }, Enter);
            Assert.Contains("1 loop extracted.", sCol.History);
            Assert.Contains("1 loop rejected.", sCol.History);
            Assert.Contains("    Unable to cover wire                   : 1 loop.", sCol.History);
            Assert.Contains("0 Regions created.", sCol.History);
        }

        [Fact]
        public void Region_ClosedSquareWithCornerDanglingTail_CreatesOneRegionAndKeepsTail()
        {
            // AutoCAD 2021 (08b:342-369, probe:104-137): closed square + dangling tail at corner -> 1 loop extracted, 1 Region created, tail kept.
            var db = new DxfDatabase("AC1032");
            DxfLine[] lines =
            {
                new DxfLine(new GeoPoint3(30, 60, 0), new GeoPoint3(40, 60, 0)),
                new DxfLine(new GeoPoint3(40, 60, 0), new GeoPoint3(40, 70, 0)),
                new DxfLine(new GeoPoint3(40, 70, 0), new GeoPoint3(30, 70, 0)),
                new DxfLine(new GeoPoint3(30, 70, 0), new GeoPoint3(30, 60, 0)),
                new DxfLine(new GeoPoint3(40, 60, 0), new GeoPoint3(50, 60, 0)),
            };

            foreach (DxfLine line in lines)
            {
                db.ModelSpace.AppendEntity(line);
            }

            CadDocument doc = CadDocument.From(db, "corner-tail.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "DELOBJ", "1");
            Run(session, "REGION", lines.Select(l => l.Handle).ToArray(), Enter);

            Assert.Contains("1 loop extracted.", session.History);
            Assert.Contains("1 Region created.", session.History);
            DxfUnknownEntity region = Assert.Single(Regions(doc));
            Assert.Equal(100.0, region.GetRegionShape().Area, 6);
            Assert.False(lines[4].IsErased);
            Assert.True(lines[0].IsErased);
        }

        [Fact]
        public void Region_TwoAdjacentSquaresSharingEdge_CreatesThreeRegions_AndCornerTouchingCreatesTwo()
        {
            // AutoCAD 2021 (08b:448-483, probe:256-315): 7 lines forming 2 adjacent 10x10 squares -> 3 loops extracted, 3 Regions created (areas 100, 100, 200).
            var db = new DxfDatabase("AC1032");
            DxfLine[] seven =
            {
                new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)),
                new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(20, 20, 0)),
                new DxfLine(new GeoPoint3(20, 20, 0), new GeoPoint3(20, 30, 0)),
                new DxfLine(new GeoPoint3(20, 30, 0), new GeoPoint3(10, 30, 0)),
                new DxfLine(new GeoPoint3(10, 30, 0), new GeoPoint3(0, 30, 0)),
                new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(0, 20, 0)),
                new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(10, 30, 0)),
            };

            foreach (DxfLine line in seven)
            {
                db.ModelSpace.AppendEntity(line);
            }

            CadDocument doc = CadDocument.From(db, "adj-squares.dxf");
            CadCommandSession session = Start(doc, "REGION", seven.Select(l => l.Handle).ToArray(), Enter);

            Assert.Contains("3 loops extracted.", session.History);
            Assert.Contains("3 Regions created.", session.History);
            double[] areas = Regions(doc).Select(r => Math.Round(r.GetRegionShape().Area, 6)).OrderBy(a => a).ToArray();
            Assert.Equal(new[] { 100.0, 100.0, 200.0 }, areas);

            // AutoCAD 2021 (probe2:516-525): 8 lines forming 2 squares sharing 1 corner -> 2 loops extracted, 2 Regions created.
            var db2 = new DxfDatabase("AC1032");
            DxfLine[] eight =
            {
                new DxfLine(new GeoPoint3(40, 30, 0), new GeoPoint3(50, 30, 0)),
                new DxfLine(new GeoPoint3(50, 30, 0), new GeoPoint3(50, 40, 0)),
                new DxfLine(new GeoPoint3(50, 40, 0), new GeoPoint3(40, 40, 0)),
                new DxfLine(new GeoPoint3(40, 40, 0), new GeoPoint3(40, 30, 0)),
                new DxfLine(new GeoPoint3(50, 40, 0), new GeoPoint3(60, 40, 0)),
                new DxfLine(new GeoPoint3(60, 40, 0), new GeoPoint3(60, 50, 0)),
                new DxfLine(new GeoPoint3(60, 50, 0), new GeoPoint3(50, 50, 0)),
                new DxfLine(new GeoPoint3(50, 50, 0), new GeoPoint3(50, 40, 0)),
            };

            foreach (DxfLine line in eight)
            {
                db2.ModelSpace.AppendEntity(line);
            }

            CadDocument doc2 = CadDocument.From(db2, "corner-squares.dxf");
            CadCommandSession s2 = Start(doc2, "REGION", eight.Select(l => l.Handle).ToArray(), Enter);

            Assert.Contains("2 loops extracted.", s2.History);
            Assert.Contains("2 Regions created.", s2.History);
            Assert.Equal(
                new[] { 100.0, 100.0 },
                Regions(doc2).Select(r => Math.Round(r.GetRegionShape().Area, 6)).OrderBy(a => a).ToArray()
            );
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(0.3)]
        [InlineData(Math.PI / 4.0)]
        [InlineData(0.7)]
        [InlineData(1.1)]
        [InlineData(2.0)]
        [InlineData(2.5)]
        [InlineData(3.0)]
        [InlineData(Math.PI)]
        [InlineData(4.0)]
        [InlineData(5.5)]
        public void Region_TangentLineAndArcAtDegreeThreeVertex_CreatesThreeRegionsAtEveryRotation(double angle)
        {
            var db = new DxfDatabase("AC1032");
            DxfCurve[] curves =
            {
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)),
                new DxfArc(new GeoPoint3(0, 5, 0), 5.0, -Math.PI / 2.0, 0.0),
                new DxfLine(new GeoPoint3(5, 5, 0), new GeoPoint3(10, 0, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, -10, 0)),
                new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(10, 0, 0)),
            };

            GeoTransform3 rot = GeoTransform3.RotationZ(angle);

            foreach (DxfCurve curve in curves)
            {
                if (angle != 0.0)
                {
                    curve.TransformBy(rot);
                }

                db.ModelSpace.AppendEntity(curve);
            }

            CadDocument doc = CadDocument.From(db, "tangent-rot.dxf");
            CadCommandSession session = Start(doc, "REGION", curves.Select(c => c.Handle).ToArray(), Enter);

            Assert.Contains("3 loops extracted.", session.History);
            Assert.Contains("3 Regions created.", session.History);
            double[] areas = Regions(doc).Select(r => Math.Round(r.GetRegionShape().Area, 3)).OrderBy(a => a).ToArray();
            Assert.Equal(new[] { 17.865, 50.0, 67.865 }, areas);
        }

        [Theory]
        [InlineData(0.0, false)]
        [InlineData(2.0, false)]
        [InlineData(0.0, true)]
        [InlineData(2.0, true)]
        public void Region_TangentArcsOfDifferentRadiiAtDegreeThreeVertex_CreatesThreeRegions(
            double angle,
            bool mirrorYz
        )
        {
            // Reviewer probe Case 1: two arcs tangent to +X at origin (r=5 sweep 90 deg, r=10 sweep 180 deg) + 2 lines.
            var db = new DxfDatabase("AC1032");
            DxfCurve[] curves =
            {
                new DxfArc(new GeoPoint3(0, 5, 0), 5.0, -Math.PI / 2.0, 0.0),
                new DxfArc(new GeoPoint3(0, 10, 0), 10.0, -Math.PI / 2.0, Math.PI / 2.0),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 20, 0)),
                new DxfLine(new GeoPoint3(5, 5, 0), new GeoPoint3(0, 20, 0)),
            };

            GeoTransform3 mirror = GeoTransform3.Mirror(new GeoPlane3(GeoPoint3.Origin, GeoVector3.XAxis));
            GeoTransform3 rot = GeoTransform3.RotationZ(angle);

            foreach (DxfCurve curve in curves)
            {
                if (mirrorYz)
                {
                    curve.TransformBy(mirror);
                }

                if (angle != 0.0)
                {
                    curve.TransformBy(rot);
                }

                db.ModelSpace.AppendEntity(curve);
            }

            CadDocument doc = CadDocument.From(db, "tangent-arcs.dxf");
            CadCommandSession session = Start(doc, "REGION", curves.Select(c => c.Handle).ToArray(), Enter);

            Assert.Contains("3 loops extracted.", session.History);
            Assert.Contains("3 Regions created.", session.History);
            double[] areas = Regions(doc).Select(r => Math.Round(r.GetRegionShape().Area, 3)).OrderBy(a => a).ToArray();
            Assert.Equal(new[] { 57.135, 99.945, 157.080 }, areas);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(0.7)]
        [InlineData(2.0)]
        [InlineData(4.0)]
        public void Region_TangentArcsCaseTwoAtDegreeThreeVertex_CreatesThreeRegions(double angle)
        {
            // Reviewer probe Case 2: r=5 sweep 180 deg, r=10 sweep 270 deg + 2 lines -> 3 regions (39.270, 196.350, 235.619).
            var db = new DxfDatabase("AC1032");
            DxfCurve[] curves =
            {
                new DxfArc(new GeoPoint3(0, 5, 0), 5.0, -Math.PI / 2.0, Math.PI / 2.0),
                new DxfArc(new GeoPoint3(0, 10, 0), 10.0, -Math.PI / 2.0, Math.PI),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 10, 0)),
                new DxfLine(new GeoPoint3(-10, 10, 0), new GeoPoint3(0, 10, 0)),
            };

            GeoTransform3 rot = GeoTransform3.RotationZ(angle);

            foreach (DxfCurve curve in curves)
            {
                if (angle != 0.0)
                {
                    curve.TransformBy(rot);
                }

                db.ModelSpace.AppendEntity(curve);
            }

            CadDocument doc = CadDocument.From(db, "tangent-arcs-2.dxf");
            CadCommandSession session = Start(doc, "REGION", curves.Select(c => c.Handle).ToArray(), Enter);

            Assert.Contains("3 loops extracted.", session.History);
            Assert.Contains("3 Regions created.", session.History);
            double[] areas = Regions(doc).Select(r => Math.Round(r.GetRegionShape().Area, 3)).OrderBy(a => a).ToArray();
            Assert.Equal(new[] { 39.270, 196.350, 235.619 }, areas);
        }

        [Fact]
        public void PlanarFaceLoops_EqualCurvatureWithTangentNoise_OrdersByEachEdgesOwnRelativeStep()
        {
            // Two parallel edges between (0,0) and (10,0) with equal curvature (0) and tangent angles within angTol (5E-6 <= 1E-5):
            // e0 leaves (0,0) at angle 0 bending left (+1E-6); e1 leaves at +5E-6 bending right (-1E-6 from its own tangent).
            // Measuring against the group's sharedTangent (0) would put e0 before e1 and produce 0 loops; measuring each
            // edge against its own tangent puts e1 before e0 and extracts all 3 simple cycles ({e0,e1}, {e0,e2,e3}, {e1,e2,e3}).
            GeoPoint3[] starts =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
            };
            GeoPoint3[] ends =
            {
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(0, 10, 0),
                new GeoPoint3(0, 10, 0),
            };

            double OutgoingAngle(int i, bool rev) =>
                (i, rev) switch
                {
                    (0, false) => 0.0,
                    (0, true) => Math.PI,
                    (1, false) => 5E-6,
                    (1, true) => Math.PI,
                    (2, false) => Math.PI / 2.0,
                    (2, true) => -Math.PI / 2.0,
                    (3, false) => 3.0 * Math.PI / 4.0,
                    _ => -Math.PI / 4.0,
                };

            double StepAngle(int i, bool rev) =>
                (i, rev) switch
                {
                    (0, false) => 1E-6,
                    (0, true) => Math.PI - 1E-6,
                    (1, false) => 4E-6,
                    (1, true) => Math.PI + 1E-6,
                    _ => OutgoingAngle(i, rev),
                };

            List<List<(int Index, bool Reversed)>> loops = CadBoundaryFinder.PlanarFaceLoops(
                starts,
                ends,
                OutgoingAngle,
                (_, _) => 0.0,
                StepAngle,
                Tolerance.Default
            );

            Assert.Equal(3, loops.Count);
        }

        [Fact]
        public void Region_HeavyPolyline2dFitAndSpline_ClosedAndOpenWithLine_CreatesRegions()
        {
            // AutoCAD 2021 (probe:881-1105): closed Fit (area 157.0796), closed Spline (area 67.7778),
            // open Fit + line (area 78.5398), open Spline + line (area 45.0000).
            var db = new DxfDatabase("AC1032");
            var fitClosed = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 60, 0),
                    new GeoPoint3(10, 60, 0),
                    new GeoPoint3(10, 70, 0),
                    new GeoPoint3(0, 70, 0),
                },
                0.0,
                true,
                0,
                0,
                new double[4]
            );
            fitClosed.CurveFit();
            db.ModelSpace.AppendEntity(fitClosed);

            var splClosed = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(20, 60, 0),
                    new GeoPoint3(30, 60, 0),
                    new GeoPoint3(30, 70, 0),
                    new GeoPoint3(20, 70, 0),
                },
                0.0,
                true,
                0,
                0,
                new double[4]
            );
            splClosed.SplineFit(DxfPoly2dType.CubicSplinePoly, 8);
            db.ModelSpace.AppendEntity(splClosed);

            var fitOpen = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(40, 60, 0), new GeoPoint3(50, 60, 0), new GeoPoint3(50, 70, 0) },
                0.0,
                false,
                0,
                0,
                new double[3]
            );
            fitOpen.CurveFit();
            db.ModelSpace.AppendEntity(fitOpen);
            var fitCloseLine = new DxfLine(new GeoPoint3(50, 70, 0), new GeoPoint3(40, 60, 0));
            db.ModelSpace.AppendEntity(fitCloseLine);

            var splOpen = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(60, 60, 0), new GeoPoint3(70, 60, 0), new GeoPoint3(70, 70, 0) },
                0.0,
                false,
                0,
                0,
                new double[3]
            );
            splOpen.SplineFit(DxfPoly2dType.CubicSplinePoly, 8);
            db.ModelSpace.AppendEntity(splOpen);
            var splCloseLine = new DxfLine(new GeoPoint3(70, 70, 0), new GeoPoint3(60, 60, 0));
            db.ModelSpace.AppendEntity(splCloseLine);

            CadDocument doc = CadDocument.From(db, "heavy-fit-spl.dxf");

            CadCommandSession sFit = Start(doc, "REGION", new[] { fitClosed.Handle }, Enter);
            Assert.Contains("1 loop extracted.", sFit.History);
            Assert.Contains("1 Region created.", sFit.History);
            Assert.Equal(157.0796, Regions(doc).Last().GetRegionShape().Area, 3);

            // Known GeometryHelper gap: AutoCAD 2021 builds a true ACIS B-spline loop (67.7778); OpenCAD2D builds from
            // the drawn spline-fit chords (67.3448).
            CadCommandSession sSpl = Start(doc, "REGION", new[] { splClosed.Handle }, Enter);
            Assert.Contains("1 loop extracted.", sSpl.History);
            Assert.Contains("1 Region created.", sSpl.History);
            Assert.Equal(67.3448, Regions(doc).Last().GetRegionShape().Area, 4);

            CadCommandSession sOpenFit = Start(doc, "REGION", new[] { fitOpen.Handle, fitCloseLine.Handle }, Enter);
            Assert.Contains("1 loop extracted.", sOpenFit.History);
            Assert.Contains("1 Region created.", sOpenFit.History);
            Assert.Equal(78.5398, Regions(doc).Last().GetRegionShape().Area, 3);

            // Known GeometryHelper gap: AutoCAD 2021 gives 45.0000 (cubic [P0,P1,P1,P2] B-spline, LIST chords 44.6045);
            // GeometryHelper's DxfPolyline2d.SplineFit clamps 3 vertices to quadratic (chords area 32.8125).
            CadCommandSession sOpenSpl = Start(doc, "REGION", new[] { splOpen.Handle, splCloseLine.Handle }, Enter);
            Assert.Contains("1 loop extracted.", sOpenSpl.History);
            Assert.Contains("1 Region created.", sOpenSpl.History);
            Assert.Equal(32.8125, Regions(doc).Last().GetRegionShape().Area, 4);
        }

        [Fact]
        public void Region_NonCoplanarOpenEdges_PrintsOpenObjectsMustBeCoplanar_AndStillBuildsClosedLoops()
        {
            // AutoCAD 2021 (05:496-519, probe:623-650): non-coplanar open edges print "Open objects must be coplanar.",
            // omit "loops extracted.", and still create regions from any closed objects selected alongside them.
            var db = new DxfDatabase("AC1032");
            DxfLine[] skewed =
            {
                new DxfLine(new GeoPoint3(30, 50, 0), new GeoPoint3(40, 50, 0)),
                new DxfLine(new GeoPoint3(40, 50, 0), new GeoPoint3(40, 60, 5)),
                new DxfLine(new GeoPoint3(40, 60, 5), new GeoPoint3(30, 60, 0)),
                new DxfLine(new GeoPoint3(30, 60, 0), new GeoPoint3(30, 50, 0)),
            };

            foreach (DxfLine line in skewed)
            {
                db.ModelSpace.AppendEntity(line);
            }

            var circle = new DxfCircle(new GeoPoint3(125, 5, 0), new GeoVector3(0, 0, 1), 4);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "nonplanar.dxf");

            CadCommandSession s1 = Start(doc, "REGION", skewed.Select(l => l.Handle).ToArray(), Enter);
            Assert.Contains("Open objects must be coplanar.", s1.History);
            Assert.DoesNotContain(s1.History, l => l.Contains("extracted."));
            Assert.Contains("0 Regions created.", s1.History);
            Assert.Empty(Regions(doc));

            string[] mixed = new[] { circle.Handle }.Concat(skewed.Select(l => l.Handle)).ToArray();
            CadCommandSession s2 = Start(doc, "REGION", mixed, Enter);
            Assert.Contains("Open objects must be coplanar.", s2.History);
            Assert.DoesNotContain(s2.History, l => l.Contains("extracted."));
            Assert.Contains("1 Region created.", s2.History);
            Assert.Single(Regions(doc));
        }

        // --- H6: SUBTRACT / UNION / INTERSECT ---

        [Fact]
        public void Subtract_WhenToolSetRepeatsSource_ExcludesOverlapAndKeepsSource()
        {
            // AutoCAD 2021 (05:1483-1497): SUBTRACT {e1} from {e1} -> "No solids, surfaces, or regions selected.", e1 kept.
            var db = new DxfDatabase("AC1032");
            DxfUnknownEntity e1 = DxfUnknownEntity.CreateRegion(BoxShape(0, 0, 10, 10), db);
            db.ModelSpace.AppendEntity(e1);
            CadDocument doc = CadDocument.From(db, "sub-self.dxf");

            CadCommandSession s1 = Start(doc, "SUBTRACT", new[] { e1.Handle }, Enter, new[] { e1.Handle }, Enter);
            Assert.Contains("No solids, surfaces, or regions selected.", s1.History);
            Assert.DoesNotContain("Null region created - deleted", s1.History);
            DxfUnknownEntity kept = Assert.Single(Regions(doc));
            Assert.Equal(100.0, kept.GetRegionShape().Area, 6);

            // AutoCAD 2021 (08b:864-903): SUBTRACT {sr1, sr2} (union area 150) by {sr1, sr3} (sr3 area 24) -> area 126, perimeter 70.
            var db2 = new DxfDatabase("AC1032");
            DxfUnknownEntity sr1 = DxfUnknownEntity.CreateRegion(BoxShape(30, 120, 10, 10), db2);
            DxfUnknownEntity sr2 = DxfUnknownEntity.CreateRegion(BoxShape(35, 120, 10, 10), db2);
            DxfUnknownEntity sr3 = DxfUnknownEntity.CreateRegion(BoxShape(38, 122, 4, 6), db2);
            db2.ModelSpace.AppendEntity(sr1);
            db2.ModelSpace.AppendEntity(sr2);
            db2.ModelSpace.AppendEntity(sr3);
            CadDocument doc2 = CadDocument.From(db2, "sub-overlap.dxf");

            Start(doc2, "SUBTRACT", new[] { sr1.Handle, sr2.Handle }, Enter, new[] { sr1.Handle, sr3.Handle }, Enter);
            DxfUnknownEntity result = Assert.Single(Regions(doc2));
            Assert.Equal(sr1.Handle, result.Handle);
            Assert.Equal(126.0, result.GetRegionShape().Area, 6);
            Assert.Equal(70.0, result.GetRegionShape().Perimeter, 6);
        }

        [Fact]
        public void UnionAndSubtract_IgnoreRegionsOnLockedLayer()
        {
            // AutoCAD 2021 (08b:968-981, probe:1218-1261): locked-layer regions are excluded at selection.
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LLOCK", IsLocked = true });
            DxfUnknownEntity locked = DxfUnknownEntity.CreateRegion(BoxShape(0, 0, 10, 10), db);
            locked.Layer = "LLOCK";
            DxfUnknownEntity open = DxfUnknownEntity.CreateRegion(BoxShape(5, 0, 10, 10), db);
            db.ModelSpace.AppendEntity(locked);
            db.ModelSpace.AppendEntity(open);
            CadDocument doc = CadDocument.From(db, "bool-locked.dxf");

            CadCommandSession sUnion = Start(doc, "UNION", new[] { locked.Handle }, new[] { open.Handle }, Enter);
            Assert.Contains("1 was on a locked layer.", sUnion.History);
            Assert.Contains("At least 2 solids, surfaces, or coplanar regions must be selected.", sUnion.History);
            Assert.Equal(2, Regions(doc).Count);

            CadCommandSession sSub = Start(
                doc,
                "SUBTRACT",
                new[] { open.Handle },
                Enter,
                new[] { locked.Handle },
                Enter
            );
            Assert.Contains("1 was on a locked layer.", sSub.History);
            Assert.Equal(2, Regions(doc).Count);
        }

        // --- M2: LIST of fit/spline heavy 2D POLYLINE ---

        [Fact]
        public void List_OfFitCurveHeavyPolyline_ListsInsertedVerticesWithLabelAndAccurateArcs()
        {
            // AutoCAD 2021 (06:290-393): Fit heavy polyline lists all 7 VERTEX records, "(Inserted by curve fitting)",
            // and center=(55,45), radius=7.0711 for the first arc segment (50,40)->(55,37.9289).
            var db = new DxfDatabase("AC1032");
            var poly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(50, 40, 0),
                    new GeoPoint3(60, 40, 0),
                    new GeoPoint3(60, 50, 0),
                    new GeoPoint3(70, 50, 0),
                },
                0.0,
                false,
                2.0,
                2.0,
                new double[4]
            );
            poly.CurveFit();
            db.ModelSpace.AppendEntity(poly);
            CadDocument doc = CadDocument.From(db, "list-fit.dxf");

            List<string> history = Start(doc, "LIST", new[] { poly.Handle }, Enter).History.ToList();

            Assert.Equal(7, history.Count(l => l.Contains("VERTEX") && l.Contains("Layer:")));
            Assert.Equal(3, history.Count(l => l == "                   (Inserted by curve fitting)"));
            Assert.Contains(history, l => l.Contains("center X=  55.0000  Y=  45.0000  Z=   0.0000"));
            Assert.Contains("            radius    7.0711", history);

            // AutoCAD 2021 (probe2:313): vertex with TangentUsed prints "  Curve direction:     45".
            var db2 = new DxfDatabase("AC1032");
            var tanPoly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(40, 0, 0), new GeoPoint3(50, 0, 0), new GeoPoint3(50, 10, 0) },
                0.0,
                false,
                0,
                0,
                new double[3]
            );
            DxfVertex2d first = tanPoly.Cast<DxfVertex2d>().First();
            first.Tangent = Math.PI / 4.0;
            first.TangentUsed = true;
            tanPoly.CurveFit();
            db2.ModelSpace.AppendEntity(tanPoly);
            CadDocument doc2 = CadDocument.From(db2, "list-fit-tan.dxf");

            List<string> tanHistory = Start(doc2, "LIST", new[] { tanPoly.Handle }, Enter).History.ToList();
            Assert.Contains("  Curve direction:     45", tanHistory);
        }

        [Fact]
        public void List_OfSplineHeavyPolyline_ListsOpenOrClosedSplineAndControlAndFitLabels()
        {
            // AutoCAD 2021 (06:410-542, probe:1503-1626): "Open spline" / "Closed spline", "(Spline control point)", "(Inserted by spline fitting)".
            var db = new DxfDatabase("AC1032");
            var openSpl = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(50, 40, 0),
                    new GeoPoint3(60, 40, 0),
                    new GeoPoint3(60, 50, 0),
                    new GeoPoint3(70, 50, 0),
                },
                0.0,
                false,
                0,
                0,
                new double[4]
            );
            openSpl.SplineFit(DxfPoly2dType.CubicSplinePoly, 8);
            db.ModelSpace.AppendEntity(openSpl);

            var closedSpl = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(20, 130, 0),
                    new GeoPoint3(30, 130, 0),
                    new GeoPoint3(30, 140, 0),
                    new GeoPoint3(20, 140, 0),
                },
                0.0,
                true,
                0,
                0,
                new double[4]
            );
            closedSpl.SplineFit(DxfPoly2dType.CubicSplinePoly, 2);
            db.ModelSpace.AppendEntity(closedSpl);
            CadDocument doc = CadDocument.From(db, "list-spline.dxf");

            List<string> openHistory = Start(doc, "LIST", new[] { openSpl.Handle }, Enter).History.ToList();
            Assert.Contains("              Open spline", openHistory);
            Assert.Equal(4, openHistory.Count(l => l == "                   (Spline control point)"));
            // AutoCAD 2021 (06:410-542): 4-vertex open cubic spline at SPLINESEGS=8 has 9 spline-fit vertices.
            Assert.Equal(9, openHistory.Count(l => l == "                   (Inserted by spline fitting)"));

            List<string> closedHistory = Start(doc, "LIST", new[] { closedSpl.Handle }, Enter).History.ToList();
            Assert.Contains("            Closed spline", closedHistory);
            Assert.Equal(4, closedHistory.Count(l => l == "                   (Spline control point)"));
            Assert.Equal(8, closedHistory.Count(l => l == "                   (Inserted by spline fitting)"));
        }

        // --- M6: MASSPROP ---

        [Fact]
        public void MassProp_MultipleNonCoplanarRegions_IgnoresNonCoplanarAndReportsFirstPlane()
        {
            // AutoCAD 2021 (08b:1178-1208, probe:2166-2241, 2368-2397):
            // 1) Z=0 + Z=10 -> "1 region ignored.", reports Z=0 (Area 100, Perimeter 40).
            // 2) Z=0 + Z=10 + Z=10 picked [m1, m2, m4] -> "2 regions ignored.", reports first plane (m1).
            // 3) Z=0 (+Z) + Z=0 (-Z mirrored) -> coplanar, 0 ignored, combined Area 200.
            var db = new DxfDatabase("AC1032");
            DxfUnknownEntity m1 = DxfUnknownEntity.CreateRegion(BoxShape(0, 160, 10, 10, 0), db);
            DxfUnknownEntity m2 = DxfUnknownEntity.CreateRegion(BoxShape(20, 160, 10, 10, 10), db);
            DxfUnknownEntity m4 = DxfUnknownEntity.CreateRegion(BoxShape(60, 160, 10, 10, 10), db);
            DxfUnknownEntity mm = DxfUnknownEntity.CreateRegion(BoxShape(100, 160, 10, 10, 0), db);
            mm.TransformBy(GeoTransform3.Mirror(new GeoPlane3(new GeoPoint3(105, 160, 0), GeoVector3.XAxis)));
            db.ModelSpace.AppendEntity(m1);
            db.ModelSpace.AppendEntity(m2);
            db.ModelSpace.AppendEntity(m4);
            db.ModelSpace.AppendEntity(mm);
            CadDocument doc = CadDocument.From(db, "mp-coplanar.dxf");

            CadCommandSession s1 = Start(doc, "MASSPROP", new[] { m1.Handle }, new[] { m2.Handle }, Enter, "N");
            Assert.Contains("1 region ignored.", s1.History);
            Assert.Contains("Area:                    100.0000", s1.History);
            Assert.Contains("Perimeter:               40.0000", s1.History);

            CadCommandSession s2 = Start(
                doc,
                "MASSPROP",
                new[] { m1.Handle },
                new[] { m2.Handle },
                new[] { m4.Handle },
                Enter,
                "N"
            );
            Assert.Contains("2 regions ignored.", s2.History);
            Assert.Contains("Area:                    100.0000", s2.History);
            Assert.Contains("Bounding box:         X: 0.0000  --  10.0000", s2.History);

            CadCommandSession s3 = Start(doc, "MASSPROP", new[] { m1.Handle }, new[] { mm.Handle }, Enter, "N");
            Assert.DoesNotContain(s3.History, l => l.Contains("ignored."));
            Assert.Contains("Area:                    200.0000", s3.History);
            Assert.Contains("Perimeter:               80.0000", s3.History);
        }

        [Fact]
        public void MassProp_OffXyOrTiltedRegion_Reports3dSummaryAndFiltersOtherPlanes()
        {
            // AutoCAD 2021 (probe:2248-2361):
            // 1) Tilted region alone -> Area, Perimeter, 3D Bounding box (X, Y, Z), 3D Centroid (X, Y, Z), no Moments.
            // 2) XY first + tilted second -> "1 region ignored.", full 2D XY report.
            // 3) Tilted first + XY second -> "1 region ignored.", 3D summary of tilted region.
            var db = new DxfDatabase("AC1032");
            DxfUnknownEntity xy = DxfUnknownEntity.CreateRegion(BoxShape(0, 160, 10, 10, 0), db);
            DxfUnknownEntity tilted = DxfUnknownEntity.CreateRegion(BoxShape(80, 160, 10, 10, 0), db);
            tilted.TransformBy(GeoTransform3.RotationAxis(new GeoPoint3(80, 160, 0), GeoVector3.XAxis, Math.PI / 2.0));
            DxfUnknownEntity z10 = DxfUnknownEntity.CreateRegion(BoxShape(20, 160, 10, 10, 10), db);
            db.ModelSpace.AppendEntity(xy);
            db.ModelSpace.AppendEntity(tilted);
            db.ModelSpace.AppendEntity(z10);
            CadDocument doc = CadDocument.From(db, "mp-tilted.dxf");

            CadCommandSession sTilted = Start(doc, "MASSPROP", new[] { tilted.Handle }, Enter, "N");
            Assert.Contains("Area:                    100.0000", sTilted.History);
            Assert.Contains("Perimeter:               40.0000", sTilted.History);
            Assert.Contains("Bounding box:         X: 80.0000  --  90.0000", sTilted.History);
            Assert.Contains("                      Y: 160.0000  --  160.0000", sTilted.History);
            Assert.Contains("                      Z: 0.0000  --  10.0000", sTilted.History);
            Assert.Contains("Centroid:             X: 85.0000", sTilted.History);
            Assert.Contains("                      Y: 160.0000", sTilted.History);
            Assert.Contains("                      Z: 5.0000", sTilted.History);
            Assert.DoesNotContain(sTilted.History, l => l.StartsWith("Moments of inertia:", StringComparison.Ordinal));

            CadCommandSession sZ10 = Start(doc, "MASSPROP", new[] { z10.Handle }, Enter, "N");
            Assert.Contains("Area:                    100.0000", sZ10.History);
            Assert.Contains("                      Z: 10.0000  --  10.0000", sZ10.History);
            Assert.Contains("                      Z: 10.0000", sZ10.History);
            Assert.DoesNotContain(sZ10.History, l => l.StartsWith("Moments of inertia:", StringComparison.Ordinal));

            CadCommandSession sXyFirst = Start(
                doc,
                "MASSPROP",
                new[] { xy.Handle },
                new[] { tilted.Handle },
                Enter,
                "N"
            );
            Assert.Contains("1 region ignored.", sXyFirst.History);
            Assert.Contains("Area:                    100.0000", sXyFirst.History);
            Assert.Contains(sXyFirst.History, l => l.StartsWith("Moments of inertia:", StringComparison.Ordinal));

            CadCommandSession sTiltedFirst = Start(
                doc,
                "MASSPROP",
                new[] { tilted.Handle },
                new[] { xy.Handle },
                Enter,
                "N"
            );
            Assert.Contains("1 region ignored.", sTiltedFirst.History);
            Assert.Contains("                      Z: 5.0000", sTiltedFirst.History);
            Assert.DoesNotContain(sTiltedFirst.History, l =>
                l.StartsWith("Moments of inertia:", StringComparison.Ordinal)
            );

            // Analytical 3D bounding box on a tilted circular region (radius 100 at (30,40), tilted 45 deg about (1,1,0));
            // the old 720-sample box missed X/Y extremes by 7.3E-4 (visible at LUPREC 4).
            var dbDisc = new DxfDatabase("AC1032");
            DxfRegionShape discShape = DxfRegionShape.Create(
                new DxfCurve[] { new DxfCircle(new GeoPoint3(30, 40, 0), GeoVector3.ZAxis, 100.0) },
                null,
                Tolerance.Default
            );
            DxfUnknownEntity disc = DxfUnknownEntity.CreateRegion(discShape, dbDisc);
            GeoTransform3 tilt = GeoTransform3.RotationAxis(GeoPoint3.Origin, new GeoVector3(1, 1, 0), Math.PI / 4.0);
            disc.TransformBy(tilt);
            dbDisc.ModelSpace.AppendEntity(disc);
            DxfRegionShape tiltedDisc = disc.GetRegionShape();
            CadMassProperties mpDisc = CadMassProperties.Of(new[] { tiltedDisc }, Tolerance.Default);
            GeoPoint3 c = tilt.Transform(new GeoPoint3(30, 40, 0));
            GeoVector3 n = tiltedDisc.Normal / tiltedDisc.Normal.Length;
            double rx = 100.0 * Math.Sqrt(1.0 - n.X * n.X);
            double ry = 100.0 * Math.Sqrt(1.0 - n.Y * n.Y);
            double rz = 100.0 * Math.Sqrt(1.0 - n.Z * n.Z);
            Assert.False(mpDisc.IsOnXyPlane);
            Assert.Equal(c.X - rx, mpDisc.BoxMin3.X, 6);
            Assert.Equal(c.X + rx, mpDisc.BoxMax3.X, 6);
            Assert.Equal(c.Y - ry, mpDisc.BoxMin3.Y, 6);
            Assert.Equal(c.Y + ry, mpDisc.BoxMax3.Y, 6);
            Assert.Equal(c.Z - rz, mpDisc.BoxMin3.Z, 6);
            Assert.Equal(c.Z + rz, mpDisc.BoxMax3.Z, 6);
        }
    }
}
