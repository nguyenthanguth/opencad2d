using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dimensional input of a grip stretch, as AutoCAD 2021's DYNDIGRIP gives it: a line's end, a vertex of a polyline, an
    /// end of an arc and a quadrant of a circle show the object's own length, change in length, angle, change in angle or
    /// radius with the grip at the cursor, and a number typed into a field holds the grip.
    /// </summary>
    public class GripDimensionsTests
    {
        private const int All = 31;
        private const double Degree = Math.PI / 180.0;

        private static CadDocument Drawing() =>
            CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Line(0, 0, 100, 0, handle: "L1"),
                    TestDrawings.Polyline("0", "P1", false, 0, 0, 0, 100, 0, 0, 100, 50, 0),
                    TestDrawings.Polyline("0", "P2", true, 0, 0, 0, 100, 0, 0, 100, 50, 0),
                    TestDrawings.Polyline("0", "P3", false, 0, 0, 1, 100, 0, 0, 100, 50, 0),
                    TestDrawings.Arc(0, 0, 50, 0, 90, handle: "A1"),
                    TestDrawings.Circle(0, 0, 20, handle: "C1")
                ),
                "gripdims.dxf"
            );

        private static CadGripDimensions Of(string handle, int grip, int bits = All) =>
            CadGripDimensions.For(Drawing(), handle, grip, bits);

        private static double[] Values(CadGripDimensions dims, double x, double y) =>
            Enumerable.Range(0, dims.Fields.Count).Select(i => dims.ValueAt(i, new GeoPoint2(x, y)).Value).ToArray();

        private static double?[] Typed(
            CadGripDimensions dims,
            params (CadGripDimensionKind kind, int segment, double value)[] numbers
        )
        {
            var typed = new double?[dims.Fields.Count];

            foreach ((CadGripDimensionKind kind, int segment, double value) in numbers)
            {
                int at = dims.Fields.ToList().FindIndex(f => f.Kind == kind && f.Segment == segment);
                Assert.True(at >= 0, kind + " is not a field");
                typed[at] = value;
            }

            return typed;
        }

        private static void Near(double expectedX, double expectedY, GeoPoint2 actual)
        {
            Assert.Equal(expectedX, actual.X, 6);
            Assert.Equal(expectedY, actual.Y, 6);
        }

        [Fact]
        public void ALinesEndStretched_ShowsTheResultingLength_TheChange_TheAngleAndItsChange()
        {
            CadGripDimensions dims = Of("L1", 1);

            Assert.Equal(
                // The order AutoCAD 2021's Tab takes them (W1).
                new[] { "Length", "Angle", "Angle change", "Length change" },
                dims.Fields.Select(f => f.Name).ToArray()
            );

            // To (150, 0): 150 long, 50 longer, still at 0 degrees; not the 50 from the grip.
            Assert.Equal(new[] { 150.0, 0.0, 0.0, 50.0 }, Values(dims, 150, 0));

            // To (100, 100): 141.42 long, at 45 degrees, turned 45 degrees from the 0 it has.
            double[] up = Values(dims, 100, 100);
            Assert.Equal(Math.Sqrt(20000.0), up[0], 9);
            Assert.Equal(45.0 * Degree, up[1], 9);
            Assert.Equal(45.0 * Degree, up[2], 9);
            Assert.Equal(Math.Sqrt(20000.0) - 100.0, up[3], 9);
        }

        [Fact]
        public void ALinesStartStretched_MeasuresTheLineAsItRunsFromItsStartToItsEnd()
        {
            CadGripDimensions dims = Of("L1", 0);

            // The start taken to (-50, 0): 150 long, 50 longer, still at 0 degrees from start to end.
            Assert.Equal(new[] { 150.0, 0.0, 0.0, 50.0 }, Values(dims, -50, 0));

            // The start taken to (100, -100): the line runs 90 degrees up from it.
            Assert.Equal(90.0 * Degree, Values(dims, 100, -100)[1], 9);
        }

        [Theory]
        [InlineData(1, new[] { "Length" })]
        [InlineData(2, new[] { "Length change" })]
        [InlineData(4, new[] { "Angle" })]
        [InlineData(8, new[] { "Angle change" })]
        [InlineData(3, new[] { "Length", "Length change" })]
        [InlineData(12, new[] { "Angle", "Angle change" })]
        [InlineData(10, new[] { "Angle change", "Length change" })]
        public void TheBitsOfDyndigrip_ChooseTheFieldsOfALine_InTheOrderTabTakesThem(int bits, string[] names)
        {
            Assert.Equal(names, Of("L1", 1, bits).Fields.Select(f => f.Name).ToArray());
        }

        [Theory]
        [InlineData("L1", 1, 0)]
        [InlineData("L1", 1, 16)]
        [InlineData("L1", 2, All)]
        [InlineData("C1", 0, All)]
        [InlineData("C1", 1, 13)]
        [InlineData("A1", 3, All)]
        [InlineData("A1", 2, All)]
        [InlineData("P1", 3, All)]
        public void AGripWithNoFieldTheBitsNameOrNoDimensionsOfItsOwn_HasNone(string handle, int grip, int bits)
        {
            Assert.Null(Of(handle, grip, bits));
        }

        [Fact]
        public void ALengthTyped_HoldsTheEndThatFarFromTheEndKeptTowardsTheCursor()
        {
            CadGripDimensions dims = Of("L1", 1);

            // 200 typed with the cursor at (50, 50): 200 along the way to the cursor.
            Near(
                200.0 / Math.Sqrt(2.0),
                200.0 / Math.Sqrt(2.0),
                Held(dims, new GeoPoint2(50, 50), Typed(dims, (CadGripDimensionKind.Resulting, 0, 200.0)))
            );

            // A change of -20 is 80 long; 30 degrees of change is the line at 30 degrees, at the cursor's distance.
            Near(0.0, 0.0, Held(dims, new GeoPoint2(0, 0), Typed(dims)));
            Near(
                80.0,
                0.0,
                Held(dims, new GeoPoint2(150, 0), Typed(dims, (CadGripDimensionKind.LengthChange, 0, -20.0)))
            );
            Near(
                60.0 * Math.Cos(30.0 * Degree),
                60.0 * Math.Sin(30.0 * Degree),
                Held(dims, new GeoPoint2(60, 0), Typed(dims, (CadGripDimensionKind.AngleChange, 0, 30.0 * Degree)))
            );
        }

        [Fact]
        public void ALengthAndAnAngleTyped_HoldThePointTheyName_WhereverTheCursorIs()
        {
            CadGripDimensions dims = Of("L1", 1);
            double?[] typed = Typed(
                dims,
                (CadGripDimensionKind.Resulting, 0, 150.0),
                (CadGripDimensionKind.AbsoluteAngle, 0, 90.0 * Degree)
            );

            Near(0.0, 150.0, Held(dims, new GeoPoint2(-500, -20), typed));
            Near(0.0, 150.0, Held(dims, new GeoPoint2(30, 400), typed));
        }

        [Fact]
        public void TheStartOfALineHeldByAnAngle_RunsFromItsStartToItsEndAtThatAngle()
        {
            // The start grip with the line at 0 degrees: the start goes left of the end kept, the cursor's distance away.
            CadGripDimensions dims = Of("L1", 0);
            double away = (new GeoPoint2(40, 30) - new GeoPoint2(100, 0)).Length;
            Near(
                100.0 - away,
                0.0,
                Held(dims, new GeoPoint2(40, 30), Typed(dims, (CadGripDimensionKind.AbsoluteAngle, 0, 0.0)))
            );
        }

        [Fact]
        public void AVertexOfAnOpenPolyline_ShowsTheSegmentBeforeItAndTheOneAfterIt()
        {
            CadGripDimensions dims = Of("P1", 1);

            // AutoCAD 2021 (W1): the segment before, then the one after, and no angle of a segment's own.
            Assert.Equal(
                new[]
                {
                    "Length (before)",
                    "Angle change (before)",
                    "Length change (before)",
                    "Length (after)",
                    "Angle change (after)",
                    "Length change (after)",
                },
                dims.Fields.Select(f => f.Name).ToArray()
            );

            // The vertex (100, 0) taken to (120, 10): the segment before runs (0, 0) to it, the one after it to (100, 50).
            double[] at = Values(dims, 120, 10);
            Assert.Equal(Math.Sqrt(120.0 * 120.0 + 100.0), at[0], 9);
            Assert.Equal(Math.Atan2(10, 120), at[1], 9);
            Assert.Equal(at[0] - 100.0, at[2], 9);
            Assert.Equal(Math.Sqrt(400.0 + 1600.0), at[3], 9);
            Assert.Equal(Math.Atan2(40, -20) - Math.PI / 2.0, at[4], 9);
            Assert.Equal(at[3] - 50.0, at[5], 9);
        }

        [Fact]
        public void TheEndVerticesOfAnOpenPolylineHaveOneSegment_AClosedOneHasTwoAtEvery()
        {
            Assert.Equal(
                new[] { "Length", "Angle change", "Length change" },
                Of("P1", 0).Fields.Select(f => f.Name).ToArray()
            );
            Assert.Equal(
                new[] { "Length", "Angle change", "Length change" },
                Of("P1", 2).Fields.Select(f => f.Name).ToArray()
            );
            Assert.Equal(6, Of("P2", 0).Fields.Count);
            Assert.Equal(6, Of("P2", 2).Fields.Count);

            // The last vertex (100, 50) of the open one taken to (100, 80): its one segment runs from (100, 0), 80 long.
            Assert.Equal(80.0, Values(Of("P1", 2), 100, 80)[0], 9);
        }

        [Fact]
        public void ABulgedSegment_IsMeasuredAlongItsArc_AndItsAngleIsThatOfItsChord()
        {
            // P3: a half circle from (0, 0) to (100, 0), bulge 1, 157.08 along. The vertex (100, 0) stays: the arc has that length.
            CadGripDimensions dims = Of("P3", 1);
            double[] same = Values(dims, 100, 0);

            Assert.Equal(Math.PI * 50.0, same[0], 9);
            Assert.Equal(0.0, same[2], 9);
            Assert.Equal(0.0, same[4], 9);

            // 200 typed for the arc: the chord is 200 over pi / 2 = 127.32 from the start kept.
            Near(
                200.0 / (Math.PI / 2.0),
                0.0,
                Held(dims, new GeoPoint2(300, 0), Typed(dims, (CadGripDimensionKind.Resulting, 0, 200.0)))
            );
        }

        [Fact]
        public void TwoLengthsTypedForTheTwoSegmentsOfAVertex_HoldThePointOfBothNearestTheCursor()
        {
            CadGripDimensions dims = Of("P1", 1);
            double?[] typed = Typed(
                dims,
                (CadGripDimensionKind.Resulting, 0, 100.0),
                (CadGripDimensionKind.Resulting, 1, 50.0)
            );

            // 100 from (0, 0) and 50 from (100, 50): they meet at (100, 0) and at (60, 80); the cursor chooses.
            Near(100.0, 0.0, Held(dims, new GeoPoint2(110, -5), typed));
            Near(60.0, 80.0, Held(dims, new GeoPoint2(70, 90), typed));
        }

        [Fact]
        public void AnAnArcsEndStretched_ShowsTheChangeInItsLengthAndItsRadius()
        {
            CadGripDimensions dims = Of("A1", 1);

            Assert.Equal(new[] { "Length change", "Radius" }, dims.Fields.Select(f => f.Name).ToArray());

            // The end (0, 50) taken to (-50, 0): the half circle through (50, 0) and (35.36, 35.36), radius 50, 25 pi longer.
            double[] half = Values(dims, -50, 0);
            Assert.Equal(25.0 * Math.PI, half[0], 6);
            Assert.Equal(50.0, half[1], 6);

            // Taken to (0, 100): the circle through (50, 0), (35.36, 35.36) and (0, 100).
            double[] up = Values(dims, 0, 100);
            double a = Math.Sqrt(50.0 * 50.0 + 100.0 * 100.0);
            double b = Math.Sqrt(
                Math.Pow(50 * Math.Cos(Math.PI / 4), 2) + Math.Pow(100 - 50 * Math.Sin(Math.PI / 4), 2)
            );
            double c = Math.Sqrt(
                Math.Pow(50 - 50 * Math.Cos(Math.PI / 4), 2) + Math.Pow(50 * Math.Sin(Math.PI / 4), 2)
            );
            double area =
                Math.Abs((0.0 - 50.0) * (50 * Math.Sin(Math.PI / 4)) - (50 * Math.Cos(Math.PI / 4) - 50.0) * 100.0)
                / 2.0;
            Assert.Equal(a * b * c / (4.0 * area), up[1], 6);
        }

        [Fact]
        public void AnArcsRadiusTyped_HoldsTheEndOnThatCircle_AndItsLengthChangeRunsTheEndRoundTheArc()
        {
            CadGripDimensions dims = Of("A1", 1);

            // Radius 50 is the circle about the centre the arc has: the end goes to it in the cursor's way.
            GeoPoint2 held = Held(dims, new GeoPoint2(-60, 10), Typed(dims, (CadGripDimensionKind.ArcRadius, 0, 50.0)));
            Assert.Equal(50.0, Math.Sqrt(held.X * held.X + held.Y * held.Y), 6);
            Assert.True(held.X < 0.0 && held.Y > 0.0);

            // 25 pi longer is a sweep of 180 degrees: the end at (-50, 0) wherever the cursor is.
            Near(
                -50.0,
                0.0,
                Held(dims, new GeoPoint2(300, 300), Typed(dims, (CadGripDimensionKind.LengthChange, 0, 25.0 * Math.PI)))
            );

            // A radius of 10 is too small to pass through the end kept and the middle: it names no point.
            Assert.False(
                dims.TryHold(
                    new GeoPoint2(7, 8),
                    Typed(dims, (CadGripDimensionKind.ArcRadius, 0, 10.0)),
                    out _,
                    out string small
                )
            );
            Assert.Equal(CadGripDimensions.Invalid, small);
        }

        [Fact]
        public void ACirclesQuadrantStretched_ShowsTheRadius_AndARadiusTypedHoldsTheCircle()
        {
            CadGripDimensions dims = Of("C1", 2);

            // AutoCAD 2021 (W1): the radius and its change.
            Assert.Equal(new[] { "Radius", "Radius change" }, dims.Fields.Select(f => f.Name).ToArray());
            Assert.Equal(new[] { 30.0, 10.0 }, Values(dims, 0, 30));

            // 40 typed with the cursor at (0, 5): the quadrant goes to 40 from the centre in the cursor's way.
            Near(0.0, 40.0, Held(dims, new GeoPoint2(0, 5), Typed(dims, (CadGripDimensionKind.ArcRadius, 0, 40.0))));
            Near(
                28.284271247,
                28.284271247,
                Held(dims, new GeoPoint2(3, 3), Typed(dims, (CadGripDimensionKind.ArcRadius, 0, 40.0)))
            );

            // A change of 5 from the 20 it has is 25.
            Near(0.0, 25.0, Held(dims, new GeoPoint2(0, 5), Typed(dims, (CadGripDimensionKind.LengthChange, 0, 5.0))));
        }

        [Fact]
        public void AnAngleChange_IsFromMinusPiToPi_AndNeverReadsMinusNought()
        {
            Assert.Equal(Math.PI, CadGripDimensions.Wrap(-Math.PI), 12);
            Assert.Equal(-Math.PI + 0.1, CadGripDimensions.Wrap(Math.PI + 0.1), 12);
            Assert.Equal(0.1, CadGripDimensions.Wrap(2.0 * Math.PI + 0.1), 12);
        }

        private static GeoPoint2 Held(CadGripDimensions dims, GeoPoint2 cursor, IReadOnlyList<double?> typed)
        {
            Assert.True(dims.TryHold(cursor, typed, out GeoPoint2 point, out string refusal), refusal);
            Assert.Null(refusal);
            return point;
        }

        [Fact]
        public void NumbersThatNameNoPoint_AreRefusedInAutoCADsWords_NotHeldAtTheCursor()
        {
            GeoPoint2 cursor = new GeoPoint2(33, 44);

            // A circle of radius 0 or below, a line of length -50 (a change of -150 from 100) or 0.
            CadGripDimensions circle = Of("C1", 1);
            CadGripDimensions line = Of("L1", 1);

            foreach (double radius in new[] { 0.0, -5.0 })
            {
                Assert.False(
                    circle.TryHold(
                        cursor,
                        Typed(circle, (CadGripDimensionKind.ArcRadius, 0, radius)),
                        out _,
                        out string said
                    )
                );
                Assert.Equal("Value must be positive and nonzero.", said);
            }

            Assert.False(
                line.TryHold(
                    cursor,
                    Typed(line, (CadGripDimensionKind.LengthChange, 0, -150.0)),
                    out _,
                    out string back
                )
            );
            Assert.Equal(CadGripDimensions.NotPositive, back);
            Assert.False(
                line.TryHold(cursor, Typed(line, (CadGripDimensionKind.Resulting, 0, 0.0)), out _, out string none)
            );
            Assert.Equal(CadGripDimensions.NotPositive, none);

            // Not a number the grip could be held by.
            Assert.False(
                line.TryHold(
                    cursor,
                    Typed(line, (CadGripDimensionKind.Resulting, 0, double.NaN)),
                    out _,
                    out string nan
                )
            );
            Assert.Equal(CadGripDimensions.Invalid, nan);

            // An arc's length change past half its sweep (78.54 long, 70 shorter), and two lengths whose circles do not meet.
            CadGripDimensions arc = Of("A1", 1);
            Assert.False(
                arc.TryHold(
                    cursor,
                    Typed(arc, (CadGripDimensionKind.LengthChange, 0, -70.0)),
                    out _,
                    out string shorter
                )
            );
            Assert.Equal(CadGripDimensions.Invalid, shorter);
            Assert.False(
                arc.TryHold(cursor, Typed(arc, (CadGripDimensionKind.ArcRadius, 0, 0.0)), out _, out string flat)
            );
            Assert.Equal(CadGripDimensions.NotPositive, flat);

            CadGripDimensions vertex = Of("P1", 1);
            Assert.False(
                vertex.TryHold(
                    cursor,
                    Typed(vertex, (CadGripDimensionKind.Resulting, 0, 10.0), (CadGripDimensionKind.Resulting, 1, 10.0)),
                    out _,
                    out string apart
                )
            );
            Assert.Equal(CadGripDimensions.Invalid, apart);
        }

        [Fact]
        public void WithNoNumberGiven_TheCursorHoldsTheGrip()
        {
            CadGripDimensions line = Of("L1", 1);

            Assert.True(line.TryHold(new GeoPoint2(33, 44), Typed(line), out GeoPoint2 point, out string refusal));
            Near(33, 44, point);
            Assert.Null(refusal);
        }

        [Fact]
        public void TwoFieldsThatAreOneDimension_OverrideEachOther_AndNoOtherPairDoes()
        {
            // A vertex of P1: before the vertex the length 0, the angle change 1 and the length change 2; after it 3, 4, 5.
            CadGripDimensions vertex = Of("P1", 1);
            Assert.True(vertex.Overrides(0, 2));
            Assert.True(vertex.Overrides(5, 3));
            Assert.False(vertex.Overrides(0, 3));
            Assert.False(vertex.Overrides(0, 5));
            Assert.False(vertex.Overrides(0, 1));
            Assert.False(vertex.Overrides(2, 5));
            Assert.False(vertex.Overrides(1, 4));

            // A line's angle and its change.
            CadGripDimensions line = Of("L1", 1);
            Assert.True(line.Overrides(1, 2));
            Assert.False(line.Overrides(0, 1));

            // An arc's length change holds its end by the length, its radius by the circle: a number of each is one too many.
            CadGripDimensions arc = Of("A1", 1);
            Assert.True(arc.Overrides(0, 1));
            Assert.False(arc.Overrides(0, 0));

            // A circle's radius and its change are one.
            Assert.True(Of("C1", 1).Overrides(0, 1));
            Assert.False(Of("C1", 1).Overrides(0, 0));
        }

        [Fact]
        public void TheClosingSegmentAtTheLastVertexOfAClosedPolyline_IsMeasuredToTheFirstVertex()
        {
            // P2 closed: (0, 0), (100, 0), (100, 50). The last vertex taken to (100, 80): the segment before it runs from
            // (100, 0), the closing one to (0, 0), as it runs from this vertex to the first.
            CadGripDimensions dims = Of("P2", 2);
            double[] at = Values(dims, 100, 80);

            Assert.Equal(80.0, at[0], 9);
            Assert.Equal(0.0, at[1], 9);
            Assert.Equal(30.0, at[2], 9);
            Assert.Equal(Math.Sqrt(100.0 * 100.0 + 80.0 * 80.0), at[3], 9);
            Assert.Equal(CadGripDimensions.Wrap(Math.Atan2(-80.0, -100.0) - Math.Atan2(-50.0, -100.0)), at[4], 9);
            Assert.Equal(Math.Sqrt(100.0 * 100.0 + 80.0 * 80.0) - Math.Sqrt(100.0 * 100.0 + 50.0 * 50.0), at[5], 9);
        }

        [Fact]
        public void AnArcSeenFromBelow_IsMeasuredInItsOwnPlane()
        {
            // An arc of radius 50 about (20, 10) with the normal (0, 0, -1), 0 to 90 degrees in its own plane, whose x runs
            // against the world's: its end grip is at (-20, 60), its start at (-70, 10).
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Entity(
                        "ARC",
                        "0",
                        256,
                        "B1",
                        "10",
                        20.0,
                        "20",
                        10.0,
                        "30",
                        0.0,
                        "40",
                        50.0,
                        "50",
                        0.0,
                        "51",
                        90.0,
                        "210",
                        0.0,
                        "220",
                        0.0,
                        "230",
                        -1.0
                    )
                ),
                "below.dxf"
            );
            string handle = "B1";
            CadGripDimensions dims = CadGripDimensions.For(document, handle, 1, All);

            // The end taken to (30, 10), the half circle about the same centre: 25 pi longer, the same radius.
            double[] half = Values(dims, 30, 10);
            Assert.Equal(25.0 * Math.PI, half[0], 6);
            Assert.Equal(50.0, half[1], 6);

            // 25 pi longer typed puts the end there whatever the cursor.
            Near(
                30.0,
                10.0,
                Held(
                    dims,
                    new GeoPoint2(-300, 300),
                    Typed(dims, (CadGripDimensionKind.LengthChange, 0, 25.0 * Math.PI))
                )
            );
        }
    }
}
