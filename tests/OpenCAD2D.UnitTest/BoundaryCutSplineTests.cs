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
    /// Areas bounded by splines and ellipses that other objects, or they themselves, cut: BOUNDARY and HATCH keep the pieces
    /// of the curves, as AutoCAD 2021 does. Every area is what its console gave for <c>-HATCH</c> with HPBOUNDRETAIN 1
    /// (accoreconsole, 2026-12-28).
    /// </summary>
    public class BoundaryCutSplineTests
    {
        private static DxfSpline Spline(params double[] xy)
        {
            int n = xy.Length / 2;
            GeoPoint3[] points = Enumerable
                .Range(0, n)
                .Select(i => new GeoPoint3(xy[2 * i], xy[2 * i + 1], 0))
                .ToArray();
            double[] knots = Enumerable
                .Range(0, n + 4)
                .Select(k => (double)Math.Max(0, Math.Min(n - 3, k - 3)))
                .ToArray();
            return new DxfSpline(3, false, false, false, points, knots, null, 0, 0);
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static DxfSpline Closed() => Spline(0, 0, 20, 5, 25, 20, 10, 30, -5, 15, 0, 0);

        private static CadDocument Drawing(out CadCommandSession session, params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1032");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            CadDocument document = CadDocument.From(database, "cut.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            return document;
        }

        private static double[] Regions(CadDocument document) =>
            document
                .ModelSpace.Block.OfType<DxfUnknownEntity>()
                .Where(e => e.DxfName == "REGION")
                .Select(e => e.GetRegionShape().Area)
                .OrderByDescending(a => a)
                .ToArray();

        private static void Boundary(CadCommandSession session, double x, double y) =>
            Run(session, "HPBOUND", "0", "-BOUNDARY", P(x, y), Enter);

        private static void Areas(double[] expected, double[] actual)
        {
            Assert.Equal(expected.Length, actual.Length);

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.InRange(actual[i], expected[i] * (1 - 2E-4) - 1E-4, expected[i] * (1 + 2E-4) + 1E-4);
            }
        }

        // The closed spline of a wheel of 100 teeth, radii 35 and 65, from control point <paramref name="from"/> to another.
        private static DxfSpline Wheel(int from, int to)
        {
            var points = new List<double>();

            for (int i = from; i <= to; i++)
            {
                double radius = i % 2 == 0 ? 65.0 : 35.0;
                points.Add(radius * Math.Cos(Math.PI * (i % 200) / 100));
                points.Add(radius * Math.Sin(Math.PI * (i % 200) / 100));
            }

            return Spline(points.ToArray());
        }

        // The hatch of every object, selected.
        private static DxfHatch HatchOfAll(params DxfEntity[] entities)
        {
            CadDocument document = Drawing(out CadCommandSession session, entities);
            session.Feed("(progn (command \"_.-HATCH\" \"_S\" (ssget \"_X\") \"\" \"\") (princ))");
            return document.ModelSpace.Block.OfType<DxfHatch>().Single();
        }

        // One loop is flagged External and the other is an island: both were External where the circle was taken to lie outside.
        private static void OneOutside(DxfHatch hatch) =>
            Assert.Single(Enumerable.Range(0, hatch.NumberOfLoops), k =>
                (hatch.GetLoopAt(k).LoopType & DxfHatchLoopTypes.External) != 0
            );

        private static DxfCircle Circle(double x, double y, double radius) =>
            new DxfCircle(new GeoPoint3(x, y, 0), GeoVector3.ZAxis, radius);

        [Fact]
        public void Hatch_OfObjectsSelected_AWheelAndACircleInsideOneOfItsTeeth_LeavesTheCircleOut()
        {
            // 50 out in the fourth tooth, which 64 points of the wheel pass by. AutoCAD 2021: 7591.5628.
            DxfHatch hatch = HatchOfAll(Wheel(0, 200), Circle(49.1144, 9.3691, 0.2));

            OneOutside(hatch);
            Assert.InRange(hatch.Area, 7591.55, 7591.58);
        }

        [Fact]
        public void Hatch_OfObjectsSelected_AClosedWheelAndACircleInsideOneOfItsTeeth_LeavesTheCircleOut()
        {
            DxfSpline wheel = Wheel(0, 200);
            var closed = new DxfSpline(3, false, true, false, wheel.ControlPoints, wheel.Knots, null, 0, 0);

            DxfHatch hatch = HatchOfAll(closed, Circle(49.1144, 9.3691, 0.2));

            OneOutside(hatch);
        }

        [Fact]
        public void Hatch_OfObjectsSelected_AWheelOfTwoOpenSplinesAndACircleInATooth_LeavesTheCircleOut()
        {
            // AutoCAD 2021: 7598.9466.
            DxfHatch hatch = HatchOfAll(Wheel(0, 100), Wheel(100, 200), Circle(49.1144, 9.3691, 0.2));

            OneOutside(hatch);
            Assert.InRange(hatch.Area, 7598.93, 7598.97);
        }

        [Fact]
        public void Hatch_OfObjectsSelected_AnEllipseAndASmallCircleAtItsRim_TakesTheCircleForAnIsland()
        {
            // 0.025 inside the rim, outside the chords of 64 points of the ellipse; AutoCAD 2021 leaves it out.
            double x = 50 * Math.Cos(Math.PI / 64) * 0.9995;
            double y = 30 * Math.Sin(Math.PI / 64) * 0.9995;
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(50, 0, 0),
                0.6,
                0,
                2 * Math.PI
            );

            DxfHatch hatch = HatchOfAll(ellipse, Circle(x, y, 0.01));

            OneOutside(hatch);
        }

        [Theory]
        [InlineData(10, 8, 238.41999722)]
        [InlineData(10, 22, 177.98614787)]
        public void Boundary_OfAClosedSplineCutByALine_IsARegionOfItsPart(double x, double y, double area)
        {
            CadDocument document = Drawing(out CadCommandSession session, Closed(), Line(-10, 12, 35, 18));

            Boundary(session, x, y);

            Areas(new[] { area }, Regions(document));
        }

        [Theory]
        [InlineData(13, 18)]
        [InlineData(13, 5)]
        public void Boundary_InALoopOfASplineThatCrossesItself_IsThatLoop(double x, double y)
        {
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(0, 0, 60, 30, -30, 30, 30, 0),
                Line(30, 0, 0, 0)
            );

            Boundary(session, x, y);

            Areas(new[] { 125.48466042 }, Regions(document));
        }

        [Fact]
        public void Hatch_InALoopOfASplineThatCrossesItself_HasSplineEdges_AndIsUndoneAndRedone()
        {
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(0, 0, 60, 30, -30, 30, 30, 0),
                Line(30, 0, 0, 0)
            );

            Run(session, "-HATCH", P(13, 18), Enter);

            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.InRange(hatch.Area, 125.47, 125.50);
            Assert.Contains(hatch.GetLoopAt(0).Curves, c => c is GeoSpline3);
            Assert.True(document.Undo());
            Assert.Empty(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(document.Redo());
            Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
        }

        [Fact]
        public void Boundary_BetweenASplineAndALineThatCrossesItTwiceWithinOneChord_IsTheThinArea()
        {
            // The line at y = 7.49 meets the spline, which rises to 7.5, at two places 2.2 apart.
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(0, 0, 10, 10, 20, 10, 30, 0),
                Line(0, 0, 30, 0),
                Line(0, 7.49, 30, 7.49)
            );

            Boundary(session, 15, 7.495);

            double area = Assert.Single(Regions(document));
            Assert.InRange(area, 0.0072, 0.0074);
        }

        [Fact]
        public void Boundary_RoundTwoSplinesThatPassCloseInTheirChords_IsNotFooledByTheChords()
        {
            // Scene 298 of the review of C31: two parts of one spline pass 0.2 apart, where chords of it crossed.
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(0, 0, 20, 30, 40, 0, 60, 30),
                Spline(0, 0.05, 20, 30.05, 40, 0.05, 60, 30.05),
                Line(0, 0, 0, 40),
                Line(0, 40, 60, 40),
                Line(60, 40, 60, 30)
            );

            Boundary(session, 30, 35);

            // Above the upper spline: its area is that under y = 40 less the spline's, from the left line to the right one.
            CadDocument alone = Drawing(
                out CadCommandSession other,
                Spline(0, 0.05, 20, 30.05, 40, 0.05, 60, 30.05),
                Line(0, 0.05, 0, 40),
                Line(0, 40, 60, 40),
                Line(60, 40, 60, 30.05)
            );
            Boundary(other, 30, 35);
            Areas(Regions(alone), Regions(document));
        }

        [Fact]
        public void Hatch_RoundAClosedSplineCutByALine_WithACircleInIt_LeavesTheCircleOut()
        {
            CadDocument document = Drawing(
                out CadCommandSession session,
                Closed(),
                Line(-10, 12, 35, 18),
                new DxfCircle(new GeoPoint3(10, 7, 0), GeoVector3.ZAxis, 3)
            );

            Run(session, "-HATCH", P(16, 9), Enter);

            Assert.InRange(document.ModelSpace.Block.OfType<DxfHatch>().Single().Area, 210.11, 210.18);
        }

        [Fact]
        public void Boundary_OfALoopThatClosesBesideOneOfThe64Points_IsARegionThatCanBeReadBack()
        {
            // The spline crosses itself 0.0003 from the 27th of its 64 points.
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(37.516, 85.117, 27.595, 69.106, 88.255, 83.276, 27.115, 19.354, 103.719, 39.59, 26.126, 88.12)
            );

            Boundary(session, 64.25, 43.35);

            Areas(new[] { 352.99947159 }, Regions(document));
        }

        [Theory]
        // The loop is 0.2 high on a span 40 long, less than two of the 16 samples of the span.
        [InlineData(20, 22.4, 0.00201401)]
        [InlineData(20, 10, 357.75201401)]
        public void Boundary_ByASmallLoopOfASplineThatCrossesItself_FindsTheCrossing(double x, double y, double area)
        {
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(0, 0, 40.25, 30, -0.25, 30, 40, 0),
                Line(40, 0, 0, 0)
            );

            Boundary(session, x, y);

            Areas(new[] { area }, Regions(document));
        }

        [Fact]
        public void Hatch_OfAPartOfASplineCutByALine_FollowsAControlPointStretched_AndIsUndone()
        {
            CadDocument document = Drawing(out CadCommandSession session, Closed(), Line(-10, 12, 35, 18));
            Run(session, "-HATCH", P(10, 8), Enter);
            double before = document.ModelSpace.Block.OfType<DxfHatch>().Single().Area;

            // The control point (20, 5), below the line, taken to (26, -1).
            session.Feed("(progn (command \"_.STRETCH\" \"_C\" \"30,-5\" \"10,7\" \"\" \"20,5\" \"26,-1\") (princ))");

            CadDocument fresh = Drawing(
                out CadCommandSession other,
                Spline(0, 0, 26, -1, 25, 20, 10, 30, -5, 15, 0, 0),
                Line(-10, 12, 35, 18)
            );
            Run(other, "-HATCH", P(10, 8), Enter);
            double moved = fresh.ModelSpace.Block.OfType<DxfHatch>().Single().Area;
            Assert.True(moved > before + 20);
            Assert.Equal(moved, document.ModelSpace.Block.OfType<DxfHatch>().Single().Area, 3);
            Assert.True(document.Undo());
            Assert.Equal(before, document.ModelSpace.Block.OfType<DxfHatch>().Single().Area, 3);
        }

        [Theory]
        [InlineData(26.35, 71.25, 142.79659438)]
        [InlineData(42.45, 57.75, 89.77071102)]
        public void Boundary_BesideTwoSplinesThatLieOnEachOtherInPart_IsARegion(double x, double y, double area)
        {
            // The first two splines are one over their first two spans, and the third lies on the first whole.
            double[] first = { 11.722, 73.836, 34.063, 60.894, 84.571, 52.995, 10.584, 78.57, 37.44, 84.077 };
            CadDocument document = Drawing(
                out CadCommandSession session,
                Spline(first.Concat(new[] { 84.35, 62.947, 23.606, 76.471 }).ToArray()),
                Spline(first.Concat(new[] { 37.201, 36.454, 74.705, 76.075 }).ToArray()),
                Line(23.606, 76.471, 11.722, 73.836),
                Spline(first.Concat(new[] { 84.35, 62.947, 23.606, 76.471 }).ToArray())
            );

            Boundary(session, x, y);

            Areas(new[] { area }, Regions(document));
        }

        [Theory]
        // The curve's radius at the angle of control point k is (P(k-1) + 4 P(k) + P(k+1)) / 6: 55 at an even k, 45 at odd.
        [InlineData(50, 52.0, true)]
        [InlineData(51, 48.0, false)]
        [InlineData(0, 10.0, true)]
        public void Boundary_NearTheRimOfAWheelOf100Teeth_FollowsTheCurveAndNot64PointsOfIt(
            int k,
            double r,
            bool inside
        )
        {
            var points = new List<double>();

            for (int i = 0; i <= 200; i++)
            {
                double radius = i % 2 == 0 ? 65.0 : 35.0;
                points.Add(radius * Math.Cos(Math.PI * i / 100));
                points.Add(radius * Math.Sin(Math.PI * i / 100));
            }

            points[400] = points[0];
            points[401] = points[1];
            CadDocument document = Drawing(out CadCommandSession session, Spline(points.ToArray()));
            double a = Math.PI * k / 100;

            Boundary(session, r * Math.Cos(a), r * Math.Sin(a));

            Areas(inside ? new[] { 7591.68850894 } : Array.Empty<double>(), Regions(document));
        }
    }
}
