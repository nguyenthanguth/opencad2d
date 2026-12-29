using System;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The rest of Geometry, the numbers as AutoCAD 2021 answered them where it answers.</summary>
    public sealed class GeometryRestTests
    {
        private static Point3d P(double x, double y, double z = 0) => new(x, y, z);

        private static Point2d Q(double x, double y) => new(x, y);

        private static Point3dCollection Points(params double[] xy)
        {
            var points = new Point3dCollection();
            for (int i = 0; i < xy.Length; i += 2)
            {
                points.Add(P(xy[i], xy[i + 1]));
            }

            return points;
        }

        private static Point2dCollection Flat(params double[] xy)
        {
            var points = new Point2dCollection();
            for (int i = 0; i < xy.Length; i += 2)
            {
                points.Add(Q(xy[i], xy[i + 1]));
            }

            return points;
        }

        private static KnotCollection Knots(params double[] values)
        {
            var knots = new KnotCollection();
            foreach (double value in values)
            {
                knots.Add(value);
            }

            return knots;
        }

        private static LineSegment3d Segment(double x1, double y1, double x2, double y2) => new(P(x1, y1), P(x2, y2));

        private static CircularArc3d Circle(double x, double y, double r) => new(P(x, y), Vector3d.ZAxis, r);

        private static NurbCurve3d Cubic() =>
            new(3, Knots(0, 0, 0, 0, 1, 2, 2, 2, 2), Points(0, 0, 1, 3, 4, 4, 6, 0, 8, 2), false);

        private static NurbCurve3d Fitted() => new(Points(0, 0, 2, 3, 5, 4, 9, 1));

        private static void Same(Point3d expected, Point3d actual, double within = 1e-8) =>
            Assert.True(expected.DistanceTo(actual) <= within, $"expected {expected}, got {actual}");

        private static void Bounds(double from, double to, Curve3d curve)
        {
            Interval interval = curve.GetInterval();
            Assert.Equal(from, interval.LowerBound, 8);
            Assert.Equal(to, interval.UpperBound, 8);
        }

        private static double[] Numbers(KnotCollection knots)
        {
            var numbers = new double[knots.Count];
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i] = knots[i];
            }

            return numbers;
        }

        [Fact]
        public void Explode_GivesThePartsAndTheStretchesBetweenTwoParameters()
        {
            var chain = new CompositeCurve3d(
                new Curve3d[] { Segment(0, 0, 5, 0), Segment(5, 0, 5, 5), Segment(5, 5, 0, 5) }
            );

            Assert.Equal(3, chain.Explode(null).Length);
            Curve3d[] middle = chain.Explode(new Interval(1, 8, 1e-9));
            Assert.Equal(2, middle.Length);
            Bounds(0.2, 1, middle[0]);
            Bounds(0, 0.6, middle[1]);
            Curve3d[] past = chain.Explode(new Interval(3, 25, 1e-9));
            Bounds(0, 3, past[2]);
            Assert.Equal(3, new PolylineCurve3d(Points(0, 0, 3, 4, 6, 0, 9, 4)).Explode(null).Length);
            Assert.Null(Segment(0, 0, 1, 0).Explode(null));
        }

        [Fact]
        public void TheBoxOfAStretch_IsOfThatStretch()
        {
            BoundBlock3d box = Segment(1, 1, 9, 7).GetOrthoBoundBlockOf(new Interval(0.2, 0.7, 1e-9));
            Same(P(2.59999999, 2.19999999, -1e-8), box.GetMinimumPoint());
            Same(P(6.60000001, 5.20000001, 1e-8), box.GetMaximumPoint());

            BoundBlock3d part = new PolylineCurve3d(Points(0, 0, 3, 4, 6, 0, 9, 4)).GetOrthoBoundBlockOf(
                new Interval(2, 8, 1e-9)
            );
            Same(P(1.2, 1.6), part.GetMinimumPoint());
            Same(P(4.8, 4), part.GetMaximumPoint());
        }

        [Fact]
        public void AnArcProjected_IsAnArcOfAnEllipseAtItsParameters()
        {
            var arc = new CircularArc3d(P(1, 2, 3), new Vector3d(0, -0.6, 0.8), Vector3d.XAxis, 5, 0.5, 2.5);
            var flat = new Plane(P(0, 0), Vector3d.ZAxis);

            var seen = Assert.IsType<EllipticalArc3d>(arc.GetOrthoProjectEntity(flat));
            Assert.Equal(5, seen.MajorRadius, 9);
            Assert.Equal(4, seen.MinorRadius, 9);
            Bounds(0.5, 2.5, seen);
            Same(P(5.387912809, 3.917702154), seen.StartPoint);

            var along = Assert.IsType<EllipticalArc3d>(arc.GetProjectedEntity(flat, new Vector3d(1, 0, 1)));
            Assert.Equal(6.32455532, along.MajorRadius, 8);
            Assert.Equal(-1.85619449, along.StartAngle, 8);
        }

        [Fact]
        public void WhatIsSeenEndOn_IsAPointAndAnArcEdgeOnItsSegment()
        {
            var flat = new Plane(P(0, 0), Vector3d.ZAxis);

            var point = Assert.IsType<Position3d>(new LineSegment3d(P(1, 1), P(1, 1, 5)).GetOrthoProjectEntity(flat));
            Same(P(1, 1), point.GetPoint());

            var edge = new CircularArc3d(P(1, 2, 3), Vector3d.YAxis, Vector3d.XAxis, 5, 0.5, 2.5);
            var segment = Assert.IsType<LineSegment3d>(edge.GetOrthoProjectEntity(flat));
            Same(P(5.387912809, 2), segment.StartPoint);
            Same(P(-3.005718078, 2), segment.EndPoint);
        }

        [Fact]
        public void TheNearestSeenAlongADirection_IsAPointOfTheCurve()
        {
            var slope = new LineSegment3d(P(1, 1, 2), P(9, 7, 5));

            PointOnCurve3d near = slope.GetProjectedClosestPointTo(P(3, 7, 5), Vector3d.ZAxis);

            Assert.Equal(0.52, near.Parameter, 9);
            Same(P(5.16, 4.12, 3.56), near.Point);
        }

        [Fact]
        public void SetMakesTheSegmentsThatTouch()
        {
            var circle = Circle(0, 0, 5);
            var segment = new LineSegment3d();

            segment.Set(circle, P(10, 0), 1.0);
            Same(P(2.5, 4.330127019), segment.EndPoint);
            segment.Set(circle, P(10, 0), 5.0);
            Same(P(2.5, -4.330127019), segment.EndPoint);
            segment.Set(circle, Circle(20, 0, 3), 1.5, 1.5);
            Same(P(0.5, 4.974937186), segment.StartPoint);
            Same(P(20.3, 2.984962311), segment.EndPoint);
            Assert.Throws<InvalidOperationException>(() => segment.Set(circle, P(1, 0), 1.0));
            Assert.Throws<InvalidOperationException>(() => segment.Set(Segment(0, 0, 1, 0), P(3, 8), 0.5));
        }

        [Theory]
        [InlineData(0.25, 0.25, -2, -2)]
        [InlineData(0.25, 0.75, -2, 2)]
        [InlineData(0.75, 0.25, 2, -2)]
        public void SetMakesTheFilletByTheParametersGiven(double first, double second, double x, double y)
        {
            var arc = new CircularArc3d();

            arc.Set(Segment(-20, 0, 20, 0), Segment(0, -20, 0, 20), 2, first, second);

            Same(P(x, y), arc.Center);
            Assert.Equal(Math.PI / 2, arc.EndAngle - arc.StartAngle, 9);
            Same(P(x, 0), arc.StartPoint);
        }

        [Fact]
        public void AFilletThatDoesNotReachBothCurves_IsRefused()
        {
            var arc = new CircularArc3d();
            var along = Segment(0, 0, 10, 0);

            Assert.Throws<InvalidOperationException>(() =>
                arc.Set(new Line3d(P(0, 0), Vector3d.XAxis), Segment(0, -3, 0, 3), 2, 1, 0.5)
            );
            Assert.Throws<InvalidOperationException>(() => arc.Set(along, Segment(0, 0, 0, 10), 20, 0.5, 0.5));
            Assert.Throws<InvalidOperationException>(() => arc.Set(along, Segment(0, 4, 10, 4), 2, 0.5, 0.5));
            Assert.Throws<InvalidOperationException>(() => arc.Set(along, Segment(0, 0, 0, 10), 0, 0.5, 0.5));
        }

        [Fact]
        public void SetMakesTheCircleTouchingThreeCurves()
        {
            var circle = new CircularArc2d();

            circle.Set(
                new LineSegment2d(Q(0, 0), Q(10, 0)),
                new LineSegment2d(Q(0, 0), Q(0, 10)),
                new LineSegment2d(Q(10, 0), Q(0, 10)),
                0.2,
                0.2,
                0.2
            );

            Assert.Equal(2.928932188, circle.Radius, 8);
            Assert.Equal(2.928932188, circle.Center.X, 8);
        }

        [Fact]
        public void KnotCollection_FindsASpanAndSplits()
        {
            var knots = Knots(0, 0, 0, 1, 2, 2, 3, 3, 3);

            Assert.Equal(3, knots.GetInterval(3, 1.5, out Interval span));
            Assert.Equal(1, span.LowerBound);
            Assert.Equal(6, knots.GetInterval(3, 3, out _));
            Assert.Equal(5, knots.GetInterval(4, 3, out _));
            Assert.Equal(1, knots.GetInterval(2, -1, out _));
            KnotCollection[] halves = knots.Split(0.5, 3, 1);
            Assert.Equal(new[] { 0.0, 0, 0, 0.5, 0.5, 0.5 }, Numbers(halves[0]));
            Assert.Equal(new[] { 0.5, 1, 2, 2, 3, 3, 3 }, Numbers(halves[1]));
            Assert.Equal(new[] { 1.0, 2, 2, 3, 3, 3 }, Numbers(knots.Split(1, 3, 1)[1]));
        }

        [Fact]
        public void ASplineIsRaisedOpenedAndClosed()
        {
            NurbCurve3d spline = Cubic();
            spline.ElevateDegree(1);
            Assert.Equal(4, spline.Degree);
            Same(P(0.75, 2.25), spline.ControlPointAt(1));

            var closed = new NurbCurve3d(
                3,
                Knots(0, 0, 0, 0, 1, 2, 2, 2, 2),
                Points(0, 0, 1, 3, 4, 4, 6, 0, 0, 0),
                false
            );
            closed.MakeOpen();
            Assert.Equal(1.0, closed.EndParameter);
            Same(P(3.75, 2.75), closed.EndPoint);

            var round = new NurbCurve3d(3, Knots(0, 1, 2, 3, 4), Points(0, 0, 4, 0, 4, 4, 0, 4), true);
            round.MakeNonPeriodic();
            Assert.Equal(7, round.NumberOfControlPoints);
            Assert.False(round.IsPeriodic(out _));

            NurbCurve3d fit = Fitted();
            fit.MakeClosed();
            Assert.Equal(5, fit.NumFitPoints);
            Assert.Equal(20.82321407, fit.EndParameter, 8);
            Same(P(-1.155607965, 0.3301737044), fit.ControlPointAt(1));

            Runtime.Exception refused = Assert.Throws<Runtime.Exception>(() => Cubic().MakeClosed());
            Assert.Equal(Runtime.ErrorStatus.NotImplementedYet, refused.ErrorStatus);
        }

        [Fact]
        public void KnotsAndControlPointsArePutInAndTakenOut()
        {
            NurbCurve3d spline = Cubic();
            spline.AddKnot(0.5);
            Same(P(0.5, 1.5), spline.ControlPointAt(1));

            spline = Cubic();
            spline.AddControlPointAt(1.5, P(2, 2), 1);
            Same(P(2, 2), spline.ControlPointAt(3));
            Assert.Equal(1.5, spline.KnotAt(5));
            Assert.Throws<InvalidOperationException>(() => Cubic().AddControlPointAt(0, P(2, 2), 1));

            var long_ = new NurbCurve3d(
                3,
                Knots(0, 0, 0, 0, 1, 2, 3, 4, 4, 4, 4),
                Points(0, 0, 1, 3, 4, 4, 6, 0, 8, 2, 9, 5, 12, 1),
                false
            );
            long_.DeleteControlPointAt(3);
            Assert.Equal(new[] { 0.0, 0, 0, 0, 1, 2, 4, 4, 4, 4 }, Numbers(long_.Knots));
        }

        [Fact]
        public void FitDataIsChangedAndTheCurveFittedAgain()
        {
            NurbCurve3d fit = Fitted();

            Assert.True(fit.SetFitTangents(new Vector3d(1, 0, 0), new Vector3d(0, 2, 0)));
            Same(P(1.201850425, 0), fit.ControlPointAt(1));
            Same(P(9, -2.333333333), fit.ControlPointAt(4));

            fit = Fitted();
            fit.FitKnotParameterization = KnotParameterizationEnum.Uniform;
            Assert.Equal(3.0, fit.EndParameter);
            fit.FitKnotParameterization = KnotParameterizationEnum.SqrtChord;
            Assert.Equal(5.91317631, fit.EndParameter, 8);

            var through = new NurbCurve3d(3, new PolylineCurve3d(Points(0, 0, 2, 3, 5, 4, 9, 1, 12, 5)), false);
            Assert.Equal(7.380403049, through.KnotAt(4), 8);
            Same(P(0.3577659731, 2.187538159), through.ControlPointAt(1), 1e-7);
        }

        [Fact]
        public void ASplineFromDerivativesAtEachPoint_DoublesItsInnerKnots()
        {
            var tangents = new Vector3dCollection(
                new[] { new Vector3d(1, 0, 0), new Vector3d(1, 1, 0), new Vector3d(1, 0, 0), new Vector3d(1, -1, 0) }
            );

            var spline = new NurbCurve3d(Points(0, 0, 2, 3, 5, 4, 9, 1), tangents, false);

            Assert.Equal(8, spline.NumberOfControlPoints);
            Same(P(0.7981495748, 1.798149575), spline.ControlPointAt(2));
        }

        [Fact]
        public void TheCubicSpline_KeepsItsPointsAndDerivatives()
        {
            var spline = new CubicSplineCurve3d(Points(0, 0, 2, 3, 5, 4, 9, 1));
            Assert.Equal(4, spline.NumberOfFitPoints);
            Assert.Equal(6, spline.NumberOfControlPoints);
            Bounds(0, 11.76782894, spline);
            Same(P(0.5248995555, 1.113450361), spline.ControlPointAt(1));
            Same(P(0, 0), spline.FitPointAt(9));

            var given = new CubicSplineCurve3d(
                Knots(0, 1, 3, 6),
                Points(0, 0, 2, 3, 5, 4, 9, 1),
                new Vector3dCollection(
                    new[]
                    {
                        new Vector3d(1, 1, 0),
                        new Vector3d(2, 0, 0),
                        new Vector3d(1, -1, 0),
                        new Vector3d(0, -2, 0),
                    }
                ),
                false
            );
            Assert.Equal(8, given.NumberOfControlPoints);
            Assert.Equal(12, given.NumberOfKnots);
            Assert.Equal(new Vector3d(1, -1, 0), given.FirstDerivativeAt(2));
            Same(P(3.333333333, 3), given.ControlPointAt(3));

            var along = new CubicSplineCurve3d(
                new CircularArc3d(P(0, 0), Vector3d.ZAxis, Vector3d.XAxis, 5, 0, 2),
                0.001
            );
            Bounds(0, 2, along);
            foreach (double t in new[] { 0.3, 1.0, 1.7 })
            {
                Assert.Equal(5, along.EvaluatePoint(t).DistanceTo(P(0, 0)), 2);
            }

            // A segment is followed by its length.
            var straight = new CubicSplineCurve3d(Segment(0, 0, 10, 0), 0.01);
            Bounds(0, 10, straight);
            Same(P(1, 0), straight.EvaluatePoint(1));

            var plane = new CubicSplineCurve2d(Flat(0, 0, 2, 3, 5, 4, 9, 1));
            Assert.Equal(Q(2, 3), plane.GetFitPointAt(1));
        }

        [Fact]
        public void ThePolylineAlongACurve_HasThePointsOfItsChordHeight()
        {
            var arc = new CircularArc3d(P(0, 0), Vector3d.ZAxis, Vector3d.XAxis, 5, 0, 2);

            var poly = new PolylineCurve3d(arc, 0.1);
            Assert.Equal(12, poly.NumberOfFitPoints);
            Same(P(4.917582792, 0.9040904162), poly.FitPointAt(1));

            var augmented = new AugmentedPolylineCurve3d(arc, 0, 2, 0.1);
            Assert.Equal(12, augmented.Points.Count);
            Assert.Equal(12, augmented.D2Vectors.Count);
            Assert.Equal(-0.9040904162, augmented.GetVectorAt(1).X, 8);
            Assert.Equal(-4.917582792, augmented.GetD2VectorAt(1).X, 8);
        }

        [Fact]
        public void TheClipBoundary_CutsAChainOfSegments()
        {
            var box = new ClipBoundary2d(Q(0, 0), Q(10, 10));

            ClipBoundary2dData cut = box.ClipPolyline(Flat(-5, 2, 15, 2, 15, 8, -5, 8));

            Assert.Equal(ClipCondition.SegmentsIntersect, cut.ClipCondition);
            Assert.Equal(4, cut.ClippedVertices.Count);
            Assert.Equal(Q(10, 8), cut.ClippedVertices[2]);
            Assert.Equal(-2, cut.ClippedSegmentSourceLabel[2]);
            Assert.Equal(3, cut.ClippedSegmentSourceLabel[3]);
        }

        [Fact]
        public void TheClipBoundary_CutsAClosedPolygon()
        {
            var box = new ClipBoundary2d(Q(0, 0), Q(10, 10));

            ClipBoundary2dData cut = box.ClipPolygon(Flat(-5, -5, 5, -5, 5, 5, -5, 5, -5, -5));

            Assert.Equal(5, cut.ClippedVertices.Count);
            Assert.Equal(Q(0, 0), cut.ClippedVertices[3]);
            var labels = new int[5];
            for (int i = 0; i < 5; i++)
            {
                labels[i] = cut.ClippedSegmentSourceLabel[i];
            }

            Assert.Equal(new[] { 0, 2, 3, -4, -1 }, labels);
            Assert.Equal(
                ClipCondition.AllSegmentsOutsideOddWinds,
                box.ClipPolygon(Flat(-5, -5, 15, -5, 15, 15, -5, 15)).ClipCondition
            );
        }

        [Fact]
        public void ACurveBoundary_KeepsCopies()
        {
            var segment = Segment(0, 0, 10, 0);

            var boundary = new CurveBoundary(1, new Curve3d[] { segment }, null, true, true);
            segment.TranslateBy(new Vector3d(5, 5, 0));

            Assert.Equal(1, boundary.NumElements);
            Assert.False(boundary.IsDegenerate);
            Same(P(0, 0), ((Curve3d)boundary.Contour.GetCurve3ds()[0]).StartPoint);
            Assert.Null(boundary.Contour.GetCurve2ds());
            Assert.Throws<InvalidOperationException>(() => boundary.DegeneratePosition);
        }

        [Fact]
        public void APointAddedToASpline_GoesWhereItsKnotFallsAmongTheGrevillePlaces()
        {
            // Knots 0 0 0 0 1 2 3 3 3 3: the places are 0, 1/3, 1, 2, 8/3 and 3.
            NurbCurve3d Six() =>
                new(3, Knots(0, 0, 0, 0, 1, 2, 3, 3, 3, 3), Points(0, 0, 1, 2, 3, 3, 5, 0, 7, 2, 8, 0), false);
            foreach ((double knot, int place) in new[] { (0.3333, 1), (0.3334, 2), (1.0, 2), (1.5, 3), (2.0, 3) })
            {
                NurbCurve3d spline = Six();
                spline.AddControlPointAt(knot, P(2, 2), 1);
                Same(P(2, 2), spline.ControlPointAt(place));
            }

            Assert.Throws<InvalidOperationException>(() => Six().AddControlPointAt(3, P(2, 2), 1));
        }

        [Fact]
        public void APointAddedToAPeriodicSpline_GoesWhereItsKnotFallsAmongTheGrevillePlaces()
        {
            NurbCurve3d Round() =>
                new(3, Knots(0, 1, 2, 3, 4, 5, 6), Points(0, 0, 4, 0, 5, 3, 3, 5, 0, 5, -1, 2), true);
            foreach ((double knot, int place) in new[] { (0.2, 5), (1.5, 0), (3.7, 2), (5.9, 4) })
            {
                NurbCurve3d spline = Round();
                spline.AddControlPointAt(knot, P(2, 2), 1);
                Same(P(2, 2), spline.ControlPointAt(place));
            }
        }

        [Fact]
        public void TheClipBoundary_SaysAllInsideOfAChainThatStartsInsideAndNeverComesIn()
        {
            var box = new ClipBoundary2d(Q(0, 0), Q(10, 10));

            Assert.Equal(ClipCondition.AllSegmentsInside, box.ClipPolyline(Flat(5, 5, 5, 20)).ClipCondition);
            Assert.Equal(ClipCondition.SegmentsIntersect, box.ClipPolyline(Flat(5, 20, 5, 5)).ClipCondition);
            Assert.Equal(ClipCondition.SegmentsIntersect, box.ClipPolyline(Flat(5, 5, 20, 5, 5, 7)).ClipCondition);
        }

        [Fact]
        public void TheClipBoundary_LabelsTheFirstCornerOfAPolygonByTheClosingPoint()
        {
            var box = new ClipBoundary2d(Flat(0, 0, 10, 0, 10, 10, 0, 10, 0, 0));

            ClipBoundary2dData cut = box.ClipPolygon(Flat(5, 5, 8, 5, 15, 8, 5, 5));

            Assert.Equal(new Point2d(5, 5), cut.ClippedVertices[cut.ClippedVertices.Count - 1]);
            Assert.Equal(3, cut.ClippedSegmentSourceLabel[cut.ClippedVertices.Count - 1]);

            // The same corner in the middle of the result.
            cut = box.ClipPolygon(Flat(11, 1, -1, -1, 3, 10, 11, 1));
            var labels = new int[cut.ClippedSegmentSourceLabel.Count];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = cut.ClippedSegmentSourceLabel[i];
            }

            Assert.Equal(new[] { 0, 1, -1, -4, 2, 3, -2 }, labels);
        }

        [Fact]
        public void TheClipBoundary_OfAnInvalidOne_ClipsNothing()
        {
            var box = new ClipBoundary2d(Q(0, 0), Q(10, 10));

            Assert.Equal(ClipError.InvalidClipBoundary, box.Set(Flat(1, 1, 1, 1, 1, 1)));
            Assert.Throws<InvalidOperationException>(() => box.ClipPolyline(Flat(-5, 5, 15, 5)));
            Assert.Equal(ClipError.InvalidClipBoundary, box.Set(Q(0, 0), Q(0, 10)));
            Assert.Throws<InvalidOperationException>(() => box.ClipPolygon(Flat(-5, 5, 15, 5, 5, 9)));
            Assert.Equal(ClipError.OK, box.Set(Q(0, 0), Q(10, 10)));
            Assert.Equal(2, box.ClipPolyline(Flat(-5, 5, 15, 5)).ClippedVertices.Count);
        }

        [Fact]
        public void ACurveBoundary_IsADisposableWrapper()
        {
            var boundary = new CurveBoundary();

            var wrapper = Assert.IsAssignableFrom<Runtime.DisposableWrapper>(boundary);
            boundary.Dispose();

            Assert.True(wrapper.IsDisposed);
            Assert.Throws<ObjectDisposedException>(() => boundary.NumElements);
        }
    }
}
