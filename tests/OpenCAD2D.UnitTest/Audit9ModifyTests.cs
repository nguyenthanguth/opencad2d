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
    /// Regression tests for audit 9 modify-command findings (TRIM/EXTEND Edge=Extend, CHAMFER Angle &amp; polyline order,
    /// FILLET hairpin/0.5-degree/tangent/zero-length &amp; CIRCLE TTR sub-micron, STRETCH shallow arc &amp; polyline bulge,
    /// ALIGN collinearity, BLEND small/near-zero derivative, LENGTHEN 1-vertex polyline, and -OVERKILL negative tolerance).
    /// </summary>
    public class Audit9ModifyTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument Drawing(params string[] entities) =>
            CadDocument.From(TestDrawings.Drawing(string.Empty, string.Empty, entities), "audit9mod.dxf");

        // Row 1: TRIM/EXTEND Edge=Extend with Standard <select all> or Quick mode must find distant non-overlapping edges.

        [Fact]
        public void TrimStandardSelectAll_WithEdgeExtend_CutsAtDistantNonOverlappingLine()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(5, 5, 5, 10, handle: "B2")
            );

            CadCommandSession session = Start(document, "TRIM", "O", "S", "E", "E", P(8, 0), Enter);

            Assert.DoesNotContain("Does not intersect with the cutting edge.", session.History);
            var trimmed = Entity<DxfLine>(document, "B1");
            Near(new GeoPoint3(0, 0, 0), trimmed.StartPoint);
            Near(new GeoPoint3(5, 0, 0), trimmed.EndPoint);
        }

        [Fact]
        public void ExtendStandardSelectAll_WithEdgeExtend_ExtendsArcToDistantNonOverlappingLine()
        {
            CadDocument document = Drawing(
                TestDrawings.Arc(0, 0, 10, 0, 30, handle: "B1"),
                TestDrawings.Line(5, 20, 5, 30, handle: "B2")
            );

            CadCommandSession session = Start(document, "EXTEND", "O", "S", "E", "E", P(9, 4), Enter);

            Assert.DoesNotContain("Path does not intersect with the bounding edge.", session.History);
            var extended = Entity<DxfArc>(document, "B1");
            Assert.Equal(Math.PI / 3.0, extended.EndAngle, 6);
        }

        [Fact]
        public void TrimAndExtendQuick_WithEdgeExtendAlreadyOn_IgnoreDistantEdgesLikeAutoCad()
        {
            CadDocument trimDoc = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(5, 5, 5, 10, handle: "B2")
            );

            // Turn Edge=Extend on via Standard EXTEND then back to Quick mode: AutoCAD 2021 Quick mode ignores Edge=Extend and erases B1.
            CadCommandSession trimSession = Start(trimDoc, "EXTEND", "O", "S", "E", "E", "O", "Q", Enter);
            Run(trimSession, "TRIM", P(8, 0), Enter);

            Assert.Null(trimDoc.FindEntity("B1"));

            CadDocument extendDoc = Drawing(
                TestDrawings.Line(0, 0, 3, 0, handle: "B1"),
                TestDrawings.Line(5, 5, 5, 10, handle: "B2")
            );

            CadCommandSession extendSession = Start(
                extendDoc,
                "EXTEND",
                "O",
                "S",
                "E",
                "E",
                "O",
                "Q",
                P(2.5, 0),
                Enter
            );

            Assert.Contains("Path does not intersect with the bounding edge.", extendSession.History);
            Near(new GeoPoint3(3, 0, 0), Entity<DxfLine>(extendDoc, "B1").EndPoint);
        }

        [Fact]
        public void QuickTrimAndExtendHeader_PrintsEdgeNoneEvenWhenEdgeExtendIsRemembered()
        {
            // Measured in AutoCAD 2021 (fu-acad/p4b_trim): with EDGEMODE=1 and TRIMEXTENDMODE=1 (Quick),
            // both TRIM and EXTEND print "Current settings: Projection=UCS, Edge=None, Mode=Quick",
            // while Standard mode prints "Current settings: Projection=UCS, Edge=Extend, Mode=Standard".
            CadDocument doc = Drawing(
                TestDrawings.Line(0, 0, 100, 0, handle: "B1"),
                TestDrawings.Line(50, -20, 50, 20, handle: "B2")
            );

            // Turn Edge=Extend on in Standard mode then switch back to Quick mode, then run Quick TRIM and Quick EXTEND.
            CadCommandSession session = Start(doc, "EXTEND", "O", "S", "E", "E", "O", "Q", Enter);

            int trimMark = session.History.Count;
            Run(session, "TRIM", Enter);
            var trimLines = session.History.Skip(trimMark).ToList();
            Assert.Contains("Current settings: Projection=UCS, Edge=None, Mode=Quick", trimLines);
            Assert.DoesNotContain("Current settings: Projection=UCS, Edge=Extend, Mode=Quick", trimLines);

            int extMark = session.History.Count;
            Run(session, "EXTEND", Enter);
            var extLines = session.History.Skip(extMark).ToList();
            Assert.Contains("Current settings: Projection=UCS, Edge=None, Mode=Quick", extLines);
            Assert.DoesNotContain("Current settings: Projection=UCS, Edge=Extend, Mode=Quick", extLines);

            // Switching to Standard mode still prints Edge=Extend.
            Run(session, "TRIM", "O", "S", Enter);
            int stdMark = session.History.Count;
            Run(session, "TRIM", Enter, Enter);
            Assert.Contains(
                "Current settings: Projection=UCS, Edge=Extend, Mode=Standard",
                session.History.Skip(stdMark)
            );
        }

        // Row 3: CHAMFER Angle with negative / clockwise (ANGDIR=1) / >= 180 angles.

        [Fact]
        public void ChamferAngle_WithAngdirClockwiseAndPositiveAngle_RefusesAsInvalidChamferAngleInsteadOfCuttingBackwards()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(0, 0, 0, 10, handle: "B2")
            );
            document.Database.Angdir = true;

            CadCommandSession session = Start(document, "CHAMFER", "A", "2", "45", P(5, 0), P(0, 5));

            Assert.Contains("Invalid chamfer angle.", session.History);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B2").StartPoint);
        }

        [Fact]
        public void ChamferAngle_OnPolylineWithNegativeAngle_RefusesInsteadOfTreatingAngleAsPositiveDistance()
        {
            CadDocument document = Drawing(
                TestDrawings.Polyline("0", "B1", true, 0, 0, 0, 10, 0, 0, 10, 10, 0, 0, 10, 0)
            );

            CadCommandSession session = Start(document, "CHAMFER", "A", "2", "-45", "P", P(5, 0));

            Assert.Contains("Invalid chamfer angle.", session.History);
            Assert.Contains("0 lines were chamfered", session.History);
            Assert.Equal(4, Entity<DxfPolyline>(document, "B1").NumberOfVertices);
        }

        // Row 4: CHAMFER on two adjacent segments of the same polyline respects selection order for Dist1 / Dist2.

        [Fact]
        public void ChamferPolylineAdjacentSegments_AppliesDist1ToFirstPickedSegmentAndDist2ToSecond()
        {
            CadDocument document = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 0, 10, 0, 0, 10, 10, 0));

            // Pick segment 1 (10,0)-(10,10) FIRST, then segment 0 (0,0)-(10,0) SECOND with Dist1=2, Dist2=5.
            Start(document, "CHAMFER", "D", "2", "5", P(10, 5), P(5, 0));

            var polyline = Entity<DxfPolyline>(document, "B1");
            Assert.Equal(4, polyline.NumberOfVertices);
            Near(P(0, 0), polyline.GetPoint2dAt(0));
            Near(P(5, 0), polyline.GetPoint2dAt(1));
            Near(P(10, 2), polyline.GetPoint2dAt(2));
            Near(P(10, 10), polyline.GetPoint2dAt(3));
        }

        [Fact]
        public void ChamferPolylineAdjacentSegments_AngleMode_AppliesLengthAndAngleToFirstPickedSegment()
        {
            CadDocument document = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 0, 10, 0, 0, 10, 10, 0));

            // Pick segment 1 (10,0)-(10,10) FIRST with Length=2, Angle=60 deg (so other cut is 2 * tan(60) = 2*sqrt(3)).
            Start(document, "CHAMFER", "A", "2", "60", P(10, 5), P(5, 0));

            var polyline = Entity<DxfPolyline>(document, "B1");
            Assert.Equal(4, polyline.NumberOfVertices);
            Near(P(0, 0), polyline.GetPoint2dAt(0));
            Near(P(10.0 - 2.0 * Math.Sqrt(3.0), 0), polyline.GetPoint2dAt(1));
            Near(P(10, 2), polyline.GetPoint2dAt(2));
            Near(P(10, 10), polyline.GetPoint2dAt(3));
        }

        // Row 5: FILLET R=0 on a hairpin polyline (0-degree corner between adjacent segments) must not write NaN.

        [Fact]
        public void FilletRadiusZero_OnHairpinPolyline_RefusesWithoutWritingNaN()
        {
            CadDocument document = Drawing(TestDrawings.Polyline("0", "B1", false, -10, 0, 0, 10, 0, 0, 0, 1E-9, 0));

            CadCommandSession session = Start(document, "FILLET", "R", "0", P(-5, 0), P(5, 0.05));

            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Contains(
                "Only two straight segments of a polyline next to each other are filleted here.",
                session.History
            );
            var polyline = Entity<DxfPolyline>(document, "B1");
            Assert.Equal(3, polyline.NumberOfVertices);

            for (int i = 0; i < polyline.NumberOfVertices; i++)
            {
                GeoPoint2 pt = polyline.GetPoint2dAt(i);
                Assert.False(double.IsNaN(pt.X) || double.IsNaN(pt.Y));
                Assert.False(double.IsNaN(polyline.GetBulgeAt(i)));
            }
        }

        [Fact]
        public void SharpHalfDegreePolylineCorner_StillChamfersAndFilletsLikeAutoCad()
        {
            // AutoCAD 2021 (accoreconsole, rev-a9-acad/p2): open LWPOLYLINE (0,0)-(100,0)-(0,0.873), a 0.5-degree corner.
            CadDocument chamferDoc = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 0, 100, 0, 0, 0, 0.873, 0));
            Start(chamferDoc, "CHAMFER", "D", "1", "1", P(5, 0), P(5, 0.82935));

            var chamfered = Entity<DxfPolyline>(chamferDoc, "B1");
            Assert.Equal(4, chamfered.NumberOfVertices);
            Near(P(99.0, 0.0), chamfered.GetPoint2dAt(1), 1E-4);
            Near(P(99.000038, 0.0087297), chamfered.GetPoint2dAt(2), 1E-4);

            CadDocument filletDoc = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 0, 100, 0, 0, 0, 0.873, 0));
            Start(filletDoc, "FILLET", "R", "0.01", P(5, 0), P(5, 0.82935));

            var filleted = Entity<DxfPolyline>(filletDoc, "B1");
            Assert.Equal(4, filleted.NumberOfVertices);
            Near(P(97.709, 0.0), filleted.GetPoint2dAt(1), 1E-3);
            Assert.Equal(0.995645, filleted.GetBulgeAt(1), 4);
            Near(P(97.7091, 0.0199996), filleted.GetPoint2dAt(2), 1E-3);
        }

        // Row 6: Shape.TrimTo projects pick onto line direction; Shape.Of rejects zero-length line.

        [Fact]
        public void FilletLineAndTangentArc_PickPerpendicularToLineAtTangentPoint_Succeeds()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(-10, 0, 10, 0, handle: "B1"),
                TestDrawings.Arc(0, 5, 5, 0, 90, handle: "B2")
            );

            // Pick line at (0, -0.1): strictly perpendicular to line at tangent point (0, 0).
            CadCommandSession session = Start(document, "FILLET", "R", "0", P(0, -0.1), P(5, 5));

            Assert.DoesNotContain("Radius is too large.", session.History);
            var line = Entity<DxfLine>(document, "B1");
            Assert.True(
                line.StartPoint.DistanceTo(new GeoPoint3(0, 0, 0)) <= 1E-6
                    || line.EndPoint.DistanceTo(new GeoPoint3(0, 0, 0)) <= 1E-6
            );
        }

        [Fact]
        public void FilletZeroLengthLineAndCircle_RefusesCleanlyWithoutNaN()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 0, 0, handle: "B1"),
                TestDrawings.Circle(0, 5, 5, handle: "B2")
            );

            CadCommandSession session = Start(document, "FILLET", "R", "1", new[] { "B1" }, P(5, 5));

            Assert.Contains("A line of no length cannot be filleted.", session.History);
            Assert.Empty(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void CircleTtr_WithSubMicronLines_StillDrawsTangentCircle()
        {
            // Lines whose 2D plan projection is 0.5 um (5e-4 mm < Tolerance.Default.EqualPoint 1e-3 mm) while 3D length
            // is 10 mm so DisplayBuilder draws them and TouchedAt passes them straight into Shape.Of inside CIRCLE TTR.
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10.0005, 0, 10)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(0, 10.0005, 10)));
            CadDocument document = CadDocument.From(db, "ttr-submicron.dxf");

            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            Run(session, "CIRCLE", "T", P(10, 0), P(0, 10), "15");

            Assert.False(session.IsRunning, string.Join(" | ", session.History));
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(15, 15, 0), circle.Center, 1E-6);
            Assert.Equal(15.0, circle.Radius, 6);
        }

        // Row 7: STRETCH on a very shallow arc whose height rounds to zero must not produce Infinity/NaN.

        [Fact]
        public void StretchShallowArc_WithZeroComputedHeight_KeepsFiniteCenterAndRadius()
        {
            var db = new DxfDatabase("AC1027");
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 1E10, 0.0, 1E-9);
            db.ModelSpace.AppendEntity(arc);
            CadDocument document = CadDocument.From(db, "shallow.dxf");
            GeoPoint3 startBefore = arc.StartPoint;

            CadCommandSession session = Start(
                document,
                "STRETCH",
                "C",
                P(startBefore.X - 1.0, startBefore.Y - 1.0),
                P(startBefore.X + 1.0, startBefore.Y + 1.0),
                Enter,
                P(0, 0),
                P(1, 0)
            );

            Assert.Contains("1 found", session.History);
            Assert.False(session.IsRunning, string.Join(" | ", session.History));
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.True(document.CanUndo);
            Assert.False(double.IsNaN(arc.Center.X) || double.IsInfinity(arc.Center.X), "Center=" + arc.Center);
            Assert.False(double.IsNaN(arc.Center.Y) || double.IsInfinity(arc.Center.Y), "Center=" + arc.Center);
            Assert.False(double.IsNaN(arc.Radius) || double.IsInfinity(arc.Radius), "Radius=" + arc.Radius);
            Assert.True(arc.Radius > 0.0);
            Assert.Equal(startBefore.X + 1.0, arc.StartPoint.X, 6);
        }

        // Row 8: BLEND Smooth with tiny first derivative (speed.LengthSquared underflows to 0) must not write NaN.

        [Fact]
        public void BlendSmooth_SplineWithTinyStartDerivative_DoesNotProduceNaNOrInfinityControlPoints()
        {
            CadDocument document = Blank();
            var spline = new DxfSpline(
                2,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(1E-160, 0, 0), new GeoPoint3(10, 10, 0) },
                new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-10
            );
            var line = new DxfLine(new GeoPoint3(-20, 0, 0), new GeoPoint3(-10, 0, 0));
            document.Database.ModelSpace.AppendEntity(spline);
            document.Database.ModelSpace.AppendEntity(line);

            CadCommandSession session = Start(document, "BLEND", "CON", "S", new[] { spline.Handle }, P(-10, 0));

            Assert.DoesNotContain("Nothing selected.", session.History);
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.DoesNotContain("Cannot BLEND this object.", session.History);
            Assert.Equal(2, All<DxfSpline>(document.ModelSpace).Count);

            foreach (DxfSpline created in All<DxfSpline>(document.ModelSpace))
            {
                foreach (GeoPoint3 cp in created.ControlPoints)
                {
                    Assert.False(double.IsNaN(cp.X) || double.IsInfinity(cp.X));
                    Assert.False(double.IsNaN(cp.Y) || double.IsInfinity(cp.Y));
                    Assert.False(double.IsNaN(cp.Z) || double.IsInfinity(cp.Z));
                }
            }
        }

        [Fact]
        public void BlendSmooth_SplineWithLargeKnotSpanAndSmallDerivative_StillBlends()
        {
            var db = new DxfDatabase("AC1027");
            var spline = new DxfSpline(
                2,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0), new GeoPoint3(10, 10, 0) },
                new[] { 0.0, 0.0, 0.0, 1E4, 1E4, 1E4 },
                null,
                1E-10,
                1E-10
            );
            var line = new DxfLine(new GeoPoint3(-20, 0, 0), new GeoPoint3(-10, 0, 0));
            db.ModelSpace.AppendEntity(spline);
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db, "blend-large-knot.dxf");

            CadCommandSession session = Start(document, "BLEND", "CON", "S", new[] { spline.Handle }, P(-10, 0));

            Assert.DoesNotContain("Cannot BLEND this object.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Equal(2, All<DxfSpline>(document.ModelSpace).Count);
        }

        // Row 10(a): LENGTHEN on 1-vertex open polyline does not throw.

        [Fact]
        public void Lengthen_SingleVertexOpenPolyline_RefusesWithoutThrowing()
        {
            CadDocument document = Blank();
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(5, 5), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(poly);

            CadCommandSession session = Start(document, "LENGTHEN", "DE", "10", new[] { poly.Handle }, Enter);

            Assert.Contains("Cannot lengthen this object: its end segment has no length.", session.History);
        }

        // Row 59: STRETCH polyline arc segment zeroes bulge on degenerate chord while keeping AutoCAD's rescale on small chords and small bulges.

        [Fact]
        public void StretchPolylineArc_ToNearZeroChord_ZeroesBulgeInsteadOfBlowingUp()
        {
            CadDocument document = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 0.5, 10, 0, 0));

            Start(document, "STRETCH", "C", P(9, -1), P(11, 1), Enter, P(0, 0), P(-10.0 + 1E-15, 0));

            var polyline = Entity<DxfPolyline>(document, "B1");
            Assert.Equal(0.0, polyline.GetBulgeAt(0));
        }

        [Fact]
        public void StretchPolylineArc_SmallChordAndSmallBulge_StillRescaleLikeAutoCad()
        {
            // AutoCAD 2021 (probe5): bulge 0.5, chord 10 stretched to 1e-6 keeps bulge ~5e6.
            CadDocument docSmallChord = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 0.5, 10, 0, 0));
            Start(docSmallChord, "STRETCH", "C", P(9, -1), P(11, 1), Enter, P(0, 0), P(-9.999999, 0));
            Assert.InRange(Entity<DxfPolyline>(docSmallChord, "B1").GetBulgeAt(0), 4.99E6, 5.01E6);

            // Small bulge 1e-6 on chord 10 stretched to 0.01 rescales to 0.001, preserving sagitta.
            CadDocument docSmallBulge = Drawing(TestDrawings.Polyline("0", "B1", false, 0, 0, 1E-6, 10, 0, 0));
            Start(docSmallBulge, "STRETCH", "C", P(9, -1), P(11, 1), Enter, P(0, 0), P(-9.99, 0));
            Assert.Equal(0.001, Entity<DxfPolyline>(docSmallBulge, "B1").GetBulgeAt(0), 6);
        }

        // Row 60: ALIGN 3 points with near-collinear tiny opposite noise does not flip normal.

        [Fact]
        public void AlignThreePoints_NearCollinearWithTinyOppositeNoise_DoesNotFlipNormal()
        {
            CadDocument document = Drawing(TestDrawings.Circle(5, 5, 2, handle: "B1"));

            Start(
                document,
                "ALIGN",
                new[] { "B1" },
                Enter,
                P(0, 0),
                P(0, 0),
                P(10, 0),
                P(10, 0),
                P(5, 1E-16),
                P(5, -1E-16)
            );

            var circle = Entity<DxfCircle>(document, "B1");
            Assert.True(circle.Normal.Z > 0.999999, "Expected normal +Z, got " + circle.Normal);
        }

        // Row 115: -OVERKILL tOlerance rejects negative number with AutoCAD 2021 message and re-prompts.

        [Fact]
        public void OverkillNegativeTolerance_WritesErrorAndRePrompts()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(0, 0, 10, 0, handle: "B2")
            );

            CadCommandSession session = Start(document, "-OVERKILL", new[] { "B1", "B2" }, Enter, "O", "-1");

            Assert.Contains("The tolerance value must be numeric and non-negative.", session.History);
            Assert.Equal("Specify tolerance for object comparison precision <0.000001>:", session.PromptText);
            Run(session, "0.0001", Enter);
            Assert.Equal(0.0001, session.Overkill.Tolerance, 9);
        }
    }
}
