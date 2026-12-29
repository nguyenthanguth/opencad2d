using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A curve of space: a point for each parameter of <see cref="GetInterval"/>, as AutoCAD's <c>Curve3d</c>.
    /// </summary>
    /// <remarks>
    /// The parameter of a segment runs from 0 to 1, of a line or a ray it counts the vector the curve was made with (a line
    /// from (1, 1) to (4, 5) is at (4, 5) at parameter 1), of an arc or an ellipse it is the angle from the reference axis,
    /// of a spline its knots, of a composite curve the length from its start.
    /// </remarks>
    public abstract partial class Curve3d : Entity3d
    {
        // A line's box and samples stop somewhere: AutoCAD 2021's at these parameters.
        private const double BoxEnd = 1e12;
        private const double Pad = 1e-8;

        private protected Curve3d(Path path) => Geometry = path;

        internal Path Geometry { get; set; }

        internal Path Path
        {
            get
            {
                Live();
                return Geometry;
            }
        }

        /// <summary>Gets whether it has a start: a line has none.</summary>
        public bool HasStartPoint => double.IsFinite(Path.Start);

        /// <summary>Gets whether it has an end: a line and a ray have none.</summary>
        public bool HasEndPoint => double.IsFinite(Path.End);

        /// <summary>Gets the point at the lower bound.</summary>
        /// <exception cref="InvalidOperationException">It has none.</exception>
        public Point3d StartPoint =>
            HasStartPoint ? Geometry.Point(Geometry.Start) : throw new InvalidOperationException();

        /// <summary>Gets the point at the upper bound.</summary>
        /// <exception cref="InvalidOperationException">It has none.</exception>
        public Point3d EndPoint => HasEndPoint ? Geometry.Point(Geometry.End) : throw new InvalidOperationException();

        /// <summary>
        /// Gets the smallest box along the axes round the curve. A line's, an arc's and an ellipse's are 1e-8 larger on each
        /// side, as AutoCAD's.
        /// </summary>
        public BoundBlock3d OrthoBoundBlock => Box(Path.Start, Path.End);

        /// <summary>
        /// Gets a box round the curve: for a straight one the box that lies along it, else the one of
        /// <see cref="OrthoBoundBlock"/>.
        /// </summary>
        public BoundBlock3d BoundBlock =>
            Path is LinePath line && line.Vector.LengthSqrd > 0.0 ? Along(line, line.Start, line.End) : OrthoBoundBlock;

        /// <summary>The bounds of the parameter, with a tolerance of nought.</summary>
        /// <returns>A new interval.</returns>
        public Interval GetInterval()
        {
            Path path = Path;
            bool below = double.IsFinite(path.Start);
            bool above = double.IsFinite(path.End);
            return below && above ? new Interval(path.Start, path.End, 0.0)
                : below ? new Interval(true, path.Start, 0.0)
                : above ? new Interval(false, path.End, 0.0)
                : new Interval(0.0);
        }

        /// <summary>Takes other bounds: a segment from 0.2 to 0.5 is the middle part of what it was.</summary>
        /// <param name="value">The bounds, both there.</param>
        /// <exception cref="InvalidOperationException">A line, or a curve whose bounds are its own.</exception>
        public void SetInterval(Interval value)
        {
            Path path = Path;
            bool line = path is LinePath && double.IsFinite(path.Start) && double.IsFinite(path.End);
            if (!value.IsBounded || !(line || path is ConicPath))
            {
                throw new InvalidOperationException();
            }

            path.Start = value.LowerBound;
            path.End = value.UpperBound;
        }

        /// <summary>The point at a parameter, which may be outside the bounds: the curve goes on as it is.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>The point.</returns>
        public Point3d EvaluatePoint(double value) => Path.Point(value);

        /// <summary>Whether it ends where it starts, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where it does.</returns>
        public bool IsClosed() => IsClosed(Tolerance.Global);

        /// <summary>Whether it ends where it starts.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsClosed(Tolerance tolerance) => Path.Closed(tolerance.EqualPoint);

        /// <summary>Whether the curve repeats: a whole circle or ellipse, or a periodic spline.</summary>
        /// <param name="period">The period; an arc that is not whole gives 2π too.</param>
        /// <returns>True where it does.</returns>
        public bool IsPeriodic(out double period) => Path.Periodic(out period);

        /// <summary>The parameter of the point of the curve nearest a point, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The parameter; see the other overload.</returns>
        public double GetParameterOf(Point3d point) => GetParameterOf(point, Tolerance.Global);

        /// <summary>
        /// The parameter of a point. Off the curve it is that of the nearest point of the curve carried on: 2 for a point
        /// beside twice the length of a segment.
        /// </summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">Not used, as AutoCAD does not refuse a point off the curve.</param>
        /// <returns>The parameter.</returns>
        public double GetParameterOf(Point3d point, Tolerance tolerance) => Path.ParameterOf(point);

        /// <summary>Whether a point is on the curve, and where.</summary>
        /// <param name="point">The point.</param>
        /// <param name="value">The parameter of the nearest point.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(Point3d point, out double value) => IsOn(point, out value, Tolerance.Global);

        /// <summary>Whether a point is on the curve, and where.</summary>
        /// <param name="point">The point.</param>
        /// <param name="value">The parameter of the nearest point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(Point3d point, out double value, Tolerance tolerance)
        {
            value = Path.Closest(point);
            return Geometry.Point(value).DistanceTo(point) <= tolerance.EqualPoint;
        }

        /// <summary>Whether a parameter is within the bounds, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(double value) => IsOn(value, Tolerance.Global);

        /// <summary>Whether a parameter is within the bounds, the tolerance measured along the curve.</summary>
        /// <param name="value">The parameter.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is; any parameter of a closed curve.</returns>
        public bool IsOn(double value, Tolerance tolerance) =>
            Path.Periodic(out _) || Geometry.Within(value, tolerance.EqualPoint);

        /// <summary>The point of the curve nearest a point, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The point on this curve.</returns>
        public PointOnCurve3d GetClosestPointTo(Point3d point) => GetClosestPointTo(point, Tolerance.Global);

        /// <summary>The point of the curve nearest a point.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The point on this curve.</returns>
        public PointOnCurve3d GetClosestPointTo(Point3d point, Tolerance tolerance) => new(this, Path.Closest(point));

        /// <summary>The points of two curves nearest each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="curve3d">The other curve.</param>
        /// <returns>Two points, this curve's first.</returns>
        public PointOnCurve3d[] GetClosestPointTo(Curve3d curve3d) => GetClosestPointTo(curve3d, Tolerance.Global);

        /// <summary>The points of two curves nearest each other; where they meet, the first meeting.</summary>
        /// <param name="curve3d">The other curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Two points, this curve's first.</returns>
        public PointOnCurve3d[] GetClosestPointTo(Curve3d curve3d, Tolerance tolerance)
        {
            (double s, double t) = Nearest.Of(Path, curve3d.Path, tolerance);
            return new[] { new PointOnCurve3d(this, s), new PointOnCurve3d(curve3d, t) };
        }

        /// <summary>
        /// The nearest point of a straight curve. AutoCAD 2021 refuses the question of an arc or an ellipse, and so do we of
        /// every curve that is not straight.
        /// </summary>
        /// <param name="point">The point.</param>
        /// <returns>The point on this curve.</returns>
        /// <exception cref="InvalidOperationException">A curve that is not straight.</exception>
        public PointOnCurve3d GetNormalPoint(Point3d point) => GetNormalPoint(point, Tolerance.Global);

        /// <summary>The nearest point of a straight curve.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The point on this curve.</returns>
        /// <exception cref="InvalidOperationException">A curve that is not straight.</exception>
        public PointOnCurve3d GetNormalPoint(Point3d point, Tolerance tolerance) =>
            Path is LinePath ? GetClosestPointTo(point, tolerance) : throw new InvalidOperationException();

        /// <summary>The distance from a point, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="point">The point.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Point3d point) => GetDistanceTo(point, Tolerance.Global);

        /// <summary>The distance from a point.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Point3d point, Tolerance tolerance) => Path.DistanceFrom(point);

        /// <summary>The distance between two curves, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="curve">The other curve.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Curve3d curve) => GetDistanceTo(curve, Tolerance.Global);

        /// <summary>The distance between two curves.</summary>
        /// <param name="curve">The other curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Curve3d curve, Tolerance tolerance)
        {
            (double s, double t) = Nearest.Of(Path, curve.Path, tolerance);
            return Geometry.Point(s).DistanceTo(curve.Geometry.Point(t));
        }

        /// <summary>
        /// The length between two parameters. From a larger to a smaller, an arc of a circle goes on round, an ellipse or a
        /// spline gives a length less than nought and a composite curve the length, as AutoCAD's. Of an arc of a circle more
        /// than a turn gives what is past the whole turns, and a NurbCurve's stops at its bounds.
        /// </summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <param name="tolerance">Not used: the length is found to 1e-12 of itself.</param>
        /// <returns>Drawing units.</returns>
        public double GetLength(double fromParameter, double toParameter, double tolerance) =>
            Path.Length(fromParameter, toParameter);

        /// <summary>The parameter a length along the curve from another. A length less than nought goes the other way.</summary>
        /// <param name="datumParameter">Where to start.</param>
        /// <param name="length">Drawing units.</param>
        /// <param name="direction">True towards larger parameters.</param>
        /// <param name="tolerance">Not used.</param>
        /// <returns>
        /// The parameter. Where the curve ends before the length does, what AutoCAD gives: the datum of a polyline, of an
        /// arc of an ellipse and of an offset curve, the start of a spline, the end of any other.
        /// </returns>
        public double GetParameterAtLength(double datumParameter, double length, bool direction, double tolerance) =>
            // AutoCAD 2021 does not walk a whole ellipse for a length less than nought.
            Path is ConicPath { Circular: false } oval
            && length < 0.0
            && oval.Full(1e-10)
                ? datumParameter
                : Path.AtLength(datumParameter, direction ? length : -length);

        /// <summary>The area between the part of the curve and its chord.</summary>
        /// <param name="startingParameter">Where to start.</param>
        /// <param name="endingParameter">Where to stop.</param>
        /// <returns>Plus where the curve turns left about its normal, less than nought the other way.</returns>
        public double GetArea(double startingParameter, double endingParameter) =>
            GetArea(startingParameter, endingParameter, Tolerance.Global);

        /// <summary>The area between the part of the curve and its chord.</summary>
        /// <param name="startingParameter">Where to start.</param>
        /// <param name="endingParameter">Where to stop.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>
        /// Plus where the curve turns left about its normal. A composite curve's is the other way round, as AutoCAD's: a
        /// square 10 by 10 walked counterclockwise on three sides gives -100.
        /// </returns>
        public double GetArea(double startingParameter, double endingParameter, Tolerance tolerance)
        {
            if (Path is LinePath)
            {
                return 0.0;
            }

            if (!IsPlanar(out Plane plane, tolerance))
            {
                throw new InvalidOperationException();
            }

            // AutoCAD 2021 counts a composite curve's area the other way, about the normal that faces up.
            if (Path is ChainPath)
            {
                Vector3d up = plane.Normal.Z < 0.0 ? -plane.Normal : plane.Normal;
                return -Geometry.Area(startingParameter, endingParameter, up);
            }

            return Geometry.Area(startingParameter, endingParameter, plane.Normal);
        }

        /// <summary>So many points spread evenly by parameter; a closed curve's end is not given twice.</summary>
        /// <param name="numSample">How many; less than 2 gives none.</param>
        /// <returns>The points. A line's are spread from -1000 to 1000, as AutoCAD's.</returns>
        public PointOnCurve3d[] GetSamplePoints(int numSample)
        {
            Path path = Path;
            if (numSample < 2)
            {
                return Array.Empty<PointOnCurve3d>();
            }

            List<double> breaks = path is LinePath ? path.Breaks() : null;
            double start = breaks?[0] ?? path.Start;
            double end = breaks?[^1] ?? path.End;
            int count = path.Closed(1e-10) ? numSample - 1 : numSample;
            var points = new PointOnCurve3d[count];
            for (int i = 0; i < count; i++)
            {
                points[i] = new PointOnCurve3d(this, start + ((end - start) * i / (numSample - 1)));
            }

            return points;
        }

        /// <summary>
        /// Points between two parameters near enough to each other that no chord leaves the curve by more than a height. An
        /// arc's are spread evenly, no further apart than a sixteenth of a half turn.
        /// </summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <param name="chordHeight">The height, more than nought.</param>
        /// <returns>The points, both ends among them.</returns>
        public PointOnCurve3d[] GetSamplePoints(double fromParameter, double toParameter, double chordHeight)
        {
            var at = new List<double> { fromParameter };
            Path path = Path;
            if (!(chordHeight > 0.0))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            if (path is ConicPath conic)
            {
                double radius = Math.Max(conic.A, conic.B);
                double step = Math.Min(Math.PI / 16.0, 2.0 * Math.Acos(Math.Max(-1.0, 1.0 - (chordHeight / radius))));
                int parts = (int)Math.Floor(Math.Abs(toParameter - fromParameter) / step) + 1;
                for (int i = 1; i <= parts; i++)
                {
                    at.Add(fromParameter + ((toParameter - fromParameter) * i / parts));
                }
            }
            else if (path is LinePath)
            {
                at.Add(toParameter);
            }
            else
            {
                double last = fromParameter;
                foreach (double next in path.Breaks())
                {
                    if (next > fromParameter && next < toParameter)
                    {
                        Sample(path, last, next, chordHeight, 0, at);
                        last = next;
                    }
                }

                Sample(path, last, toParameter, chordHeight, 0, at);
            }

            return at.ConvertAll(t => new PointOnCurve3d(this, t)).ToArray();
        }

        /// <summary>The same as <see cref="GetSamplePoints(double, double, double)"/>.</summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <param name="chordHeight">The height.</param>
        /// <returns>The points.</returns>
        public PointOnCurve3d[] GetNewSamplePoints(double fromParameter, double toParameter, double chordHeight) =>
            GetSamplePoints(fromParameter, toParameter, chordHeight);

        /// <summary>
        /// The curve cut at a parameter: two pieces. A ray gives a segment and a ray.
        /// </summary>
        /// <param name="value">A parameter inside the bounds; any of a closed circle or ellipse.</param>
        /// <returns>The two pieces, new curves.</returns>
        /// <exception cref="InvalidOperationException">
        /// A line, or a parameter outside the bounds (AutoCAD 2021 stops with a fatal error there).
        /// </exception>
        public Curve3d[] GetSplitCurves(double value)
        {
            Path path = Path;
            if (path is ConicPath conic && conic.Full(1e-10))
            {
                value = conic.Turn(value);
            }

            if (!double.IsFinite(path.Start) || !(value > path.Start && value < path.End))
            {
                throw new InvalidOperationException();
            }

            if (path is LinePath line && !double.IsFinite(line.End))
            {
                Point3d at = line.Point(value);
                return new Curve3d[]
                {
                    new LineSegment3d(line.Point(line.Start), at),
                    new Ray3d(at, line.Vector.GetNormal()),
                };
            }

            if (path is LinePath segment)
            {
                Point3d at = segment.Point(value);
                return new Curve3d[]
                {
                    new LineSegment3d(segment.Point(segment.Start), at),
                    new LineSegment3d(at, segment.Point(segment.End)),
                };
            }

            return Array.ConvertAll(path.Split(value), Wrap);
        }

        /// <summary>
        /// Turns the curve round, so that it starts where it ended, and gives a copy of it: the curve itself is changed, as
        /// AutoCAD's is. A line or a ray keeps its point and runs the other way.
        /// </summary>
        /// <returns>A copy of the curve turned round.</returns>
        public Curve3d GetReverseParameterCurve()
        {
            Path path = Path;
            if (path is LinePath line && !double.IsFinite(line.End))
            {
                line.Vector = -line.Vector;
            }
            else
            {
                path.Reverse();
            }

            TurnedRound();
            return (Curve3d)Clone();
        }

        /// <summary>The curves a distance beside this one, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="distance">To the left of the curve seen from the end of the normal; less than nought, to the right.</param>
        /// <param name="planeNormal">The normal of the plane.</param>
        /// <param name="extensionType">How corners are joined.</param>
        /// <returns>New curves; none where an arc's radius would not be more than nought.</returns>
        public Curve3d[] GetTrimmedOffset(
            double distance,
            Vector3d planeNormal,
            OffsetCurveExtensionType extensionType
        ) => GetTrimmedOffset(distance, planeNormal, extensionType, Tolerance.Global);

        /// <summary>The curves a distance beside this one.</summary>
        /// <param name="distance">To the left of the curve seen from the end of the normal.</param>
        /// <param name="planeNormal">The normal of the plane.</param>
        /// <param name="extensionType">How corners are joined.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>
        /// A straight curve for a straight one, an arc for an arc, an <see cref="OffsetCurve3d"/> for an ellipse or a spline.
        /// A polyline or composite curve of segments and circular arcs gives chains, each a <see cref="CompositeCurve3d"/>
        /// or a single curve: corners that open are filled as <paramref name="extensionType"/> says and corners that close
        /// trimmed, so that the polyline (0, 0), (10, 0), (10, 10) offset by 1 is two segments that meet at (9, 1), each
        /// keeping the parameters of the segment moved: the first runs from 0 to 0.9. An ellipse or a spline offset further
        /// to the inside than it bends has its loops cut off: an ellipse 6 by 3 offset 2 to the inside is one composite
        /// curve of two <see cref="OffsetCurve3d"/>. None where nothing is left, where the curve has a gap, or does not lie
        /// square to the normal.
        /// </returns>
        public Curve3d[] GetTrimmedOffset(
            double distance,
            Vector3d planeNormal,
            OffsetCurveExtensionType extensionType,
            Tolerance tolerance
        )
        {
            Path path = Path;
            Vector3d normal = planeNormal.GetNormal(tolerance);
            if (path is LinePath line)
            {
                // AutoCAD 2021 refuses a ray.
                if (double.IsFinite(line.Start) && !double.IsFinite(line.End))
                {
                    throw new InvalidOperationException();
                }

                var copy = (Curve3d)Clone();
                ((LinePath)copy.Geometry).Origin += normal.CrossProduct(line.Vector.GetNormal()) * distance;
                return new[] { copy };
            }

            if (path is OffsetPath beside)
            {
                return Further(beside, normal, distance, tolerance);
            }

            if (path is ConicPath arc && arc.A == arc.B)
            {
                double radius = arc.A - (normal.DotProduct(arc.Normal) < 0.0 ? -distance : distance);
                if (!(radius > tolerance.EqualPoint))
                {
                    return Array.Empty<Curve3d>();
                }

                var copy = (Curve3d)Clone();
                var round = (ConicPath)copy.Geometry;
                round.A = radius;
                round.B = radius;
                return new[] { copy };
            }

            if (path is ChainPath || path is SplinePath { Degree: 1, Weights: null, IsPeriodic: false })
            {
                return Math.Abs(distance) <= tolerance.EqualPoint
                    ? new[] { (Curve3d)Clone() }
                    : ChainOffset.Of(path, normal, distance, extensionType, tolerance);
            }

            return Unfolded(new OffsetPath(path.Clone(), normal, distance));
        }

        // An offset of an offset curve is the same curve further off; AutoCAD 2021 adds the distances whichever way round
        // the curve has been turned.
        private static Curve3d[] Further(OffsetPath beside, Vector3d normal, double distance, Tolerance tolerance)
        {
            // Mirrored, what was to the left of the curve is to its right.
            Vector3d own = beside.Normal.TransformBy(beside.Moved);
            if (beside.Moved.GetDeterminant() < 0.0)
            {
                own = -own;
            }

            var further = (OffsetPath)beside.Clone();
            further.Reversed = false;
            further.Distance += (normal.DotProduct(own) < 0.0 ? -distance : distance) / own.Length;
            if (further.Base is ConicPath { Circular: true } arc)
            {
                double radius = arc.A - (further.Distance * arc.Normal.DotProduct(further.Normal));
                return radius > tolerance.EqualPoint
                    ? new Curve3d[] { new OffsetCurve3d(further) }
                    : Array.Empty<Curve3d>();
            }

            return Unfolded(further);
        }

        // An offset of an ellipse or a spline with its loops cut off: one curve for each run of pieces left.
        private static Curve3d[] Unfolded(OffsetPath path) =>
            path.Base is LinePath
                ? new Curve3d[] { new OffsetCurve3d(path) }
                : OffsetLoops
                    .Of(path)
                    .ConvertAll(run =>
                        run.Count == 1
                            ? (Curve3d)new OffsetCurve3d(run[0])
                            : new CompositeCurve3d(new ChainPath(new List<Path>(run)))
                    )
                    .ToArray();

        /// <summary>Whether the curve is straight, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The line it lies on, or null.</param>
        /// <returns>True where it is.</returns>
        public bool IsLinear(out Line3d line) => IsLinear(out line, Tolerance.Global);

        /// <summary>Whether the curve is straight.</summary>
        /// <param name="line">The line it lies on, or null.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsLinear(out Line3d line, Tolerance tolerance)
        {
            line = null;
            Path path = Path;
            if (path is LinePath straight)
            {
                line = new Line3d(straight.Origin, straight.Vector);
                return true;
            }

            List<Point3d> points = Frame(path);
            Point3d first = points[0];
            Vector3d along = Furthest(points, first);
            if (along.Length <= tolerance.EqualPoint)
            {
                return false;
            }

            Vector3d unit = along.GetNormal();
            foreach (Point3d point in points)
            {
                if ((point - first).CrossProduct(unit).Length > tolerance.EqualPoint)
                {
                    return false;
                }
            }

            line = new Line3d(first, unit);
            return true;
        }

        /// <summary>Whether the curve lies in a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane, or null. Of the two sides a straight curve's and a spline's normal faces up.</param>
        /// <returns>True where it does.</returns>
        public bool IsPlanar(out Plane plane) => IsPlanar(out plane, Tolerance.Global);

        /// <summary>Whether the curve lies in a plane.</summary>
        /// <param name="plane">The plane, or null.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsPlanar(out Plane plane, Tolerance tolerance)
        {
            plane = null;
            Path path = Path;
            if (path is ConicPath conic)
            {
                plane = new Plane(conic.Center, conic.Normal);
                return true;
            }

            if (path is LinePath line)
            {
                Vector3d square = Vector3d.ZAxis.CrossProduct(line.Vector);
                Vector3d up = square.Length > tolerance.EqualVector ? square : line.Vector.CrossProduct(Vector3d.XAxis);
                plane = new Plane(line.Origin, up.GetNormal());
                return true;
            }

            if (path is OffsetPath beside)
            {
                bool flat = Wrap(beside.Base.Clone()).IsPlanar(out plane, tolerance);
                plane?.TransformBy(beside.Moved);
                return flat;
            }

            if (path is ChainPath chain)
            {
                return Turning(chain, out plane, tolerance);
            }

            // A spline's plane stands on the middle of its control points, as AutoCAD 2021's.
            List<Point3d> frame = Frame(path);
            if (!Flat(frame, out plane, tolerance))
            {
                return false;
            }

            if (path is SplinePath)
            {
                var sum = default(Vector3d);
                frame.ForEach(p => sum += p.GetAsVector());
                plane = new Plane((sum / frame.Count).AsPoint(), plane.Normal);
            }

            return true;
        }

        /// <summary>Whether two curves lie in one plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="curve3d">The other curve.</param>
        /// <param name="plane">The plane, or null.</param>
        /// <returns>True where they do.</returns>
        public bool IsCoplanarWith(Curve3d curve3d, out Plane plane) =>
            IsCoplanarWith(curve3d, out plane, Tolerance.Global);

        /// <summary>Whether two curves lie in one plane.</summary>
        /// <param name="curve3d">The other curve.</param>
        /// <param name="plane">The plane, or null.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsCoplanarWith(Curve3d curve3d, out Plane plane, Tolerance tolerance)
        {
            plane = null;
            var points = new List<Point3d>(Frame(Path));
            points.AddRange(Frame(curve3d.Path));
            return Flat(points, out plane, tolerance);
        }

        /// <summary>Whether the curve has no length, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="result">The point it is, or null.</param>
        /// <returns>True where it has none.</returns>
        public bool IsDegenerate(out Entity3d result) => IsDegenerate(out result, Tolerance.Global);

        /// <summary>Whether the curve has no length.</summary>
        /// <param name="result">The point it is, or null.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it has none.</returns>
        public bool IsDegenerate(out Entity3d result, Tolerance tolerance)
        {
            Path path = Path;
            double size = path switch
            {
                LinePath line => line.Vector.Length,
                ConicPath conic => Math.Max(conic.A, conic.B),
                _ => Furthest(Frame(path), Frame(path)[0]).Length,
            };
            result = size <= tolerance.EqualPoint ? new Position3d(path.Point(Math.Max(path.Start, 0.0))) : null;
            return result != null;
        }

        internal static Curve3d Wrap(Path path) =>
            path switch
            {
                SplinePath { Degree: 1, Weights: null, IsPeriodic: false } poly => new PolylineCurve3d(poly),
                SplinePath spline => new NurbCurve3d(spline),
                ConicPath { Circular: true } arc => new CircularArc3d(arc),
                ConicPath ellipse => new EllipticalArc3d(ellipse),
                ChainPath chain => new CompositeCurve3d(chain),
                OffsetPath offset => new OffsetCurve3d(offset),
                LinePath line when !double.IsFinite(line.Start) => new Line3d(line.Origin, line.Vector),
                LinePath line when !double.IsFinite(line.End) => new Ray3d(line.Origin, line.Vector),
                LinePath line => new LineSegment3d(line),
                _ => throw new InvalidOperationException(),
            };

        // What a curve keeps beside its path, turned round with it.
        internal virtual void TurnedRound() { }

        private protected override Entity3d Copy()
        {
            var copy = (Curve3d)MemberwiseClone();
            copy.Geometry = Geometry.Clone();
            return copy;
        }

        private protected override void Apply(Matrix3d transform) => Geometry.Transform(transform);

        private protected override bool Holds(Point3d point, Tolerance tolerance) =>
            Geometry.Point(Geometry.Closest(point)).DistanceTo(point) <= tolerance.EqualPoint;

        private protected override bool Same(Entity3d other, Tolerance tolerance)
        {
            Path a = Geometry;
            Path b = ((Curve3d)other).Geometry;
            if (a is LinePath one && b is LinePath two)
            {
                return one.Origin.IsEqualTo(two.Origin, tolerance) && one.Vector.IsEqualTo(two.Vector, tolerance);
            }

            // The same bounds, and the same points at places spread along them.
            double slack = tolerance.EqualPoint;
            if (Math.Abs(a.Start - b.Start) > slack || Math.Abs(a.End - b.End) > slack)
            {
                return false;
            }

            List<double> at = a.Breaks();
            foreach (double t in at)
            {
                if (!a.Point(t).IsEqualTo(b.Point(t), tolerance))
                {
                    return false;
                }
            }

            return true;
        }

        // A composite curve's plane, as AutoCAD 2021's: that of its first arc (its centre and normal) or first corner of two
        // straight curves (the corner, the normal against the turn), whichever comes first; the XY plane where it has none.
        private static bool Turning(ChainPath chain, out Plane plane, Tolerance tolerance)
        {
            Point3d origin = Point3d.Origin;
            Vector3d normal = Vector3d.ZAxis;
            for (int i = 0; i < chain.Parts.Count; i++)
            {
                if (chain.Parts[i] is ConicPath conic)
                {
                    origin = conic.Center;
                    normal = conic.Normal;
                    break;
                }

                if (i + 1 < chain.Parts.Count && chain.Parts[i] is LinePath one && chain.Parts[i + 1] is LinePath two)
                {
                    Vector3d turn = two.Vector.CrossProduct(one.Vector);
                    if (turn.Length > tolerance.EqualVector * one.Vector.Length * two.Vector.Length)
                    {
                        origin = one.Point(one.End);
                        normal = turn.GetNormal();
                        break;
                    }
                }
            }

            List<Point3d> points = Frame(chain);
            if (normal == Vector3d.ZAxis && origin == Point3d.Origin)
            {
                // Nothing turns: the XY plane where the curve lies in it, else any plane the points lie in.
                if (points.TrueForAll(p => Math.Abs(p.Z) <= tolerance.EqualPoint))
                {
                    plane = new Plane(origin, normal);
                    return true;
                }

                return Flat(points, out plane, tolerance);
            }

            foreach (Point3d point in points)
            {
                if (Math.Abs((point - origin).DotProduct(normal)) > tolerance.EqualPoint)
                {
                    plane = null;
                    return false;
                }
            }

            plane = new Plane(origin, normal);
            return true;
        }

        // The points that say where a curve lies: a spline's control points, else points along it.
        private static List<Point3d> Frame(Path path)
        {
            if (path is SplinePath spline)
            {
                return spline.Control;
            }

            List<double> at = path.Breaks();
            var points = at.ConvertAll(path.Point);
            for (int i = 0; i + 1 < at.Count; i++)
            {
                points.Add(path.Point(0.5 * (at[i] + at[i + 1])));
            }

            return points;
        }

        // The plane of points that lie in one, its normal facing up.
        private static bool Flat(List<Point3d> points, out Plane plane, Tolerance tolerance)
        {
            plane = null;
            Point3d first = points[0];
            Vector3d along = Furthest(points, first).GetNormal();
            var normal = default(Vector3d);
            foreach (Point3d point in points)
            {
                Vector3d across = along.CrossProduct(point - first);
                if (across.Length > normal.Length)
                {
                    normal = across;
                }
            }

            if (normal.Length <= tolerance.EqualPoint)
            {
                Vector3d square = Vector3d.ZAxis.CrossProduct(along);
                normal = square.Length > 1e-10 ? square : Vector3d.XAxis;
            }

            normal = normal.GetNormal();
            if (normal.Z < 0.0)
            {
                normal = -normal;
            }

            foreach (Point3d point in points)
            {
                if (Math.Abs((point - first).DotProduct(normal)) > tolerance.EqualPoint)
                {
                    return false;
                }
            }

            plane = new Plane(first, normal);
            return true;
        }

        private static Vector3d Furthest(List<Point3d> points, Point3d from)
        {
            var furthest = default(Vector3d);
            foreach (Point3d point in points)
            {
                if ((point - from).Length > furthest.Length)
                {
                    furthest = point - from;
                }
            }

            return furthest;
        }

        private static void Sample(Path path, double a, double b, double height, int depth, List<double> at)
        {
            Point3d from = path.Point(a);
            Vector3d chord = path.Point(b) - from;
            double worst = 0.0;
            for (int i = 1; i < 4; i++)
            {
                Vector3d away = path.Point(a + ((b - a) * i / 4.0)) - from;
                double along = chord.LengthSqrd > 0.0 ? away.DotProduct(chord) / chord.LengthSqrd : 0.0;
                worst = Math.Max(worst, (away - (chord * Math.Min(Math.Max(along, 0.0), 1.0))).Length);
            }

            if (worst > height && depth < 16)
            {
                double middle = 0.5 * (a + b);
                Sample(path, a, middle, height, depth + 1, at);
                Sample(path, middle, b, height, depth + 1, at);
            }
            else
            {
                at.Add(b);
            }
        }

        // The box that lies along a stretch of a straight curve, its base at the end asked first.
        private static BoundBlock3d Along(LinePath line, double start, double end)
        {
            Point3d from = line.Point(double.IsFinite(start) ? start : -BoxEnd);
            Point3d to = line.Point(double.IsFinite(end) ? end : BoxEnd);
            Vector3d u = start > end ? -line.Vector.GetNormal() : line.Vector.GetNormal();
            Vector3d v = (Vector3d.ZAxis.CrossProduct(u).Length > 1e-10 ? Vector3d.ZAxis : Vector3d.XAxis)
                .CrossProduct(u)
                .GetNormal();
            Vector3d w = u.CrossProduct(v);
            return new BoundBlock3d(
                from - (u * Pad) - (v * Pad) - (w * Pad),
                u * (from.DistanceTo(to) + (2.0 * Pad)),
                v * (2.0 * Pad),
                w * (2.0 * Pad)
            );
        }

        private BoundBlock3d Box(double from, double to)
        {
            Path path = Path;
            from = double.IsFinite(from) ? from : -BoxEnd;
            to = double.IsFinite(to) ? to : BoxEnd;
            var at = new List<double> { from, to };
            if (path is ConicPath conic)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    double turn = Math.Atan2(conic.Y[axis] * conic.B, conic.X[axis] * conic.A) - conic.Phase;
                    for (int i = 0; i < 2; i++)
                    {
                        double t = turn + (i * Math.PI);
                        t += Path.TwoPi * Math.Ceiling((from - t) / Path.TwoPi);
                        if (t < to)
                        {
                            at.Add(t);
                        }
                    }
                }
            }
            else if (path is not LinePath)
            {
                List<double> breaks = path.Breaks();
                for (int i = 0; i + 1 < breaks.Count; i++)
                {
                    // Of a stretch of the curve, only what lies on it.
                    double start = Math.Max(breaks[i], from);
                    double end = Math.Min(breaks[i + 1], to);
                    if (!(end > start))
                    {
                        continue;
                    }

                    at.Add(start);
                    for (int axis = 0; axis < 3; axis++)
                    {
                        double low = start;
                        double high = end;
                        double rise = path.Derivative(low + ((high - low) * 1e-9), 1)[axis];
                        if (rise * path.Derivative(high - ((high - low) * 1e-9), 1)[axis] < 0.0)
                        {
                            for (int k = 0; k < 60; k++)
                            {
                                double middle = 0.5 * (low + high);
                                if (rise * path.Derivative(middle, 1)[axis] > 0.0)
                                {
                                    low = middle;
                                }
                                else
                                {
                                    high = middle;
                                }
                            }

                            at.Add(low);
                        }
                    }
                }
            }

            var box = new BoundBlock3d();
            box.Start(path.Point(from));
            foreach (double t in at)
            {
                box.Extend(path.Point(t));
            }

            if (path is LinePath || path is ConicPath || path is OffsetPath)
            {
                box.Swell(Pad);
            }
            else if (path is ChainPath)
            {
                box.Swell(2.0 * Pad);
            }

            return box;
        }
    }
}
