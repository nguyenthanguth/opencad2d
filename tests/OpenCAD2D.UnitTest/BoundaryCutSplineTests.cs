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
