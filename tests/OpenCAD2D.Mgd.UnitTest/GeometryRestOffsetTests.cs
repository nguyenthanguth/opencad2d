using System;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Offsets, overlaps and ranges of curves as AutoCAD 2021 answered them.</summary>
    public sealed class GeometryRestOffsetTests
    {
        private static Point3d P(double x, double y, double z = 0) => new(x, y, z);

        private static Point3dCollection Points(params double[] xy)
        {
            var points = new Point3dCollection();
            for (int i = 0; i < xy.Length; i += 2)
            {
                points.Add(P(xy[i], xy[i + 1]));
            }

            return points;
        }

        private static PolylineCurve3d Poly(params double[] xy) => new(Points(xy));

        private static LineSegment3d Segment(double x1, double y1, double x2, double y2) => new(P(x1, y1), P(x2, y2));

        private static EllipticalArc3d Ellipse(double from = 0, double to = 2 * Math.PI) =>
            new(P(0, 0), Vector3d.XAxis, Vector3d.YAxis, 6, 3, from, to);

        private static Curve3d Offset(
            Curve3d curve,
            double distance,
            OffsetCurveExtensionType type = OffsetCurveExtensionType.Fillet
        ) => Assert.Single(curve.GetTrimmedOffset(distance, Vector3d.ZAxis, type));

        private static Curve3d[] Parts(Curve3d curve) => Assert.IsType<CompositeCurve3d>(curve).GetCurves();

        private static void Bounds(double from, double to, Curve3d curve)
        {
            Interval interval = curve.GetInterval();
            Assert.Equal(from, interval.LowerBound, 8);
            Assert.Equal(to, interval.UpperBound, 8);
        }

        private static void Same(Point3d expected, Point3d actual, double within = 1e-8) =>
            Assert.True(expected.DistanceTo(actual) <= within, $"expected {expected}, got {actual}");

        [Fact]
        public void ASegmentOfAnOffsetKeepsTheParametersOfTheMovedLine()
        {
            Curve3d[] inside = Parts(Offset(Poly(0, 0, 10, 0, 10, 10), 1));
            Bounds(0, 0.9, inside[0]);
            Bounds(0.1, 1, inside[1]);

            Curve3d[] extended = Parts(Offset(Poly(0, 0, 10, 0, 10, 10), -1, OffsetCurveExtensionType.Extend));
            Bounds(0, 1.1, extended[0]);
            Bounds(-0.1, 1, extended[1]);

            Curve3d[] chamfered = Parts(Offset(Poly(0, 0, 10, 0, 10, 10), -1, OffsetCurveExtensionType.Chamfer));
            Bounds(0, 1.041421356, chamfered[0]);
            Bounds(-0.4142135624, 0.4142135624, chamfered[1]);
            Bounds(-0.04142135624, 1, chamfered[2]);
        }

        [Fact]
        public void AFilledCornerKeepsTheParametersOfTheWholeArcAboutIt()
        {
            Curve3d[] parts = Parts(Offset(Poly(0, 0, 10, 0, 10, 1, 11, 1, 11, 0, 20, 0), 2));

            var arc = Assert.IsType<CircularArc3d>(parts[1]);
            Assert.Equal(0.5235987756, arc.StartAngle, 8);
            Assert.Equal(1.570796327, arc.EndAngle, 8);
        }

        [Theory]
        [InlineData(1.6, 3.357571208, 6.067206753, 0.2159785541, 2.925614099)]
        [InlineData(2.0, 3.675818698, 5.748959263, 0.5342260446, 2.607366609)]
        [InlineData(2.9, 4.412255798, 5.012522162, 1.270663145, 1.870929509)]
        public void AnEllipseOffsetFurtherInThanItBends_HasItsLoopsCutOff(
            double distance,
            double from,
            double to,
            double secondFrom,
            double secondTo
        )
        {
            Curve3d[] parts = Parts(Offset(Ellipse(), distance));

            Assert.Equal(2, parts.Length);
            Assert.Equal(from, parts[0].GetInterval().LowerBound, 7);
            Assert.Equal(to, parts[0].GetInterval().UpperBound, 7);
            Assert.Equal(secondFrom, parts[1].GetInterval().LowerBound, 7);
            Assert.Equal(secondTo, parts[1].GetInterval().UpperBound, 7);
            Same(parts[0].EndPoint, parts[1].StartPoint, 1e-6);
        }

        [Fact]
        public void AnOffsetNearerThanTheCurveEverywhere_GivesNothing()
        {
            foreach (double distance in new[] { 3.0, 3.5, 13.0 })
            {
                Assert.Empty(Ellipse().GetTrimmedOffset(distance, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            }
        }

        [Fact]
        public void TheOffsetOfHalfAnEllipse_StopsWhereItComesNearerItsEnd()
        {
            var offset = Assert.IsType<OffsetCurve3d>(Offset(Ellipse(0, Math.PI), 1.6));

            Assert.Equal(0.1727401053, offset.GetInterval().LowerBound, 7);
            Assert.Equal(2.968852549, offset.GetInterval().UpperBound, 7);
            Same(P(4.400041409, -0.01151118108), offset.StartPoint, 1e-7);
        }

        [Fact]
        public void ASplineThatLoopsOnTheInside_IsCutToo()
        {
            var spline = new NurbCurve3d(Points(0, 0, 5, 0, 6, 3, 7, 0, 12, 0));

            Curve3d[] parts = Parts(Offset(spline, 2));

            Assert.Equal(3, parts.Length);
            Bounds(0, 2.947187398, parts[0]);
            Bounds(5.142135351, 11.18241997, parts[1]);
        }

        [Fact]
        public void AChainWithAnEllipse_IsOffsetPieceByPiece()
        {
            var arc = new EllipticalArc3d(P(10, 3), Vector3d.XAxis, Vector3d.YAxis, 5, 3, 1.5 * Math.PI, 2 * Math.PI);
            var chain = new CompositeCurve3d(new Curve3d[] { Segment(0, -3, 10, 0), arc, Segment(15, 3, 12, 10) });

            Curve3d[] inside = Parts(Offset(chain, 1));
            Assert.Equal(4, inside.Length);
            Assert.IsType<CircularArc3d>(inside[1]);
            Bounds(0, 0.2914567945, inside[1]);
            Bounds(4.71238898, 6.160744533, inside[2]);
            Bounds(0.0326322818, 1, inside[3]);

            Curve3d[] carried = Parts(Offset(chain, -1, OffsetCurveExtensionType.Extend));
            Assert.Equal(3, carried.Length);
            Bounds(0, 0.9863484194, carried[0]);
            Bounds(4.739325868, 6.331817311, carried[1]);
            Bounds(-0.02388986507, 1, carried[2]);

            Curve3d[] rounded = Parts(Offset(chain, -1));
            Assert.Equal(4, rounded.Length);
            Bounds(0, 0.4048917863, rounded[2]);

            Curve3d[] chamfered = Parts(Offset(chain, -1, OffsetCurveExtensionType.Chamfer));
            Assert.Equal(4, chamfered.Length);
            Bounds(4.739325868, 6.307321496, chamfered[1]);
        }

        [Fact]
        public void AChainWithASpline_IsTrimmedWhereThePiecesCross()
        {
            var chain = new CompositeCurve3d(
                new Curve3d[] { Segment(0, 0, 10, 0), new NurbCurve3d(Points(10, 0, 13, 1, 15, 4, 14, 8)) }
            );

            Curve3d[] parts = Parts(Offset(chain, 1));

            Bounds(0, 0.9903031132, parts[0]);
            Bounds(0.0953434979, 10.89093456, parts[1]);
        }

        [Fact]
        public void AChainThatCrossesItself_GivesEachHalfAsOneCurve()
        {
            Curve3d[] offset = Poly(0, 0, 10, 10, 10, 0, 0, 10)
                .GetTrimmedOffset(1, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet);

            Assert.Equal(2, offset.Length);
            Assert.Equal(2, Parts(offset[0]).Length);
        }

        [Fact]
        public void ChainsThatShareStretches_OverlapPieceByPiece()
        {
            var meet = new CurveCurveIntersector3d(Poly(0, 0, 10, 0, 10, 10), Poly(5, 0, 10, 0, 10, 5), Vector3d.ZAxis);

            Assert.Equal(2, meet.OverlapCount());
            Assert.Equal(1, meet.NumberOfIntersectionPoints);
            Same(P(10, 0), meet.GetIntersectionPoint(0));

            var square = Poly(0, 0, 10, 0, 10, 10, 0, 10, 0, 0);
            Assert.Equal(4, new CurveCurveIntersector3d(square, square, Vector3d.ZAxis).OverlapCount());
        }

        private static CircularArc3d Arc(double from, double to) =>
            new(P(0, 0), Vector3d.ZAxis, Vector3d.XAxis, 5, from, to);

        [Fact]
        public void TwoLongArcs_ShareTwoStretches()
        {
            var meet = new CurveCurveIntersector3d(Arc(0, 5), Arc(4, 8), Vector3d.ZAxis);

            Assert.Equal(2, meet.OverlapCount());
            // In the second curve's order.
            Assert.Equal(4.0, meet.GetOverlapRanges(0)[0].LowerBound, 9);
            Assert.Equal(5.0, meet.GetOverlapRanges(0)[0].UpperBound, 9);
        }

        [Fact]
        public void ARangeStandsForTheBoundsOfItsCurve()
        {
            // AutoCAD 2021: an arc from 1.5 to 2.9 asked about from 3.1 to 4.7 is that stretch of its circle.
            var meet = new CurveCurveIntersector3d(
                Arc(1.5, 2.9),
                Arc(0, 6),
                new Interval(3.1, 4.7, 1e-9),
                new Interval(0, 6, 1e-9),
                Vector3d.ZAxis
            );

            Assert.Equal(1, meet.OverlapCount());
            Assert.Equal(3.1, meet.GetOverlapRanges(0)[0].LowerBound, 9);
            Assert.Equal(4.7, meet.GetOverlapRanges(0)[0].UpperBound, 9);
        }

        [Fact]
        public void TheRangesOfTheIntersector_CutTheSharedParts()
        {
            CurveCurveIntersector3d Meet(double from, double to, double second = 1) =>
                new(
                    Segment(-5, 0, 20, 0),
                    Segment(2, 0, 8, 0),
                    new Interval(from, to, 1e-9),
                    new Interval(0, second, 1e-9),
                    Vector3d.ZAxis
                );

            CurveCurveIntersector3d half = Meet(0, 0.5);
            Assert.Equal(1, half.OverlapCount());
            Assert.Equal(0.28, half.GetOverlapRanges(0)[0].LowerBound, 9);
            Assert.Equal(0.5, half.GetOverlapRanges(0)[0].UpperBound, 9);
            Assert.Equal(0.9166666667, half.GetOverlapRanges(0)[1].UpperBound, 8);

            Assert.Equal(0, Meet(0.9, 1).OverlapCount());

            CurveCurveIntersector3d end = Meet(0, 0.28);
            Assert.Equal(0, end.OverlapCount());
            Assert.Equal(1, end.NumberOfIntersectionPoints);
        }
    }
}
