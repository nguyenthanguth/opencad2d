using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An entity that runs along a path, as AutoCAD's <c>Curve</c>. A parameter is AutoCAD's: of a line the length from its
    /// start, of a circle or an arc the angle, of a polyline the number of the segment and the part of it, of a spline its
    /// knots.
    /// </summary>
    public abstract partial class Curve : Entity
    {
        private protected Curve(DxfEntity own)
            : base(own) { }

        private protected Curve(Database database, ulong handle)
            : base(database, handle) { }

        private DxfCurve Way => (DxfCurve)Dxf;

        /// <summary>Gets or sets the start; a line, a ray and an xline alone are moved by it.</summary>
        /// <exception cref="NotImplementedException">A kind whose start is not set.</exception>
        public virtual Point3d StartPoint
        {
            get
            {
                Started();

                if (Way is DxfXline)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                return Point(c => c.StartPoint);
            }
            set => SetStart(value);
        }

        /// <summary>Gets or sets the end; a line alone is moved by it.</summary>
        /// <exception cref="NotImplementedException">A kind whose end is not set.</exception>
        public virtual Point3d EndPoint
        {
            get
            {
                Started();
                Ended();
                return Point(c => c.EndPoint);
            }
            set => SetEnd(value);
        }

        /// <summary>Gets the parameter of the start.</summary>
        public virtual double StartParam
        {
            get
            {
                Started();

                if (Way is DxfXline)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                return Ask(c => c.StartParam);
            }
        }

        /// <summary>Gets the parameter of the end.</summary>
        public virtual double EndParam
        {
            get
            {
                Started();
                Ended();
                return Way is DxfArc arc && Whole(arc) ? arc.StartAngle : Ask(c => c.EndParam);
            }
        }

        /// <summary>Gets whether the curve ends where it starts.</summary>
        public new bool Closed => Way.Closed;

        /// <summary>Gets whether the curve runs on round past its end.</summary>
        public virtual bool IsPeriodic => Way is DxfPolyline line ? line.Closed : Way is DxfEllipse || Way.IsPeriodic;

        /// <summary>Gets the area the curve encloses, closed by a straight line from its end to its start where open.</summary>
        public virtual double Area
        {
            get
            {
                Ended();

                if (Way is DxfArc arc && Whole(arc))
                {
                    return 0.0;
                }

                if (Way is DxfPolyline3d space)
                {
                    return InPlane(space);
                }

                return Way is DxfPolyline line && line.NumberOfVertices == 0 ? 0.0 : Ask(c => c.Area);
            }
        }

        /// <summary>Gets a spline of the same shape, in no drawing.</summary>
        /// <exception cref="Runtime.Exception">eNotApplicable for a lightweight polyline, a ray and an xline.</exception>
        public virtual Spline Spline
        {
            get
            {
                if (Way is DxfPolyline || Way is DxfRay || Way is DxfXline)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                if (Way is DxfCircle { Radius: <= 0.0 } || Way is DxfArc { Radius: <= 0.0 })
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                // A spline's own is itself again, fit points and all.
                if (Way is DxfSpline own)
                {
                    return (Spline)Detached((DxfSpline)own.Clone());
                }

                if (Way is DxfLine line && !(line.Length > 0.0))
                {
                    throw new Exception(ErrorStatus.DegenerateGeometry);
                }

                // A line's runs from 0 to 1.
                return (Spline)Detached(
                    Way is DxfLine straight
                        ? Wrapping.Made(() =>
                            new DxfSpline(
                                1,
                                false,
                                false,
                                false,
                                new[] { straight.StartPoint, straight.EndPoint },
                                new[] { 0.0, 0.0, 1.0, 1.0 },
                                null,
                                1e-10,
                                1e-10
                            )
                        )
                        : Ask(c => c.Spline)
                );
            }
        }

        /// <summary>Gets the point at a parameter.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>The point.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput off the curve.</exception>
        public virtual Point3d GetPointAtParameter(double value)
        {
            Started();

            switch (Way)
            {
                case DxfRay ray:
                    return Wrapping.From(ray.BasePoint) + (Wrapping.From(ray.UnitDir) * value);
                case DxfXline xline:
                    return Wrapping.From(xline.BasePoint) + (Wrapping.From(xline.UnitDir) * value);
                case DxfCircle _:
                    return Point(c => c.GetPointAtParameter(InTurn(value)));
                case DxfArc arc:
                    return Point(c => c.GetPointAtParameter(InArc(arc, value)));
                case DxfEllipse oval:
                    return Wrapping.From(oval.Center) + At(oval, value, 0);
                case DxfLine line:
                    Within(value, line.Length, 1e-14 * (1.0 + line.Length));
                    break;
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    OnChain(value);
                    break;
            }

            return Point(c => c.GetPointAtParameter(value));
        }

        /// <summary>Gets the parameter of a point of the curve.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The parameter.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a point off the curve.</exception>
        public virtual double GetParameterAtPoint(Point3d point)
        {
            Started();
            Touches(point);
            return Found(c => c.GetParameterAtPoint(Wrapping.To(point)));
        }

        /// <summary>Gets the length from the start to a parameter.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>Drawing units.</returns>
        public virtual double GetDistanceAtParameter(double value)
        {
            Started();

            // AutoCAD 2021 reads a parameter of a line, a ray, an xline and an arc as it is, past the ends too.
            switch (Way)
            {
                case DxfLine _:
                    return value;
                case DxfRay _:
                case DxfXline _:
                    return Math.Abs(value);
                case DxfArc arc:
                    return arc.Radius * (value - arc.StartAngle);
                case DxfCircle circle:
                    return circle.Radius * value;
                case DxfEllipse _:
                case DxfSpline _:
                    // Past the ends of an ellipse or a spline: the ends'.
                    return Ask(c => c.GetDistanceAtParameter(Math.Min(Math.Max(value, c.StartParam), c.EndParam)));
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    OnChain(value);
                    return Ask(c => c.GetDistanceAtParameter(value));
                default:
                    return Ask(c => c.GetDistanceAtParameter(value));
            }
        }

        /// <summary>Gets the parameter at a length from the start.</summary>
        /// <param name="dist">Drawing units.</param>
        /// <returns>The parameter.</returns>
        public virtual double GetParameterAtDistance(double dist)
        {
            Started();

            switch (Way)
            {
                case DxfLine _:
                case DxfRay _:
                case DxfXline _:
                    return dist;
                case DxfArc arc:
                    return arc.StartAngle + (dist / arc.Radius);
                case DxfCircle circle:
                    double round = 2.0 * Math.PI * circle.Radius;
                    double on = dist < 0.0 || dist > round ? dist - (round * Math.Floor(dist / round)) : dist;
                    return on / circle.Radius;
                case DxfEllipse oval:
                    return OnEllipse(oval, dist);
                case DxfSpline spline:
                    // Past either end of a spline AutoCAD 2021 gives the start.
                    double whole = spline.GetDistanceAtParameter(spline.EndParam);
                    return dist < 0.0 || dist > whole + PastSpline
                        ? spline.StartParam
                        : Ask(c => c.GetParameterAtDistance(Math.Min(dist, whole)));
                case DxfPolyline _:
                case DxfPolyline2d _:
                    double along = AlongChain(dist);
                    return Ask(c => c.GetParameterAtDistance(along));
                case DxfPolyline3d _ when dist < 0.0:
                    // Below the start of a 3D polyline AutoCAD 2021 runs on along its first segment.
                    double first = Ask(c => c.GetDistanceAtParameter(Math.Min(1.0, c.EndParam)));
                    return first > 0.0 ? dist / first : throw new Exception(ErrorStatus.InvalidInput);
                case DxfPolyline3d _:
                    double on3 = AlongChain(dist);
                    return Ask(c => c.GetParameterAtDistance(on3));
                default:
                    return Ask(c => c.GetParameterAtDistance(dist));
            }
        }

        /// <summary>Gets the length from the start to a point of the curve.</summary>
        /// <param name="point">The point.</param>
        /// <returns>Drawing units.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a point off the curve.</exception>
        public virtual double GetDistAtPoint(Point3d point)
        {
            Started();
            Touches(point);
            double found = Found(c => c.GetDistAtPoint(Wrapping.To(point)));

            // The start of a circle is its end: AutoCAD 2021 gives 0 there.
            return Way is DxfCircle circle && found > (2.0 * Math.PI * circle.Radius) - 1e-10 ? 0.0 : found;
        }

        /// <summary>Gets the point at a length from the start.</summary>
        /// <param name="value">Drawing units.</param>
        /// <returns>The point.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput past an end.</exception>
        public virtual Point3d GetPointAtDist(double value)
        {
            Started();

            switch (Way)
            {
                case DxfCircle _:
                case DxfRay _:
                case DxfXline _:
                    return GetPointAtParameter(GetParameterAtDistance(value));
                case DxfEllipse oval:
                    return Wrapping.From(oval.Center) + At(oval, OnEllipse(oval, value), 0);
                case DxfSpline spline:
                    double length = spline.GetDistanceAtParameter(spline.EndParam);
                    return value < 0.0 || value > length + PastSpline
                        ? StartPoint
                        : Point(c => c.GetPointAtDist(Math.Min(value, length)));
                case DxfLine line:
                    Within(value, line.Length, 1e-14 * (1.0 + line.Length));
                    break;
                case DxfArc arc:
                    // Past an end AutoCAD 2021 takes the angle round the circle, and refuses one off the arc.
                    double sweep = arc.Radius * (Whole(arc) ? 0.0 : arc.TotalAngle);

                    if (value < -1e-10 || value > sweep + 1e-10)
                    {
                        return GetPointAtParameter(arc.StartAngle + (value / arc.Radius));
                    }

                    break;
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    double along = AlongChain(value);
                    return Point(c => c.GetPointAtDist(along));
            }

            return Point(c => c.GetPointAtDist(value));
        }

        /// <summary>Gets the first derivative at a parameter: how the point runs as the parameter grows.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>The vector, of the length the parameter gives it: a line's is its delta.</returns>
        public virtual Vector3d GetFirstDerivative(double value)
        {
            Started();

            switch (Way)
            {
                case DxfLine line:
                    return Wrapping.From(line.Delta);
                case DxfRay ray:
                    return Wrapping.From(ray.UnitDir);
                case DxfXline xline:
                    return Wrapping.From(xline.UnitDir);
                case DxfCircle _:
                    return Wrapping.From(Ask(c => c.GetFirstDerivative(InTurn(value))));
                case DxfArc arc:
                    return Wrapping.From(Ask(c => c.GetFirstDerivative(InArc(arc, value))));
                case DxfEllipse oval:
                    return At(oval, value, 1);
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    OnChain(value);
                    break;
            }

            return Wrapping.From(Ask(c => c.GetFirstDerivative(value))) / Swept(value, 1);
        }

        /// <summary>Gets the first derivative at a point of the curve.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The vector.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a point off the curve.</exception>
        public virtual Vector3d GetFirstDerivative(Point3d point) =>
            // A ray and an xline have the one derivative, wherever the point.
            Way is DxfRay
            || Way is DxfXline
                ? GetFirstDerivative(0.0)
                : GetFirstDerivative(GetParameterAtPoint(point));

        /// <summary>Gets the second derivative at a parameter.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>The vector; none for a straight curve.</returns>
        public virtual Vector3d GetSecondDerivative(double value)
        {
            Started();

            switch (Way)
            {
                case DxfLine _:
                case DxfRay _:
                case DxfXline _:
                    return new Vector3d(0.0, 0.0, 0.0);
                case DxfCircle _:
                    return Wrapping.From(Ask(c => c.GetSecondDerivative(InTurn(value))));
                case DxfArc arc:
                    return Wrapping.From(Ask(c => c.GetSecondDerivative(InArc(arc, value))));
                case DxfEllipse oval:
                    return At(oval, value, 2);
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    OnChain(value);
                    break;
            }

            return Wrapping.From(Ask(c => c.GetSecondDerivative(value))) / Swept(value, 2);
        }

        /// <summary>Gets the second derivative at a point of the curve.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The vector.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a point off the curve.</exception>
        public virtual Vector3d GetSecondDerivative(Point3d point) =>
            Way is DxfRay || Way is DxfXline
                ? GetSecondDerivative(0.0)
                : GetSecondDerivative(GetParameterAtPoint(point));

        /// <summary>Gets the point of the curve nearest a point.</summary>
        /// <param name="givenPoint">The point.</param>
        /// <param name="extend">Whether the curve is taken past its ends.</param>
        /// <returns>The point of the curve.</returns>
        public virtual Point3d GetClosestPointTo(Point3d givenPoint, bool extend)
        {
            Started();
            return Point(c => c.GetClosestPointTo(Wrapping.To(givenPoint), extend));
        }

        /// <summary>Gets the point of the curve nearest a point as seen along a direction.</summary>
        /// <param name="givenPoint">The point.</param>
        /// <param name="direction">The direction of sight.</param>
        /// <param name="extend">Whether the curve is taken past its ends.</param>
        /// <returns>The point of the curve.</returns>
        public virtual Point3d GetClosestPointTo(Point3d givenPoint, Vector3d direction, bool extend)
        {
            Started();
            GeoPoint3? found = LispDrawing.ClosestPointAlong(
                Way,
                Wrapping.To(givenPoint),
                Wrapping.To(direction),
                extend
            );
            return found.HasValue ? Wrapping.From(found.Value) : throw new Exception(ErrorStatus.InvalidInput);
        }

        /// <summary>
        /// Gets the curves a distance to one side, in no drawing: outward of a circle for a positive distance, to the right
        /// of the way of a line.
        /// </summary>
        /// <param name="offsetDist">Drawing units.</param>
        /// <returns>The curves.</returns>
        public virtual DBObjectCollection GetOffsetCurves(double offsetDist)
        {
            Started();

            if (Way is DxfRay || Way is DxfXline)
            {
                return Shifted(AsLine(offsetDist));
            }

            if (Way is DxfPolyline3d)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            if (offsetDist == 0.0 && (Way is DxfEllipse || Way is DxfSpline))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DBObjectCollection made = Curves(Ask(c => c.GetOffsetCurves(offsetDist)));
            return made.Count == 0 && Way is DxfEllipse ? throw new Exception(ErrorStatus.InvalidOffset) : made;
        }

        /// <summary>Gets the curves a distance to one side in the plane of a normal, for a line, a spline, a ray and an xline.</summary>
        /// <param name="normal">The normal of the plane.</param>
        /// <param name="offsetDist">Drawing units.</param>
        /// <returns>The curves.</returns>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for any other kind, as in AutoCAD.</exception>
        public virtual DBObjectCollection GetOffsetCurvesGivenPlaneNormal(Vector3d normal, double offsetDist)
        {
            if (!(Way is DxfLine || Way is DxfSpline || Way is DxfRay || Way is DxfXline))
            {
                throw new Exception(ErrorStatus.NotImplementedYet);
            }

            // AutoCAD 2021 never comes back from a spline with a normal of no length; it is refused as a line's is.
            if (normal.Length < 1e-10)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return Way is DxfSpline
                ? Curves(Ask(c => c.GetOffsetCurvesGivenPlaneNormal(Wrapping.To(normal), offsetDist)))
                : Beside(normal, offsetDist);
        }

        /// <summary>Gets the pieces the curve is cut into at parameters, in no drawing; the curve stays.</summary>
        /// <param name="value">The parameters.</param>
        /// <returns>The pieces in the order of the curve.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a parameter off the curve, or for none.</exception>
        public virtual DBObjectCollection GetSplitCurves(DoubleCollection value)
        {
            ArgumentNullException.ThrowIfNull(value);
            Started();
            var parameters = new double[value.Count];

            for (int i = 0; i < parameters.Length; i++)
            {
                parameters[i] = value[i];
            }

            if (parameters.Length == 0)
            {
                Modelled<int>(() => throw new Exception(ErrorStatus.InvalidInput));
            }

            return Split(parameters);
        }

        /// <summary>Gets the pieces the curve is cut into at points of it, in no drawing.</summary>
        /// <param name="points">The points.</param>
        /// <returns>The pieces.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a point off the curve, or for none.</exception>
        public virtual DBObjectCollection GetSplitCurves(Point3dCollection points)
        {
            ArgumentNullException.ThrowIfNull(points);
            Started();
            var at = new List<GeoPoint3>();

            foreach (Point3d point in points)
            {
                at.Add(Wrapping.To(point));
            }

            // AutoCAD 2021 cuts a circle at one point nowhere, though at one parameter it does.
            if (at.Count == 0 || (at.Count == 1 && Way is DxfCircle))
            {
                Modelled<int>(() => throw new Exception(ErrorStatus.InvalidInput));
            }

            return Split(at.ConvertAll(point => Found(c => c.GetParameterAtPoint(point))));
        }

        /// <summary>Turns the curve round, so that it starts where it ended.</summary>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for an ellipse, a ray and an xline, as in AutoCAD.</exception>
        public virtual void ReverseCurve()
        {
            if (Way is DxfEllipse || Way is DxfRay || Way is DxfXline)
            {
                throw new Exception(ErrorStatus.NotImplementedYet);
            }

            Started();

            if (Way is DxfPolyline { Closed: true })
            {
                Change<DxfPolyline>(Turn);
                return;
            }

            Change<DxfCurve>(c => c.ReverseCurve());
        }

        /// <summary>Takes the curve on to a parameter past one of its ends.</summary>
        /// <param name="newParameter">The parameter.</param>
        public virtual void Extend(double newParameter)
        {
            Extensible();

            switch (Way)
            {
                case DxfLine line:
                    // AutoCAD 2021 moves the end to any parameter above 0, the start to one below.
                    GeoPoint3 at = line.StartPoint + (line.Delta * (newParameter / line.Length));
                    Change<DxfLine>(l =>
                    {
                        if (newParameter > 0.0)
                        {
                            l.EndPoint = at;
                        }
                        else
                        {
                            l.StartPoint = at;
                        }
                    });
                    break;
                case DxfArc arc:
                    double from = arc.StartAngle;
                    double to = arc.EndParam;

                    if (InTurn(newParameter - from) <= to - from)
                    {
                        throw new Exception(ErrorStatus.InvalidInput);
                    }

                    Change<DxfArc>(a =>
                    {
                        if (newParameter > to)
                        {
                            a.EndAngle = InTurn(newParameter);
                        }
                        else
                        {
                            a.StartAngle = InTurn(newParameter);
                        }
                    });
                    break;
                case DxfRay _:
                case DxfXline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    throw new Exception(ErrorStatus.NotApplicable);
                default:
                    Modelled(() =>
                    {
                        Change<DxfCurve>(c => c.Extend(newParameter));
                        return 0;
                    });
                    break;
            }
        }

        /// <summary>Takes one end of the curve to a point.</summary>
        /// <param name="extendStart">Whether it is the start.</param>
        /// <param name="toPoint">The point.</param>
        public virtual void Extend(bool extendStart, Point3d toPoint)
        {
            Extensible();

            if (Way is DxfRay || Way is DxfXline)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            Modelled(() =>
            {
                Change<DxfCurve>(c => c.Extend(extendStart, Wrapping.To(toPoint)));
                return 0;
            });
        }

        /// <summary>Gets the curve seen on a plane along a direction, in no drawing.</summary>
        /// <param name="planeToProjectOn">The plane.</param>
        /// <param name="projectionDirection">The direction of sight.</param>
        /// <returns>The curve on the plane.</returns>
        public virtual Curve GetProjectedCurve(Plane planeToProjectOn, Vector3d projectionDirection)
        {
            ArgumentNullException.ThrowIfNull(planeToProjectOn);
            Started();
            var plane = new GeoPlane3(Wrapping.To(planeToProjectOn.PointOnPlane), Wrapping.To(planeToProjectOn.Normal));
            return Modelled(() =>
                (Curve)Detached(Ask(c => c.GetProjectedCurve(plane, Wrapping.To(projectionDirection))))
            );
        }

        /// <summary>Gets the curve seen on a plane along its normal, in no drawing.</summary>
        /// <param name="planeToProjectOn">The plane.</param>
        /// <returns>The curve on the plane.</returns>
        public virtual Curve GetOrthoProjectedCurve(Plane planeToProjectOn)
        {
            ArgumentNullException.ThrowIfNull(planeToProjectOn);
            return GetProjectedCurve(planeToProjectOn, planeToProjectOn.Normal);
        }

        // What moves an end: a line's both, the base of a ray.
        private protected virtual void SetStart(Point3d value) => throw new NotImplementedException();

        private protected virtual void SetEnd(Point3d value) => throw new NotImplementedException();

        // What the library refuses with an ArgumentException is AutoCAD's eInvalidInput.
        private protected T Ask<T>(Func<DxfCurve, T> ask) => Wrapping.Made(() => ask((DxfCurve)Dxf));

        private protected Point3d Point(Func<DxfCurve, GeoPoint3> ask) => Wrapping.From(Ask(ask));

        private static DBObjectCollection Curves(IReadOnlyList<DxfCurve> made)
        {
            var curves = new DBObjectCollection();

            foreach (DxfCurve curve in made)
            {
                curves.Add(Detached(curve));
            }

            return curves;
        }

        // A lightweight polyline of no vertices and a spline of no points are nowhere; so is a 2D polyline of none, which
        // AutoCAD 2021 refuses with another status.
        private void Started()
        {
            DxfDBObject own = Dxf;

            if (own is DxfPolyline { NumberOfVertices: 0 } || own is DxfSpline { IsNull: true })
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }

            if (own is DxfPolyline2d old && !old.GetEnumerator().MoveNext())
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }
        }

        // A ray and an xline have no end.
        private void Ended()
        {
            if (Dxf is DxfRay || Dxf is DxfXline)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }
        }

        private void Extensible()
        {
            if (Dxf is DxfCircle)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }
        }

        // As AutoCAD 2021: one place cuts a whole ellipse nowhere, and a closed polyline at it and at its start.
        private DBObjectCollection Split(IReadOnlyList<double> parameters)
        {
            if (Dxf is DxfCircle circle)
            {
                return Cut(circle, parameters);
            }

            if (Dxf is DxfEllipse { Closed: true } oval)
            {
                parameters = Round(oval, parameters);
            }

            if (
                Dxf is DxfPolyline { Closed: true } line
                && parameters.Count == 1
                && parameters[0] > 1e-10
                && parameters[0] < line.NumberOfVertices - 1e-10
            )
            {
                var open = (DxfPolyline)line.Clone();
                Refusals.Run(() =>
                {
                    open.AddVertexAt(open.NumberOfVertices, open.GetPoint2dAt(0), 0.0, 0.0, 0.0);
                    open.Closed = false;
                });
                return Curves(Wrapping.Made(() => open.GetSplitCurves(parameters)));
            }

            return Modelled(() => Curves(Ask(c => c.GetSplitCurves(parameters))));
        }

        // A circle cut at parameters, any turn of them: an arc from each to the next, round to the first. Of one place alone
        // the arc goes from it to itself, which AutoCAD 2021 reads as an arc of no length.
        private static DBObjectCollection Cut(DxfCircle circle, IReadOnlyList<double> parameters)
        {
            var at = new List<double>(parameters);
            at.Sort();

            for (int i = at.Count - 1; i > 0; i--)
            {
                if (at[i] == at[i - 1])
                {
                    at.RemoveAt(i);
                }
            }

            var pieces = new List<DxfCurve>();

            for (int i = 0; i < at.Count; i++)
            {
                double from = InTurn(at[i]);
                var piece = (DxfArc)
                    Wrapping.Made(() => circle.GetSplitCurves(new[] { from, InTurn(from + Math.PI) }))[0];
                double to = InTurn(at[(i + 1) % at.Count]);
                Refusals.Run(() =>
                {
                    piece.StartAngle = from;
                    piece.EndAngle = to;
                });
                pieces.Add(piece);
            }

            return Curves(pieces);
        }

        // The parameters of a whole ellipse taken round to its own turn; two places of it at least, or nothing is cut.
        private static List<double> Round(DxfEllipse oval, IReadOnlyList<double> parameters)
        {
            double start = oval.StartParam;
            double end = oval.EndParam;
            var at = new List<double>();
            bool two = false;

            foreach (double parameter in parameters)
            {
                double value = parameter >= start && parameter <= end ? parameter : start + InTurn(parameter - start);
                at.Add(value);
                double apart = InTurn(value - at[0]);
                two |= apart > 1e-10 && apart < (2.0 * Math.PI) - 1e-10;
            }

            return two ? at : throw new Exception(ErrorStatus.GeneralModelingFailure);
        }

        // An ellipse and a spline answer eGeneralModelingFailure where the other kinds answer eInvalidInput.
        private T Modelled<T>(Func<T> ask)
        {
            try
            {
                return ask();
            }
            catch (Exception refused)
                when (refused.ErrorStatus is ErrorStatus.InvalidInput or ErrorStatus.NotApplicable
                    && (Dxf is DxfEllipse || Dxf is DxfSpline)
                )
            {
                throw new Exception(ErrorStatus.GeneralModelingFailure);
            }
        }

        private double Found(Func<DxfCurve, double> ask) => Modelled(() => Ask(ask));

        // AutoCAD 2021 refuses a point 1e-10 off a curve, but takes one 1e-7 off an ellipse, a spline or a lightweight
        // polyline; a straight or a round curve is taken as far as it goes, and a lightweight polyline does not look at
        // the height above its plane.
        private void Touches(Point3d point)
        {
            bool endless = Way is DxfLine || Way is DxfRay || Way is DxfXline || Way is DxfArc || Way is DxfCircle;
            Vector3d off = Point(c => c.GetClosestPointTo(Wrapping.To(point), endless)) - point;

            if (Way is DxfPolyline line)
            {
                Vector3d up = Wrapping.From(line.Normal).GetNormal();
                off -= up * off.DotProduct(up);
            }

            bool fitted = Way is DxfEllipse || Way is DxfSpline || Way is DxfPolyline;

            if (off.Length > (fitted ? 1e-6 : 1e-10))
            {
                Modelled<int>(() => throw new Exception(ErrorStatus.InvalidInput));
            }
        }

        // AutoCAD 2021 takes a distance 3e-11 past the end of a spline as the end, and 1e-10 past it as nowhere.
        private const double PastSpline = 5e-11;

        // A parameter of a polyline: no further than the end; below the start a lightweight one takes 1e-7 and not 1e-6, a
        // 3D one nothing.
        private void OnChain(double value)
        {
            Below(value, EndParam, Slack());
            DxfDBObject own = Dxf;

            if ((own is DxfPolyline && value < -5e-7) || (own is DxfPolyline3d && value < -1e-14))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        // A distance along a polyline, on it: none below 0; past the end a lightweight one takes up to 1e-6 as the end, a 2D
        // or 3D one the rounding only, as AutoCAD 2021.
        private double AlongChain(double dist)
        {
            double length = Ask(c => c.GetDistanceAtParameter(c.EndParam));
            double slack = Dxf is DxfPolyline ? 1e-6 : 1e-14 * (1.0 + length);
            return dist >= 0.0 && dist <= length + slack
                ? Math.Min(dist, length)
                : throw new Exception(ErrorStatus.InvalidInput);
        }

        // A 2D polyline takes a parameter a little past its end, a lightweight one does not.
        private double Slack() => Dxf is DxfPolyline2d ? 1e-10 : 1e-14 * (1.0 + EndParam);

        private static double InTurn(double angle) => angle - (2.0 * Math.PI * Math.Floor(angle / (2.0 * Math.PI)));

        // A parameter of an arc taken round to its own turn; off the arc it is refused.
        private static double InArc(DxfArc arc, double value)
        {
            double start = arc.StartAngle;
            double turned = InTurn(value - start);
            double on = turned > (2.0 * Math.PI) - 1e-10 ? start : start + turned;
            return on <= arc.EndParam + 1e-10 && !Whole(arc) ? on : throw new Exception(ErrorStatus.InvalidInput);
        }

        // No further than the end, but for the rounding.
        private static void Below(double value, double end, double slack)
        {
            if (value > end + slack)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        private static void Within(double value, double end, double slack)
        {
            if (value < -slack)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Below(value, end, slack);
        }

        // The point of the whole ellipse at a parameter, from its centre, and its derivatives.
        private static Vector3d At(DxfEllipse oval, double value, int derivative)
        {
            double at = value + (derivative * 0.5 * Math.PI);
            return (Wrapping.From(oval.MajorAxis) * Math.Cos(at)) + (Wrapping.From(oval.MinorAxis) * Math.Sin(at));
        }

        // The parameter a length along the whole ellipse from the start. As AutoCAD 2021, a length past a whole turn wraps to
        // the first turn, and one below 0 to the turn before it.
        private static double OnEllipse(DxfEllipse oval, double dist)
        {
            double start = oval.StartParam;

            return Wrapping.Made(() =>
            {
                var whole = (DxfEllipse)oval.Clone();
                whole.StartParam = start;
                whole.EndParam = start + (2.0 * Math.PI);
                double round = whole.GetDistanceAtParameter(whole.EndParam);

                if (dist >= 0.0 && dist <= round)
                {
                    return whole.GetParameterAtDistance(dist);
                }

                double rest = dist - (round * Math.Floor(dist / round));
                double on = whole.GetParameterAtDistance(Math.Min(rest, round));
                return dist < 0.0 ? on - (2.0 * Math.PI) : on;
            });
        }

        // AutoCAD 2021 gives the derivative of an arc segment of a polyline by its angle, not by the parameter.
        private double Swept(double value, int derivative)
        {
            double bulge = 0.0;

            if (Dxf is DxfPolyline line)
            {
                int count = line.Closed ? line.NumberOfVertices : line.NumberOfVertices - 1;
                int segment = Math.Min(Math.Max((int)Math.Floor(value), 0), count - 1);
                bulge = segment < 0 ? 0.0 : line.GetBulgeAt(segment);
            }
            else if (Dxf is DxfPolyline2d old)
            {
                var vertices = new List<DxfVertex2d>();

                foreach (DxfVertex2d vertex in old)
                {
                    if (vertex.VertexType != DxfVertex2dType.SplineControlVertex)
                    {
                        vertices.Add(vertex);
                    }
                }

                int count = old.Closed ? vertices.Count : vertices.Count - 1;
                int segment = Math.Min(Math.Max((int)Math.Floor(value), 0), count - 1);
                bulge = segment < 0 ? 0.0 : vertices[segment].Bulge;
            }

            // The second derivative of a clockwise segment comes out turned round, as AutoCAD's.
            double sweep = 4.0 * Math.Atan(Math.Abs(bulge));
            return bulge == 0.0 ? 1.0
                : derivative == 2 ? sweep * sweep * Math.Sign(bulge)
                : sweep;
        }

        // The area of a 3D polyline that lies in one plane, closed by a straight line.
        private double InPlane(DxfPolyline3d space)
        {
            if (!space.GetEnumerator().MoveNext())
            {
                return 0.0;
            }

            if (!GetGeCurve().IsPlanar(out _))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var points = new List<Point3d>();

            foreach (DxfPolylineVertex3d vertex in space)
            {
                if (vertex.VertexType != DxfVertex3dType.ControlVertex)
                {
                    points.Add(Wrapping.From(vertex.Position));
                }
            }

            var twice = new Vector3d(0.0, 0.0, 0.0);

            for (int i = 1; i + 1 < points.Count; i++)
            {
                twice += (points[i] - points[0]).CrossProduct(points[i + 1] - points[0]);
            }

            return 0.5 * twice.Length;
        }

        // A straight curve moved beside itself: to the right of its way seen from the end of the normal.
        private DBObjectCollection Beside(Vector3d normal, double distance)
        {
            var curve = (DxfCurve)Dxf;
            Vector3d way = Wrapping
                .From(
                    curve is DxfLine line ? line.Delta
                    : curve is DxfRay ray ? ray.UnitDir
                    : ((DxfXline)curve).UnitDir
                )
                .GetNormal();

            if (Math.Abs(way.DotProduct(normal.GetNormal())) > 1e-10)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return Shifted(way.CrossProduct(normal).GetNormal() * distance);
        }

        // How far a ray or an xline goes aside: as far as a line along it does.
        private Vector3d AsLine(double distance)
        {
            var curve = (DxfCurve)Dxf;
            var ray = curve as DxfRay;
            GeoPoint3 from = ray?.BasePoint ?? ((DxfXline)curve).BasePoint;
            GeoVector3 way = ray?.UnitDir ?? ((DxfXline)curve).UnitDir;
            var line = new DxfLine(from, from + way);
            var made = (DxfLine)Wrapping.Made(() => line.GetOffsetCurves(distance))[0];
            return Wrapping.From(made.StartPoint) - Wrapping.From(from);
        }

        private DBObjectCollection Shifted(Vector3d shift)
        {
            var moved = (DxfCurve)((DxfCurve)Dxf).Clone();
            Refusals.Run(() => moved.TransformBy(GeoTransform3.Translation(Wrapping.To(shift))));
            return Curves(new[] { moved });
        }

        // Every vertex in the other order, as AutoCAD 2021 turns a closed polyline: it starts at its last vertex.
        private static void Turn(DxfPolyline line)
        {
            int count = line.NumberOfVertices;
            var points = new GeoPoint2[count];
            var bulges = new double[count];
            var starts = new double[count];
            var ends = new double[count];

            for (int i = 0; i < count; i++)
            {
                points[i] = line.GetPoint2dAt(i);
                bulges[i] = line.GetBulgeAt(i);
                starts[i] = line.GetStartWidthAt(i);
                ends[i] = line.GetEndWidthAt(i);
            }

            for (int i = 0; i < count; i++)
            {
                int segment = (count + count - 2 - i) % count;
                line.SetPointAt(i, points[count - 1 - i]);
                line.SetBulgeAt(i, -bulges[segment]);
                line.SetStartWidthAt(i, ends[segment]);
                line.SetEndWidthAt(i, starts[segment]);
            }
        }

        // An arc of one angle for both ends is of no length in AutoCAD 2021.
        private protected static bool Whole(DxfArc arc) => arc.StartAngle == arc.EndAngle;
    }

    /// <summary>A straight line, as AutoCAD's <c>Line</c>: from (0, 0, 0) to (30, 40, 0) is 50 long.</summary>
    public class Line : Curve
    {
        /// <summary>Makes a line of no length at the origin, in no drawing.</summary>
        public Line()
            : base(new DxfLine()) { }

        /// <summary>Makes a line between two points, in no drawing.</summary>
        /// <param name="pointer1">The start.</param>
        /// <param name="pointer2">The end.</param>
        public Line(Point3d pointer1, Point3d pointer2)
            : base(new DxfLine(Wrapping.To(pointer1), Wrapping.To(pointer2))) { }

        internal Line(Database database, ulong handle)
            : base(database, handle) { }

        private DxfLine Own => (DxfLine)Dxf;

        /// <summary>Gets or sets the start.</summary>
        public override Point3d StartPoint
        {
            get => Wrapping.From(Own.StartPoint);
            set => Change<DxfLine>(line => line.StartPoint = Wrapping.To(value));
        }

        /// <summary>Gets or sets the end.</summary>
        public override Point3d EndPoint
        {
            get => Wrapping.From(Own.EndPoint);
            set => Change<DxfLine>(line => line.EndPoint = Wrapping.To(value));
        }

        /// <summary>Gets the length.</summary>
        public double Length => Own.Length;

        /// <summary>Gets the end less the start.</summary>
        public Vector3d Delta => Wrapping.From(Own.Delta);

        /// <summary>Gets the direction of the line seen from above, radians from the X axis, 0 up to 2 pi.</summary>
        public double Angle
        {
            get
            {
                Vector3d delta = Delta;
                double angle = Math.Atan2(delta.Y, delta.X);
                return angle < 0.0 ? angle + (2.0 * Math.PI) : angle;
            }
        }

        /// <summary>Gets or sets the direction the thickness runs.</summary>
        /// <exception cref="Runtime.Exception">eDegenerateGeometry for a vector of no length.</exception>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set
            {
                Wrapping.Direction(value);
                Change<DxfLine>(line => line.Normal = Wrapping.To(value.GetNormal()));
            }
        }

        /// <summary>Gets or sets how far the line is drawn out into a face, along its normal.</summary>
        public double Thickness
        {
            get => Own.Thickness;
            set => Change<DxfLine>(line => line.Thickness = value);
        }
    }

    /// <summary>A circle, as AutoCAD's <c>Circle</c>: one of radius 5 is 31.415926535897931 round.</summary>
    public class Circle : Curve
    {
        /// <summary>Makes a circle of radius 0 at the origin, in no drawing.</summary>
        public Circle()
            : base(new DxfCircle { Radius = 0.0 }) { }

        /// <summary>Makes a circle, in no drawing. As AutoCAD, a radius below 0 makes one of radius 0.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal of the circle's plane.</param>
        /// <param name="radius">The radius.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a normal of no length.</exception>
        public Circle(Point3d center, Vector3d normal, double radius)
            : base(Wrapping.Made(() => new DxfCircle(Wrapping.To(center), Wrapping.To(normal), Math.Max(radius, 0.0))))
        { }

        internal Circle(Database database, ulong handle)
            : base(database, handle) { }

        private DxfCircle Own => (DxfCircle)Dxf;

        /// <summary>Gets or sets the centre.</summary>
        public Point3d Center
        {
            get => Wrapping.From(Own.Center);
            set => Change<DxfCircle>(circle => circle.Center = Wrapping.To(value));
        }

        /// <summary>Gets or sets the radius; above 0, else eDegenerateGeometry.</summary>
        public double Radius
        {
            get => Own.Radius;
            set
            {
                Positive(value);
                Change<DxfCircle>(circle => circle.Radius = value);
            }
        }

        /// <summary>Gets or sets twice the radius; above 0, else eDegenerateGeometry.</summary>
        public double Diameter
        {
            get => 2.0 * Own.Radius;
            set => Radius = value / 2.0;
        }

        /// <summary>Gets or sets the length round; above 0, else eDegenerateGeometry.</summary>
        public double Circumference
        {
            get => 2.0 * Math.PI * Own.Radius;
            set => Radius = value / (2.0 * Math.PI);
        }

        /// <summary>Gets or sets the normal of the circle's plane.</summary>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set
            {
                Wrapping.Direction(value);
                Change<DxfCircle>(circle => circle.Normal = Wrapping.To(value.GetNormal()));
            }
        }

        /// <summary>Gets or sets how far the circle is drawn out into a tube, along its normal.</summary>
        public double Thickness
        {
            get => Own.Thickness;
            set => Change<DxfCircle>(circle => circle.Thickness = value);
        }

        private static void Positive(double radius)
        {
            if (!(radius > 0.0))
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }
        }
    }
}
