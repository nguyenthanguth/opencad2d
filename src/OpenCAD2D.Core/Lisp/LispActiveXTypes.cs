using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The members of the kinds of entity a routine reads and writes: a line, a circle, an arc, a light-weight polyline, a
    /// text, an MText, a block reference, its attributes and the attribute definitions of its block (section 1 of the L4
    /// spec, D224 as D244 corrects it). Each is read from the typed entity of the DXF layer and written through it in the
    /// undo step of the evaluation (<see cref="ChangeEntity"/>), as AutoCAD's ActiveX object model does. A point is a variant
    /// of three doubles; an angle is in radians.
    /// </summary>
    internal sealed partial class LispActiveX
    {
        partial void RegisterTypeMembers()
        {
            RegisterLineMembers();
            RegisterCircleMembers();
            RegisterArcMembers();
            RegisterPolylineMembers();
            RegisterPointMembers();
            RegisterEllipseMembers();
            RegisterSplineMembers();
            RegisterRegionMembers();
            RegisterTextMembers();
            RegisterStyleNameMembers();
            RegisterMTextMembers();
            RegisterReferenceMembers();
            RegisterDynamicBlockMembers();
            RegisterAttributeMembers();
            RegisterTextBox();
        }

        #region Helpers

        private static LispVariant PointOf(GeoPoint3 point) =>
            LispVariant.Point(point.X + 0.0, point.Y + 0.0, point.Z + 0.0);

        private static LispVariant VectorOf(GeoVector3 vector) =>
            LispVariant.Point(vector.X + 0.0, vector.Y + 0.0, vector.Z + 0.0);

        private static GeoPoint3 ToPoint(object converted)
        {
            var point = (double[])converted;

            if (
                double.IsNaN(point[0])
                || double.IsInfinity(point[0])
                || double.IsNaN(point[1])
                || double.IsInfinity(point[1])
                || double.IsNaN(point[2])
                || double.IsInfinity(point[2])
            )
            {
                throw Automation("Invalid argument");
            }

            return new GeoPoint3(point[0], point[1], point[2]);
        }

        private static double Finite(object value)
        {
            double number = (double)value;

            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                throw Automation("Invalid argument");
            }

            return number;
        }

        private static double NonNegative(object value)
        {
            double number = (double)value;

            if (!(number >= 0.0) || double.IsInfinity(number))
            {
                throw Automation("Invalid argument");
            }

            return number;
        }

        private static string ValidTag(object value)
        {
            string tag = (string)value;

            if (string.IsNullOrEmpty(tag) || tag.IndexOfAny(new[] { ' ', '\r', '\n' }) >= 0)
            {
                throw Automation("Invalid argument");
            }

            return tag;
        }

        private static string ValidPrompt(object value)
        {
            string prompt = (string)value;

            if (prompt.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                throw Automation("Invalid argument");
            }

            return prompt;
        }

        private T As<T>(LispVlaObject target)
            where T : DxfEntity => (T)EntityOf(target);

        private void Set<T>(LispVlaObject target, string property, Action<T> change)
            where T : DxfEntity => ChangeEntity(target, property, e => change((T)e));

        #endregion

        #region Line, circle, arc, polyline

        private void RegisterLineMembers()
        {
            Func<LispVlaObject, bool> line = OfInterfaces("IAcadLine");
            DxfLine Line(LispVlaObject o) => As<DxfLine>(o);

            Property(
                "StartPoint",
                line,
                o => PointOf(Line(o).StartPoint),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 point = ToPoint(v);
                    Set<DxfLine>(o, "Start point", e => e.StartPoint = point);
                }
            );
            Property(
                "EndPoint",
                line,
                o => PointOf(Line(o).EndPoint),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 point = ToPoint(v);
                    Set<DxfLine>(o, "End point", e => e.EndPoint = point);
                }
            );
            Property("Length", line, o => Line(o).Length);
            Property("Angle", line, o => Line(o).Angle);
            Property("Delta", line, o => VectorOf(Line(o).Delta));
            Property(
                "Thickness",
                line,
                o => Line(o).Thickness,
                LispAxType.Double,
                (o, v) =>
                {
                    double thickness = Finite(v);
                    Set<DxfLine>(o, "Thickness", e => e.Thickness = thickness);
                }
            );
        }

        private static double Positive(object value)
        {
            double number = (double)value;

            if (!(number > 0.0) || double.IsInfinity(number))
            {
                throw Automation("Invalid argument");
            }

            return number;
        }

        private void RegisterCircleMembers()
        {
            Func<LispVlaObject, bool> circle = OfInterfaces("IAcadCircle");
            DxfCircle Circle(LispVlaObject o) => As<DxfCircle>(o);

            Property(
                "Center",
                circle,
                o => PointOf(Circle(o).Center),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 center = ToPoint(v);
                    Set<DxfCircle>(o, "Center", e => e.Center = center);
                }
            );
            Property(
                "Radius",
                circle,
                o => Circle(o).Radius,
                LispAxType.Double,
                (o, v) =>
                {
                    double radius = Positive(v);
                    Set<DxfCircle>(o, "Radius", e => e.Radius = radius);
                }
            );
            Property(
                "Diameter",
                circle,
                o => Circle(o).Diameter,
                LispAxType.Double,
                (o, v) =>
                {
                    double diameter = Positive(v);
                    Set<DxfCircle>(o, "Diameter", e => e.Diameter = diameter);
                }
            );
            Property(
                "Circumference",
                circle,
                o => Circle(o).Circumference,
                LispAxType.Double,
                (o, v) =>
                {
                    double circumference = Positive(v);
                    Set<DxfCircle>(o, "Circumference", e => e.Circumference = circumference);
                }
            );

            // Area is writable on a circle: the radius that holds the area (AutoCAD 2021, GUI g2: 100.0 gives 5.6419).
            Property(
                "Area",
                circle,
                o => Circle(o).Area,
                LispAxType.Double,
                (o, v) =>
                {
                    double area = Positive(v);
                    Set<DxfCircle>(o, "Area", e => e.Radius = Math.Sqrt(area / Math.PI));
                }
            );
        }

        private void RegisterArcMembers()
        {
            Func<LispVlaObject, bool> arc = OfInterfaces("IAcadArc");
            DxfArc Arc(LispVlaObject o) => As<DxfArc>(o);

            Property(
                "Center",
                arc,
                o => PointOf(Arc(o).Center),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 center = ToPoint(v);
                    Set<DxfArc>(o, "Center", e => e.Center = center);
                }
            );
            Property(
                "Radius",
                arc,
                o => Arc(o).Radius,
                LispAxType.Double,
                (o, v) =>
                {
                    double radius = Positive(v);
                    Set<DxfArc>(o, "Radius", e => e.Radius = radius);
                }
            );
            Property(
                "StartAngle",
                arc,
                o => Arc(o).StartAngle,
                LispAxType.Double,
                (o, v) =>
                {
                    double angle = Finite(v);
                    Set<DxfArc>(o, "Start angle", e => e.StartAngle = angle);
                }
            );
            Property(
                "EndAngle",
                arc,
                o => Arc(o).EndAngle,
                LispAxType.Double,
                (o, v) =>
                {
                    double angle = Finite(v);
                    Set<DxfArc>(o, "End angle", e => e.EndAngle = angle);
                }
            );

            // StartPoint and EndPoint are read only on an arc: a write is Type mismatch (AutoCAD 2021, GUI g2).
            Property("StartPoint", arc, o => PointOf(Arc(o).StartPoint));
            Property("EndPoint", arc, o => PointOf(Arc(o).EndPoint));
            Property("ArcLength", arc, o => Arc(o).Length);
            Property("TotalAngle", arc, o => Arc(o).TotalAngle);
            Property("Area", arc, o => Arc(o).Area);
        }

        private void RegisterPolylineMembers()
        {
            Func<LispVlaObject, bool> polyline = OfInterfaces("IAcadLWPolyline");
            DxfPolyline Polyline(LispVlaObject o) => As<DxfPolyline>(o);

            Property(
                "Coordinates",
                polyline,
                o =>
                {
                    DxfPolyline p = Polyline(o);
                    var values = new double[p.NumberOfVertices * 2];

                    for (int i = 0; i < p.NumberOfVertices; i++)
                    {
                        GeoPoint2 vertex = p.GetPoint2dAt(i);
                        values[2 * i] = vertex.X + 0.0;
                        values[2 * i + 1] = vertex.Y + 0.0;
                    }

                    return LispVariant.OfArray(LispSafeArray.Doubles(values));
                },
                LispAxType.Coordinates,
                (o, v) => Set<DxfPolyline>(o, "Coordinates", e => SetCoordinates(e, (double[])v))
            );
            Property(
                "Closed",
                polyline,
                o => Polyline(o).Closed,
                LispAxType.Bool,
                (o, v) => Set<DxfPolyline>(o, "Closed", e => e.Closed = (bool)v)
            );
            Property(
                "Elevation",
                polyline,
                o => Polyline(o).Elevation,
                LispAxType.Double,
                (o, v) =>
                {
                    double elevation = Finite(v);
                    Set<DxfPolyline>(o, "Elevation", e => e.Elevation = elevation);
                }
            );
            Property("Length", polyline, o => Polyline(o).Length);
            Property("Area", polyline, o => Polyline(o).Area);
            Property(
                "ConstantWidth",
                polyline,
                o => Polyline(o).ConstantWidth,
                LispAxType.Double,
                (o, v) =>
                {
                    double width = NonNegative(v);
                    Set<DxfPolyline>(o, "Constant width", e => e.ConstantWidth = width);
                }
            );
            IndexedProperty(
                "Coordinate",
                polyline,
                LispAxType.Int,
                (o, idx) =>
                {
                    DxfPolyline p = Polyline(o);
                    int index = VertexIndex(p, (int)idx);
                    GeoPoint2 vertex = p.GetPoint2dAt(index);
                    return LispVariant.OfArray(LispSafeArray.Doubles(vertex.X + 0.0, vertex.Y + 0.0));
                },
                LispAxType.Point2D,
                (o, idx, v) =>
                {
                    DxfPolyline p = Polyline(o);
                    int index = VertexIndex(p, (int)idx);
                    var point = (GeoPoint2)v;
                    Set<DxfPolyline>(o, "Coordinate", e => e.SetPointAt(index, point));
                }
            );
            Method("GetBulge", polyline, 1, new[] { LispAxType.Int }, (o, a) =>
            {
                DxfPolyline p = Polyline(o);
                return p.GetBulgeAt(VertexIndex(p, (int)a[0]));
            });
            Method("SetBulge", polyline, 2, new[] { LispAxType.Int, LispAxType.Double }, (o, a) =>
            {
                DxfPolyline p = Polyline(o);
                int index = VertexIndex(p, (int)a[0]);
                double bulge = Finite(a[1]);
                Set<DxfPolyline>(o, "Bulge", e => e.SetBulgeAt(index, bulge));
                return null;
            });
            Method("GetWidth", polyline, 3, new[] { LispAxType.Int, LispAxType.Symbol, LispAxType.Symbol }, (o, a) =>
            {
                DxfPolyline p = Polyline(o);
                int index = VertexIndex(p, (int)a[0]);
                double startWidth = p.GetStartWidthAt(index) + 0.0;
                double endWidth = p.GetEndWidthAt(index) + 0.0;

                if (a[1] is LispSymbol startSym)
                {
                    startSym.Value = startWidth;
                }

                if (a[2] is LispSymbol endSym)
                {
                    endSym.Value = endWidth;
                }

                return null;
            });
            Method("SetWidth", polyline, 3, new[] { LispAxType.Int, LispAxType.Double, LispAxType.Double }, (o, a) =>
            {
                DxfPolyline p = Polyline(o);
                int index = VertexIndex(p, (int)a[0]);
                double startWidth = NonNegative(a[1]);
                double endWidth = NonNegative(a[2]);
                Set<DxfPolyline>(o, "Width", e =>
                {
                    e.SetStartWidthAt(index, startWidth);
                    e.SetEndWidthAt(index, endWidth);
                });
                return null;
            });
            Method("AddVertex", polyline, 2, new[] { LispAxType.Int, LispAxType.Point2D }, (o, a) =>
            {
                DxfPolyline p = Polyline(o);
                int index = (int)a[0];

                if (index < 0 || index > p.NumberOfVertices)
                {
                    throw Automation("Invalid argument");
                }

                var point = (GeoPoint2)a[1];
                Set<DxfPolyline>(o, "Add vertex", e => e.AddVertexAt(index, point, 0.0, 0.0, 0.0));
                return null;
            });
        }

        private static int VertexIndex(DxfPolyline polyline, int index)
        {
            if (index < 0 || index >= polyline.NumberOfVertices)
            {
                throw Automation("Invalid argument");
            }

            return index;
        }

        private static GeoPoint2 Point2DFrom(object value, object held, bool legacy)
        {
            IReadOnlyList<object> raw;

            if (held is LispCons)
            {
                if (!legacy)
                {
                    throw new LispException(
                        "lisp value has no coercion to VARIANT with this type:  " + LispInterpreter.Print(value, true)
                    );
                }

                raw = ProperListOrMismatch(held);
            }
            else if (held is LispSafeArray array && array.Rank == 1)
            {
                if (array.Items.Length != 2)
                {
                    throw Automation("Incorrect number of elements in SafeArray");
                }

                raw = array.Items;
            }
            else
            {
                throw Mismatch();
            }

            if (raw.Count != 2)
            {
                throw Mismatch();
            }

            double x = FiniteNumber(raw[0]);
            double y = FiniteNumber(raw[1]);
            return new GeoPoint2(x, y);
        }

        private static double[] Points3DOf(object given, bool legacy)
        {
            object held = given is LispVariant variant ? variant.Value : given;
            IReadOnlyList<object> raw;

            if (held is LispCons)
            {
                if (!legacy)
                {
                    throw new LispException(
                        "lisp value has no coercion to VARIANT with this type:  " + LispInterpreter.Print(given, true)
                    );
                }

                raw = ProperListOrMismatch(held);
            }
            else if (held is LispSafeArray array && array.Rank == 1)
            {
                raw = array.Items;
            }
            else
            {
                throw Mismatch();
            }

            var values = new double[raw.Count];

            for (int i = 0; i < values.Length; i++)
            {
                values[i] = FiniteNumber(raw[i]);
            }

            if (values.Length < 6 || values.Length % 3 != 0)
            {
                throw Automation("Invalid argument");
            }

            return values;
        }

        private static LispVariant PointsArrayOf(IReadOnlyList<GeoPoint3> points)
        {
            var values = new double[points.Count * 3];

            for (int i = 0; i < points.Count; i++)
            {
                values[3 * i] = points[i].X + 0.0;
                values[3 * i + 1] = points[i].Y + 0.0;
                values[3 * i + 2] = points[i].Z + 0.0;
            }

            return LispVariant.OfArray(LispSafeArray.Doubles(values));
        }

        private static List<GeoPoint3> ToPoints3D(double[] values)
        {
            int count = values.Length / 3;
            var points = new List<GeoPoint3>(count);

            for (int i = 0; i < count; i++)
            {
                points.Add(new GeoPoint3(values[3 * i], values[3 * i + 1], values[3 * i + 2]));
            }

            return points;
        }

        private void RegisterPointMembers()
        {
            Func<LispVlaObject, bool> point = OfInterfaces("IAcadPoint");
            DxfDBPoint Point(LispVlaObject o) => As<DxfDBPoint>(o);

            Property(
                "Coordinates",
                point,
                o => PointOf(Point(o).Position),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 position = ToPoint(v);
                    Set<DxfDBPoint>(o, "Position", e => e.Position = position);
                }
            );
        }

        private void RegisterEllipseMembers()
        {
            Func<LispVlaObject, bool> ellipse = OfInterfaces("IAcadEllipse");
            DxfEllipse Ellipse(LispVlaObject o) => As<DxfEllipse>(o);

            Property(
                "Center",
                ellipse,
                o => PointOf(Ellipse(o).Center),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 center = ToPoint(v);
                    Set<DxfEllipse>(o, "Center", e => e.Center = center);
                }
            );
            Property(
                "MajorAxis",
                ellipse,
                o => VectorOf(Ellipse(o).MajorAxis),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 p = ToPoint(v);
                    var axis = new GeoVector3(p.X, p.Y, p.Z);

                    if (!(axis.Length > Session.Tolerance.EqualPoint))
                    {
                        throw Automation("Invalid argument");
                    }

                    Set<DxfEllipse>(o, "Major axis", e =>
                        e.Set(e.Center, e.Normal, axis, e.RadiusRatio, e.StartAngle, e.EndAngle)
                    );
                }
            );
            Property(
                "MajorRadius",
                ellipse,
                o => Ellipse(o).MajorRadius,
                LispAxType.Double,
                (o, v) =>
                {
                    double radius = EllipseRadius(v);
                    Set<DxfEllipse>(o, "Major radius", e => SetEllipseMajorRadius(e, radius));
                }
            );
            Property("MinorAxis", ellipse, o => VectorOf(Ellipse(o).MinorAxis));
            Property(
                "MinorRadius",
                ellipse,
                o => Ellipse(o).MinorRadius,
                LispAxType.Double,
                (o, v) =>
                {
                    double radius = EllipseRadius(v);
                    Set<DxfEllipse>(o, "Minor radius", e => SetEllipseMinorRadius(e, radius));
                }
            );
            Property(
                "RadiusRatio",
                ellipse,
                o => Ellipse(o).RadiusRatio,
                LispAxType.Double,
                (o, v) =>
                {
                    double ratio = Finite(v);

                    if (ratio < 0.0 || ratio > 1.0 + EllipseRatioSlack)
                    {
                        throw Automation("Invalid input");
                    }

                    if (ratio == 0.0)
                    {
                        throw Automation("Degenerate geometry");
                    }

                    ratio = Math.Min(ratio, 1.0);
                    Set<DxfEllipse>(o, "Radius ratio", e => e.RadiusRatio = ratio);
                }
            );
            Property(
                "StartAngle",
                ellipse,
                o => Ellipse(o).StartAngle,
                LispAxType.Double,
                (o, v) =>
                {
                    double angle = Finite(v);
                    Set<DxfEllipse>(o, "Start angle", e => e.StartAngle = angle);
                }
            );
            Property(
                "EndAngle",
                ellipse,
                o => Ellipse(o).EndAngle,
                LispAxType.Double,
                (o, v) =>
                {
                    double angle = Finite(v);
                    Set<DxfEllipse>(o, "End angle", e => e.EndAngle = angle);
                }
            );
            Property("StartPoint", ellipse, o => PointOf(Ellipse(o).StartPoint));
            Property("EndPoint", ellipse, o => PointOf(Ellipse(o).EndPoint));
            Property("Area", ellipse, o => Ellipse(o).Area);
        }

        /// <summary>
        /// How far over 1 a minor radius may stand over the major one (as a ratio) and still be taken as 1: AutoCAD 2021 (measured
        /// with <c>vlax-put-property</c> in acad.exe) takes a ratio of 1.0000001 as a circle and refuses 1.0000002.
        /// </summary>
        private const double EllipseRatioSlack = 1e-7;

        /// <summary>
        /// The radius ratio of a minor radius over a major one; a minor radius longer than the major is refused as AutoCAD 2021
        /// refuses it (<c>Automation Error. General modeling failure</c>, nothing changed), where one within
        /// <see cref="EllipseRatioSlack"/> of it makes a circle.
        /// </summary>
        private static double EllipseRatio(double minorRadius, double majorRadius)
        {
            double ratio = minorRadius / majorRadius;

            if (ratio > 1.0 + EllipseRatioSlack)
            {
                throw new InvalidOperationException("General modeling failure");
            }

            return Math.Min(ratio, 1.0);
        }

        /// <summary>
        /// A radius of an ellipse set: <c>Automation Error. Description was not provided.</c> for one of no length or less, as
        /// AutoCAD 2021 answers it.
        /// </summary>
        private static double EllipseRadius(object value)
        {
            if ((double)value <= 0.0)
            {
                throw Automation("Description was not provided.");
            }

            return Positive(value);
        }

        /// <summary>
        /// Sets the major radius, the minor radius staying as it is: the angles of an arc stay as they are and the parameters
        /// follow (AutoCAD 2021). A radius below the minor one is refused (<see cref="EllipseRatio"/>).
        /// </summary>
        private static void SetEllipseMajorRadius(DxfEllipse ellipse, double majorRadius)
        {
            GeoVector3 axis = ellipse.MajorAxis;
            double currentMajor = axis.Length;

            if (currentMajor <= 0.0)
            {
                throw new InvalidOperationException("Invalid ellipse major axis");
            }

            double ratio = EllipseRatio(ellipse.MinorRadius, majorRadius);
            ellipse.Set(
                ellipse.Center,
                ellipse.Normal,
                axis * (majorRadius / currentMajor),
                ratio,
                ellipse.StartAngle,
                ellipse.EndAngle
            );
        }

        /// <summary>
        /// Sets the minor radius, the major axis staying as it is: the angles of an arc stay as they are and the parameters
        /// follow (AutoCAD 2021). A radius above the major one is refused (<see cref="EllipseRatio"/>).
        /// </summary>
        private static void SetEllipseMinorRadius(DxfEllipse ellipse, double minorRadius)
        {
            double ratio = EllipseRatio(minorRadius, ellipse.MajorRadius);
            ellipse.Set(ellipse.Center, ellipse.Normal, ellipse.MajorAxis, ratio, ellipse.StartAngle, ellipse.EndAngle);
        }

        private void RegisterSplineMembers()
        {
            Func<LispVlaObject, bool> spline = OfInterfaces("IAcadSpline");
            DxfSpline Spline(LispVlaObject o) => As<DxfSpline>(o);

            Property(
                "ControlPoints",
                spline,
                o => PointsArrayOf(Spline(o).ControlPoints),
                LispAxType.Points3D,
                (o, v) =>
                {
                    List<GeoPoint3> points = ToPoints3D((double[])v);
                    Set<DxfSpline>(o, "Control points", e => e.ControlPoints = points);
                }
            );
            Property(
                "FitPoints",
                spline,
                o => PointsArrayOf(Spline(o).FitPoints),
                LispAxType.Points3D,
                (o, v) =>
                {
                    List<GeoPoint3> points = ToPoints3D((double[])v);
                    Set<DxfSpline>(o, "Fit points", e => e.FitData = new DxfFitData(points, e.Degree, e.FitTolerance));
                }
            );
            Property("Degree", spline, o => Spline(o).Degree);
            Property("Closed", spline, o => Spline(o).Closed);
            Property("Area", spline, o => LispDrawing.AreaOf(Spline(o)) ?? throw Automation("Not applicable"));
            Property("IsPeriodic", spline, o => Spline(o).IsPeriodic);
            Property("IsPlanar", spline, o => LispDrawing.IsPlanarCurve(Spline(o)));
        }

        // A region's Area, Perimeter and Centroid, none written; Centroid is two numbers in the UCS (AutoCAD 2021, C36).
        private void RegisterRegionMembers()
        {
            Func<LispVlaObject, bool> region = OfInterfaces("IAcadRegion");
            DxfRegionShape Shape(LispVlaObject o) =>
                (EntityOf(o) as DxfUnknownEntity)?.GetRegionShape() ?? throw Automation("Not applicable");

            Property("Area", region, o => Shape(o).Area);
            Property("Perimeter", region, o => Shape(o).Perimeter);
            Property("Centroid", region, o =>
                CadMassProperties.CentroidInUcs(Shape(o), Document.Ucs.Current, Session.Tolerance) is GeoPoint2 centroid
                    ? LispVariant.OfArray(LispSafeArray.Doubles(centroid.X + 0.0, centroid.Y + 0.0))
                    : throw Automation("Region is not on the UCS plane")
            );
            Property("Normal", region, o => VectorOf(Shape(o).Normal));
        }

        /// <summary>
        /// The numbers of a variant or a safearray of doubles that a polyline's <c>Coordinates</c> is given: two for each vertex,
        /// at least two vertices (ours: AutoCAD's words for a count that does not fit are not known).
        /// </summary>
        private static double[] CoordinatesOf(object given, bool legacy)
        {
            object held = given is LispVariant variant ? variant.Value : given;
            IReadOnlyList<object> raw;

            if (held is LispCons)
            {
                if (!legacy)
                {
                    // The coercion error a list gets where a variant goes (AutoCAD 2021, GUI g2: a point); ours for the coordinates.
                    throw new LispException(
                        "lisp value has no coercion to VARIANT with this type:  " + LispInterpreter.Print(given, true)
                    );
                }

                raw = ProperListOrMismatch(held);
            }
            else if (held is LispSafeArray array && array.Rank == 1)
            {
                raw = array.Items;
            }
            else
            {
                throw Mismatch();
            }

            var values = new double[raw.Count];

            for (int i = 0; i < values.Length; i++)
            {
                object item = raw[i] is LispVariant inner ? inner.Value : raw[i];
                double coordinate =
                    item is double real ? real
                    : item is int whole ? whole
                    : throw Mismatch();

                if (double.IsNaN(coordinate) || double.IsInfinity(coordinate))
                {
                    throw Automation("Invalid argument");
                }

                values[i] = coordinate;
            }

            if (values.Length < 4 || values.Length % 2 != 0)
            {
                throw Automation("Invalid argument");
            }

            return values;
        }

        /// <summary>Gives a polyline the vertices of 2n numbers: the first of its vertices that are there are moved and keep their bulges and widths, the rest are taken out or added straight (AutoCAD 2021, GUI g3: four numbers make two vertices).</summary>
        private static void SetCoordinates(DxfPolyline polyline, double[] values)
        {
            int count = values.Length / 2;
            int had = polyline.NumberOfVertices;

            for (int i = 0; i < Math.Min(count, had); i++)
            {
                polyline.SetPointAt(i, new GeoPoint2(values[2 * i], values[2 * i + 1]));
            }

            for (int i = had; i < count; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(values[2 * i], values[2 * i + 1]), 0.0, 0.0, 0.0);
            }

            for (int i = had - 1; i >= count; i--)
            {
                polyline.RemoveVertexAt(i);
            }
        }

        #endregion

        #region Text and MText

        /// <summary>The fonts the drawing measures a text in while it is measured: those of the document, and the Fonts folder of Windows, as MLEADEREDIT measures. A path the drawing has already is kept.</summary>
        private IDisposable Measuring() => new MeasuringScope(Document);

        internal sealed class MeasuringScope : IDisposable
        {
            private readonly IDisposable _borrowed;

            internal MeasuringScope(CadDocument document)
                : this(document, document.Database) { }

            /// <summary>Lends the fonts of a document to another drawing, one an external reference names, for as long as the scope lives.</summary>
            internal MeasuringScope(CadDocument document, DxfDatabase database)
                : this(document, database, null) { }

            /// <summary>
            /// As <see cref="MeasuringScope(CadDocument, DxfDatabase)"/> with the folders already put together by
            /// <see cref="PathOf"/>, for one who measures many texts in turn; null puts them together here.
            /// </summary>
            internal MeasuringScope(CadDocument document, DxfDatabase database, string path)
            {
                if (!string.IsNullOrEmpty(database.FontSearchPath))
                {
                    return;
                }

                path = path ?? PathOf(document);

                if (path.Trim().Length > 0)
                {
                    _borrowed = document.BorrowFonts(database, path);
                }
            }

            /// <summary>The folders fonts are looked for in for a document: its drawing's, its fonts' own, then those of Windows.</summary>
            internal static string PathOf(CadDocument document)
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                string own = document.FontFolder;
                // A folder with a semicolon in its name cannot stand in a list of folders.
                IEnumerable<string> folders = document.Fonts.FoldersFor(
                    own != null && own.IndexOf(';') < 0 ? own : null
                );

                if (!string.IsNullOrEmpty(windows))
                {
                    folders = folders.Concat(new[] { windows });
                }

                return string.Join(";", folders);
            }

            public void Dispose() => _borrowed?.Dispose();
        }

        /// <summary>
        /// Changes a text, an MText or an attribute. A text that is not left on its baseline is worked out again from its words
        /// in the document's fonts as the change is made (<see cref="MeasuringScope"/>); an attribute is routed through its
        /// parent INSERT by <see cref="ChangeEntity"/>.
        /// </summary>
        private void ChangeText(LispVlaObject target, string property, Action<DxfEntity> change) =>
            // The fonts of the drawing measure here; a text whose font is not found is placed by its picture, as the TEXT command
            // places it (AutoCAD 2021 measures it by the font it draws it in).
            ChangeEntity(target, property, e =>
            {
                DxfDBText text = e is DxfDBText held && !held.IsDefaultAlignment ? held : null;
                string before = text == null ? null : CadCommands.StartKey(text);

                bool measured = true;

                using (text == null ? null : Measuring())
                {
                    change(e);
                    measured = text == null || text.IsMeasured;
                }

                if (!measured)
                {
                    CadCommands.RealignIfDriven(Document, text, before);
                }
            });

        /// <summary>Gives a TEXT or MTEXT words, which make a field where they hold field codes (AutoCAD 2021, GUI g2: <c>%&lt;\AcVar Filename \f "%fn2"&gt;%</c> reads back the file's name and keeps its codes for <c>FieldCode</c>).</summary>
        private void SetWords(LispVlaObject target, string words) =>
            ChangeText(target, "Contents", e =>
                CadFields.Set(e, words, CadCommands.FieldContext(Session, CadFieldContexts.Demand))
            );

        /// <summary>The name of a text style of the drawing as it is kept; <c>Automation Error. Key not found</c> for one that is not there (AutoCAD 2021, GUI g2).</summary>
        private string StyleNamed(string name)
        {
            DxfTextStyleTable styles = Document.Database.TextStyleTable;
            return styles.Has(name) ? styles[name].Name : throw Automation("Key not found");
        }

        /// <summary>
        /// <c>StyleName</c> of a dimension, a leader, a tolerance, a multileader and a table, as AutoCAD 2021 has it: a dimension
        /// is drawn in the style with its overrides gone, even given the style it has; a leader, a tolerance and a multileader keep
        /// what they override.
        /// </summary>
        private void RegisterStyleNameMembers()
        {
            Func<LispVlaObject, bool> dimension = Dimensions();
            Func<LispVlaObject, bool> leader = OfInterfaces("IAcadLeader");
            Func<LispVlaObject, bool> tolerance = OfInterfaces("IAcadTolerance");
            Func<LispVlaObject, bool> mleader = OfInterfaces("IAcadMLeader");
            Func<LispVlaObject, bool> table = OfInterfaces("IAcadTable");

            string DimensionStyle(object name)
            {
                DxfDimStyleTable styles = Document.Database.DimStyleTable;
                return styles.Has((string)name) ? styles[(string)name].Name : throw Automation("Key not found");
            }

            string Held(IEnumerable<string> names, object name) =>
                names.FirstOrDefault(n => string.Equals(n, (string)name, StringComparison.OrdinalIgnoreCase))
                ?? throw Automation("Key not found");

            Property(
                "StyleName",
                dimension,
                o => As<DxfDimension>(o).DimensionStyleName,
                LispAxType.String,
                (o, v) =>
                {
                    string style = DimensionStyle(v);
                    Set<DxfDimension>(o, "Dim style", d =>
                    {
                        d.DimensionStyleName = style;
                        d.SetFromStyle();

                        // Its picture drawn in the style, as setpropertyvalue draws it.
                        if (d.DimBlock != null && d.DimBlock.IsAnonymous && !CadCommands.Redraw(d, Document.Database))
                        {
                            throw new InvalidOperationException("The dimension cannot be drawn.");
                        }
                    });
                }
            );
            Property(
                "StyleName",
                leader,
                o => As<DxfLeader>(o).DimensionStyleName,
                LispAxType.String,
                (o, v) =>
                {
                    string style = DimensionStyle(v);
                    Set<DxfLeader>(o, "Dim style", e => e.DimensionStyleName = style);
                }
            );
            // AutoCAD 2021 keeps the overrides of a tolerance, as it does a leader's.
            Property(
                "StyleName",
                tolerance,
                o => As<DxfTolerance>(o).DimensionStyleName,
                LispAxType.String,
                (o, v) =>
                {
                    string style = DimensionStyle(v);
                    Set<DxfTolerance>(o, "Dim style", e => e.DimensionStyleName = style);
                }
            );
            Property(
                "StyleName",
                mleader,
                o => As<DxfMLeader>(o).MLeaderStyle,
                LispAxType.String,
                (o, v) =>
                {
                    var names = (IEnumerable<DxfDBDictionaryEntry>)Document.Database.MLeaderStyleDictionary;
                    string style = Held(names?.Select(e => e.Key) ?? Enumerable.Empty<string>(), v);
                    Set<DxfMLeader>(o, "Multileader style", e => TakeStyle(e, style));
                }
            );
            Property(
                "StyleName",
                table,
                o => As<DxfTable>(o).TableStyleName,
                LispAxType.String,
                (o, v) =>
                {
                    DxfTableStyle style = CadTableStyleEditor.Find(Document.Database, (string)v)
                        ?? throw Automation("Key not found");
                    Set<DxfTable>(o, "Table style", e =>
                    {
                        e.TableStyle = style;

                        // Its picture drawn in the style, its rows grown to the words, as setpropertyvalue draws it.
                        CadTableEditor.Redraw(e, CadDocument.Showing(Document.Database));
                    });
                }
            );
        }

        // AutoCAD 2021 gives a multileader put in a style that style's values, but for those it has of its own: its words 1.5
        // high and arrows 0.5 stay over a style of words 8 high, whose landing distance of 1 it takes. What differs from the
        // style it leaves is its own.
        private void TakeStyle(DxfMLeader mleader, string name)
        {
            DxfDBDictionaryEntry left = (
                (IEnumerable<DxfDBDictionaryEntry>)Document.Database.MLeaderStyleDictionary
            ).FirstOrDefault(e => string.Equals(e.Key, mleader.MLeaderStyle, StringComparison.OrdinalIgnoreCase));
            var old = left.Value as DxfMLeaderStyle;

            if (old == null)
            {
                mleader.MLeaderStyle = name;
                return;
            }

            var own = new DxfMLeaderStyle();
            mleader.GetOverridedMLeaderStyle(own);
            mleader.MLeaderStyle = name;
            mleader.SetFromStyle();
            bool Differs(double a, double b) => Math.Abs(a - b) > Session.Tolerance.EqualPoint;

            if (Differs(own.TextHeight, old.TextHeight))
            {
                mleader.TextHeight = own.TextHeight;
            }

            if (Differs(own.ArrowSize, old.ArrowSize))
            {
                mleader.ArrowSize = own.ArrowSize;
            }

            if (Differs(own.DoglegLength, old.DoglegLength))
            {
                mleader.DoglegLength = own.DoglegLength;
            }

            if (Differs(own.LandingGap, old.LandingGap))
            {
                mleader.LandingGap = own.LandingGap;
            }

            if (!own.TextColor.Equals(old.TextColor))
            {
                mleader.TextColor = own.TextColor;
            }

            if (!own.LeaderLineColor.Equals(old.LeaderLineColor))
            {
                mleader.LeaderLineColor = own.LeaderLineColor;
            }

            if (own.LeaderLineType != old.LeaderLineType)
            {
                mleader.LeaderLineType = own.LeaderLineType;
            }

            if (own.LeaderLineWeight != old.LeaderLineWeight)
            {
                mleader.LeaderLineWeight = own.LeaderLineWeight;
            }

            if (own.EnableLanding != old.EnableLanding)
            {
                mleader.EnableLanding = own.EnableLanding;
            }

            if (own.EnableDogleg != old.EnableDogleg)
            {
                mleader.EnableDogleg = own.EnableDogleg;
            }
        }

        /// <summary>The value AutoCAD's <c>Alignment</c> gives for a text: 0 left, 1 centre, 2 right, 3 aligned, 4 middle, 5 fit, then the nine of a height: 6 to 8 top, 9 to 11 middle, 12 to 14 bottom.</summary>
        internal static int AlignmentOf(DxfDBText text)
        {
            int across = (int)text.HorizontalMode;

            switch (text.VerticalMode)
            {
                case DxfTextVerticalMode.TextTop:
                    return 6 + across;
                case DxfTextVerticalMode.TextVerticalMid:
                    return 9 + across;
                case DxfTextVerticalMode.TextBottom:
                    return 12 + across;
                default:
                    return across;
            }
        }

        internal static void SetAlignment(DxfDBText text, int alignment)
        {
            DxfTextHorizontalMode across;
            DxfTextVerticalMode up;

            if (alignment < 6)
            {
                across = (DxfTextHorizontalMode)alignment;
                up = DxfTextVerticalMode.TextBase;
            }
            else
            {
                across = (DxfTextHorizontalMode)((alignment - 6) % 3);
                up =
                    alignment < 9 ? DxfTextVerticalMode.TextTop
                    : alignment < 12 ? DxfTextVerticalMode.TextVerticalMid
                    : DxfTextVerticalMode.TextBottom;
            }

            // The pair is never one AutoCAD has no place for in between: back to the baseline before an aligned, a fitted or a
            // middle mode, the mode across first before a height.
            if (up == DxfTextVerticalMode.TextBase)
            {
                text.VerticalMode = up;
                text.HorizontalMode = across;
            }
            else
            {
                text.HorizontalMode = across;
                text.VerticalMode = up;
            }
        }

        private void RegisterTextMembers()
        {
            Func<LispVlaObject, bool> text = OfInterfaces("IAcadText");
            Func<LispVlaObject, bool> textLike = OfInterfaces("IAcadText", "IAcadAttributeReference", "IAcadAttribute");
            DxfDBText Text(LispVlaObject o) => As<DxfDBText>(o);

            Property("TextString", text, o => Text(o).TextString, LispAxType.String, (o, v) => SetWords(o, (string)v));
            Property(
                "ScaleFactor",
                text,
                o => Text(o).WidthFactor,
                LispAxType.Double,
                (o, v) =>
                {
                    double factor = Positive(v);
                    ChangeText(o, "Width factor", e => ((DxfDBText)e).WidthFactor = factor);
                }
            );
            Property(
                "ObliqueAngle",
                text,
                o => Text(o).Oblique,
                LispAxType.Double,
                (o, v) =>
                {
                    double oblique = Finite(v);
                    ChangeText(o, "Oblique angle", e => ((DxfDBText)e).Oblique = oblique);
                }
            );
            Property(
                "Alignment",
                textLike,
                o => AlignmentOf(Text(o)),
                LispAxType.Int,
                (o, v) =>
                {
                    int alignment = (int)v;

                    if (alignment < 0 || alignment > 14)
                    {
                        throw Automation("Invalid argument");
                    }

                    // An annotative text is never Aligned (3) or Fit (5), as JUSTIFYTEXT of AutoCAD 2021 leaves it as it is.
                    if ((alignment == 3 || alignment == 5) && Text(o).Annotative == DxfAnnotativeStates.True)
                    {
                        return;
                    }

                    // The words are worked out in their fonts even from a text that was left, as it is made to hold another point.
                    ChangeEntity(o, "Justify", e =>
                    {
                        using (Measuring())
                        {
                            SetAlignment((DxfDBText)e, alignment);
                        }
                    });
                }
            );

            // The second point of a text left on its baseline is not used: a put is not applicable (AutoCAD 2021, GUI g3), a read
            // gives the origin (GUI g2).
            Property(
                "TextAlignmentPoint",
                textLike,
                o => PointOf(Text(o).AlignmentPoint),
                LispAxType.Point,
                (o, v) =>
                {
                    if (Text(o).IsDefaultAlignment)
                    {
                        throw Automation("Not applicable");
                    }

                    GeoPoint3 point = ToPoint(v);
                    ChangeText(o, "Alignment point", e => ((DxfDBText)e).AlignmentPoint = point);
                }
            );

            Property(
                "Height",
                textLike,
                o => Text(o).Height,
                LispAxType.Double,
                (o, v) =>
                {
                    double height = Positive(v);
                    ChangeText(o, "Height", e => ((DxfDBText)e).Height = height);
                }
            );
            Property(
                "Rotation",
                textLike,
                o => Text(o).Rotation,
                LispAxType.Double,
                (o, v) =>
                {
                    double rotation = Finite(v);

                    // Aligned and fitted words take their angle from their two points; theirs is read only.
                    if (
                        Text(o).HorizontalMode == DxfTextHorizontalMode.TextAlign
                        || Text(o).HorizontalMode == DxfTextHorizontalMode.TextFit
                    )
                    {
                        throw Automation("Description was not provided.");
                    }

                    ChangeText(o, "Rotation", e => ((DxfDBText)e).Rotation = rotation);
                }
            );
            Property(
                "StyleName",
                textLike,
                o => Text(o).TextStyleName,
                LispAxType.String,
                (o, v) =>
                {
                    string style = StyleNamed((string)v);
                    ChangeText(o, "Text style", e => ((DxfDBText)e).TextStyleName = style);
                }
            );
            Property(
                "InsertionPoint",
                textLike,
                o => PointOf(Text(o).Position),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 point = ToPoint(v);
                    ChangeText(o, "Position", e => ((DxfDBText)e).Position = point);
                }
            );

            Method("FieldCode", OfInterfaces("IAcadText", "IAcadMText"), 0, NoParameters, (o, a) =>
                CadFields.CodesOf(EntityOf(o))
            );
        }

        private void RegisterMTextMembers()
        {
            Func<LispVlaObject, bool> mtext = OfInterfaces("IAcadMText");
            DxfMText MText(LispVlaObject o) => As<DxfMText>(o);

            Property("TextString", mtext, o => MText(o).Contents, LispAxType.String, (o, v) => SetWords(o, (string)v));
            Property(
                "Height",
                mtext,
                o => MText(o).TextHeight,
                LispAxType.Double,
                (o, v) =>
                {
                    double height = Positive(v);
                    Set<DxfMText>(o, "Text height", e => e.TextHeight = height);
                }
            );
            Property(
                "Rotation",
                mtext,
                o => MText(o).Rotation,
                LispAxType.Double,
                (o, v) =>
                {
                    double rotation = Finite(v);
                    Set<DxfMText>(o, "Rotation", e => e.Rotation = rotation);
                }
            );
            Property(
                "StyleName",
                mtext,
                o => MText(o).TextStyleName,
                LispAxType.String,
                (o, v) =>
                {
                    string style = StyleNamed((string)v);
                    Set<DxfMText>(o, "Text style", e => e.TextStyleName = style);
                }
            );
            Property(
                "InsertionPoint",
                mtext,
                o => PointOf(MText(o).Location),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 location = ToPoint(v);
                    Set<DxfMText>(o, "Location", e => e.Location = location);
                }
            );
            Property(
                "Width",
                mtext,
                o => MText(o).Width,
                LispAxType.Double,
                (o, v) =>
                {
                    double width = NonNegative(v);
                    Set<DxfMText>(o, "Width", e => e.Width = width);
                }
            );
            Property(
                "AttachmentPoint",
                mtext,
                o => (int)MText(o).Attachment,
                LispAxType.Int,
                (o, v) =>
                {
                    int attachment = (int)v;

                    if (attachment < 1 || attachment > 9)
                    {
                        throw Automation("Invalid argument");
                    }

                    Set<DxfMText>(o, "Attachment", e => e.Attachment = (DxfAttachmentPoint)attachment);
                }
            );
        }

        #endregion

        #region Block references and attributes

        private void RegisterReferenceMembers()
        {
            Func<LispVlaObject, bool> reference = OfInterfaces("IAcadBlockReference", "IAcadMInsertBlock");
            DxfBlockReference Reference(LispVlaObject o) => As<DxfBlockReference>(o);

            Property(
                "Name",
                reference,
                o => Reference(o).Name,
                LispAxType.String,
                (o, v) =>
                {
                    string name = (string)v;

                    if (!Document.Database.BlockTable.Has(name))
                    {
                        throw Automation("Key not found");
                    }

                    Set<DxfBlockReference>(o, "Name", e => e.BlockTableRecord = Document.Database.BlockTable[name]);
                }
            );
            Property("EffectiveName", reference, o => CadDynamicBlocks.NameOf(Reference(o)));
            Property(
                "InsertionPoint",
                reference,
                o => PointOf(Reference(o).Position),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 position = ToPoint(v);
                    Set<DxfBlockReference>(o, "Position", e => e.Position = position);
                }
            );
            Property(
                "Rotation",
                reference,
                o => Reference(o).Rotation,
                LispAxType.Double,
                (o, v) =>
                {
                    double rotation = Finite(v);
                    Set<DxfBlockReference>(o, "Rotation", e => e.Rotation = rotation);
                }
            );
            Property(
                "XScaleFactor",
                reference,
                o => Reference(o).ScaleFactors.X,
                LispAxType.Double,
                (o, v) => SetScale(o, 0, (double)v)
            );
            Property(
                "YScaleFactor",
                reference,
                o => Reference(o).ScaleFactors.Y,
                LispAxType.Double,
                (o, v) => SetScale(o, 1, (double)v)
            );
            Property(
                "ZScaleFactor",
                reference,
                o => Reference(o).ScaleFactors.Z,
                LispAxType.Double,
                (o, v) => SetScale(o, 2, (double)v)
            );
            Property("HasAttributes", reference, o => AttributesOf(Reference(o)).Count > 0);
            Property("IsDynamicBlock", reference, o => CadDynamicBlocks.IsDynamic(Reference(o)));

            Method("GetAttributes", reference, 0, NoParameters, (o, a) =>
                LispVariant.OfArray(
                    LispSafeArray.Objects(AttributesOf(Reference(o)).Select(x => WrapEntity(x.Item)).ToList())
                )
            );
            Method("GetConstantAttributes", reference, 0, NoParameters, (o, a) =>
                LispVariant.OfArray(
                    LispSafeArray.Objects(ConstantAttributesOf(Reference(o)).Select(x => WrapEntity(x.Item)).ToList())
                )
            );
        }

        private void SetScale(LispVlaObject target, int axis, double factor)
        {
            if (factor == 0.0 || double.IsNaN(factor) || double.IsInfinity(factor))
            {
                throw Automation("Invalid argument");
            }

            Set<DxfBlockReference>(target, "Scale", e =>
            {
                GeoVector3 now = e.ScaleFactors;
                e.ScaleFactors = new GeoVector3(
                    axis == 0 ? factor : now.X,
                    axis == 1 ? factor : now.Y,
                    axis == 2 ? factor : now.Z
                );
            });
        }

        /// <summary>The attributes a reference holds, in order: the ATTRIBs of its record that are not erased.</summary>
        private static List<DxfAttributeReference> AttributesOf(DxfBlockReference reference) =>
            reference.AttributeCollection.Where(a => !a.IsErased).ToList();

        /// <summary>The attribute definitions of a reference's block that are constant, in order: their values are the block's, not the reference's.</summary>
        private static List<DxfAttributeDefinition> ConstantAttributesOf(DxfBlockReference reference)
        {
            DxfBlockTableRecord block = reference.BlockTableRecord;

            return block == null
                ? new List<DxfAttributeDefinition>()
                : block.OfType<DxfAttributeDefinition>().Where(d => !d.IsErased && d.Constant).ToList();
        }

        private void RegisterAttributeMembers()
        {
            Func<LispVlaObject, bool> reference = OfInterfaces("IAcadAttributeReference");
            Func<LispVlaObject, bool> definition = OfInterfaces("IAcadAttribute");
            Func<LispVlaObject, bool> both = OfInterfaces("IAcadAttributeReference", "IAcadAttribute");
            DxfAttributeReference Reference(LispVlaObject o) => As<DxfAttributeReference>(o);
            DxfAttributeDefinition Definition(LispVlaObject o) => As<DxfAttributeDefinition>(o);

            // Attributes write to the ATTRIB of their INSERT, as the Properties palette does (D224); entmod of an ATTRIB stays refused.
            Property(
                "TagString",
                reference,
                o => Reference(o).Tag,
                LispAxType.String,
                (o, v) =>
                {
                    string tag = ValidTag(v);
                    ChangeText(o, "Tag", e => ((DxfAttributeReference)e).Tag = tag);
                }
            );
            Property(
                "TagString",
                definition,
                o => Definition(o).Tag,
                LispAxType.String,
                (o, v) =>
                {
                    string tag = ValidTag(v);
                    ChangeText(o, "Tag", e => ((DxfAttributeDefinition)e).Tag = tag);
                }
            );
            Property(
                "PromptString",
                definition,
                o => Definition(o).Prompt,
                LispAxType.String,
                (o, v) =>
                {
                    string prompt = ValidPrompt(v);
                    ChangeText(o, "Prompt", e => ((DxfAttributeDefinition)e).Prompt = prompt);
                }
            );
            Property(
                "TextString",
                both,
                o => As<DxfDBText>(o).TextString,
                LispAxType.String,
                (o, v) => ChangeText(o, "Value", e => ((DxfDBText)e).TextString = (string)v)
            );
            Property(
                "Invisible",
                reference,
                o => Reference(o).Invisible,
                LispAxType.Bool,
                (o, v) => ChangeText(o, "Invisible", e => ((DxfAttributeReference)e).Invisible = (bool)v)
            );
            Property(
                "Invisible",
                definition,
                o => Definition(o).Invisible,
                LispAxType.Bool,
                (o, v) => ChangeText(o, "Invisible", e => ((DxfAttributeDefinition)e).Invisible = (bool)v)
            );
            Property("Constant", reference, o => Reference(o).IsConstant);
            Property("Constant", definition, o => Definition(o).Constant);
        }

        #endregion
    }
}
