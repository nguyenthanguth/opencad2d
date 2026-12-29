using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// An arc or a whole circle of the plane, as AutoCAD's <c>CircularArc2d</c>. Its angles count from
    /// <see cref="ReferenceVector"/>, to the left, or to the right where <see cref="IsClockWise"/>.
    /// </summary>
    public sealed class CircularArc2d : Curve2d
    {
        /// <summary>Makes the circle of radius 1 at the origin.</summary>
        public CircularArc2d()
            : this(Point2d.Origin, 1.0) { }

        /// <summary>Makes a whole circle.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="radius">The radius.</param>
        public CircularArc2d(Point2d center, double radius)
            : this(center, radius, 0.0, Path.TwoPi, Vector2d.XAxis, false) { }

        /// <summary>Makes an arc.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="radius">The radius.</param>
        /// <param name="startAngle">Radians.</param>
        /// <param name="endAngle">Radians.</param>
        /// <param name="referenceVector">Where the angles count from.</param>
        /// <param name="isClockWise">Whether they count to the right.</param>
        public CircularArc2d(
            Point2d center,
            double radius,
            double startAngle,
            double endAngle,
            Vector2d referenceVector,
            bool isClockWise
        )
            : base(new CircularArc3d(Made(center, radius, startAngle, endAngle, referenceVector, isClockWise))) { }

        /// <summary>Makes the arc between two points by its bulge or its height.</summary>
        /// <param name="startPoint">The start.</param>
        /// <param name="endPoint">The end.</param>
        /// <param name="bulge">
        /// The tangent of a quarter of the angle, or the height over the chord; to the left turn where more than nought.
        /// </param>
        /// <param name="bulgeFlag">True where <paramref name="bulge"/> is the height.</param>
        public CircularArc2d(Point2d startPoint, Point2d endPoint, double bulge, bool bulgeFlag)
            : base(new CircularArc3d(Bulged(startPoint, endPoint, bulge, bulgeFlag))) { }

        /// <summary>Makes the arc through three points.</summary>
        /// <param name="startPoint">The start.</param>
        /// <param name="point">A point between.</param>
        /// <param name="endPoint">The end.</param>
        public CircularArc2d(Point2d startPoint, Point2d point, Point2d endPoint)
            : base(new CircularArc3d(Conics.Through(Up(startPoint), Up(point), Up(endPoint)))) { }

        internal CircularArc2d(CircularArc3d space)
            : base(space) { }

        private ConicPath Round => (ConicPath)Path;

        /// <summary>Gets or sets the centre.</summary>
        public Point2d Center
        {
            get => Down(Round.Center);
            set => Round.Center = Up(value);
        }

        /// <summary>Gets or sets the radius.</summary>
        public double Radius
        {
            get => Round.A;
            set => Round.A = Round.B = Math.Abs(value);
        }

        /// <summary>Gets or sets the direction of angle nought, of length 1.</summary>
        public Vector2d ReferenceVector
        {
            get => Down(Round.X);
            set
            {
                ConicPath path = Round;
                bool clockwise = IsClockWise;
                Vector2d x = value.GetNormal();
                path.X = Up(x);
                path.Y = Up(Left(x, clockwise));
            }
        }

        /// <summary>Gets the angle of the start.</summary>
        public double StartAngle => Round.Start + Round.Phase;

        /// <summary>Gets the angle of the end.</summary>
        public double EndAngle => Round.End + Round.Phase;

        /// <summary>Gets whether it turns to the right.</summary>
        public bool IsClockWise => Round.Normal.Z < 0.0;

        /// <summary>Changes the two angles.</summary>
        /// <param name="startAngle">Radians.</param>
        /// <param name="endAngle">Radians.</param>
        public void SetAngles(double startAngle, double endAngle) => Round.SetAngles(startAngle, endAngle);

        /// <summary>Makes it the rest of its circle: from the same start to the same end, turning the other way.</summary>
        public void SetToComplement()
        {
            ConicPath path = Round;
            path.Y = -path.Y;
            path.SetAngles(Path.TwoPi - path.Start - path.Phase, Path.TwoPi - path.End - path.Phase);
        }

        /// <summary>Changes it to a whole circle.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="radius">The radius.</param>
        public void Set(Point2d center, double radius) =>
            Put(Made(center, radius, 0.0, Path.TwoPi, Vector2d.XAxis, false));

        /// <summary>Changes it to an arc.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="radius">The radius.</param>
        /// <param name="angle1">The start.</param>
        /// <param name="angle2">The end.</param>
        /// <param name="referenceVector">Where the angles count from.</param>
        /// <param name="isClockWise">Whether they count to the right.</param>
        public void Set(
            Point2d center,
            double radius,
            double angle1,
            double angle2,
            Vector2d referenceVector,
            bool isClockWise
        ) => Put(Made(center, radius, angle1, angle2, referenceVector, isClockWise));

        /// <summary>Changes it to the arc between two points.</summary>
        /// <param name="startPoint">The start.</param>
        /// <param name="endPoint">The end.</param>
        /// <param name="bulge">The bulge or the height.</param>
        /// <param name="bulgeFlag">True for the height.</param>
        public void Set(Point2d startPoint, Point2d endPoint, double bulge, bool bulgeFlag) =>
            Put(Bulged(startPoint, endPoint, bulge, bulgeFlag));

        /// <summary>Changes it to the arc through three points.</summary>
        /// <param name="startPoint">The start.</param>
        /// <param name="point">A point between.</param>
        /// <param name="endPoint">The end.</param>
        public void Set(Point2d startPoint, Point2d point, Point2d endPoint) =>
            Put(Conics.Through(Up(startPoint), Up(point), Up(endPoint)));

        /// <summary>
        /// Makes it the arc of a radius that touches two curves, a fillet, from the first to the second the short way.
        /// </summary>
        /// <param name="curve1">A curve with a start or an end.</param>
        /// <param name="curve2">Another.</param>
        /// <param name="radius">The radius; its sign does not count.</param>
        /// <param name="parameter1">Near which parameter of the first it shall touch.</param>
        /// <param name="parameter2">Near which parameter of the second.</param>
        /// <exception cref="InvalidOperationException">No arc of that radius touches both on the curves.</exception>
        public void Set(Curve2d curve1, Curve2d curve2, double radius, double parameter1, double parameter2) =>
            Put(Touching.Fillet(curve1.Space, curve2.Space, radius, parameter1, parameter2));

        /// <summary>Makes it the whole circle that touches three curves.</summary>
        /// <param name="curve1">A curve with a start or an end.</param>
        /// <param name="curve2">A second.</param>
        /// <param name="curve3">A third.</param>
        /// <param name="parameter1">Near which parameter of the first it shall touch.</param>
        /// <param name="parameter2">Near which parameter of the second.</param>
        /// <param name="parameter3">Near which parameter of the third.</param>
        /// <exception cref="InvalidOperationException">No circle touches all three on the curves.</exception>
        public void Set(
            Curve2d curve1,
            Curve2d curve2,
            Curve2d curve3,
            double parameter1,
            double parameter2,
            double parameter3
        ) => Put(Touching.Circle(curve1.Space, curve2.Space, curve3.Space, parameter1, parameter2, parameter3));

        /// <summary>The line through a point square to the radius to it.</summary>
        /// <param name="point">A point of the circle.</param>
        /// <returns>A new line.</returns>
        public Line2d GetTangent(Point2d point) => GetTangent(point, Tolerance.Global);

        /// <summary>The line through a point square to the radius to it, running against the arc's turn.</summary>
        /// <param name="point">A point of the circle.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new line.</returns>
        public Line2d GetTangent(Point2d point, Tolerance tolerance) =>
            new(point, Down(((CircularArc3d)Space).GetTangent(Up(point), tolerance).Direction));

        /// <summary>Whether a point is inside the circle, and not on it.</summary>
        /// <param name="point">The point.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point2d point) => IsInside(point, Tolerance.Global);

        /// <summary>Whether a point is inside the circle, and not on it.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point2d point, Tolerance tolerance) =>
            ((CircularArc3d)Space).IsInside(Up(point), tolerance);

        /// <summary>Where the arc meets a straight curve.</summary>
        /// <param name="line">The straight curve.</param>
        /// <returns>See <see cref="CircularArc3d.IntersectWith(LinearEntity3d, Tolerance)"/>.</returns>
        public Point2d[] IntersectWith(LinearEntity2d line) => IntersectWith(line, Tolerance.Global);

        /// <summary>Where the arc meets a straight curve.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null.</returns>
        public Point2d[] IntersectWith(LinearEntity2d line, Tolerance tolerance) =>
            LinearEntity2d.Down(((CircularArc3d)Space).IntersectWith((LinearEntity3d)line.Space, tolerance));

        /// <summary>Where two arcs meet.</summary>
        /// <param name="arc">The other.</param>
        /// <returns>One or two points, or null.</returns>
        public Point2d[] IntersectWith(CircularArc2d arc) => IntersectWith(arc, Tolerance.Global);

        /// <summary>Where two arcs meet.</summary>
        /// <param name="arc">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null.</returns>
        public Point2d[] IntersectWith(CircularArc2d arc, Tolerance tolerance) =>
            LinearEntity2d.Down(((CircularArc3d)Space).IntersectWith((CircularArc3d)arc.Space, tolerance));

        private static Vector2d Left(Vector2d x, bool clockwise) =>
            clockwise ? new Vector2d(x.Y, -x.X) : new Vector2d(-x.Y, x.X);

        private static ConicPath Made(
            Point2d center,
            double radius,
            double start,
            double end,
            Vector2d reference,
            bool clockwise
        )
        {
            Vector2d x = reference.GetNormal();
            double r = Math.Abs(radius);
            return new ConicPath(Up(center), Up(x), Up(Left(x, clockwise)), r, r, start, end) { Circular = true };
        }

        private static ConicPath Bulged(Point2d from, Point2d to, double value, bool height)
        {
            double half = 0.5 * from.GetDistanceTo(to);
            double bulge = height ? value / half : value;
            if (!(half > 0.0) || bulge == 0.0 || !double.IsFinite(bulge))
            {
                // What AutoCAD 2021 gives where there is no arc to make.
                return Made(new Point2d(0.5, 0.0), 0.5, 0.0, Math.PI, Vector2d.XAxis, true);
            }

            Vector2d chord = (to - from) / (2.0 * half);
            var left = new Vector2d(-chord.Y, chord.X);

            // From the middle of the chord to the centre, to the left for an arc that turns left by less than a half.
            double toCenter = half * (1.0 - (bulge * bulge)) / (2.0 * bulge);
            Point2d center = from + (chord * half) + (left * toCenter);
            double radius = half * (1.0 + (bulge * bulge)) / (2.0 * Math.Abs(bulge));
            return Made(center, radius, 0.0, 4.0 * Math.Atan(Math.Abs(bulge)), from - center, bulge < 0.0);
        }

        private void Put(ConicPath path)
        {
            ConicPath mine = Round;
            mine.Center = path.Center;
            mine.X = path.X;
            mine.Y = path.Y;
            mine.A = path.A;
            mine.B = path.B;
            mine.Start = path.Start;
            mine.End = path.End;
            mine.Phase = path.Phase;
        }
    }

    /// <summary>An arc of an ellipse of the plane or a whole one, as AutoCAD's <c>EllipticalArc2d</c>.</summary>
    public sealed class EllipticalArc2d : Curve2d
    {
        /// <summary>Makes the circle of radius 1 at the origin as an ellipse.</summary>
        public EllipticalArc2d()
            : this(Point2d.Origin, Vector2d.XAxis, Vector2d.YAxis, 1.0, 1.0) { }

        /// <summary>Makes the ellipse that is a circular arc.</summary>
        /// <param name="arc">The arc.</param>
        public EllipticalArc2d(CircularArc2d arc)
            : base(new EllipticalArc3d(Copied(arc))) { }

        /// <summary>Makes a whole ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The first axis.</param>
        /// <param name="minorAxis">The second; to the right of the first for an ellipse that turns right.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        public EllipticalArc2d(
            Point2d center,
            Vector2d majorAxis,
            Vector2d minorAxis,
            double majorRadius,
            double minorRadius
        )
            : this(center, majorAxis, minorAxis, majorRadius, minorRadius, 0.0, Path.TwoPi) { }

        /// <summary>Makes an arc of an ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The first axis.</param>
        /// <param name="minorAxis">The second.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        /// <param name="startAngle">The parameter of the start.</param>
        /// <param name="endAngle">The parameter of the end.</param>
        public EllipticalArc2d(
            Point2d center,
            Vector2d majorAxis,
            Vector2d minorAxis,
            double majorRadius,
            double minorRadius,
            double startAngle,
            double endAngle
        )
            : base(
                new EllipticalArc3d(
                    Up(center),
                    Up(majorAxis),
                    Up(minorAxis),
                    majorRadius,
                    minorRadius,
                    startAngle,
                    endAngle
                )
            ) { }

        internal EllipticalArc2d(EllipticalArc3d space)
            : base(space) { }

        private ConicPath Oval => (ConicPath)Path;

        private EllipticalArc3d Solid => (EllipticalArc3d)Space;

        /// <summary>Gets or sets the centre.</summary>
        public Point2d Center
        {
            get => Down(Oval.Center);
            set => Oval.Center = Up(value);
        }

        /// <summary>Gets or sets half the length along the first axis.</summary>
        public double MajorRadius
        {
            get => Oval.A;
            set => Oval.A = Math.Abs(value);
        }

        /// <summary>Gets or sets half the length along the second axis.</summary>
        public double MinorRadius
        {
            get => Oval.B;
            set => Oval.B = Math.Abs(value);
        }

        /// <summary>Gets the first axis, of length 1.</summary>
        public Vector2d MajorAxis => Down(Oval.X);

        /// <summary>Gets the second axis, of length 1.</summary>
        public Vector2d MinorAxis => Down(Oval.Y);

        /// <summary>Gets the parameter of the start.</summary>
        public double StartAngle => Oval.Start + Oval.Phase;

        /// <summary>Gets the parameter of the end.</summary>
        public double EndAngle => Oval.End + Oval.Phase;

        /// <summary>Gets whether it turns to the right.</summary>
        public bool IsClockWise => Oval.Normal.Z < 0.0;

        /// <summary>Changes the two bounds.</summary>
        /// <param name="startAngle">The start.</param>
        /// <param name="endAngle">The end.</param>
        public void SetAngles(double startAngle, double endAngle) => Oval.SetAngles(startAngle, endAngle);

        /// <summary>Changes the two axes.</summary>
        /// <param name="majorAxis">The first.</param>
        /// <param name="minorAxis">The second.</param>
        public void SetAxes(Vector2d majorAxis, Vector2d minorAxis) => Solid.SetAxes(Up(majorAxis), Up(minorAxis));

        /// <summary>Changes it to a circular arc.</summary>
        /// <param name="arc">The arc.</param>
        public void Set(CircularArc2d arc)
        {
            ConicPath path = Copied(arc);
            Solid.Set(path.Center, path.X, path.Y, path.A, path.B, path.Start, path.End);
        }

        /// <summary>Changes it to a whole ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The first axis.</param>
        /// <param name="minorAxis">The second.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        public void Set(
            Point2d center,
            Vector2d majorAxis,
            Vector2d minorAxis,
            double majorRadius,
            double minorRadius
        ) => Set(center, majorAxis, minorAxis, majorRadius, minorRadius, 0.0, Path.TwoPi);

        /// <summary>Changes it to an arc of an ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The first axis.</param>
        /// <param name="minorAxis">The second.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        /// <param name="startAngle">The start.</param>
        /// <param name="endAngle">The end.</param>
        public void Set(
            Point2d center,
            Vector2d majorAxis,
            Vector2d minorAxis,
            double majorRadius,
            double minorRadius,
            double startAngle,
            double endAngle
        ) => Solid.Set(Up(center), Up(majorAxis), Up(minorAxis), majorRadius, minorRadius, startAngle, endAngle);

        /// <summary>Whether both radii are one.</summary>
        /// <returns>True where they are.</returns>
        public bool IsCircular() => Solid.IsCircular();

        /// <summary>Whether both radii are one.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsCircular(Tolerance tolerance) => Solid.IsCircular(tolerance);

        /// <summary>Whether a point is inside the whole ellipse.</summary>
        /// <param name="point">The point.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point2d point) => Solid.IsInside(Up(point));

        /// <summary>Whether a point is inside the whole ellipse.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point2d point, Tolerance tolerance) => Solid.IsInside(Up(point), tolerance);

        /// <summary>Where the ellipse meets a straight curve.</summary>
        /// <param name="line">The straight curve.</param>
        /// <returns>One or two points, or null.</returns>
        public Point2d[] IntersectWith(LinearEntity2d line) => IntersectWith(line, Tolerance.Global);

        /// <summary>Where the ellipse meets a straight curve.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null.</returns>
        public Point2d[] IntersectWith(LinearEntity2d line, Tolerance tolerance) =>
            LinearEntity2d.Down(Solid.IntersectWith((LinearEntity3d)line.Space, tolerance));

        private static ConicPath Copied(CircularArc2d arc)
        {
            var path = (ConicPath)arc.Path.Clone();
            path.Circular = false;
            return path;
        }
    }
}
