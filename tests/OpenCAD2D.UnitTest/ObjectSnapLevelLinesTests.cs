using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Behaviour tests for the intersection snap across fans of lines and circles, segment-end tolerance slack, rays,
    /// deterministic ties, and parallel level-line bundles at arbitrary angles, pinned on the X-sweep code before the
    /// level-line optimization.
    /// </summary>
    public sealed class ObjectSnapLevelLinesTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-5);

        private static PickIndex Index(params string[] entities)
        {
            CadDocument document = CadDocument.From(TestDrawings.Drawing(null, null, entities), "levels-behaviour.dxf");
            return document.GetPickIndex(document.ModelSpace);
        }

        private static CadSnapResult Intersection(PickIndex index, double x, double y, double aperture) =>
            new ObjectSnap(Tol) { Modes = CadSnapModes.Intersection }.Snap(index, P(x, y), aperture);

        [Fact]
        public void AFanOfLinesAndCircles_GivesThePinnedKindPointAndHandle()
        {
            // A fan of lines radiating from (0, 0) every 15 degrees plus two concentric circles of radii 20 and 40.
            var entities = new List<string>
            {
                TestDrawings.Circle(0, 0, 20, handle: "C1"),
                TestDrawings.Circle(0, 0, 40, handle: "C2"),
            };

            for (int i = 0; i < 12; i++)
            {
                double angle = i * 15.0 * Math.PI / 180.0;
                double dx = 60.0 * Math.Cos(angle);
                double dy = 60.0 * Math.Sin(angle);
                entities.Add(TestDrawings.Line(-dx, -dy, dx, dy, handle: "F" + i.ToString("D2")));
            }

            PickIndex index = Index(entities.ToArray());

            // Near the 45-degree ray (F03) meeting circle C1 (radius 20) at (10*sqrt(2), 10*sqrt(2)).
            double r20 = 20.0 / Math.Sqrt(2.0);
            CadSnapResult inner = Intersection(index, r20 + 0.2, r20 - 0.1, 3.0);
            Assert.Equal(CadSnapKind.Intersection, inner.Kind);
            Near(P(r20, r20), inner.Point, 1E-9);
            Assert.Equal("C1", inner.Handle);

            // Near the 30-degree ray (F02) meeting circle C2 (radius 40) at (20*sqrt(3), 20).
            double x30 = 40.0 * Math.Cos(Math.PI / 6.0);
            double y30 = 40.0 * Math.Sin(Math.PI / 6.0);
            CadSnapResult outer = Intersection(index, x30 - 0.15, y30 + 0.2, 3.0);
            Assert.Equal(CadSnapKind.Intersection, outer.Kind);
            Near(P(x30, y30), outer.Point, 1E-9);
            Assert.Equal("C2", outer.Handle);

            // At the fan hub (0, 0): pinned on the old code (F09's crossing with another spoke is ~1E-16 closer to
            // (0.05, -0.05) than exact (0, 0)).
            CadSnapResult hub = Intersection(index, 0.05, -0.05, 3.0);
            Assert.Equal(CadSnapKind.Intersection, hub.Kind);
            Near(P(0, 0), hub.Point, 1E-9);
            Assert.Equal("F09", hub.Handle);
        }

        [Fact]
        public void CrossingsAtSegmentEnds_WithinAndBeyondPointTolerance_MatchPinnedResultsAtFortyFiveDegreesAndLargeCoordinates()
        {
            const double shift = 27000000.0;
            double inv = 1.0 / Math.Sqrt(2.0);

            GeoPoint2 Turn(double x, double y) => P(shift + (x - y) * inv, shift + (x + y) * inv);

            // Main 45-degree line along local y = 0, from x = -10 to x = +30, plus perpendicular stubs at x = 0, 10, 20
            // ending 0.0004 short (inside EqualPoint = 1E-3), 0.0004 past, and 0.002 short (outside EqualPoint).
            GeoPoint2 m0 = Turn(-10, 0);
            GeoPoint2 m1 = Turn(30, 0);
            GeoPoint2 s0 = Turn(0, -5);
            GeoPoint2 s1 = Turn(0, -0.0004);
            GeoPoint2 p0 = Turn(10, -5);
            GeoPoint2 p1 = Turn(10, 0.0004);
            GeoPoint2 f0 = Turn(20, -5);
            GeoPoint2 f1 = Turn(20, -0.002);

            PickIndex index = Index(
                TestDrawings.Line(m0.X, m0.Y, m1.X, m1.Y, handle: "M1"),
                TestDrawings.Line(s0.X, s0.Y, s1.X, s1.Y, handle: "S1"),
                TestDrawings.Line(p0.X, p0.Y, p1.X, p1.Y, handle: "P1"),
                TestDrawings.Line(f0.X, f0.Y, f1.X, f1.Y, handle: "F1")
            );

            GeoPoint2 cShort = Turn(0.1, 0.1);
            CadSnapResult rShort = Intersection(index, cShort.X, cShort.Y, 1.0);
            Assert.Equal(CadSnapKind.Intersection, rShort.Kind);
            Near(Turn(0, 0), rShort.Point, 1E-6);
            Assert.Equal("M1", rShort.Handle);

            GeoPoint2 cPast = Turn(10.1, 0.1);
            CadSnapResult rPast = Intersection(index, cPast.X, cPast.Y, 1.0);
            Assert.Equal(CadSnapKind.Intersection, rPast.Kind);
            Near(Turn(10, 0), rPast.Point, 1E-6);
            Assert.Equal("M1", rPast.Handle);

            GeoPoint2 cFar = Turn(20.1, 0.1);
            Assert.Equal(CadSnapKind.None, Intersection(index, cFar.X, cFar.Y, 1.0).Kind);
        }

        [Fact]
        public void ARayCrossingParallelFortyFiveDegreeLines_SnapsAheadOfBaseAndNotBehind()
        {
            double inv = 1.0 / Math.Sqrt(2.0);
            var entities = new List<string>();

            // Twenty parallel 45-degree lines so the dominant direction is 45 degrees.
            for (int i = -10; i < 10; i++)
            {
                double offset = i * 5.0;
                entities.Add(
                    TestDrawings.Line(
                        -100.0,
                        -100.0 + offset,
                        100.0,
                        100.0 + offset,
                        handle: "L" + (i + 10).ToString("D2")
                    )
                );
            }

            // A ray starting at (0, 0) running along (1, -1) normalized (perpendicular to the 45-degree bundle).
            entities.Add(
                TestDrawings.Entity(
                    "RAY",
                    "0",
                    256,
                    "R1",
                    100,
                    "AcDbRay",
                    10,
                    0.0,
                    20,
                    0.0,
                    30,
                    0.0,
                    11,
                    inv,
                    21,
                    -inv,
                    31,
                    0.0
                )
            );

            PickIndex index = Index(entities.ToArray());

            // Ahead of the ray's base: crosses line i = -4 (y = x - 20) at (10, -10).
            CadSnapResult ahead = Intersection(index, 10.2, -9.9, 2.0);
            Assert.Equal(CadSnapKind.Intersection, ahead.Kind);
            Near(P(10.0, -10.0), ahead.Point, 1E-9);
            Assert.Equal("L06", ahead.Handle);

            // Behind the ray's base: line i = +4 (y = x + 20) lies at (-10, 10) behind the ray origin.
            Assert.Equal(CadSnapKind.None, Intersection(index, -10.2, 9.9, 2.0).Kind);
        }

        [Fact]
        public void EquidistantCrossingsAndMultiLineJunctions_BreakTiesByHandleThenXThenY_RegardlessOfEntityOrder()
        {
            // Two crossings equidistant from cursor (0, 0): (-1, 0) from H1/H2 (handle "A2") and (+1, 0) from H3/H4 (handle "B1").
            string[] forward =
            {
                TestDrawings.Line(-5, 0, 5, 0, handle: "Z1"),
                TestDrawings.Line(-1, -5, -1, 5, handle: "B2"),
                TestDrawings.Line(1, -5, 1, 5, handle: "A2"),
            };
            string[] reversed = { forward[2], forward[1], forward[0] };

            CadSnapResult rForward = Intersection(Index(forward), 0.0, 0.0, 5.0);
            CadSnapResult rReversed = Intersection(Index(reversed), 0.0, 0.0, 5.0);
            Assert.Equal(CadSnapKind.Intersection, rForward.Kind);
            Near(P(1.0, 0.0), rForward.Point, 1E-9);
            Assert.Equal("A2", rForward.Handle);
            Assert.Equal(rForward.Kind, rReversed.Kind);
            Near(rForward.Point, rReversed.Point, 1E-12);
            Assert.Equal(rForward.Handle, rReversed.Handle);

            // Same handle (single polyline crossing itself via a shared line) at equidistant points (-1, 0) and (+1, 0):
            // lower X wins (-1, 0).
            string[] sameHandleX =
            {
                TestDrawings.Line(-5, 0, 5, 0, handle: "A0"),
                TestDrawings.Polyline("0", "P1", false, -1, -5, 0, -1, 5, 0, 1, 5, 0, 1, -5, 0),
            };
            CadSnapResult tieX = Intersection(Index(sameHandleX), 0.0, 0.0, 5.0);
            Assert.Equal(CadSnapKind.Intersection, tieX.Kind);
            Near(P(-1.0, 0.0), tieX.Point, 1E-9);
            Assert.Equal("A0", tieX.Handle);

            // Same handle and same X at equidistant points (0, -1) and (0, +1): lower Y wins (0, -1).
            string[] sameHandleY =
            {
                TestDrawings.Line(0, -5, 0, 5, handle: "A0"),
                TestDrawings.Polyline("0", "P1", false, -5, -1, 0, 5, -1, 0, 5, 1, 0, -5, 1, 0),
            };
            CadSnapResult tieY = Intersection(Index(sameHandleY), 0.0, 0.0, 5.0);
            Assert.Equal(CadSnapKind.Intersection, tieY.Kind);
            Near(P(0.0, -1.0), tieY.Point, 1E-9);
            Assert.Equal("A0", tieY.Handle);

            // Exact three-line junction at (0, 0) using integer coordinates: lowest ordinal handle "A1" wins in either order.
            string[] junction =
            {
                TestDrawings.Line(-10, 0, 10, 0, handle: "Z9"),
                TestDrawings.Line(0, -10, 0, 10, handle: "M5"),
                TestDrawings.Line(-10, -10, 10, 10, handle: "A1"),
            };
            string[] junctionRev = { junction[2], junction[1], junction[0] };
            CadSnapResult jFwd = Intersection(Index(junction), 0.1, 0.2, 5.0);
            CadSnapResult jRev = Intersection(Index(junctionRev), 0.1, 0.2, 5.0);
            Assert.Equal(CadSnapKind.Intersection, jFwd.Kind);
            Near(P(0.0, 0.0), jFwd.Point, 1E-12);
            Assert.Equal("A1", jFwd.Handle);
            Assert.Equal(jFwd.Handle, jRev.Handle);
            Near(jFwd.Point, jRev.Point, 1E-12);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(30.0)]
        [InlineData(45.0)]
        [InlineData(90.0)]
        public void ShuffledParallelLevelLinesAtAnyAngle_GiveTheSameCrossingAsOrdered(double angleDegrees)
        {
            const int count = 200;
            double radians = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);

            GeoPoint2 Turn(double x, double y) => P(x * cos - y * sin, x * sin + y * cos);

            var ordered = new List<string>(count + 2);

            for (int i = 0; i < count; i++)
            {
                double y = (i - count / 2) * 0.5;
                GeoPoint2 a = Turn(-100.0, y);
                GeoPoint2 b = Turn(100.0, y);
                ordered.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "L" + i.ToString("D3")));
            }

            GeoPoint2 c0 = Turn(0.1, -100.0);
            GeoPoint2 c1 = Turn(0.1, 100.0);
            ordered.Add(TestDrawings.Line(c0.X, c0.Y, c1.X, c1.Y, handle: "C1"));

            var shuffled = new List<string>(ordered);
            var random = new Random((int)angleDegrees + 17);

            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                string swap = shuffled[i];
                shuffled[i] = shuffled[j];
                shuffled[j] = swap;
            }

            GeoPoint2 cursor = Turn(0.12, 0.04);
            CadSnapResult fromOrdered = Intersection(Index(ordered.ToArray()), cursor.X, cursor.Y, 80.0);
            CadSnapResult fromShuffled = Intersection(Index(shuffled.ToArray()), cursor.X, cursor.Y, 80.0);

            Assert.Equal(CadSnapKind.Intersection, fromOrdered.Kind);
            Near(Turn(0.1, 0.0), fromOrdered.Point, 1E-9);
            Assert.Equal("C1", fromOrdered.Handle);
            Assert.Equal(fromOrdered.Kind, fromShuffled.Kind);
            Near(fromOrdered.Point, fromShuffled.Point, 1E-12);
            Assert.Equal(fromOrdered.Handle, fromShuffled.Handle);
        }
    }
}
