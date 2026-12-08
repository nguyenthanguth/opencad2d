using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Core;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// OFFSET as AutoCAD 2021 asks it: a distance or Through, Erase and Layer, then an object and the side, again and again,
    /// with Multiple and Undo inside. Polylines follow OFFSETGAPTYPE (0 extend, 1 fillet, 2 chamfer) and keep per-vertex
    /// widths; other curves use the library's <c>GetOffsetCurves</c>.
    /// </summary>
    internal static partial class CadCommands
    {
        // The session key shared by OFFSETGAPTYPE (0 extend, 1 fillet, 2 chamfer) and OFFSET.
        internal const string OffsetGapTypeKey = "offsetgaptype";

        private static readonly GeoVector3 PlanUp = new GeoVector3(0.0, 0.0, 1.0);

        private static IEnumerable<CadPrompt> Offset(CadCommandContext c)
        {
            bool erase = c.Remembered("offset.erase", 0.0) != 0.0;
            bool current = c.Remembered("offset.layer", 0.0) != 0.0;
            double distance = c.Remembered("offset.distance", -1.0);
            int gapType = (int)Kept(c.Session, OffsetGapTypeKey, 0.0);
            c.Write(
                "Current settings: Erase source="
                    + (erase ? "Yes" : "No")
                    + "  Layer="
                    + (current ? "Current" : "Source")
                    + "  OFFSETGAPTYPE="
                    + gapType.ToString(CultureInfo.InvariantCulture)
            );

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        "Specify offset distance",
                        null,
                        new[] { "Through", "Erase", "Layer" },
                        distance < 0.0 ? "Through" : Length(distance),
                        true
                    )
                    .TakingDistance();

                if (c.Input.Is("Through"))
                {
                    distance = -1.0;
                    break;
                }

                if (c.Input.Is("Erase"))
                {
                    yield return CadPrompt.ForKeyword(
                        "Erase source object after offsetting?",
                        new[] { "Yes", "No" },
                        erase ? "Yes" : "No"
                    );
                    erase = c.Input.Is("Yes") || (c.Input.IsNone && erase);
                    c.Remember("offset.erase", erase ? 1.0 : 0.0);
                    continue;
                }

                if (c.Input.Is("Layer"))
                {
                    yield return CadPrompt.ForKeyword(
                        "Enter layer option for offset objects",
                        new[] { "Current", "Source" },
                        current ? "Current" : "Source"
                    );
                    current = c.Input.Is("Current") || (c.Input.IsNone && current);
                    c.Remember("offset.layer", current ? 1.0 : 0.0);
                    continue;
                }

                if (c.Input.IsNone)
                {
                    break;
                }

                double typed;

                if (c.Input.IsPoint)
                {
                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint("Specify second point", first);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    typed = (c.Input.Point - first).Length;
                }
                else if (
                    c.Input.Kind != CadInputKind.Text
                    || !CadUnits.TryLength(c.Input.Text, c.Database.Lunits, out typed)
                    || double.IsNaN(typed)
                    || double.IsInfinity(typed)
                )
                {
                    c.Write("Requires numeric distance, two points, or option keyword.");
                    continue;
                }

                if (!(typed > c.Session.Tolerance.EqualPoint))
                {
                    c.Write("Value must be positive and nonzero.");
                    continue;
                }

                distance = typed;
                break;
            }

            c.Remember("offset.distance", distance);
            bool through = distance < 0.0;
            var marks = new List<CadGroupMark>();

            while (true)
            {
                yield return CadPrompt
                    .ForEntity("Select object to offset", new[] { "Exit", "Undo" }, "Exit")
                    .Expecting("Exit");

                if (c.Input.Is("Undo"))
                {
                    TakeBackLast(c, marks);
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                string source = c.Input.Handles[0];

                if (!Offsettable(c, source))
                {
                    continue;
                }

                bool multiple = false;
                bool erased = false;

                while (true)
                {
                    string ask = through ? "Specify through point" : "Specify point on side to offset";
                    string from = source;

                    // The offset the point at the cursor would make, as AutoCAD 2021 drags it to the side the cursor is on.
                    CadPreview shown = CadPreview.Making(c, input =>
                        OffsetCurves(c.Session, from, input.Point, distance, true) is IReadOnlyList<DxfCurve> curves
                            ? OffsetCopies(curves, current ? c.Database.Clayer : null)
                            : null
                    );
                    yield return (
                        multiple
                            ? CadPrompt.ForPoint(ask, null, new[] { "Exit", "Undo" }, "next object")
                            : CadPrompt.ForPoint(ask, null, new[] { "Exit", "Multiple", "Undo" }, "Exit")
                    ).Previewing(shown);

                    if (c.Input.Is("Exit"))
                    {
                        yield break;
                    }

                    if (c.Input.Is("Multiple"))
                    {
                        multiple = true;
                        continue;
                    }

                    if (c.Input.Is("Undo"))
                    {
                        TakeBackLast(c, marks);
                        break;
                    }

                    if (!c.Input.IsPoint)
                    {
                        break;
                    }

                    c.OpenUndoStep();
                    CadGroupMark mark = c.Document.MarkGroup();
                    string made = OffsetOne(c, source, c.Input.Point, distance, erase && !erased, current);

                    if (made == null)
                    {
                        if (!multiple)
                        {
                            break;
                        }

                        continue;
                    }

                    marks.Add(mark);
                    erased = erased || erase;

                    if (!multiple)
                    {
                        break;
                    }

                    // Multiple offsets each new curve from the one made last, as AutoCAD's does: 10, 20, 30 from the first.
                    source = made;
                }
            }
        }

        /// <summary>Reads the drawing back to before the last pick of the command, or says there is nothing to undo.</summary>
        private static void TakeBackLast(CadCommandContext c, List<CadGroupMark> marks)
        {
            if (marks.Count == 0)
            {
                c.Write("Everything has been undone");
                return;
            }

            c.Document.BackTo(marks[marks.Count - 1]);
            marks.RemoveAt(marks.Count - 1);
        }

        /// <summary>Whether an object can be offset: a curve of the plan on a layer not locked.</summary>
        private static bool Offsettable(CadCommandContext c, string handle)
        {
            DxfEntity entity = c.Document.FindEntity(handle);

            if (!CadEdits.CanOffset(entity))
            {
                c.Write("Cannot offset that object.");
                return false;
            }

            if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                c.Write("Object is on a locked layer.");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Offsets one curve to the side of a point, or through it, as one pick of OFFSET: the side is that of the point from the
        /// curve where it comes nearest, a line's own way along it, the rest outwards or to the right. Gives the handle of the
        /// first curve made, or null where none was.
        /// </summary>
        private static string OffsetOne(
            CadCommandContext c,
            string handle,
            GeoPoint2 side,
            double distance,
            bool erase,
            bool currentLayer
        )
        {
            CadEditPlan plan = CadEdits.Offset(
                c.Session,
                handle,
                side,
                distance,
                erase,
                currentLayer ? c.Database.Clayer : null
            );

            if (plan == null)
            {
                c.Write("Cannot offset that object.");
                return null;
            }

            CadEditResult result = c.Apply(plan.Planned, plan.Write);
            return result.Succeeded ? AddedHandle(result) : null;
        }

        /// <summary>The curves OFFSET adds of those an offset made, as they are added and previewed: copies, on a layer given or their own.</summary>
        internal static List<DxfCurve> OffsetCopies(IReadOnlyList<DxfCurve> made, string layer)
        {
            var copies = new List<DxfCurve>();

            foreach (DxfCurve piece in made)
            {
                DxfCurve copy = (DxfCurve)piece.Clone();
                CadOwnerTag.Remove(copy);

                if (layer != null)
                {
                    copy.Layer = layer;
                }

                copies.Add(copy);
            }

            return copies;
        }

        /// <summary>
        /// The curves the offset of one curve to the side of a point, or through it, makes, as <see cref="OffsetOne"/> adds them
        /// and the prompt of the side previews them; null where it makes none.
        /// </summary>
        internal static IReadOnlyList<DxfCurve> OffsetCurves(
            CadCommandSession session,
            string handle,
            GeoPoint2 side,
            double distance,
            bool quiet = false
        )
        {
            if (!(session.Document.FindEntity(handle) is DxfCurve curve))
            {
                return null;
            }

            GeoPoint3 at = P3(side);
            IReadOnlyList<DxfCurve> made;

            try
            {
                bool straight = curve is DxfLine || curve is DxfXline || curve is DxfRay;
                GeoPoint3 near = curve.GetClosestPointTo(at, straight);
                var away = new GeoVector2(side.X - near.X, side.Y - near.Y);
                double length = distance < 0.0 ? away.Length : distance;

                // Through a point past an end of an open arc, ellipse, polyline or spline, where its nearest point is that end:
                // the distance is that to the line tangent there, and the side the point stands of it, as AutoCAD measures it.
                bool beyond = false;
                GeoVector3 tangent = default;

                if (distance < 0.0 && !straight && !curve.Closed)
                {
                    double slack = session.Tolerance.EqualPoint;

                    if (near.DistanceTo(curve.StartPoint) <= slack || near.DistanceTo(curve.EndPoint) <= slack)
                    {
                        tangent = Way(curve, near, slack);
                        double speed = Math.Sqrt(tangent.X * tangent.X + tangent.Y * tangent.Y);
                        beyond = speed > 0.0;

                        if (beyond)
                        {
                            length = Math.Abs(tangent.X * away.Y - tangent.Y * away.X) / speed;
                        }
                    }
                }

                if (!(length > session.Tolerance.EqualPoint))
                {
                    return null;
                }

                switch (curve)
                {
                    case DxfArc arc:
                        bool outsideArc = beyond
                            ? away.X * (near.X - arc.Center.X) + away.Y * (near.Y - arc.Center.Y) > 0.0
                            : Outside(arc.Center, side, arc.Radius);
                        made = arc.GetOffsetCurves(outsideArc ? length : -length);
                        break;
                    case DxfCircle circle:
                        made = circle.GetOffsetCurves(Outside(circle.Center, side, circle.Radius) ? length : -length);
                        break;
                    case DxfEllipse ellipse:
                        // Beyond an end the outer side is that of the normal that points away from the centre.
                        bool outsideEllipse = beyond
                            ? (away.X * tangent.Y - away.Y * tangent.X)
                                * ((near.X - ellipse.Center.X) * tangent.Y - (near.Y - ellipse.Center.Y) * tangent.X)
                                > 0.0
                            : OutsideEllipse(ellipse, side);
                        made = ellipse.GetOffsetCurves(outsideEllipse ? length : -length);
                        break;
                    case DxfPolyline polyline:
                    {
                        GeoVector3 way = Way(curve, near, session.Tolerance.EqualPoint);
                        double left = way.X * away.Y - way.Y * away.X;
                        double signed = left < 0.0 ? length : -length;
                        int gapType = (int)Kept(session, OffsetGapTypeKey, 0.0);
                        made = OffsetPolyline(polyline, signed, gapType, session.Tolerance);
                        break;
                    }
                    default:
                    {
                        // A line goes to the left of its way above nought, a polyline and a spline to the right, seen from above.
                        GeoVector3 way = Way(curve, near, session.Tolerance.EqualPoint);
                        double left = way.X * away.Y - way.Y * away.X;
                        double signed = straight ? (left > 0.0 ? length : -length) : (left < 0.0 ? length : -length);
                        made = curve.GetOffsetCurvesGivenPlaneNormal(PlanUp, signed);
                        break;
                    }
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                // The preview asks at every move of the mouse, and logs nothing.
                if (!quiet)
                {
                    GeometryHelperLog.Debug("OFFSET: " + handle + " has no offset there: " + exception.Message);
                }

                made = null;
            }

            return made;
        }

        /// <summary>
        /// The way a curve runs at a point of it: its first derivative there. At a vertex of a polyline whose segment there has no
        /// length, a vertex given twice, the way of the nearest segment that has one, as AutoCAD takes it: the polyline (0, 0),
        /// (10, 0), (10, 10), (10, 10) runs up at its last vertex, as it does without the repeat, and (0, 0), (10, 0), (10, 0),
        /// (10, 10) runs up at its second, as it does without the repeat.
        /// </summary>
        /// <param name="curve">The curve.</param>
        /// <param name="at">The point, on the curve.</param>
        /// <param name="slack">The length below which a segment has none.</param>
        private static GeoVector3 Way(DxfCurve curve, GeoPoint3 at, double slack)
        {
            GeoVector3 way = curve.GetFirstDerivative(at);

            if (
                Math.Sqrt(way.X * way.X + way.Y * way.Y) > slack
                || !(curve is DxfPolyline || curve is DxfPolyline2d || curve is DxfPolyline3d)
            )
            {
                return way;
            }

            // The vertex given twice: the segments after it, as a polyline's way at a vertex is that of the segment that follows,
            // then the ones before it, for a repeat at the end.
            int vertex = (int)Math.Round(curve.GetParameterAtPoint(at));

            for (double parameter = vertex + 0.5; parameter < curve.EndParam; parameter += 1.0)
            {
                GeoVector3 along = curve.GetFirstDerivative(parameter);

                if (Math.Sqrt(along.X * along.X + along.Y * along.Y) > slack)
                {
                    return along;
                }
            }

            for (double parameter = vertex - 0.5; parameter > curve.StartParam; parameter -= 1.0)
            {
                GeoVector3 along = curve.GetFirstDerivative(parameter);

                if (Math.Sqrt(along.X * along.X + along.Y * along.Y) > slack)
                {
                    return along;
                }
            }

            return way;
        }

        private static bool Outside(GeoPoint3 center, GeoPoint2 point, double radius) =>
            new GeoVector2(point.X - center.X, point.Y - center.Y).Length > radius;

        /// <summary>Whether a point of the plan lies outside an ellipse, measured in the ellipse's own axes.</summary>
        private static bool OutsideEllipse(DxfEllipse ellipse, GeoPoint2 point)
        {
            GeoVector3 major = ellipse.MajorAxis;
            GeoVector3 minor = ellipse.MinorAxis;
            var from = new GeoVector3(point.X - ellipse.Center.X, point.Y - ellipse.Center.Y, 0.0);
            double u = from.DotProduct(major) / major.DotProduct(major);
            double v = from.DotProduct(minor) / minor.DotProduct(minor);
            return u * u + v * v > 1.0;
        }

        /// <summary>
        /// Offsets a lightweight polyline honouring OFFSETGAPTYPE (0 extend/miter, 1 fillet/round, 2 chamfer) and keeping
        /// per-vertex widths as AutoCAD 2021 does: matched segments keep their own start/end widths, and inserted corner-fill
        /// arcs or chamfers take the preceding segment's ending width.
        /// </summary>
        private static IReadOnlyList<DxfCurve> OffsetPolyline(
            DxfPolyline polyline,
            double signed,
            int gapType,
            Tolerance tolerance
        )
        {
            if (!PlanUp.IsParallelTo(polyline.Normal, Tolerance.Default))
            {
                throw new ArgumentException("A polyline is offset in its own plane.", nameof(polyline));
            }

            int n = polyline.NumberOfVertices;

            if (n < 2)
            {
                throw new InvalidOperationException("A polyline needs two vertices at least.");
            }

            double constant = polyline.ConstantWidth;
            bool hasPerVertexWidths = false;

            for (int i = 0; i < n; i++)
            {
                if (polyline.GetStartWidthAt(i) != constant || polyline.GetEndWidthAt(i) != constant)
                {
                    hasPerVertexWidths = true;
                    break;
                }
            }

            if (gapType == 0 && !hasPerVertexWidths)
            {
                return polyline.GetOffsetCurvesGivenPlaneNormal(PlanUp, signed);
            }

            double offsetDist = PlanUp.DotProduct(polyline.Normal) < 0.0 ? -signed : signed;
            OffsetOptions options =
                gapType == 1 ? new OffsetOptions(OffsetJoin.Round)
                : gapType == 2 ? new OffsetOptions(OffsetJoin.Chamfer)
                : new OffsetOptions(OffsetJoin.Miter, double.PositiveInfinity);

            var srcPoints = new List<GeoPoint2>(n);
            var srcBulges = new List<double>(n);
            var srcSw = new List<double>(n);
            var srcEw = new List<double>(n);

            for (int i = 0; i < n; i++)
            {
                srcPoints.Add(polyline.GetPoint2dAt(i));
                srcBulges.Add(polyline.GetBulgeAt(i));
                srcSw.Add(polyline.GetStartWidthAt(i));
                srcEw.Add(polyline.GetEndWidthAt(i));
            }

            var chains = new List<KeyValuePair<IReadOnlyList<GeoPoint2>, KeyValuePair<IReadOnlyList<double>, bool>>>();

            if (polyline.Closed)
            {
                List<GeoPoint2> loopPts = srcPoints;
                List<double> loopBulges = srcBulges;

                if (loopPts.Count < 3)
                {
                    loopPts = new List<GeoPoint2>(n * 2);
                    loopBulges = new List<double>(n * 2);

                    for (int i = 0; i < n; i++)
                    {
                        GeoPoint2 a = srcPoints[i];
                        GeoPoint2 b = srcPoints[(i + 1) % n];
                        double bulge = srcBulges[i];
                        GeoPoint2 mid;
                        double halfBulge;

                        if (
                            DxfBulgeChain.TryArc(
                                a.X,
                                a.Y,
                                b.X,
                                b.Y,
                                bulge,
                                out double cx,
                                out double cy,
                                out double r,
                                out double a0,
                                out double theta
                            )
                        )
                        {
                            double angle = a0 + theta * 0.5;
                            mid = new GeoPoint2(cx + Math.Cos(angle) * r, cy + Math.Sin(angle) * r);
                            halfBulge = Math.Tan(Math.Atan(bulge) * 0.5);
                        }
                        else
                        {
                            mid = new GeoPoint2((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
                            halfBulge = 0.0;
                        }

                        loopPts.Add(a);
                        loopBulges.Add(halfBulge);
                        loopPts.Add(mid);
                        loopBulges.Add(halfBulge);
                    }
                }

                var polygon = new GeoPolygonArc2(loopPts, loopBulges);

                if (Offset2.CrossingsOf(polygon, Tolerance.Default) > 0)
                {
                    return Array.Empty<DxfCurve>();
                }

                double sideways = polygon.IsClockwise ? -offsetDist : offsetDist;

                foreach (GeoPolygonArc2 one in Offset2.Offset(polygon, sideways, options, Tolerance.Default, false))
                {
                    chains.Add(
                        new KeyValuePair<IReadOnlyList<GeoPoint2>, KeyValuePair<IReadOnlyList<double>, bool>>(
                            one.Vertices,
                            new KeyValuePair<IReadOnlyList<double>, bool>(one.Bulges, true)
                        )
                    );
                }
            }
            else
            {
                var chain = new GeoPolylineArc2(srcPoints, srcBulges);

                foreach (GeoPolylineArc2 one in Offset2.Offset(chain, -offsetDist, options, Tolerance.Default))
                {
                    chains.Add(
                        new KeyValuePair<IReadOnlyList<GeoPoint2>, KeyValuePair<IReadOnlyList<double>, bool>>(
                            one.Vertices,
                            new KeyValuePair<IReadOnlyList<double>, bool>(one.Bulges, false)
                        )
                    );
                }
            }

            var result = new List<DxfCurve>(chains.Count);

            foreach (KeyValuePair<IReadOnlyList<GeoPoint2>, KeyValuePair<IReadOnlyList<double>, bool>> item in chains)
            {
                IReadOnlyList<GeoPoint2> pts = item.Key;
                IReadOnlyList<double> bulges = item.Value.Key;
                bool closed = item.Value.Value;

                if (pts.Count < 2)
                {
                    continue;
                }

                double[] outSw = null;
                double[] outEw = null;

                if (hasPerVertexWidths)
                {
                    MapOffsetWidths(
                        srcPoints,
                        srcBulges,
                        srcSw,
                        srcEw,
                        polyline.Closed,
                        offsetDist,
                        pts,
                        bulges,
                        closed,
                        tolerance,
                        out outSw,
                        out outEw
                    );
                }

                var made = new DxfPolyline();

                for (int i = 0; i < pts.Count; i++)
                {
                    double b = i < bulges.Count ? bulges[i] : 0.0;
                    made.AddVertexAt(
                        i,
                        pts[i],
                        b,
                        hasPerVertexWidths ? outSw[i] : 0.0,
                        hasPerVertexWidths ? outEw[i] : 0.0
                    );
                }

                made.SetPropertiesFrom(polyline);
                made.Normal = polyline.Normal;
                made.Elevation = polyline.Elevation;
                made.Thickness = polyline.Thickness;
                made.Plinegen = polyline.Plinegen;
                made.Closed = closed;

                if (!hasPerVertexWidths && constant != 0.0)
                {
                    made.ConstantWidth = constant;
                }

                result.Add(made);
            }

            return result;
        }

        /// <summary>
        /// Maps source polyline segment widths onto an offset polyline: segments lying on a source segment's offset carrier
        /// keep that segment's start/end widths; corner-fill segments (OFFSETGAPTYPE 1 fillet arcs or 2 chamfers) take the
        /// preceding segment's ending width as both start and end width, matching AutoCAD 2021.
        /// </summary>
        private static void MapOffsetWidths(
            IReadOnlyList<GeoPoint2> srcPts,
            IReadOnlyList<double> srcBulges,
            IReadOnlyList<double> srcSw,
            IReadOnlyList<double> srcEw,
            bool srcClosed,
            double offsetDist,
            IReadOnlyList<GeoPoint2> outPts,
            IReadOnlyList<double> outBulges,
            bool outClosed,
            Tolerance tolerance,
            out double[] outSw,
            out double[] outEw
        )
        {
            int outCount = outPts.Count;
            outSw = new double[outCount];
            outEw = new double[outCount];
            int outSegs = outClosed ? outCount : outCount - 1;
            int srcCount = srcPts.Count;
            int srcSegs = srcClosed ? srcCount : srcCount - 1;
            var matched = new bool[outSegs];
            double matchTol = Math.Max(tolerance.EqualPoint * 10.0, 1E-5);

            for (int j = 0; j < outSegs; j++)
            {
                GeoPoint2 p = outPts[j];
                GeoPoint2 q = outPts[(j + 1) % outCount];
                double ob = j < outBulges.Count ? outBulges[j] : 0.0;
                bool outArc = DxfBulgeChain.TryArc(
                    p.X,
                    p.Y,
                    q.X,
                    q.Y,
                    ob,
                    out double ocx,
                    out double ocy,
                    out double orad,
                    out double oa0,
                    out double otheta
                );
                GeoVector2 ovec = q - p;
                double olen = ovec.Length;

                if (!outArc && olen <= tolerance.EqualPoint)
                {
                    continue;
                }

                int bestIdx = -1;
                bool bestReversed = false;
                double bestPrimary = double.PositiveInfinity;
                double bestSecondary = double.PositiveInfinity;

                for (int i = 0; i < srcSegs; i++)
                {
                    GeoPoint2 a = srcPts[i];
                    GeoPoint2 b = srcPts[(i + 1) % srcCount];
                    double sb = srcBulges[i];
                    bool srcArc = DxfBulgeChain.TryArc(
                        a.X,
                        a.Y,
                        b.X,
                        b.Y,
                        sb,
                        out double scx,
                        out double scy,
                        out double srad,
                        out double sa0,
                        out double stheta
                    );

                    if (srcArc != outArc)
                    {
                        continue;
                    }

                    if (!srcArc)
                    {
                        GeoVector2 svec = b - a;
                        double slen = svec.Length;

                        if (slen <= tolerance.EqualPoint)
                        {
                            continue;
                        }

                        double ux = svec.X / slen;
                        double uy = svec.Y / slen;
                        double oux = ovec.X / olen;
                        double ouy = ovec.Y / olen;
                        double dot = ux * oux + uy * ouy;

                        if (Math.Abs(dot) < 1.0 - 1E-5)
                        {
                            continue;
                        }

                        // Right-hand unit normal in OCS (positive offsetDist moves along right normal).
                        double nx = uy;
                        double ny = -ux;
                        double mx = (p.X + q.X) * 0.5;
                        double my = (p.Y + q.Y) * 0.5;
                        double perpErr = Math.Abs((mx - a.X) * nx + (my - a.Y) * ny - offsetDist);

                        if (perpErr > matchTol)
                        {
                            continue;
                        }

                        double along = (mx - a.X) * ux + (my - a.Y) * uy;
                        double excess =
                            along < 0.0 ? -along
                            : along > slen ? along - slen
                            : 0.0;

                        if (
                            excess < bestPrimary - 1E-9
                            || (Math.Abs(excess - bestPrimary) <= 1E-9 && perpErr < bestSecondary - 1E-12)
                        )
                        {
                            bestIdx = i;
                            bestReversed = dot < 0.0;
                            bestPrimary = excess;
                            bestSecondary = perpErr;
                        }
                    }
                    else
                    {
                        double centerErr = Math.Sqrt((ocx - scx) * (ocx - scx) + (ocy - scy) * (ocy - scy));

                        if (centerErr > matchTol)
                        {
                            continue;
                        }

                        // A CCW arc (sb > 0) has its right normal pointing outward (radius + offsetDist); CW inward.
                        double expectedRadius = srad + Math.Sign(sb) * offsetDist;
                        double radErr = Math.Abs(orad - expectedRadius);

                        if (expectedRadius <= tolerance.EqualPoint || radErr > matchTol)
                        {
                            continue;
                        }

                        double omid = oa0 + otheta * 0.5;
                        double smid = sa0 + stheta * 0.5;
                        double dAng = Math.Abs(Math.Atan2(Math.Sin(omid - smid), Math.Cos(omid - smid)));
                        double err = centerErr + radErr;

                        if (
                            dAng < bestPrimary - 1E-9
                            || (Math.Abs(dAng - bestPrimary) <= 1E-9 && err < bestSecondary - 1E-12)
                        )
                        {
                            bestIdx = i;
                            bestReversed = Math.Sign(ob) != Math.Sign(sb);
                            bestPrimary = dAng;
                            bestSecondary = err;
                        }
                    }
                }

                if (bestIdx >= 0)
                {
                    matched[j] = true;
                    outSw[j] = bestReversed ? srcEw[bestIdx] : srcSw[bestIdx];
                    outEw[j] = bestReversed ? srcSw[bestIdx] : srcEw[bestIdx];
                }
            }

            // Fill corner-fill segments (fillets/chamfers) from the nearest preceding matched segment's ending width.
            for (int j = 0; j < outSegs; j++)
            {
                if (matched[j])
                {
                    continue;
                }

                double width = 0.0;

                for (int step = 1; step <= outSegs; step++)
                {
                    int prev = j - step;

                    if (prev < 0)
                    {
                        if (!outClosed)
                        {
                            break;
                        }

                        prev += outSegs;
                    }

                    if (matched[prev])
                    {
                        width = outEw[prev];
                        break;
                    }
                }

                outSw[j] = width;
                outEw[j] = width;
            }

            if (!outClosed && outCount > 1)
            {
                double endW = outEw[outCount - 2];
                outSw[outCount - 1] = endW;
                outEw[outCount - 1] = endW;
            }
        }
    }
}
