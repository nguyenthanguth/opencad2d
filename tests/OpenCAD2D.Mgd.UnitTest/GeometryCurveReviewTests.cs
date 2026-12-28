using System;
using System.Linq;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What the review of the curves measured in AutoCAD 2021: splines, offsets, turned and near curves.</summary>
    public sealed class GeometryCurveReviewTests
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

        private static LineSegment3d Segment(double x1, double y1, double x2, double y2) => new(P(x1, y1), P(x2, y2));

        private static CircularArc3d Arc(double x, double y, double r, double from, double to, double up = 1) =>
            new(P(x, y), Vector3d.ZAxis * up, Vector3d.XAxis, r, from, to);

        private static KnotCollection Knots(params double[] values)
        {
            var knots = new KnotCollection();
            foreach (double value in values)
            {
                knots.Add(value);
            }

            return knots;
        }

        private static NurbCurve3d Cubic(params double[] xy) =>
            new(3, Knots(0, 0, 0, 0, 2, 2, 2, 2), Points(xy), false);

        private static NurbCurve3d Round(int degree) =>
            new(degree, Knots(0, 1, 2.5, 3, 5, 6), Points(0, 0, 4, 0, 6, 3, 3, 6, -1, 4), true);

        private static void Same(Point3d expected, Point3d actual, double within = 1e-8) =>
            Assert.True(expected.DistanceTo(actual) <= within, $"expected {expected}, got {actual}");

        [Theory]
        [InlineData(1, -1, 4)]
        [InlineData(2, 1, 5)]
        [InlineData(3, 2.803571429, 5.339285714)]
        [InlineData(4, 4.174963925, 4.471861472)]
        public void APeriodicSplineOfFivePoints_StartsWhereAutoCADs(int degree, double x, double y)
        {
            NurbCurve3d spline = Round(degree);
            Same(P(x, y), spline.EvaluatePoint(0));

            spline.GetReverseParameterCurve();

            Same(P(x, y), spline.EvaluatePoint(0));
            Same(Round(degree).EvaluatePoint(6 - 1.7), spline.EvaluatePoint(1.7));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void AKnotPutIntoAPeriodicSpline_LeavesItsShape(int degree)
        {
            foreach (double knot in new[] { 0.5, 4.0, 5.5 })
            {
                NurbCurve3d spline = Round(degree);
                spline.InsertKnot(knot);

                Assert.Equal(6, spline.NumberOfControlPoints);
                for (int i = 0; i <= 24; i++)
                {
                    Same(Round(degree).EvaluatePoint(i / 4.0), spline.EvaluatePoint(i / 4.0));
                }
            }

            NurbCurve3d trimmed = Round(degree);
            trimmed.HardTrimByParams(0.5, 5.5);
            Same(Round(degree).EvaluatePoint(2.75), trimmed.EvaluatePoint(2.75));
            Same(Round(degree).EvaluatePoint(5.5), trimmed.EndPoint);
        }

        [Fact]
        public void JoiningSplines_RaisesTheLowerDegree()
        {
            NurbCurve3d cubic = Cubic(0, 0, 1, 3, 4, 4, 6, 0);
            var square = new NurbCurve3d(2, Knots(0, 0, 0, 1, 1, 1), Points(6, 0, 8, 2, 10, 0), false);

            cubic.JoinWith(square);

            Assert.Equal(3, cubic.Degree);
            Assert.Equal(7, cubic.NumberOfControlPoints);
            Same(P(6 + (4.0 / 3.0), 4.0 / 3.0), cubic.ControlPointAt(4));
            Same(P(10, 0), cubic.EndPoint);
            var line = new NurbCurve3d(Segment(-2, 0, 0, 0));
            line.JoinWith(Cubic(0, 0, 1, 3, 4, 4, 6, 0));
            Assert.Equal(3, line.Degree);
            Same(P(-4.0 / 3.0, 0), line.ControlPointAt(1));

            // A curve broken where two ends apart were joined keeps the break when raised.
            var broken = new NurbCurve3d(Segment(0, 0, 1, 0));
            broken.JoinWith(new NurbCurve3d(Segment(5, 0, 6, 0)));
            broken.JoinWith(Cubic(6, 0, 7, 3, 8, 4, 9, 0));
            Same(P(0.5, 0), broken.EvaluatePoint(0.5));
            Same(P(5.5, 0), broken.EvaluatePoint(1.5));
        }

        [Fact]
        public void JoiningRationalSplines_ScalesTheWeightsAsAutoCAD()
        {
            var weighted = new NurbCurve3d(
                3,
                Knots(0, 0, 0, 0, 2, 2, 2, 2),
                Points(7, 0, 7, -3, 9, -3, 10, 0),
                new DoubleCollection(new double[] { 3, 1, 1, 4 }),
                false
            );
            NurbCurve3d plain = Cubic(0, 0, 1, 3, 4, 4, 6, 0);

            plain.JoinWith(weighted);

            Assert.Equal(3.0, plain.GetWeightAt(0), 12);
            Assert.Equal(4.0, plain.GetWeightAt(7), 12);
        }

        [Fact]
        public void ALengthOrAPlaceFurtherThanASpline_StopsAsAutoCADs()
        {
            var spline = new NurbCurve3d(Points(0, 0, 2, 3, 5, 4, 9, 1, 12, 5));
            var chain = new PolylineCurve3d(Points(0, 0, 2, 3, 5, 4, 9, 1));
            var oval = new EllipticalArc3d(P(0, 0), Vector3d.XAxis, Vector3d.YAxis, 6, 3);

            Assert.Equal(spline.GetLength(0, 1, 1e-9), spline.GetLength(-1, 1, 1e-9), 9);
            Assert.Equal(0.0, spline.GetParameterAtLength(0.25, 2000, true, 1e-9), 12);
            Assert.Equal(1.5, chain.GetParameterAtLength(1.5, 500, true, 1e-9), 12);
            Assert.Equal(0.25, chain.GetParameterAtLength(0.25, 2, false, 1e-9), 12);
            Assert.Equal(0.25, oval.GetParameterAtLength(0.25, -2, true, 1e-9), 12);
            Assert.Equal(5.256721466, Arc(0, 0, 2, 0, 1).GetLength(1, 500, 1e-9), 8);
            Assert.Equal(4 * Math.PI, Arc(0, 0, 2, 0, 1).GetLength(0, 2 * Math.PI, 1e-9), 8);
        }

        [Fact]
        public void TheOffsetOfAPolyline_IsTrimmedAndFilledAsAsked()
        {
            var bent = new PolylineCurve3d(Points(0, 0, 10, 0, 10, 10));

            var inside = (CompositeCurve3d)
                Assert.Single(bent.GetTrimmedOffset(1, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            Curve3d[] pieces = inside.GetCurves();
            Assert.Equal(2, pieces.Length);
            Same(P(9, 1), pieces[0].EndPoint);
            Same(P(9, 10), pieces[1].EndPoint);

            foreach (
                (OffsetCurveExtensionType type, double length) in new[]
                {
                    (OffsetCurveExtensionType.Fillet, 21.57079633),
                    (OffsetCurveExtensionType.Chamfer, 21.65685425),
                    (OffsetCurveExtensionType.Extend, 22.0),
                }
            )
            {
                Curve3d outside = Assert.Single(bent.GetTrimmedOffset(-1, Vector3d.ZAxis, type));
                Assert.Equal(length, outside.GetInterval().UpperBound, 7);
            }

            // A normal that faces down turns the side over; a distance too large leaves nothing.
            Curve3d under = Assert.Single(bent.GetTrimmedOffset(1, -Vector3d.ZAxis, OffsetCurveExtensionType.Extend));
            Same(P(11, -1), ((CompositeCurve3d)under).GetCurves()[0].EndPoint);
            Assert.Empty(bent.GetTrimmedOffset(12, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
        }

        [Fact]
        public void TheOffsetOfAClosedChain_StartsAsAutoCADs()
        {
            var square = new PolylineCurve3d(Points(0, 0, 10, 0, 10, 10, 0, 10, 0, 0));

            foreach ((double distance, Point3d start) in new[] { (1.0, P(1, 9)), (-1.0, P(-1, -1)) })
            {
                Curve3d found = Assert.Single(
                    square.GetTrimmedOffset(distance, Vector3d.ZAxis, OffsetCurveExtensionType.Extend)
                );
                Same(start, found.StartPoint);
            }

            var half = new CompositeCurve3d(new Curve3d[] { Arc(0, 0, 5, 0, Math.PI), Segment(-5, 0, 5, 0) });
            var inner = (CompositeCurve3d)
                Assert.Single(half.GetTrimmedOffset(1, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            var arc = Assert.IsType<CircularArc3d>(inner.GetCurves()[1]);
            Assert.Equal(4.0, arc.Radius, 9);
            Assert.Equal(0.2526802551, arc.StartAngle, 8);
            Assert.Equal(2.888912398, arc.EndAngle, 8);
        }

        [Fact]
        public void TheOffsetOfAChainWithAGapOrAnotherPlane_IsNothing()
        {
            var gap = new CompositeCurve3d(new Curve3d[] { Segment(0, 0, 10, 0), Segment(12, 1, 20, 6) });
            var tilted = new PolylineCurve3d(new Point3dCollection(new[] { P(0, 0), P(10, 0), P(10, 10, 10) }));

            Assert.Empty(gap.GetTrimmedOffset(1, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            Assert.Empty(tilted.GetTrimmedOffset(1, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            Assert.Single(tilted.GetTrimmedOffset(1, new Vector3d(0, -1, 1), OffsetCurveExtensionType.Fillet));
        }

        [Fact]
        public void AnOffsetCurve_KeepsWhatItWasMadeOf()
        {
            var beside = new OffsetCurve3d(Arc(10, 2, 2, 0.5, 2), Vector3d.ZAxis, 0.75);
            Point3d at = beside.EvaluatePoint(1);
            Assert.True(beside.ParameterDirection);

            beside.GetReverseParameterCurve();

            Assert.False(beside.ParameterDirection);
            Assert.Equal(0.75, beside.OffsetDistance, 12);
            Assert.Equal(Vector3d.ZAxis, ((CircularArc3d)beside.Curve).Normal);
            Same(at, beside.EvaluatePoint(1.5));

            var mirror = Matrix3d.Mirroring(new Plane(Point3d.Origin, Vector3d.XAxis));
            beside.TransformBy(mirror);

            Assert.Equal(mirror, beside.Transformation);
            Same(P(10, 2), ((CircularArc3d)beside.Curve).Center);
            Same(at.TransformBy(mirror), beside.EvaluatePoint(1.5));
            Same(beside.EvaluatePoint(0.5), beside.StartPoint);

            var further = (OffsetCurve3d)
                Assert.Single(beside.GetTrimmedOffset(0.5, -Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            Assert.Equal(1.25, further.OffsetDistance, 12);
            Assert.Empty(beside.GetTrimmedOffset(2, -Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
        }

        [Fact]
        public void AnOffsetThatWouldCrossItself_IsRefused()
        {
            var oval = new EllipticalArc3d(P(0, 0), Vector3d.XAxis, Vector3d.YAxis, 6, 3);

            Assert.Single(oval.GetTrimmedOffset(1, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet));
            var refused = Assert.Throws<OpenCAD2D.Runtime.Exception>(() =>
                oval.GetTrimmedOffset(2, Vector3d.ZAxis, OffsetCurveExtensionType.Fillet)
            );
            Assert.Equal(OpenCAD2D.Runtime.ErrorStatus.NotImplementedYet, refused.ErrorStatus);
        }

        [Fact]
        public void AMirroredPlane_FacesItsMirroredNormal()
        {
            var plane = new Plane(P(1, 2, 3), Vector3d.XAxis, new Vector3d(1, 3, 0));

            plane.TransformBy(Matrix3d.Mirroring(new Plane(Point3d.Origin, Vector3d.XAxis)));

            Assert.True(plane.Normal.IsEqualTo(Vector3d.ZAxis));
            Assert.True(plane.GetCoordinateSystem().Yaxis.IsEqualTo(Vector3d.YAxis));
            Assert.True(plane.GetCoordinateSystem().Xaxis.IsEqualTo(-Vector3d.XAxis));
        }

        [Fact]
        public void TheCompositeCurve_HasAutoCADsPlaneAreaAndLength()
        {
            var turned = new CompositeCurve3d(new Curve3d[] { Segment(0, 0, 10, 0), Segment(10, 0, 10, 10) });
            var rounded = new CompositeCurve3d(
                new Curve3d[] { Segment(0, 0, 10, 0), Arc(10, 2, 2, 1.5 * Math.PI, 2 * Math.PI) }
            );
            var straight = new CompositeCurve3d(new Curve3d[] { Segment(1, 2, 10, 2) });

            Assert.True(turned.IsPlanar(out Plane corner));
            Same(P(10, 0), corner.PointOnPlane);
            Assert.True(corner.Normal.IsEqualTo(-Vector3d.ZAxis));
            Assert.True(rounded.IsPlanar(out Plane centred));
            Same(P(10, 2), centred.PointOnPlane);
            Assert.True(straight.IsPlanar(out Plane ground));
            Same(Point3d.Origin, ground.PointOnPlane);
            Assert.Equal(-11.14159265, rounded.GetArea(0, rounded.GetInterval().UpperBound), 6);
            Assert.Equal(1.25, rounded.GetLength(1.5, 0.25, 1e-9), 9);
        }

        [Fact]
        public void APointOfACurve_MovesAndTheCurveStays()
        {
            var segment = new LineSegment3d(P(1, 1), P(3, 5));
            var point = new PointOnCurve3d(segment, 0.5);

            point.TransformBy(Matrix3d.Rotation(1, Vector3d.ZAxis, Point3d.Origin));

            Same(P(-1.443808343, 3.303848887), point.Point);
            Same(P(1, 1), point.Curve.StartPoint);
            point.Parameter = 0;
            Same(P(-0.3011686789, 1.381773291), point.Point);
        }

        [Fact]
        public void CurvesThatTouch_MeetWhereTheyTouch()
        {
            var spline = new NurbCurve3d(Points(0, 0, 5, 5, 10, 0));

            foreach (Curve3d other in new Curve3d[] { Segment(-1, 5, 11, 5), Arc(5, 7, 2, 0, 2 * Math.PI) })
            {
                var meet = new CurveCurveIntersector3d(spline, other, Vector3d.ZAxis);
                Assert.Equal(1, meet.NumberOfIntersectionPoints);
                Same(P(5, 5), meet.GetIntersectionPoint(0));
                Assert.True(meet.IsTangential(0));
            }

            // Two crossings close together stay two.
            var below = new CurveCurveIntersector3d(spline, Segment(-1, 5 - 1e-9, 11, 5 - 1e-9), Vector3d.ZAxis);
            Assert.Equal(2, below.NumberOfIntersectionPoints);
        }

        [Fact]
        public void ALineBeforeASpline_GivesTheMeetingsAlongTheSpline()
        {
            var wave = new NurbCurve3d(Points(0, 0, 2, 3, 4, -3, 6, 3, 8, -3, 10, 0));

            var meet = new CurveCurveIntersector3d(Segment(11, 0.5, -1, 0.5), wave, Vector3d.ZAxis);

            double[] along = Enumerable
                .Range(0, meet.NumberOfIntersectionPoints)
                .Select(i => meet.GetIntersectionParameters(i)[1])
                .ToArray();
            Assert.Equal(4, along.Length);
            Assert.Equal(along.OrderBy(t => t), along);
        }

        [Fact]
        public void AnEndShortOfAnArc_MeetsItWithinTheToleranceGiven()
        {
            CircularArc3d circle = Arc(1e6, 1e6, 5, 0, 2 * Math.PI);
            LineSegment3d reaching = Segment(1e6, 1e6, 1e6 + 4.9999, 1e6);

            Assert.Null(circle.IntersectWith(reaching));
            Assert.Single(circle.IntersectWith(reaching, new Tolerance(1e-3, 1e-3)));
        }

        [Fact]
        public void CurvesThatRunAlongEachOther_GiveTheSharedPartAndNoPoints()
        {
            var chain = new PolylineCurve3d(Points(0, 0, 10, 0, 10, 10));
            var spline = new NurbCurve3d(Points(0, 0, 2, 3, 5, 4, 9, 1, 12, 5));
            var oval = new EllipticalArc3d(P(0, 0), Vector3d.XAxis, Vector3d.YAxis, 6, 3);
            NurbCurve3d piece = (NurbCurve3d)((NurbCurve3d)spline.Clone()).GetSplitCurves(5)[1];

            foreach (
                (Curve3d one, Curve3d other, double from, double to) in new (Curve3d, Curve3d, double, double)[]
                {
                    (chain, Segment(2, 0, 7, 0), 2, 7),
                    (chain, new PolylineCurve3d(Points(2, 0, 10, 0, 10, 5)), 2, 15),
                    (spline, (Curve3d)spline.Clone(), 0, spline.EndParameter),
                    (spline, piece, 5, spline.EndParameter),
                    (oval, (Curve3d)oval.Clone(), 0, 2 * Math.PI),
                }
            )
            {
                var meet = new CurveCurveIntersector3d(one, other, Vector3d.ZAxis);

                Assert.Equal(1, meet.OverlapCount());
                Assert.Equal(0, meet.NumberOfIntersectionPoints);
                Assert.Equal(from, meet.GetOverlapRanges(0)[0].LowerBound, 6);
                Assert.Equal(to, meet.GetOverlapRanges(0)[0].UpperBound, 6);
                Assert.True(meet.OverlapDirection());
            }
        }

        [Fact]
        public void TurningASegmentRound_SwapsItsEnds()
        {
            LineSegment3d segment = Segment(1, 2, 4, 6);

            segment.GetReverseParameterCurve();

            Same(P(4, 6), segment.StartPoint);
            Same(P(1, 2), segment.EndPoint);
        }
    }
}
