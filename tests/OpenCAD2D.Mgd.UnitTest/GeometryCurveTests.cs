using System;
using System.Linq;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Curves, their meetings and offsets as AutoCAD 2021 answers for them.</summary>
    public sealed class GeometryCurveTests
    {
        private static Point3d P(double x, double y, double z = 0) => new(x, y, z);

        private static CircularArc3d Circle(double x, double y, double r = 5) => new(P(x, y), Vector3d.ZAxis, r);

        private static void Same(Point3d expected, Point3d actual, double within = 1e-8) =>
            Assert.True(expected.DistanceTo(actual) <= within, $"expected {expected}, got {actual}");

        private static void Same(Point3d[] expected, Point3d[] actual)
        {
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                Same(expected[i], actual[i]);
            }
        }

        [Fact]
        public void TheParameterOfAStraightCurve_CountsItsVector()
        {
            var segment = new LineSegment3d(P(1, 1), P(9, 7));
            var line = new Line3d(P(1, 1), new Vector3d(6, 8, 0));

            Same(P(5, 4), segment.EvaluatePoint(0.5));
            Same(P(4, 5), line.EvaluatePoint(0.5));
            Assert.Equal(2.0, new LineSegment3d(P(0, 0), P(10, 0)).GetParameterOf(P(20, 3)), 12);
            Assert.Equal(1.0, new LineSegment3d(P(0, 0), P(10, 0)).GetClosestPointTo(P(20, 3)).Parameter, 12);
            Assert.Equal(0.05, segment.GetParameterAtLength(0.25, 2, false, 1e-9), 12);
            Assert.Equal(0.05, segment.GetParameterAtLength(0.25, -2, true, 1e-9), 12);
            Assert.False(line.HasStartPoint);
            Assert.Throws<InvalidOperationException>(() => line.StartPoint);
        }

        [Fact]
        public void TurningACurveRound_ChangesItAndKeepsItsBounds()
        {
            var arc = new CircularArc3d(P(1, 2), Vector3d.ZAxis, Vector3d.YAxis, 5, 0.25, 2.5);
            Point3d start = arc.StartPoint;

            var copy = (CircularArc3d)arc.GetReverseParameterCurve();

            Assert.NotSame(arc, copy);
            Same(start, arc.EndPoint);
            Assert.Equal(0.25, arc.GetInterval().LowerBound, 12);
            Assert.Equal(Math.PI - 2.5, arc.StartAngle, 12);
            Assert.Equal(-Vector3d.ZAxis, arc.Normal);
            Same(P(-2.890365984, -1.140868114), arc.EvaluatePoint(0.5));
        }

        [Fact]
        public void AnArcThroughThreePoints_CountsFromTheFirst()
        {
            var arc = new CircularArc3d(P(-4, 2), P(1, 7), P(6, 2));

            Same(P(1, 2), arc.Center);
            Assert.Equal(-Vector3d.ZAxis, arc.Normal);
            Assert.Equal(-Vector3d.XAxis, arc.ReferenceVector);
            Assert.Equal(Math.PI, arc.EndAngle, 12);
        }

        [Fact]
        public void TheBulgeAndTheHeightOfAnArc_GiveItsCentre()
        {
            var bulged = new CircularArc2d(new Point2d(0, 0), new Point2d(10, 0), 0.5, false);
            var high = new CircularArc2d(new Point2d(0, 0), new Point2d(10, 0), -2, true);

            Assert.True(bulged.Center.IsEqualTo(new Point2d(5, 3.75)));
            Assert.False(bulged.IsClockWise);
            Assert.True(high.Center.IsEqualTo(new Point2d(5, -5.25)));
            Assert.True(high.IsClockWise);
        }

        [Fact]
        public void TheTwoMeetingsOfAStraightCurveAndAnArc_StartOnTheLeftOfTheWayToTheLine()
        {
            CircularArc3d circle = Circle(0, 0);

            Same(new[] { P(3, 4), P(3, -4) }, circle.IntersectWith(new Line3d(P(3, 0), -Vector3d.YAxis)));
            Same(new[] { P(-3, -4), P(-3, 4) }, circle.IntersectWith(new Line3d(P(-3, 0), Vector3d.YAxis)));
            Same(new[] { P(4, -3), P(-4, -3) }, circle.IntersectWith(new Line3d(P(0, -3), Vector3d.XAxis)));
            Same(new[] { P(-3, -4), P(-3, 4) }, circle.IntersectWith(Circle(-6, 0)));
            Assert.Null(circle.IntersectWith(Circle(0, 0)));
        }

        [Fact]
        public void StraightCurvesThatShareALength_MeetInNoPointAndOverlap()
        {
            var segment = new LineSegment3d(P(0, 0), P(10, 0));
            var other = new LineSegment3d(P(15, 0), P(5, 0));

            Assert.Null(segment.IntersectWith(other));
            var shared = (LineSegment3d)segment.Overlap(other);
            Same(P(5, 0), shared.StartPoint);
            Same(P(10, 0), shared.EndPoint);
            Same(
                P(10.001, 0),
                segment.IntersectWith(new LineSegment3d(P(10.001, -1), P(10.001, 1)), new Tolerance(1e-6, 0.01))[0]
            );
        }

        [Fact]
        public void TheIntersector_GivesParametersAndTouching()
        {
            var x = new CurveCurveIntersector3d(Circle(0, 0), new LineSegment3d(P(-8, 5), P(8, 5)), Vector3d.ZAxis);

            Assert.Equal(1, x.NumberOfIntersectionPoints);
            Assert.True(x.IsTangential(0));
            Assert.Equal(Math.PI / 2, x.GetIntersectionParameters(0)[0], 9);
            Assert.Equal(0.5, x.GetIntersectionParameters(0)[1], 9);

            var over = new CurveCurveIntersector3d(
                Circle(0, 0),
                new CircularArc3d(P(0, 0), Vector3d.ZAxis, Vector3d.XAxis, 5, 1, 2),
                Vector3d.ZAxis
            );
            Assert.Equal(1, over.OverlapCount());
            Assert.Equal(1.0, over.GetOverlapRanges(0)[0].LowerBound, 9);
            Assert.Equal(2.0, over.GetOverlapRanges(0)[1].UpperBound, 9);
        }

        [Fact]
        public void TheParameterOfAPointBesideAnEllipse_IsItsAngleByTheTwoRadii()
        {
            var ellipse = new EllipticalArc3d(P(1, 2), Vector3d.XAxis, Vector3d.YAxis, 6, 3);

            Assert.Equal(Math.Atan(0.25), ellipse.GetParameterOf(P(9, 3, 1)), 9);
            Assert.Equal(2.730878165, ellipse.GetLength(0, 0.75, 1e-9), 7);
        }

        [Fact]
        public void ASplineThroughPoints_HasKnotsAtTheChordsAndFreeEnds()
        {
            var fit = new Point3dCollection(new[] { P(0, 0), P(2, 3), P(5, 4), P(9, 1), P(12, 5) });

            var spline = new NurbCurve3d(fit);

            Assert.Equal(7, spline.NumberOfControlPoints);
            Assert.Equal(3.605551275, spline.KnotAt(4), 8);
            Same(P(0.5270670863, 1.08422695), spline.ControlPointAt(1));
            Same(P(5.80235962, 5.110079651), spline.ControlPointAt(3));
            Same(P(5, 4), spline.EvaluatePoint(spline.KnotAt(5)));
        }

        [Fact]
        public void ATangentOfAFittedSpline_CountsWithItsLength()
        {
            var fit = new Point3dCollection(new[] { P(0, 0), P(2, 3), P(5, 4), P(9, 1), P(12, 5) });

            var spline = new NurbCurve3d(fit, Vector3d.XAxis, new Vector3d(0, 2, 0), true, true);

            Same(P(1.229286812, 3.57535129), spline.ControlPointAt(2));
            Same(P(12, 5.0 - (10.0 / 3.0)), spline.ControlPointAt(5));
        }

        [Fact]
        public void AnEllipseAsASpline_HasRationalQuarters()
        {
            var spline = new NurbCurve3d(new EllipticalArc3d(P(1, 2), Vector3d.XAxis, Vector3d.YAxis, 6, 3, 0.25, 2.5));

            Assert.Equal(8, spline.NumberOfKnots);
            Assert.Equal(5, spline.NumberOfControlPoints);
            Same(P(5.877637871, 4.574728558), spline.ControlPointAt(1));
            Assert.Equal(0.8459244992, spline.GetWeightAt(1), 9);
        }

        [Fact]
        public void APeriodicSpline_StartsOneControlPointOn()
        {
            var knots = new KnotCollection();
            foreach (double k in new double[] { 0, 1, 2, 3, 4 })
            {
                knots.Add(k);
            }

            var square = new Point3dCollection(new[] { P(0, 0), P(4, 0), P(4, 4), P(0, 4) });
            var spline = new NurbCurve3d(3, knots, square, true);

            Same(P(10.0 / 3, 10.0 / 3), spline.EvaluatePoint(0));
            Same(P(2, 23.0 / 6), spline.EvaluatePoint(0.5));
            Assert.True(spline.IsClosed());
        }

        [Fact]
        public void OffsetsGoLeft_AndAnArcTooSmallGivesNone()
        {
            CircularArc3d circle = Circle(0, 0);
            var type = OffsetCurveExtensionType.Fillet;

            Assert.Equal(7.0, ((CircularArc3d)circle.GetTrimmedOffset(-2, Vector3d.ZAxis, type)[0]).Radius, 12);
            Assert.Empty(circle.GetTrimmedOffset(5, Vector3d.ZAxis, type));
            var line = (LineSegment3d)new LineSegment3d(P(1, 1), P(9, 7)).GetTrimmedOffset(1, Vector3d.ZAxis, type)[0];
            Same(P(0.4, 1.8), line.StartPoint);
        }

        [Fact]
        public void SamplesByChordHeight_AreNoFurtherApartThanASixteenthOfAHalfTurn()
        {
            CircularArc3d circle = Circle(0, 0);

            Assert.Equal(18, circle.GetSamplePoints(0, Math.PI, 0.5).Length);
            Assert.Equal(26, circle.GetSamplePoints(0, Math.PI, 0.01).Length);
            Assert.Equal(80, circle.GetSamplePoints(0, Math.PI, 0.001).Length);
        }

        [Fact]
        public void PlanesMeetInALine_AndParallelogramsInASegment()
        {
            var one = new Plane(P(1, 2, 3), Vector3d.XAxis);
            var two = new Plane(P(4, 5, 6), Vector3d.YAxis);
            var floor = new BoundedPlane(P(0, 0), new Vector3d(10, 0, 0), new Vector3d(0, 10, 0));
            var wall = new BoundedPlane(P(3, -5, -5), new Vector3d(0, 10, 0), new Vector3d(0, 0, 10));

            Line3d line = one.IntersectWith(two);
            Same(P(1, 5, 3), line.PointOnLine);
            Assert.Equal(Vector3d.ZAxis, line.Direction);
            LineSegment3d cut = floor.IntersectWith(wall);
            Same(P(3, 5), cut.StartPoint);
            Same(P(3, 0), cut.EndPoint);
        }

        [Fact]
        public void ATransformationThatIsNotOneScale_IsRefusedForAnArc()
        {
            var stretch = new Matrix3d(new double[] { 2, 0, 0, 0, 0, 5, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 });

            var refused = Assert.Throws<Runtime.Exception>(() => Circle(0, 0).TransformBy(stretch));

            Assert.Equal(Runtime.ErrorStatus.CannotScaleNonUniformly, refused.ErrorStatus);
        }

        [Fact]
        public void ADisposedCurve_Throws()
        {
            var segment = new LineSegment3d();
            segment.Dispose();

            Assert.Throws<ObjectDisposedException>(() => segment.EvaluatePoint(0));
        }

        // 5,000 random pairs of segments and circles against GeometryHelper's own answers.
        [Fact]
        public void RandomMeetings_AreGeometryHelpers()
        {
            var random = new Random(6);
            double Next() => Math.Round((random.NextDouble() * 40) - 20, 3);
            double Size() => Math.Round((random.NextDouble() * 12) + 0.5, 3);
            for (int n = 0; n < 5000; n++)
            {
                var a = new Point2d(Next(), Next());
                var b = new Point2d(Next(), Next());
                var c = new Point2d(Next(), Next());
                var d = new Point2d(Next(), Next());
                double r = Size();
                double s = Size();
                var segment = new LineSegment2d(a, b);

                // An end that nearly touches is judged by each library's own tolerance: the tests above have those.
                if (
                    new[] { c, d }.Any(p => segment.GetDistanceTo(p) < 0.01)
                    || new[] { a, b }.Any(p => new LineSegment2d(c, d).GetDistanceTo(p) < 0.01)
                    || Math.Abs(new Line2d(a, b).GetDistanceTo(c) - r) < 0.01
                    || Math.Abs(Math.Abs(c.GetDistanceTo(d) - r) - s) < 0.01
                    || Math.Abs(c.GetDistanceTo(d) - (r + s)) < 0.01
                )
                {
                    continue;
                }

                var circle = new CircularArc2d(c, r);
                var theirs = new GeoLine2(new GeoPoint2(a.X, a.Y), new GeoPoint2(b.X, b.Y));
                var round = new GeoCircle2(new GeoPoint2(c.X, c.Y), r);

                Agree(
                    $"{n} segment {a} {b} circle {c} {r}",
                    theirs.GetIntersections(round),
                    circle.IntersectWith(segment)
                );
                Agree(
                    $"{n} circle {c} {r} circle {d} {s}",
                    round.GetIntersections(new GeoCircle2(new GeoPoint2(d.X, d.Y), s)),
                    circle.IntersectWith(new CircularArc2d(d, s))
                );
                var other = new GeoLine2(new GeoPoint2(c.X, c.Y), new GeoPoint2(d.X, d.Y));
                GeoPoint2[] crossing = theirs.TryIntersectWith(other, out GeoPoint2 at)
                    ? new[] { at }
                    : Array.Empty<GeoPoint2>();
                Agree($"{n} segments {a} {b} {c} {d}", crossing, segment.IntersectWith(new LineSegment2d(c, d)));
            }
        }

        // 5,000 random ellipses and splines: the points they meet a segment in lie on both, as many as the changes of
        // side found by walking the curve, and no walked point is nearer than the closest one.
        [Fact]
        public void RandomEllipsesAndSplines_MeetWhereTheyCrossAndKnowTheirNearestPoint()
        {
            var random = new Random(7);
            double Next() => (random.NextDouble() * 40) - 20;
            for (int n = 0; n < 5000; n++)
            {
                Curve2d curve =
                    n % 2 == 0
                        ? new EllipticalArc2d(
                            new Point2d(Next() / 4, Next() / 4),
                            Vector2d.XAxis.RotateBy(Next()),
                            Vector2d.XAxis,
                            1 + (random.NextDouble() * 10),
                            1 + (random.NextDouble() * 10)
                        )
                        : new NurbCurve2d(
                            new Point2dCollection(
                                Enumerable.Range(0, 5).Select(_ => new Point2d(Next(), Next())).ToArray()
                            )
                        );
                if (curve is EllipticalArc2d oval)
                {
                    oval.SetAxes(oval.MajorAxis, oval.MajorAxis.RotateBy(Math.PI / 2));
                }

                var from = new Point2d(Next(), Next());
                var to = new Point2d(Next(), Next());
                var segment = new LineSegment2d(from, to);
                double start = curve.GetInterval().LowerBound;
                double end = curve.GetInterval().UpperBound;
                Vector2d way = to - from;
                var walked = new Point2d[2001];
                for (int i = 0; i < walked.Length; i++)
                {
                    walked[i] = curve.EvaluatePoint(start + ((end - start) * i / 2000.0));
                }

                int crossings = 0;
                for (int i = 0; i + 1 < walked.Length; i++)
                {
                    double one = Side(way, walked[i] - from);
                    double two = Side(way, walked[i + 1] - from);
                    if (one * two < 0)
                    {
                        Point2d at = walked[i] + ((walked[i + 1] - walked[i]) * (one / (one - two)));
                        double along = (at - from).DotProduct(way) / way.LengthSqrd;
                        crossings += along > 0.001 && along < 0.999 ? 1 : 0;
                    }
                }

                var meet = new CurveCurveIntersector2d(curve, segment);
                Assert.True(meet.NumberOfIntersectionPoints >= crossings, $"case {n}: {crossings} crossings");
                for (int i = 0; i < meet.NumberOfIntersectionPoints; i++)
                {
                    Point2d point = meet.GetIntersectionPoint(i);
                    Assert.True(
                        curve.GetDistanceTo(point) <= 1e-7,
                        $"case {n}: off the curve by {curve.GetDistanceTo(point)} at {point} {from} {to}"
                    );
                    Assert.True(segment.GetDistanceTo(point) <= 1e-7, $"case {n}: off the segment");
                }

                var beside = new Point2d(Next(), Next());
                double nearest = walked.Min(p => p.GetDistanceTo(beside));
                Assert.True(curve.GetDistanceTo(beside) <= nearest + 1e-9, $"case {n}: a nearer point");
            }
        }

        private static double Side(Vector2d way, Vector2d to) => (way.X * to.Y) - (way.Y * to.X);

        private static void Agree(string n, GeoPoint2[] theirs, Point2d[] ours)
        {
            int count = ours?.Length ?? 0;
            Assert.True(theirs.Length == count, $"case {n}: {theirs.Length} there, {count} here");
            foreach (GeoPoint2 point in theirs)
            {
                Assert.True(
                    ours.Any(p => p.GetDistanceTo(new Point2d(point.X, point.Y)) <= 1e-6),
                    $"case {n}: ({point.X}, {point.Y}) not here"
                );
            }
        }
    }
}
