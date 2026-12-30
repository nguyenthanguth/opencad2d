using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The objects constraints can be tied to, as numbers the solver moves and back: a LINE, a CIRCLE, an ARC and a light
    /// polyline, its arc segments with their bulges, each drawn in the plane of the world's XY (its normal on the Z axis);
    /// any other object, a line out of the plane, is not one.
    /// </summary>
    internal static class CadConstraintShapes
    {
        private const double Flat = 1E-9;

        /// <summary>The shape of an object; null for an object constraints cannot be tied to.</summary>
        internal static CadShape Of(DxfEntity entity)
        {
            if (entity == null)
            {
                return null;
            }

            string handle = entity.Handle;

            switch (entity)
            {
                case DxfLine line:
                    return Flat3(line.Normal) && Level(line.StartPoint.Z) && Level(line.EndPoint.Z)
                        ? new CadShape(
                            handle,
                            CadShapeKind.Line,
                            new[] { line.StartPoint.X, line.StartPoint.Y, line.EndPoint.X, line.EndPoint.Y }
                        )
                        : null;
                case DxfCircle circle:
                    return
                        Flat3(circle.Normal)
                        && Level(circle.Center.Z)
                        && circle.Radius > 0.0
                        && !double.IsInfinity(circle.Radius)
                        ? new CadShape(
                            handle,
                            CadShapeKind.Circle,
                            new[] { circle.Center.X, circle.Center.Y, circle.Radius }
                        )
                        : null;
                case DxfArc arc:
                    if (
                        !Flat3(arc.Normal)
                        || !Level(arc.Center.Z)
                        || !(arc.Radius > 0.0)
                        || double.IsInfinity(arc.Radius)
                    )
                    {
                        return null;
                    }

                    return new CadShape(
                        handle,
                        CadShapeKind.Arc,
                        new[]
                        {
                            arc.Center.X,
                            arc.Center.Y,
                            arc.Radius,
                            arc.Center.X + arc.Radius * Math.Cos(arc.StartAngle),
                            arc.Center.Y + arc.Radius * Math.Sin(arc.StartAngle),
                            arc.Center.X + arc.Radius * Math.Cos(arc.EndAngle),
                            arc.Center.Y + arc.Radius * Math.Sin(arc.EndAngle),
                        }
                    );
                case DxfPolyline polyline:
                    if (!Flat3(polyline.Normal) || polyline.NumberOfVertices < 2 || !Level(polyline.Elevation))
                    {
                        return null;
                    }

                    bool bulged = !polyline.IsOnlyLines;
                    var values = new double[polyline.NumberOfVertices * (bulged ? 3 : 2)];

                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        GeoPoint2 p = polyline.GetPoint2dAt(i);
                        values[2 * i] = p.X;
                        values[2 * i + 1] = p.Y;

                        if (bulged)
                        {
                            values[2 * polyline.NumberOfVertices + i] = polyline.GetBulgeAt(i);
                        }
                    }

                    return new CadShape(handle, CadShapeKind.Polyline, values, polyline.Closed) { Bulged = bulged };
                case DxfEllipse ellipse:
                    if (
                        !Flat3(ellipse.Normal)
                        || !Level(ellipse.Center.Z)
                        || !Level(ellipse.MajorAxis.Z)
                        || !(ellipse.RadiusRatio > 0.0)
                        || double.IsInfinity(ellipse.RadiusRatio)
                    )
                    {
                        return null;
                    }

                    double majorLen = Math.Sqrt(
                        ellipse.MajorAxis.X * ellipse.MajorAxis.X + ellipse.MajorAxis.Y * ellipse.MajorAxis.Y
                    );

                    if (!(majorLen > 1E-9) || double.IsInfinity(majorLen))
                    {
                        return null;
                    }

                    var round = new List<double>
                    {
                        ellipse.Center.X,
                        ellipse.Center.Y,
                        ellipse.Center.X + ellipse.MajorAxis.X,
                        ellipse.Center.Y + ellipse.MajorAxis.Y,
                        ellipse.RadiusRatio,
                    };

                    // An elliptical arc has its two ends after them.
                    if (!ellipse.Closed)
                    {
                        GeoPoint3 first = ellipse.StartPoint;
                        GeoPoint3 last = ellipse.EndPoint;
                        round.AddRange(new[] { first.X, first.Y, last.X, last.Y });
                    }

                    return new CadShape(handle, CadShapeKind.Ellipse, round.ToArray());
                case DxfDBText text:
                    if (!Flat3(text.Normal) || !Level(text.Position.Z))
                    {
                        return null;
                    }

                    GeoPoint3 anchor = AnchorOf(text);
                    return new CadShape(
                        handle,
                        CadShapeKind.Text,
                        new[]
                        {
                            anchor.X,
                            anchor.Y,
                            anchor.X + Math.Cos(text.Rotation),
                            anchor.Y + Math.Sin(text.Rotation),
                        }
                    );
                case DxfMText mtext:
                    if (!Flat3(mtext.Normal) || !Level(mtext.Location.Z))
                    {
                        return null;
                    }

                    return new CadShape(
                        handle,
                        CadShapeKind.Text,
                        new[]
                        {
                            mtext.Location.X,
                            mtext.Location.Y,
                            mtext.Location.X + Math.Cos(mtext.Rotation),
                            mtext.Location.Y + Math.Sin(mtext.Rotation),
                        }
                    );
                case DxfSpline spline:
                    if (spline.IsNull || spline.NumControlPoints < 2)
                    {
                        return null;
                    }

                    var ctrl = new double[spline.NumControlPoints * 2];

                    for (int i = 0; i < spline.NumControlPoints; i++)
                    {
                        GeoPoint3 p = spline.GetControlPointAt(i);

                        if (!Level(p.Z))
                        {
                            return null;
                        }

                        ctrl[2 * i] = p.X;
                        ctrl[2 * i + 1] = p.Y;
                    }

                    SplineCurvatureFactors(spline, out double startCurv, out double endCurv);
                    return new CadShape(handle, CadShapeKind.Spline, ctrl, spline.Closed)
                    {
                        StartCurvatureFactor = startCurv,
                        EndCurvatureFactor = endCurv,
                    };
            }

            return null;
        }

        private static void SplineCurvatureFactors(DxfSpline spline, out double startFactor, out double endFactor)
        {
            startFactor = 0.0;
            endFactor = 0.0;

            try
            {
                DxfNurbsData data = spline.NurbsData;
                int p = data.Degree;

                if (p < 2 || spline.NumControlPoints < 3)
                {
                    return;
                }

                double baseFactor = (p - 1.0) / p;
                IReadOnlyList<double> knots = data.GetKnots();

                if (knots != null && knots.Count > p + 2)
                {
                    double du1 = knots[p + 1] - knots[p];
                    double du2 = knots[p + 2] - knots[p];
                    startFactor = du1 > 1E-12 && du2 > 1E-12 ? baseFactor * (du1 / du2) : baseFactor;
                    int endIdx = knots.Count - 1 - p;

                    if (endIdx >= 2)
                    {
                        double eu1 = knots[endIdx] - knots[endIdx - 1];
                        double eu2 = knots[endIdx] - knots[endIdx - 2];
                        endFactor = eu1 > 1E-12 && eu2 > 1E-12 ? baseFactor * (eu1 / eu2) : baseFactor;
                    }
                    else
                    {
                        endFactor = baseFactor;
                    }
                }
                else
                {
                    startFactor = baseFactor;
                    endFactor = baseFactor;
                }
            }
            catch (Exception)
            {
                startFactor = 2.0 / 3.0;
                endFactor = 2.0 / 3.0;
            }
        }

        /// <summary>
        /// Whether an object has left the world's XY plane: a point of it off the plane, or a circle, an arc, an ellipse, a
        /// polyline or a text tilted. A line from (0, 0, 5) to (10, 0, 5) has; one turned about itself has not.
        /// </summary>
        internal static bool IsOffPlane(DxfEntity entity)
        {
            bool Off(double z) => Math.Abs(z) > Tolerance.Default.EqualPoint;
            bool Tilted(GeoVector3 normal) =>
                Math.Abs(normal.X) > Tolerance.Default.EqualVector
                || Math.Abs(normal.Y) > Tolerance.Default.EqualVector;

            switch (entity)
            {
                case DxfLine line:
                    return Off(line.StartPoint.Z) || Off(line.EndPoint.Z);
                case DxfCircle circle:
                    return Tilted(circle.Normal) || Off(circle.Center.Z);
                case DxfArc arc:
                    return Tilted(arc.Normal) || Off(arc.Center.Z);
                case DxfEllipse ellipse:
                    return Tilted(ellipse.Normal) || Off(ellipse.Center.Z) || Off(ellipse.MajorAxis.Z);
                case DxfPolyline polyline:
                    return Tilted(polyline.Normal) || Off(polyline.Elevation);
                case DxfDBText text:
                    return Tilted(text.Normal) || Off(text.Position.Z);
                case DxfMText mtext:
                    return Tilted(mtext.Normal) || Off(mtext.Location.Z);
                case DxfSpline spline:
                    return !spline.IsNull
                        && Enumerable.Range(0, spline.NumControlPoints).Any(i => Off(spline.GetControlPointAt(i).Z));
                default:
                    return false;
            }
        }

        private static bool Flat3(GeoVector3 normal) =>
            Math.Abs(normal.X) < Flat && Math.Abs(normal.Y) < Flat && normal.Z > 0.0;

        private static bool Level(double z) => Math.Abs(z) < 1E-9;

        /// <summary>
        /// Whether a solve gave an object numbers other than it has, which it is then written back for: more than 1E-12 and the
        /// rounding of the number (4E-10 at 1E6). AutoCAD 2021 drops a constraint off by 3E-10 or more when it reads a DXF: a
        /// point 500 from the origin that a solve moved by 2E-9 and that was left where it stood lost its constraint.
        /// </summary>
        internal static bool Differ(double[] a, double[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (Writes(a[i], b[i]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether one number of an object is written back, as <see cref="Differ"/> says.</summary>
        internal static bool Writes(double a, double b) => Math.Abs(a - b) > 1E-12 + 4E-16 * Math.Abs(a);

        /// <summary>
        /// Whether two coordinates are apart by more than a hair: 1E-10 of the number where it is up to 1E6 (1E-4 mm at most), so
        /// that a correction of 0.1 mm of a coordinate at 2.3E9 is not taken for rounding.
        /// </summary>
        internal static bool Differs(double a, double b) =>
            Math.Abs(a - b) > 1E-10 * Math.Max(1.0, Math.Min(Math.Abs(a), 1E6));

        /// <summary>Writes the numbers of a shape solved back into its object.</summary>
        internal static void Apply(DxfEntity entity, CadShape shape, double[] values)
        {
            switch (entity)
            {
                case DxfLine line:
                    line.StartPoint = new GeoPoint3(values[0], values[1], line.StartPoint.Z);
                    line.EndPoint = new GeoPoint3(values[2], values[3], line.EndPoint.Z);
                    break;
                case DxfCircle circle:
                    circle.Center = new GeoPoint3(values[0], values[1], circle.Center.Z);
                    circle.Radius = values[2];
                    break;
                case DxfArc arc:
                    arc.Center = new GeoPoint3(values[0], values[1], arc.Center.Z);
                    arc.Radius = values[2];
                    arc.StartAngle = Normalised(Math.Atan2(values[4] - values[1], values[3] - values[0]));
                    arc.EndAngle = Normalised(Math.Atan2(values[6] - values[1], values[5] - values[0]));
                    break;
                case DxfPolyline polyline:
                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        polyline.SetPointAt(i, new GeoPoint2(values[2 * i], values[2 * i + 1]));
                    }

                    if (shape.Bulged)
                    {
                        for (int i = 0; i < polyline.NumberOfVertices; i++)
                        {
                            double bulge = values[2 * polyline.NumberOfVertices + i];

                            if (polyline.GetBulgeAt(i) != bulge)
                            {
                                polyline.SetBulgeAt(i, bulge);
                            }
                        }
                    }

                    break;
                case DxfEllipse ellipse when values.Length > 5:
                    // An arc solved to a ratio above one has its axes the other way round: the longer one is the major.
                    double ratio = Math.Max(1E-6, values[4]);
                    var major = new GeoVector3(values[2] - values[0], values[3] - values[1], 0.0);
                    double quarter = 0.0;

                    if (ratio > 1.0)
                    {
                        major = new GeoVector3(-major.Y * ratio, major.X * ratio, 0.0);
                        ratio = 1.0 / ratio;
                        quarter = Math.PI / 2.0;
                    }

                    ellipse.Set(
                        new GeoPoint3(values[0], values[1], ellipse.Center.Z),
                        ellipse.Normal,
                        major,
                        ratio,
                        AngleOfEnd(values, 5, quarter, ellipse.StartAngle),
                        AngleOfEnd(values, 7, quarter, ellipse.EndAngle)
                    );
                    break;
                case DxfEllipse ellipse:
                    ellipse.Set(
                        new GeoPoint3(values[0], values[1], ellipse.Center.Z),
                        ellipse.Normal,
                        new GeoVector3(values[2] - values[0], values[3] - values[1], 0.0),
                        Math.Max(1E-6, Math.Min(1.0, values[4])),
                        ellipse.StartAngle,
                        ellipse.EndAngle
                    );
                    break;
                case DxfDBText text:
                    PlaceText(text, values);
                    break;
                case DxfMText mtext:
                    mtext.Location = new GeoPoint3(values[0], values[1], mtext.Location.Z);
                    mtext.Rotation = Normalised(Math.Atan2(values[3] - values[1], values[2] - values[0]));
                    break;
                case DxfSpline spline:
                    if (spline.HasFitData)
                    {
                        spline.PurgeFitData();
                    }

                    for (int i = 0; i < spline.NumControlPoints && 2 * i + 1 < values.Length; i++)
                    {
                        GeoPoint3 was = spline.GetControlPointAt(i);
                        spline.SetControlPointAt(i, new GeoPoint3(values[2 * i], values[2 * i + 1], was.Z));
                    }

                    break;
            }
        }

        // The angle from the major axis of an end of an elliptical arc solved, a quarter turn less where its axes changed
        // places; the one it had where that is the same to the rounding, so that an arc whose ends did not move on it keeps its
        // numbers, an end at 2 pi as 2 pi and not nought.
        private static double AngleOfEnd(double[] v, int end, double quarter, double had)
        {
            double ux = v[2] - v[0];
            double uy = v[3] - v[1];
            double x = v[end] - v[0];
            double y = v[end + 1] - v[1];
            double angle = Normalised(Math.Atan2(ux * y - uy * x, ux * x + uy * y) - quarter);
            return Math.Abs(Math.IEEERemainder(angle - had, 2.0 * Math.PI)) > 1E-10 ? angle : had;
        }

        /// <summary>
        /// The one point a TEXT is held by, as AutoCAD 2021 ties it: its alignment point where it is justified, else its
        /// start. A text "HELLO" justified right at (10, 10) is held at (10, 10), not at the start of its words.
        /// </summary>
        internal static GeoPoint3 AnchorOf(DxfDBText text) =>
            text.IsDefaultAlignment ? text.Position : text.AlignmentPoint;

        // A justified text moves and turns whole: the start of its words stays where it was from the point it is held by.
        private static void PlaceText(DxfDBText text, double[] values)
        {
            double angle = Normalised(Math.Atan2(values[3] - values[1], values[2] - values[0]));

            if (text.IsDefaultAlignment)
            {
                text.Position = new GeoPoint3(values[0], values[1], text.Position.Z);
                text.Rotation = angle;
                return;
            }

            GeoPoint3 start = text.Position;
            GeoPoint3 held = text.AlignmentPoint;
            double turn = angle - text.Rotation;
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            double x = start.X - held.X;
            double y = start.Y - held.Y;
            text.Rotation = angle;
            text.AlignmentPoint = new GeoPoint3(values[0], values[1], held.Z);
            text.Position = new GeoPoint3(values[0] + x * cos - y * sin, values[1] + x * sin + y * cos, start.Z);
        }

        private static double Normalised(double angle)
        {
            double turn = 2.0 * Math.PI;
            angle %= turn;
            return angle < 0.0 ? angle + turn : angle;
        }

        /// <summary>
        /// The place of a part of a shape: the start, the end or the middle of a line or of a segment, the start, the end or
        /// the centre of an arc, the centre of a circle; null for a part the shape has none of.
        /// </summary>
        internal static GeoPoint2? PointOf(CadShape shape, CadRef r)
        {
            double[] v = shape.Values;

            switch (shape.Kind)
            {
                case CadShapeKind.Line:
                    switch (r.Part)
                    {
                        case CadPart.Start:
                            return new GeoPoint2(v[0], v[1]);
                        case CadPart.End:
                            return new GeoPoint2(v[2], v[3]);
                        case CadPart.Mid:
                            return new GeoPoint2((v[0] + v[2]) / 2.0, (v[1] + v[3]) / 2.0);
                    }

                    return null;
                case CadShapeKind.Circle:
                    return r.Part == CadPart.Center ? new GeoPoint2(v[0], v[1]) : (GeoPoint2?)null;
                case CadShapeKind.Arc:
                    switch (r.Part)
                    {
                        case CadPart.Center:
                            return new GeoPoint2(v[0], v[1]);
                        case CadPart.Start:
                            return new GeoPoint2(v[3], v[4]);
                        case CadPart.End:
                            return new GeoPoint2(v[5], v[6]);
                    }

                    return null;
                case CadShapeKind.Polyline:
                    if (r.Segment < 0 || r.Segment >= shape.Segments)
                    {
                        return null;
                    }

                    int a = 2 * r.Segment;
                    int b = 2 * ((r.Segment + 1) % shape.Vertices);

                    switch (r.Part)
                    {
                        case CadPart.Start:
                            return new GeoPoint2(v[a], v[a + 1]);
                        case CadPart.End:
                            return new GeoPoint2(v[b], v[b + 1]);
                        case CadPart.Mid:
                            return new GeoPoint2((v[a] + v[b]) / 2.0, (v[a + 1] + v[b + 1]) / 2.0);
                        case CadPart.Center:
                            CadShape round = shape.RoundOf(r);
                            return round.Kind == CadShapeKind.Arc
                                ? new GeoPoint2(round.Values[0], round.Values[1])
                                : (GeoPoint2?)null;
                    }

                    return null;
                case CadShapeKind.Ellipse:
                    switch (r.Part)
                    {
                        case CadPart.Center:
                            return new GeoPoint2(v[0], v[1]);
                        case CadPart.Start when v.Length > 5:
                            return new GeoPoint2(v[5], v[6]);
                        case CadPart.End when v.Length > 5:
                            return new GeoPoint2(v[7], v[8]);
                    }

                    return null;
                case CadShapeKind.Text:
                    return r.Part == CadPart.Start ? new GeoPoint2(v[0], v[1]) : (GeoPoint2?)null;
                case CadShapeKind.Spline:
                    if (v.Length < 4)
                    {
                        return null;
                    }

                    switch (r.Part)
                    {
                        case CadPart.Start:
                            return new GeoPoint2(v[0], v[1]);
                        case CadPart.End:
                            return new GeoPoint2(v[v.Length - 2], v[v.Length - 1]);
                    }

                    return null;
            }

            return null;
        }

        /// <summary>
        /// The middle of the curve of an arc segment of a polyline: (10, 0) to (10, 10) with a bulge of 1 has it at (15, 5).
        /// Null where the segment is not an arc.
        /// </summary>
        internal static GeoPoint2? ArcMiddle(CadShape shape, int segment)
        {
            if (shape.Kind != CadShapeKind.Polyline || !shape.IsArc(segment))
            {
                return null;
            }

            double[] v = shape.Values;
            int a = 2 * segment;
            int b = 2 * ((segment + 1) % shape.Vertices);

            return DisplayItem2.TryBulgeArc(
                v[a],
                v[a + 1],
                v[b],
                v[b + 1],
                v[2 * shape.Vertices + segment],
                out double cx,
                out double cy,
                out double radius,
                out double start,
                out double sweep
            )
                ? new GeoPoint2(
                    cx + radius * Math.Cos(start + sweep / 2.0),
                    cy + radius * Math.Sin(start + sweep / 2.0)
                )
                : (GeoPoint2?)null;
        }

        /// <summary>
        /// The parts of a shape (or of one segment of it) that a point can be picked at, with where each lies: the ends, the
        /// middle of a line or a straight segment, the centre of a circle, an arc or an arc segment, in that order. An elliptical arc has its ends and its centre.
        /// </summary>
        internal static List<KeyValuePair<CadPart, GeoPoint2>> PartsOf(CadShape shape, int segment)
        {
            var parts = new List<KeyValuePair<CadPart, GeoPoint2>>();
            var probe = new CadRef(shape.Handle, segment, CadPart.Start);

            // The middle of an arc segment's curve is not worked out.
            foreach (
                CadPart part in shape.IsArc(segment)
                    ? new[] { CadPart.Start, CadPart.End, CadPart.Center }
                    : new[] { CadPart.Start, CadPart.End, CadPart.Mid, CadPart.Center }
            )
            {
                GeoPoint2? p = PointOf(shape, probe.Of(part));

                if (p.HasValue)
                {
                    parts.Add(new KeyValuePair<CadPart, GeoPoint2>(part, p.Value));
                }
            }

            return parts;
        }

        /// <summary>
        /// The part of <paramref name="parts"/> nearest <paramref name="at"/>; ties keep the earlier part in the list.
        /// </summary>
        internal static KeyValuePair<CadPart, GeoPoint2> NearestPart(
            List<KeyValuePair<CadPart, GeoPoint2>> parts,
            GeoPoint2 at
        )
        {
            KeyValuePair<CadPart, GeoPoint2> best = parts[0];
            double least = (best.Value - at).Length;

            for (int i = 1; i < parts.Count; i++)
            {
                double d = (parts[i].Value - at).Length;

                if (d < least)
                {
                    least = d;
                    best = parts[i];
                }
            }

            return best;
        }
    }
}
