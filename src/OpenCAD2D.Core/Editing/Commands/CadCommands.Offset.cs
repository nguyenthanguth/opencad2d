using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Core;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// OFFSET as AutoCAD 2021 asks it: a distance or Through, Erase and Layer, then an object and the side, again and again,
    /// with Multiple and Undo inside. Lightweight polylines follow OFFSETGAPTYPE (0 extend, 1 fillet, 2 chamfer) and keep
    /// per-vertex widths; heavy polylines and other curves use the library's <c>GetOffsetCurves</c>, a heavy polyline keeping its widths.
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
                CadTexts.Format(
                    "cmd.offset.current-settings",
                    erase ? "Yes" : "No",
                    current ? "Current" : "Source",
                    gapType.ToString(CultureInfo.InvariantCulture)
                )
            );

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.common.specify-offset-distance"),
                        null,
                        new[] { "Through", "Erase", "Layer" },
                        distance < 0.0 ? "Through" : Length(c, distance),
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
                        CadTexts.Get("cmd.offset.erase-source-object-after-offsetting"),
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
                        CadTexts.Get("cmd.offset.enter-layer-option-for-offset-objects"),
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
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), first);

                    // Enter takes the distance the first prompt offered, as AutoCAD 2021 does, a Through distance or the one shown.
                    if (c.Input.IsNone)
                    {
                        break;
                    }

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    typed = (c.Input.Point - first).Length;

                    // Two points so far apart that the distance is no number (-1e308,0 and 1e308,0) are no distance, as typed text is not.
                    if (double.IsNaN(typed) || double.IsInfinity(typed))
                    {
                        c.Write(CadTexts.Get("cmd.common.requires-distance-points-or-option"));
                        continue;
                    }
                }
                else if (
                    c.Input.Kind != CadInputKind.Text
                    || !CadUnits.TryLength(c.Input.Text, c.Database.Lunits, out typed)
                    || double.IsNaN(typed)
                    || double.IsInfinity(typed)
                )
                {
                    c.Write(CadTexts.Get("cmd.common.requires-distance-points-or-option"));
                    continue;
                }

                if (!(typed > c.Session.Tolerance.EqualPoint))
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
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
                    .ForEntity(CadTexts.Get("cmd.offset.select-object-to-offset"), new[] { "Exit", "Undo" }, "Exit")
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
                bool madeOne = false;

                // In Multiple each offset is of the object picked, as many distances from it as picks have gone to that side, so
                // that one side and then the other of a circle of 100 offset by 10 give 110, 120, 90, 130, as AutoCAD 2021 gives.
                // Through goes through its point whatever went before.
                var sides = new OffsetSides();

                while (true)
                {
                    string ask = through
                        ? CadTexts.Get("cmd.common.specify-through-point")
                        : CadTexts.Get("cmd.offset.specify-point-on-side-to-offset");
                    string from = source;

                    // The offset the point at the cursor would make, as AutoCAD 2021 drags it to the side the cursor is on.
                    CadPreview shown = CadPreview
                        .Making(c, input =>
                            OffsetCurves(c.Session, from, input.Point, distance, true, multiple ? sides : null)
                                is IReadOnlyList<DxfCurve> curves
                                ? OffsetCopies(curves, current ? c.Database.Clayer : null)
                                : null
                        )
                        .OfResult();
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
                        // Multiple with Erase keeps the object while it is offset and erases it when the next one is asked for,
                        // as AutoCAD 2021 does: Exit leaves it.
                        if (multiple && erase && madeOne)
                        {
                            EraseOffsetSource(c, source, marks);
                        }

                        break;
                    }

                    c.OpenUndoStep();
                    CadGroupMark mark = c.Document.MarkGroup();
                    string made = OffsetOne(
                        c,
                        source,
                        c.Input.Point,
                        distance,
                        erase && !multiple,
                        current,
                        multiple ? sides : null
                    );

                    if (made == null)
                    {
                        // A pick that makes nothing ends the object, in Multiple too, as AutoCAD 2021 ends it.
                        if (multiple && erase && madeOne)
                        {
                            EraseOffsetSource(c, source, marks);
                        }

                        break;
                    }

                    marks.Add(mark);
                    madeOne = true;

                    if (!multiple)
                    {
                        break;
                    }

                    sides.Count();
                }
            }
        }

        /// <summary>The picks of one object's Multiple that have gone to each side of it.</summary>
        internal sealed class OffsetSides
        {
            private readonly int[] _made = new int[2];
            private bool _last;

            // The distances the offset to a side is from the object: one more than have gone there.
            public int Times(bool positive)
            {
                _last = positive;
                return _made[positive ? 1 : 0] + 1;
            }

            // The offset last asked of was made.
            public void Count() => _made[_last ? 1 : 0]++;
        }

        // The erase of an object Multiple has offset, a step of its own to U, as AutoCAD 2021's is.
        private static void EraseOffsetSource(CadCommandContext c, string source, List<CadGroupMark> marks)
        {
            CadGroupMark mark = c.Document.MarkGroup();

            if (
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, source) }, s =>
                    s.Document.FindEntity(source).Erase()
                ).Succeeded
            )
            {
                marks.Add(mark);
            }
        }

        /// <summary>Reads the drawing back to before the last pick of the command, or says there is nothing to undo.</summary>
        private static void TakeBackLast(CadCommandContext c, List<CadGroupMark> marks)
        {
            if (marks.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.offset.everything-has-been-undone"));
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
                c.Write(CadTexts.Get("cmd.offset.cannot-offset-that-object"));
                return false;
            }

            if (
                entity is DxfSpline spline
                && IsTilted(spline, out GeoVector3 normal, out _)
                && Math.Abs(normal.Z) <= Tolerance.Default.EqualVector
            )
            {
                c.Write(CadTexts.Get("cmd.offset.cannot-offset-that-object-at-current"));
                return false;
            }

            if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                c.Write(CadTexts.Get("cmd.offset.object-is-on-a-locked-layer"));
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
            bool currentLayer,
            OffsetSides sides = null
        )
        {
            CadEditPlan plan = CadEdits.Offset(
                c.Session,
                handle,
                side,
                distance,
                erase,
                currentLayer ? c.Database.Clayer : null,
                sides
            );

            if (plan == null)
            {
                c.Write(CadTexts.Get("cmd.offset.cannot-offset-that-object"));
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
            bool quiet = false,
            OffsetSides sides = null
        )
        {
            if (!(session.Document.FindEntity(handle) is DxfCurve curve))
            {
                return null;
            }

            // A flat helix is offset as its spline, and what it makes is a SPLINE, as AutoCAD 2021 gives it.
            if (curve is DxfHelix helix)
            {
                curve = helix.Spline;
            }

            GeoPoint3 at = P3(side);
            IReadOnlyList<DxfCurve> made;

            // A spline of a tilted plane is offset in it (AutoCAD 2021), the pick taken along the view onto the plane.
            GeoVector3 tilt = PlanUp;

            if (curve is DxfSpline sloped && IsTilted(sloped, out GeoVector3 normal, out GeoPoint3 on))
            {
                if (Math.Abs(normal.Z) <= Tolerance.Default.EqualVector)
                {
                    return null;
                }

                tilt = normal;
                at = new GeoPoint3(
                    side.X,
                    side.Y,
                    on.Z - (normal.X * (side.X - on.X) + normal.Y * (side.Y - on.Y)) / normal.Z
                );
            }

            try
            {
                bool straight = curve is DxfLine || curve is DxfXline || curve is DxfRay;
                GeoPoint3 near = curve.GetClosestPointTo(at, straight);
                var away = new GeoVector2(side.X - near.X, side.Y - near.Y);
                bool inPlan = tilt.Equals(PlanUp);
                double length =
                    distance >= 0.0 ? distance
                    : inPlan ? away.Length
                    : (at - near).Length;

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
                            length = inPlan
                                ? Math.Abs(tangent.X * away.Y - tangent.Y * away.X) / speed
                                : tangent.CrossProduct(at - near).Length / tangent.Length;
                        }
                    }
                }

                if (!(length > session.Tolerance.EqualPoint))
                {
                    return null;
                }

                // The distance signed for a side, taken once more for each pick of Multiple that has gone there.
                double Signed(bool positive)
                {
                    double far = sides == null || distance < 0.0 ? length : length * sides.Times(positive);
                    return positive ? far : -far;
                }

                switch (curve)
                {
                    case DxfSpline spline when !inPlan:
                    {
                        // To the right of its way seen from the tip of the plane's normal, as a flat one seen from above.
                        bool onLeft =
                            Way(curve, near, session.Tolerance.EqualPoint).CrossProduct(at - near).DotProduct(tilt)
                            > 0.0;
                        made = spline.GetOffsetCurvesGivenPlaneNormal(tilt, Signed(!onLeft));
                        break;
                    }
                    case DxfArc arc:
                        bool outsideArc = beyond
                            ? away.X * (near.X - arc.Center.X) + away.Y * (near.Y - arc.Center.Y) > 0.0
                            : Outside(arc.Center, side, arc.Radius);
                        made = arc.GetOffsetCurves(Signed(outsideArc));
                        break;
                    case DxfCircle circle:
                        made = circle.GetOffsetCurves(Signed(Outside(circle.Center, side, circle.Radius)));
                        break;
                    case DxfEllipse ellipse:
                        // Beyond an end the outer side is that of the normal that points away from the centre.
                        bool outsideEllipse = beyond
                            ? (away.X * tangent.Y - away.Y * tangent.X)
                                * ((near.X - ellipse.Center.X) * tangent.Y - (near.Y - ellipse.Center.Y) * tangent.X)
                                > 0.0
                            : OutsideEllipse(ellipse, side);
                        made = ellipse.GetOffsetCurves(Signed(outsideEllipse));
                        break;
                    case DxfPolyline polyline:
                    {
                        GeoVector3 way = Way(curve, near, session.Tolerance.EqualPoint);
                        bool onLeft = OnLeft(curve, near, away, way, session.Tolerance.EqualPoint);
                        double signed = Signed(!onLeft);
                        int gapType = (int)Kept(session, OffsetGapTypeKey, 0.0);
                        made = OffsetPolyline(polyline, signed, gapType, session.Tolerance);
                        break;
                    }
                    default:
                    {
                        // A line goes to the left of its way above nought, a polyline and a spline to the right, seen from above.
                        GeoVector3 way = Way(curve, near, session.Tolerance.EqualPoint);
                        double left = way.X * away.Y - way.Y * away.X;
                        double signed = Signed(
                            straight ? left > 0.0 : !OnLeft(curve, near, away, way, session.Tolerance.EqualPoint)
                        );
                        made = curve.GetOffsetCurvesGivenPlaneNormal(PlanUp, signed);

                        if (curve is DxfPolyline2d heavy)
                        {
                            KeepHeavyWidths(heavy, made, signed, session.Tolerance);
                        }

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

        // Whether a spline lies in a plane that is not the plan: its unit normal, turned to z above nought, and a point of it.
        private static bool IsTilted(DxfSpline spline, out GeoVector3 normal, out GeoPoint3 on)
        {
            var points = new List<GeoPoint3>(spline.NumControlPoints);

            for (int i = 0; i < spline.NumControlPoints; i++)
            {
                points.Add(spline.GetControlPointAt(i));
            }

            on = points.Count > 0 ? points[0] : GeoPoint3.Origin;
            return CadSplines.TryNormal(points, out normal) && !normal.IsParallelTo(PlanUp, Tolerance.Default);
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

        /// <summary>
        /// Whether a point stands on the left of a curve, seen from above, which a polyline offsets to the right of when it is on
        /// the right. Along a segment it is the side of the way there. Nearest a vertex that joins two segments it is the side of
        /// the polyline's own two halves there: on the left only where it is left of both segments, when the polyline turns left,
        /// and anywhere but right of both, when it turns right, so that (105, -20) beside the corner (100, 0) of the triangle
        /// (0, 0), (100, 0), (0, 100) is outside it, as AutoCAD 2021 takes it, where the way of the segment that leaves alone
        /// put it inside.
        /// </summary>
        /// <param name="curve">The curve.</param>
        /// <param name="near">The point of the curve nearest the pick.</param>
        /// <param name="away">The pick as seen from <paramref name="near"/>.</param>
        /// <param name="way">The way of the curve at <paramref name="near"/>: the segment that leaves a vertex.</param>
        /// <param name="slack">The length below which a segment has none.</param>
        private static bool OnLeft(DxfCurve curve, GeoPoint3 near, GeoVector2 away, GeoVector3 way, double slack)
        {
            double leaving = way.X * away.Y - way.Y * away.X;

            if (!(curve is DxfPolyline || curve is DxfPolyline2d))
            {
                return !(leaving < 0.0);
            }

            double vertex = Math.Round(curve.GetParameterAtPoint(near));

            if (
                vertex < curve.StartParam
                || vertex > curve.EndParam
                || near.DistanceTo(curve.GetPointAtParameter(vertex)) > slack
                || (!curve.Closed && (vertex <= curve.StartParam || vertex >= curve.EndParam))
            )
            {
                return !(leaving < 0.0);
            }

            // The segment that arrives, the nearest before the vertex that has a length; a closed polyline's last for its first vertex.
            double end = vertex <= curve.StartParam ? curve.EndParam : vertex;
            int segments = (int)Math.Round(curve.EndParam - curve.StartParam);

            for (int back = 0; back < segments; back++)
            {
                GeoVector3 arriving = curve.GetFirstDerivative(end - back - 1E-6);
                double speedIn = Math.Sqrt(arriving.X * arriving.X + arriving.Y * arriving.Y);

                if (!(speedIn > slack))
                {
                    continue;
                }

                double speedOut = Math.Sqrt(way.X * way.X + way.Y * way.Y);
                double turn = arriving.X * way.Y - arriving.Y * way.X;
                double arrived = arriving.X * away.Y - arriving.Y * away.X;

                if (Math.Abs(turn) <= 1E-9 * speedIn * speedOut)
                {
                    break;
                }

                return turn > 0.0 ? arrived > 0.0 && leaving > 0.0 : !(arrived < 0.0 && leaving < 0.0);
            }

            return !(leaving < 0.0);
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

            List<DxfPolyVertex> srcModel = polyline.Model();
            int n = srcModel.Count;

            if (n < 2)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.offset.a-polyline-needs-two-vertices-at"));
            }

            double constant = polyline.ConstantWidth;
            bool hasPerVertexWidths = false;

            for (int i = 0; i < n; i++)
            {
                if (srcModel[i].StartWidth != constant || srcModel[i].EndWidth != constant)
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
                DxfPolyVertex v = srcModel[i];
                srcPoints.Add(new GeoPoint2(v.X, v.Y));
                srcBulges.Add(v.Bulge);
                srcSw.Add(v.StartWidth);
                srcEw.Add(v.EndWidth);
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

                double elevation = polyline.Elevation;
                var model = new List<DxfPolyVertex>(pts.Count);

                for (int i = 0; i < pts.Count; i++)
                {
                    double b = i < bulges.Count ? bulges[i] : 0.0;
                    double sw = hasPerVertexWidths ? outSw[i] : 0.0;
                    double ew = hasPerVertexWidths ? outEw[i] : 0.0;
                    bool hasW = hasPerVertexWidths && (sw != 0.0 || ew != 0.0);
                    model.Add(new DxfPolyVertex(pts[i].X, pts[i].Y, elevation, b, sw, ew, hasW));
                }

                var made = new DxfPolyline();
                made.SetPropertiesFrom(polyline);
                made.Take(
                    model,
                    closed,
                    polyline.Normal,
                    elevation,
                    polyline.Thickness,
                    polyline.Plinegen,
                    hasPerVertexWidths ? 0.0 : constant
                );
                result.Add(made);
            }

            return result;
        }

        /// <summary>
        /// Gives the polylines an offset of a heavy 2D polyline made the start and end widths of the segments they lie along, as
        /// <see cref="OffsetPolyline"/> does for a lightweight one (the library writes them with none): a taper from 0 to 5
        /// over a segment 100 long stays a taper from 0 to 5 on its offset. A polyline of no widths, or one fitted by a curve
        /// or a spline, is left as the library made it.
        /// </summary>
        /// <param name="source">The heavy polyline that was offset.</param>
        /// <param name="made">The polylines the offset made.</param>
        /// <param name="signed">The distance the offset was asked for, to the right of the way above nought.</param>
        /// <param name="tolerance">The session's tolerance.</param>
        private static void KeepHeavyWidths(
            DxfPolyline2d source,
            IReadOnlyList<DxfCurve> made,
            double signed,
            Tolerance tolerance
        )
        {
            List<DxfVertex2d> vertices = source.ToList();

            if (
                made == null
                || source.PolyType != DxfPoly2dType.SimplePoly
                || vertices.Count < 2
                || !PlanUp.IsParallelTo(source.Normal, Tolerance.Default)
                || !vertices.Any(v => v.StartWidth != 0.0 || v.EndWidth != 0.0)
            )
            {
                return;
            }

            double offsetDist = PlanUp.DotProduct(source.Normal) < 0.0 ? -signed : signed;
            var srcPoints = new List<GeoPoint2>(vertices.Count);

            foreach (DxfVertex2d v in vertices)
            {
                GeoPoint3 at = source.VertexPosition(v);
                srcPoints.Add(new GeoPoint2(at.X, at.Y));
            }

            List<double> srcBulges = vertices.Select(v => v.Bulge).ToList();
            List<double> srcSw = vertices.Select(v => v.StartWidth).ToList();
            List<double> srcEw = vertices.Select(v => v.EndWidth).ToList();

            foreach (DxfCurve piece in made)
            {
                if (!(piece is DxfPolyline2d offset))
                {
                    continue;
                }

                List<DxfVertex2d> outVertices = offset.ToList();

                if (outVertices.Count < 2)
                {
                    continue;
                }

                var outPoints = new List<GeoPoint2>(outVertices.Count);

                foreach (DxfVertex2d v in outVertices)
                {
                    GeoPoint3 at = offset.VertexPosition(v);
                    outPoints.Add(new GeoPoint2(at.X, at.Y));
                }

                MapOffsetWidths(
                    srcPoints,
                    srcBulges,
                    srcSw,
                    srcEw,
                    source.Closed,
                    offsetDist,
                    outPoints,
                    outVertices.Select(v => v.Bulge).ToList(),
                    offset.Closed,
                    tolerance,
                    out double[] outSw,
                    out double[] outEw
                );

                for (int i = 0; i < outVertices.Count; i++)
                {
                    outVertices[i].StartWidth = outSw[i];
                    outVertices[i].EndWidth = outEw[i];
                }
            }
        }

        private struct OffsetSourceLine
        {
            internal int Index;
            internal double Ax;
            internal double Ay;
            internal double Ux;
            internal double Uy;
            internal double Nx;
            internal double Ny;
            internal double Length;
        }

        private struct OffsetSourceArc
        {
            internal int Index;
            internal double Cx;
            internal double Cy;
            internal double ExpectedRadius;
            internal double MidAngle;
            internal int BulgeSign;
        }

        /// <summary>
        /// Maps source polyline segment widths onto an offset polyline in O((M + N) log N) via <see cref="CadRTree"/> and
        /// a lazy carrier-line BVH: segments lying on a source segment's offset carrier keep that segment's start/end
        /// widths (matching the brute-force scan identically even when miters push a segment past its source ends);
        /// corner-fill segments (OFFSETGAPTYPE 1 fillet arcs or 2 chamfers) take the preceding segment's ending width as
        /// both start and end width, matching AutoCAD 2021.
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

            var srcLines = new List<OffsetSourceLine>(srcSegs);
            var srcArcs = new List<OffsetSourceArc>();
            var lineBoxes = new double[srcSegs * 4];
            double[] arcBoxes = null;

            for (int i = 0; i < srcSegs; i++)
            {
                GeoPoint2 a = srcPts[i];
                GeoPoint2 b = srcPts[(i + 1) % srcCount];
                double sb = srcBulges[i];

                if (
                    Math.Abs(sb) >= 1E-8
                    && DxfBulgeChain.TryArc(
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
                    )
                )
                {
                    int sign = Math.Sign(sb);
                    double expectedRadius = srad + sign * offsetDist;

                    if (expectedRadius <= tolerance.EqualPoint)
                    {
                        continue;
                    }

                    if (arcBoxes == null)
                    {
                        arcBoxes = new double[srcSegs * 4];
                    }

                    int arcSlot = srcArcs.Count;
                    srcArcs.Add(
                        new OffsetSourceArc
                        {
                            Index = i,
                            Cx = scx,
                            Cy = scy,
                            ExpectedRadius = expectedRadius,
                            MidAngle = sa0 + stheta * 0.5,
                            BulgeSign = sign,
                        }
                    );
                    arcBoxes[4 * arcSlot] = scx;
                    arcBoxes[4 * arcSlot + 1] = scy;
                    arcBoxes[4 * arcSlot + 2] = scx;
                    arcBoxes[4 * arcSlot + 3] = scy;
                }
                else
                {
                    double dx = b.X - a.X;
                    double dy = b.Y - a.Y;
                    double slen = Math.Sqrt(dx * dx + dy * dy);

                    if (slen <= tolerance.EqualPoint)
                    {
                        continue;
                    }

                    double ux = dx / slen;
                    double uy = dy / slen;
                    // Right-hand unit normal in OCS (positive offsetDist moves along right normal).
                    double nx = uy;
                    double ny = -ux;
                    int lineSlot = srcLines.Count;
                    srcLines.Add(
                        new OffsetSourceLine
                        {
                            Index = i,
                            Ax = a.X,
                            Ay = a.Y,
                            Ux = ux,
                            Uy = uy,
                            Nx = nx,
                            Ny = ny,
                            Length = slen,
                        }
                    );
                    double axOff = a.X + offsetDist * nx;
                    double ayOff = a.Y + offsetDist * ny;
                    double bxOff = b.X + offsetDist * nx;
                    double byOff = b.Y + offsetDist * ny;
                    lineBoxes[4 * lineSlot] = Math.Min(axOff, bxOff);
                    lineBoxes[4 * lineSlot + 1] = Math.Min(ayOff, byOff);
                    lineBoxes[4 * lineSlot + 2] = Math.Max(axOff, bxOff);
                    lineBoxes[4 * lineSlot + 3] = Math.Max(ayOff, byOff);
                }
            }

            CadRTree lineTree = srcLines.Count > 0 ? new CadRTree(lineBoxes, srcLines.Count) : null;
            CadRTree arcTree = srcArcs.Count > 0 ? new CadRTree(arcBoxes, srcArcs.Count) : null;
            OffsetLineCarrierIndex carrierIndex = null;
            var hits = new List<int>();
            int[] treeLevel = null;
            int[] treeNode = null;

            for (int j = 0; j < outSegs; j++)
            {
                GeoPoint2 p = outPts[j];
                GeoPoint2 q = outPts[(j + 1) % outCount];
                double ob = j < outBulges.Count ? outBulges[j] : 0.0;
                double ocx = 0.0;
                double ocy = 0.0;
                double orad = 0.0;
                double oa0 = 0.0;
                double otheta = 0.0;
                bool outArc =
                    Math.Abs(ob) >= 1E-8
                    && DxfBulgeChain.TryArc(p.X, p.Y, q.X, q.Y, ob, out ocx, out ocy, out orad, out oa0, out otheta);

                int bestIdx = -1;
                bool bestReversed = false;
                double bestPrimary = double.PositiveInfinity;
                double bestSecondary = double.PositiveInfinity;

                if (!outArc)
                {
                    double odx = q.X - p.X;
                    double ody = q.Y - p.Y;
                    double olen = Math.Sqrt(odx * odx + ody * ody);

                    if (olen <= tolerance.EqualPoint || lineTree == null)
                    {
                        continue;
                    }

                    double oux = odx / olen;
                    double ouy = ody / olen;
                    double mx = (p.X + q.X) * 0.5;
                    double my = (p.Y + q.Y) * 0.5;
                    double ptTol =
                        matchTol + 1E-6 + 1E-12 * (Math.Max(Math.Abs(mx), Math.Abs(my)) + Math.Abs(offsetDist));
                    hits.Clear();
                    lineTree.Search(mx - ptTol, my - ptTol, mx + ptTol, my + ptTol, hits, ref treeLevel, ref treeNode);

                    if (hits.Count > 1)
                    {
                        hits.Sort();
                    }

                    for (int h = 0; h < hits.Count; h++)
                    {
                        TryMatchOffsetLine(
                            srcLines[hits[h]],
                            oux,
                            ouy,
                            mx,
                            my,
                            offsetDist,
                            matchTol,
                            ref bestIdx,
                            ref bestReversed,
                            ref bestPrimary,
                            ref bestSecondary
                        );
                    }

                    // Any candidate with excess == 0 (or within the 1E-9 tie band of 0) lies within ptTol of (mx, my),
                    // so lineTree already returned every line that could affect the outcome. Otherwise query the exact
                    // carrier-line index so mitered/trimmed segments past shifted source endpoints always find their
                    // source while corner-fill chamfers are rejected in O(log N).
                    if (bestIdx < 0 || bestPrimary > 0.0)
                    {
                        double initialExcess = bestIdx >= 0 ? bestPrimary : double.PositiveInfinity;
                        bestIdx = -1;
                        bestReversed = false;
                        bestPrimary = double.PositiveInfinity;
                        bestSecondary = double.PositiveInfinity;

                        if (carrierIndex == null)
                        {
                            carrierIndex = new OffsetLineCarrierIndex(srcLines, lineBoxes, offsetDist);
                        }

                        hits.Clear();
                        carrierIndex.Search(mx, my, oux, ouy, matchTol, initialExcess, hits);

                        if (hits.Count > 1)
                        {
                            hits.Sort();
                        }

                        for (int h = 0; h < hits.Count; h++)
                        {
                            TryMatchOffsetLine(
                                srcLines[hits[h]],
                                oux,
                                ouy,
                                mx,
                                my,
                                offsetDist,
                                matchTol,
                                ref bestIdx,
                                ref bestReversed,
                                ref bestPrimary,
                                ref bestSecondary
                            );
                        }
                    }
                }
                else
                {
                    if (arcTree == null)
                    {
                        continue;
                    }

                    double omid = oa0 + otheta * 0.5;
                    int obSign = Math.Sign(ob);
                    double arcTol = matchTol + 1E-9 + 1E-12 * Math.Max(Math.Abs(ocx), Math.Abs(ocy));
                    hits.Clear();
                    arcTree.Search(
                        ocx - arcTol,
                        ocy - arcTol,
                        ocx + arcTol,
                        ocy + arcTol,
                        hits,
                        ref treeLevel,
                        ref treeNode
                    );

                    if (hits.Count > 1)
                    {
                        hits.Sort();
                    }

                    for (int h = 0; h < hits.Count; h++)
                    {
                        TryMatchOffsetArc(
                            srcArcs[hits[h]],
                            ocx,
                            ocy,
                            orad,
                            omid,
                            obSign,
                            matchTol,
                            ref bestIdx,
                            ref bestReversed,
                            ref bestPrimary,
                            ref bestSecondary
                        );
                    }
                }

                if (bestIdx >= 0)
                {
                    matched[j] = true;
                    outSw[j] = bestReversed ? srcEw[bestIdx] : srcSw[bestIdx];
                    outEw[j] = bestReversed ? srcSw[bestIdx] : srcEw[bestIdx];
                }
            }

            // Fill corner-fill segments (fillets/chamfers) in O(M) from the nearest preceding matched segment's ending width.
            int lastMatched = -1;

            for (int j = outSegs - 1; j >= 0; j--)
            {
                if (matched[j])
                {
                    lastMatched = j;
                    break;
                }
            }

            if (lastMatched >= 0)
            {
                double currentWidth = outClosed ? outEw[lastMatched] : 0.0;

                for (int j = 0; j < outSegs; j++)
                {
                    if (matched[j])
                    {
                        currentWidth = outEw[j];
                    }
                    else
                    {
                        outSw[j] = currentWidth;
                        outEw[j] = currentWidth;
                    }
                }
            }

            if (!outClosed && outCount > 1)
            {
                double endW = outEw[outCount - 2];
                outSw[outCount - 1] = endW;
                outEw[outCount - 1] = endW;
            }
        }

        private static bool TryComputeOffsetLineMatch(
            OffsetSourceLine line,
            double oux,
            double ouy,
            double mx,
            double my,
            double offsetDist,
            double matchTol,
            out bool reversed,
            out double excess,
            out double perpErr
        )
        {
            double dot = line.Ux * oux + line.Uy * ouy;

            if (Math.Abs(dot) < 1.0 - 1E-5)
            {
                reversed = false;
                excess = 0.0;
                perpErr = 0.0;
                return false;
            }

            perpErr = Math.Abs((mx - line.Ax) * line.Nx + (my - line.Ay) * line.Ny - offsetDist);

            if (perpErr > matchTol)
            {
                reversed = false;
                excess = 0.0;
                return false;
            }

            double along = (mx - line.Ax) * line.Ux + (my - line.Ay) * line.Uy;
            excess =
                along < 0.0 ? -along
                : along > line.Length ? along - line.Length
                : 0.0;
            reversed = dot < 0.0;
            return true;
        }

        private static void TryMatchOffsetLine(
            OffsetSourceLine line,
            double oux,
            double ouy,
            double mx,
            double my,
            double offsetDist,
            double matchTol,
            ref int bestIdx,
            ref bool bestReversed,
            ref double bestPrimary,
            ref double bestSecondary
        )
        {
            if (
                !TryComputeOffsetLineMatch(
                    line,
                    oux,
                    ouy,
                    mx,
                    my,
                    offsetDist,
                    matchTol,
                    out bool reversed,
                    out double excess,
                    out double perpErr
                )
            )
            {
                return;
            }

            if (
                excess < bestPrimary - 1E-9
                || (
                    Math.Abs(excess - bestPrimary) <= 1E-9
                    && (
                        perpErr < bestSecondary - 1E-12
                        || (Math.Abs(perpErr - bestSecondary) <= 1E-12 && (bestIdx < 0 || line.Index < bestIdx))
                    )
                )
            )
            {
                bestIdx = line.Index;
                bestReversed = reversed;
                bestPrimary = excess;
                bestSecondary = perpErr;
            }
        }

        private static void TryMatchOffsetArc(
            OffsetSourceArc arc,
            double ocx,
            double ocy,
            double orad,
            double omid,
            int obSign,
            double matchTol,
            ref int bestIdx,
            ref bool bestReversed,
            ref double bestPrimary,
            ref double bestSecondary
        )
        {
            double dcx = ocx - arc.Cx;
            double dcy = ocy - arc.Cy;
            double centerErr = Math.Sqrt(dcx * dcx + dcy * dcy);

            if (centerErr > matchTol)
            {
                return;
            }

            double radErr = Math.Abs(orad - arc.ExpectedRadius);

            if (radErr > matchTol)
            {
                return;
            }

            double dAng = Math.Abs(Math.Atan2(Math.Sin(omid - arc.MidAngle), Math.Cos(omid - arc.MidAngle)));
            double err = centerErr + radErr;

            if (
                dAng < bestPrimary - 1E-9
                || (
                    Math.Abs(dAng - bestPrimary) <= 1E-9
                    && (
                        err < bestSecondary - 1E-12
                        || (Math.Abs(err - bestSecondary) <= 1E-12 && (bestIdx < 0 || arc.Index < bestIdx))
                    )
                )
            )
            {
                bestIdx = arc.Index;
                bestReversed = obSign != arc.BulgeSign;
                bestPrimary = dAng;
                bestSecondary = err;
            }
        }

        /// <summary>
        /// Carrier-line index over each source line's infinite offset carrier parameterized by canonical angle
        /// <c>theta in [0, pi)</c> and signed normal distance <c>cd</c> from a local origin, built directly on
        /// <see cref="CadRTree"/> with <see cref="CarrierBoxFilter"/> pruning. Collinear lines on the same carrier are
        /// grouped into buckets; buckets with more than <see cref="SmallBucketLimit"/> lines also store a sorted
        /// along-carrier interval index (another <see cref="CadRTree"/>) so queries over combs with thousands of
        /// collinear teeth bound the along-carrier search in O(log N) instead of scanning every tooth.
        /// </summary>
        private sealed class OffsetLineCarrierIndex
        {
            private const int SmallBucketLimit = 16;
            private const double BucketThetaQuantum = 1E-6;
            private const double BucketMaxThetaSpan = 2E-6;
            private const double BucketMaxCdSpan = 1E-5;
            private const int AngleBinCount = 640; // Bin width pi / 640 ~= 0.004909 rad > CarrierAngleSlack (~0.004473 rad).
            private const double AngleBinScale = AngleBinCount / Math.PI;
            private static readonly double CarrierAngleSlack = Math.Acos(1.0 - 1E-5) + 1E-6;

            private readonly IReadOnlyList<OffsetSourceLine> _srcLines;
            private readonly double _ox0;
            private readonly double _oy0;
            private readonly double _offsetDist;
            private readonly CadRTree _tree;
            private readonly CarrierBucket[] _buckets;
            private readonly int[] _slots;
            private readonly ulong[] _angleMask;
            private readonly List<int> _bucketHits = new List<int>();
            private readonly List<int> _subHits = new List<int>();
            private int[] _treeLevel;
            private int[] _treeNode;

            private struct CarrierBucket
            {
                public int Start;
                public int Count;
                public double Ux;
                public double Uy;
                public double[] SMin;
                public double[] SMax;
                public int[] PrefixArgMax;
                public CadRTree IntervalTree;
            }

            private struct RawBucket
            {
                public int Start;
                public int Count;
                public double MinT;
                public double MinD;
                public double MaxT;
                public double MaxD;
                public int OriginalIndex;
            }

            private readonly struct CarrierBoxFilter : ICadRTreeFilter
            {
                private readonly double _qt0;
                private readonly double _qt1;
                private readonly double _px;
                private readonly double _py;
                private readonly double _r;
                private readonly double _queryTol;

                public CarrierBoxFilter(double qt0, double qt1, double px, double py, double r, double queryTol)
                {
                    _qt0 = qt0;
                    _qt1 = qt1;
                    _px = px;
                    _py = py;
                    _r = r;
                    _queryTol = queryTol;
                }

                public bool Matches(double minX, double minY, double maxX, double maxY)
                {
                    double ct0 = Math.Max(minX, _qt0);
                    double ct1 = Math.Min(maxX, _qt1);

                    if (ct0 > ct1)
                    {
                        return false;
                    }

                    double tm = 0.5 * (ct0 + ct1);
                    double halfW = 0.5 * (ct1 - ct0);
                    double st = Math.Sin(tm);
                    double ct = Math.Cos(tm);
                    double fMid = _px * st - _py * ct;
                    double fpMid = _px * ct + _py * st;
                    double halfSpan = Math.Abs(fpMid) * halfW + 0.5 * _r * halfW * halfW + _queryTol;
                    return maxY >= fMid - halfSpan && minY <= fMid + halfSpan;
                }
            }

            internal OffsetLineCarrierIndex(
                IReadOnlyList<OffsetSourceLine> srcLines,
                double[] lineBoxes,
                double offsetDist
            )
            {
                _srcLines = srcLines;
                _offsetDist = offsetDist;
                int count = srcLines.Count;

                if (count == 0)
                {
                    _tree = null;
                    _buckets = Array.Empty<CarrierBucket>();
                    _slots = Array.Empty<int>();
                    _angleMask = Array.Empty<ulong>();
                    return;
                }

                _angleMask = new ulong[(AngleBinCount + 63) >> 6];

                double minX = double.PositiveInfinity;
                double minY = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double maxY = double.NegativeInfinity;

                for (int i = 0; i < count; i++)
                {
                    minX = Math.Min(minX, lineBoxes[4 * i]);
                    minY = Math.Min(minY, lineBoxes[4 * i + 1]);
                    maxX = Math.Max(maxX, lineBoxes[4 * i + 2]);
                    maxY = Math.Max(maxY, lineBoxes[4 * i + 3]);
                }

                _ox0 = 0.5 * (minX + maxX);
                _oy0 = 0.5 * (minY + maxY);

                var thetas = new double[count];
                var cds = new double[count];
                var thetaKeys = new long[count];
                var order = new int[count];

                for (int i = 0; i < count; i++)
                {
                    OffsetSourceLine line = srcLines[i];
                    double cux = line.Ux;
                    double cuy = line.Uy;
                    double cnx = line.Nx;
                    double cny = line.Ny;
                    double sign = 1.0;

                    if (cuy < 0.0 || (cuy == 0.0 && cux < 0.0))
                    {
                        cux = -cux;
                        cuy = -cuy;
                        cnx = -cnx;
                        cny = -cny;
                        sign = -1.0;
                    }

                    double theta = Math.Atan2(cuy, cux);

                    if (theta < 0.0)
                    {
                        theta = 0.0;
                    }
                    else if (theta >= Math.PI)
                    {
                        theta = 0.0;
                        cnx = -cnx;
                        cny = -cny;
                        sign = -sign;
                    }

                    thetas[i] = theta;
                    cds[i] = (line.Ax - _ox0) * cnx + (line.Ay - _oy0) * cny + sign * offsetDist;
                    thetaKeys[i] = (long)Math.Floor(theta / BucketThetaQuantum);
                    order[i] = i;

                    int bin = AngleBin(theta);
                    _angleMask[bin >> 6] |= 1UL << (bin & 63);
                }

                // Group by quantized angle cell then exact cd so rotated combs whose tips jitter by ~1E-10 rad stay
                // contiguous in cd instead of interleaving with parallel bases. Use key-array sorts to avoid delegate
                // overhead in .NET Framework 4.8.
                Array.Sort(thetaKeys, order);
                var runKeys = new double[count];
                var tieKeys = new double[count];

                for (int i = 0; i < count; )
                {
                    int j = i + 1;
                    long key = thetaKeys[i];

                    while (j < count && thetaKeys[j] == key)
                    {
                        j++;
                    }

                    if (j - i > 1)
                    {
                        for (int k = i; k < j; k++)
                        {
                            runKeys[k] = cds[order[k]];
                        }

                        Array.Sort(runKeys, order, i, j - i);

                        for (int p = i; p < j; )
                        {
                            int q = p + 1;
                            double cdVal = runKeys[p];

                            while (q < j && runKeys[q].CompareTo(cdVal) == 0)
                            {
                                q++;
                            }

                            if (q - p > 1)
                            {
                                for (int k = p; k < q; k++)
                                {
                                    tieKeys[k] = thetas[order[k]];
                                }

                                CadRTree.SortByKeyThenIndex(tieKeys, order, p, q - p);
                            }

                            p = q;
                        }
                    }

                    i = j;
                }

                var rawBuckets = new List<RawBucket>();
                int pos = 0;

                while (pos < count)
                {
                    int first = order[pos];
                    double bMinT = thetas[first];
                    double bMaxT = bMinT;
                    double bMinD = cds[first];
                    double bMaxD = bMinD;
                    int end = pos + 1;

                    while (end < count)
                    {
                        int next = order[end];
                        double nt = thetas[next];
                        double nd = cds[next];
                        double candMinT = Math.Min(bMinT, nt);
                        double candMaxT = Math.Max(bMaxT, nt);
                        double candMinD = Math.Min(bMinD, nd);
                        double candMaxD = Math.Max(bMaxD, nd);

                        if (candMaxT - candMinT > BucketMaxThetaSpan || candMaxD - candMinD > BucketMaxCdSpan)
                        {
                            break;
                        }

                        bMinT = candMinT;
                        bMaxT = candMaxT;
                        bMinD = candMinD;
                        bMaxD = candMaxD;
                        end++;
                    }

                    rawBuckets.Add(
                        new RawBucket
                        {
                            Start = pos,
                            Count = end - pos,
                            MinT = bMinT,
                            MinD = bMinD,
                            MaxT = bMaxT,
                            MaxD = bMaxD,
                            OriginalIndex = rawBuckets.Count,
                        }
                    );
                    pos = end;
                }

                // Pre-sort buckets by exact (MinT, MinD, MaxT, MaxD, OriginalIndex) so CadRTree.PackOrder keeps
                // slices of parallel carriers disjoint in cd.
                int bucketCount = rawBuckets.Count;
                var bucketOrder = new int[bucketCount];
                var bucketMinT = new double[bucketCount];

                for (int bi = 0; bi < bucketCount; bi++)
                {
                    bucketOrder[bi] = bi;
                    bucketMinT[bi] = rawBuckets[bi].MinT;
                }

                Array.Sort(bucketMinT, bucketOrder);

                for (int i = 0; i < bucketCount; )
                {
                    int j = i + 1;
                    double mt = bucketMinT[i];

                    while (j < bucketCount && bucketMinT[j].CompareTo(mt) == 0)
                    {
                        j++;
                    }

                    if (j - i > 1)
                    {
                        for (int k = i; k < j; k++)
                        {
                            runKeys[k] = rawBuckets[bucketOrder[k]].MinD;
                        }

                        Array.Sort(runKeys, bucketOrder, i, j - i);

                        for (int p = i; p < j; )
                        {
                            int q = p + 1;
                            double md = runKeys[p];

                            while (q < j && runKeys[q].CompareTo(md) == 0)
                            {
                                q++;
                            }

                            if (q - p > 1)
                            {
                                Array.Sort(
                                    bucketOrder,
                                    p,
                                    q - p,
                                    Comparer<int>.Create(
                                        (a, b) =>
                                        {
                                            RawBucket ra = rawBuckets[a];
                                            RawBucket rb = rawBuckets[b];
                                            int c = ra.MaxT.CompareTo(rb.MaxT);

                                            if (c != 0)
                                            {
                                                return c;
                                            }

                                            c = ra.MaxD.CompareTo(rb.MaxD);
                                            return c != 0 ? c : ra.OriginalIndex.CompareTo(rb.OriginalIndex);
                                        }
                                    )
                                );
                            }

                            p = q;
                        }
                    }

                    i = j;
                }

                _buckets = new CarrierBucket[bucketCount];
                _slots = new int[count];
                var bucketBoxes = new double[bucketCount * 4];
                int writePos = 0;

                for (int bi = 0; bi < bucketCount; bi++)
                {
                    RawBucket rb = rawBuckets[bucketOrder[bi]];
                    int m = rb.Count;
                    bucketBoxes[4 * bi] = rb.MinT;
                    bucketBoxes[4 * bi + 1] = rb.MinD;
                    bucketBoxes[4 * bi + 2] = rb.MaxT;
                    bucketBoxes[4 * bi + 3] = rb.MaxD;

                    var bucket = new CarrierBucket { Start = writePos, Count = m };

                    if (m <= SmallBucketLimit)
                    {
                        for (int k = 0; k < m; k++)
                        {
                            _slots[writePos + k] = order[rb.Start + k];
                        }
                    }
                    else
                    {
                        double tRep = 0.5 * (rb.MinT + rb.MaxT);
                        double bUx = Math.Cos(tRep);
                        double bUy = Math.Sin(tRep);
                        bucket.Ux = bUx;
                        bucket.Uy = bUy;

                        var rawSMin = new double[m];
                        var rawSMax = new double[m];
                        var localSlots = new int[m];
                        var localOrder = new int[m];

                        for (int k = 0; k < m; k++)
                        {
                            int slot = order[rb.Start + k];
                            localSlots[k] = slot;
                            localOrder[k] = k;
                            OffsetSourceLine line = srcLines[slot];
                            double axOff = line.Ax + offsetDist * line.Nx;
                            double ayOff = line.Ay + offsetDist * line.Ny;
                            double bxOff = axOff + line.Length * line.Ux;
                            double byOff = ayOff + line.Length * line.Uy;
                            double sa = (axOff - _ox0) * bUx + (ayOff - _oy0) * bUy;
                            double sb = (bxOff - _ox0) * bUx + (byOff - _oy0) * bUy;
                            rawSMin[k] = sa < sb ? sa : sb;
                            rawSMax[k] = sa < sb ? sb : sa;
                        }

                        var sMinKeys = new double[m];
                        Array.Copy(rawSMin, sMinKeys, m);
                        Array.Sort(sMinKeys, localOrder);

                        for (int p = 0; p < m; )
                        {
                            int q = p + 1;
                            double sv = sMinKeys[p];

                            while (q < m && sMinKeys[q].CompareTo(sv) == 0)
                            {
                                q++;
                            }

                            if (q - p > 1)
                            {
                                Array.Sort(
                                    localOrder,
                                    p,
                                    q - p,
                                    Comparer<int>.Create(
                                        (a, b) =>
                                        {
                                            int c = rawSMax[a].CompareTo(rawSMax[b]);
                                            return c != 0 ? c : localSlots[a].CompareTo(localSlots[b]);
                                        }
                                    )
                                );
                            }

                            p = q;
                        }

                        var sMin = new double[m];
                        var sMax = new double[m];
                        bool disjoint = true;

                        for (int k = 0; k < m; k++)
                        {
                            int from = localOrder[k];
                            _slots[writePos + k] = localSlots[from];
                            double loS = rawSMin[from];
                            double hiS = rawSMax[from];
                            sMin[k] = loS;
                            sMax[k] = hiS;

                            if (k > 0 && loS < sMax[k - 1])
                            {
                                disjoint = false;
                            }
                        }

                        bucket.SMin = sMin;
                        bucket.SMax = sMax;

                        if (!disjoint)
                        {
                            var prefixArgMax = new int[m];
                            var sBoxes = new double[m * 4];
                            double bestMaxS = double.NegativeInfinity;
                            int bestMaxIdx = 0;

                            for (int k = 0; k < m; k++)
                            {
                                double hiS = sMax[k];

                                if (k == 0 || hiS > bestMaxS)
                                {
                                    bestMaxS = hiS;
                                    bestMaxIdx = k;
                                }

                                prefixArgMax[k] = bestMaxIdx;
                                sBoxes[4 * k] = sMin[k];
                                sBoxes[4 * k + 1] = 0.0;
                                sBoxes[4 * k + 2] = hiS;
                                sBoxes[4 * k + 3] = 0.0;
                            }

                            bucket.PrefixArgMax = prefixArgMax;
                            bucket.IntervalTree = new CadRTree(sBoxes, m);
                        }
                    }

                    _buckets[bi] = bucket;
                    writePos += m;
                }

                _tree = new CadRTree(bucketBoxes, bucketCount);
            }

            internal void Search(
                double mx,
                double my,
                double oux,
                double ouy,
                double matchTol,
                double initialExcess,
                List<int> hits
            )
            {
                if (_tree == null)
                {
                    return;
                }

                double coux = oux;
                double couy = ouy;

                if (couy < 0.0 || (couy == 0.0 && coux < 0.0))
                {
                    coux = -coux;
                    couy = -couy;
                }

                double otheta = Math.Atan2(couy, coux);

                if (otheta < 0.0 || otheta >= Math.PI)
                {
                    otheta = 0.0;
                }

                // O(1) exact angle rejection: bin width (pi / 640) exceeds CarrierAngleSlack, so any matching source
                // line must fall in this angle bin or one of its two circular neighbours.
                int bin = AngleBin(otheta);
                int bPrev = bin == 0 ? AngleBinCount - 1 : bin - 1;
                int bNext = bin == AngleBinCount - 1 ? 0 : bin + 1;

                if (
                    (_angleMask[bin >> 6] & (1UL << (bin & 63))) == 0
                    && (_angleMask[bPrev >> 6] & (1UL << (bPrev & 63))) == 0
                    && (_angleMask[bNext >> 6] & (1UL << (bNext & 63))) == 0
                )
                {
                    return;
                }

                double px = mx - _ox0;
                double py = my - _oy0;
                double r = Math.Sqrt(px * px + py * py);
                double coordScale = Math.Max(
                    Math.Max(Math.Abs(mx), Math.Abs(my)),
                    Math.Max(Math.Abs(_ox0), Math.Abs(_oy0))
                );
                double queryTol = matchTol + 1E-9 * (1.0 + r + Math.Abs(_offsetDist)) + 1E-12 * coordScale;

                double lo = otheta - CarrierAngleSlack;
                double hi = otheta + CarrierAngleSlack;
                _bucketHits.Clear();
                _tree.Search(
                    new CarrierBoxFilter(Math.Max(0.0, lo), Math.Min(Math.PI, hi), px, py, r, queryTol),
                    _bucketHits,
                    ref _treeLevel,
                    ref _treeNode
                );

                if (lo < 0.0)
                {
                    _tree.Search(
                        new CarrierBoxFilter(Math.PI + lo, Math.PI, px, py, r, queryTol),
                        _bucketHits,
                        ref _treeLevel,
                        ref _treeNode
                    );
                }
                else if (hi > Math.PI)
                {
                    _tree.Search(
                        new CarrierBoxFilter(0.0, hi - Math.PI, px, py, r, queryTol),
                        _bucketHits,
                        ref _treeLevel,
                        ref _treeNode
                    );
                }

                if (_bucketHits.Count == 0)
                {
                    return;
                }

                bool hasLargeBucket = false;

                for (int i = 0; i < _bucketHits.Count; i++)
                {
                    if (_buckets[_bucketHits[i]].SMin != null)
                    {
                        hasLargeBucket = true;
                        break;
                    }
                }

                if (!hasLargeBucket)
                {
                    for (int i = 0; i < _bucketHits.Count; i++)
                    {
                        CarrierBucket bucket = _buckets[_bucketHits[i]];
                        int end = bucket.Start + bucket.Count;

                        for (int k = bucket.Start; k < end; k++)
                        {
                            hits.Add(_slots[k]);
                        }
                    }

                    return;
                }

                // Pass 1: probe nearest candidates in each bucket in O(log m) to tighten bestExcess.
                double bestExcess = initialExcess;
                int firstIdx = -1;
                double firstSM = 0.0;

                for (int i = 0; i < _bucketHits.Count; i++)
                {
                    CarrierBucket bucket = _buckets[_bucketHits[i]];

                    if (bucket.SMin == null)
                    {
                        int end = bucket.Start + bucket.Count;

                        for (int k = bucket.Start; k < end; k++)
                        {
                            ProbeSlot(_slots[k], oux, ouy, mx, my, matchTol, ref bestExcess);
                        }
                    }
                    else
                    {
                        double sM = px * bucket.Ux + py * bucket.Uy;
                        int idx = LowerBound(bucket.SMin, sM);

                        if (i == 0)
                        {
                            firstIdx = idx;
                            firstSM = sM;
                        }

                        if (idx < bucket.Count)
                        {
                            ProbeSlot(_slots[bucket.Start + idx], oux, ouy, mx, my, matchTol, ref bestExcess);

                            if (idx + 1 < bucket.Count)
                            {
                                ProbeSlot(_slots[bucket.Start + idx + 1], oux, ouy, mx, my, matchTol, ref bestExcess);
                            }
                        }

                        if (idx > 0)
                        {
                            int prev = idx - 1;
                            ProbeSlot(_slots[bucket.Start + prev], oux, ouy, mx, my, matchTol, ref bestExcess);

                            if (bucket.PrefixArgMax != null)
                            {
                                int bestLeft = bucket.PrefixArgMax[prev];

                                if (bestLeft != prev)
                                {
                                    ProbeSlot(
                                        _slots[bucket.Start + bestLeft],
                                        oux,
                                        ouy,
                                        mx,
                                        my,
                                        matchTol,
                                        ref bestExcess
                                    );
                                }
                            }
                        }
                    }
                }

                // Pass 2: by Cauchy-Schwarz on the closest point C of [A', B'] to M, any matching line with
                // excess <= bestExcess + 1E-6 satisfies dist(sM, [sMin_b, sMax_b]) <= |M - C| <= excess + matchTol.
                // Walking outward on disjoint sorted buckets (or querying the 1D interval CadRTree when intervals
                // overlap) therefore returns a guaranteed superset of every candidate that can win or tie.
                bool bounded = !double.IsPositiveInfinity(bestExcess);
                double reach = bounded
                    ? bestExcess
                        + matchTol
                        + 1E-6
                        + 1E-9 * (1.0 + r + Math.Abs(_offsetDist) + bestExcess)
                        + 1E-12 * coordScale
                    : 0.0;

                for (int i = 0; i < _bucketHits.Count; i++)
                {
                    CarrierBucket bucket = _buckets[_bucketHits[i]];

                    if (bucket.SMin == null || !bounded)
                    {
                        int end = bucket.Start + bucket.Count;

                        for (int k = bucket.Start; k < end; k++)
                        {
                            hits.Add(_slots[k]);
                        }
                    }
                    else if (bucket.IntervalTree != null)
                    {
                        double sM = i == 0 && firstIdx >= 0 ? firstSM : px * bucket.Ux + py * bucket.Uy;
                        _subHits.Clear();
                        bucket.IntervalTree.Search(
                            sM - reach,
                            0.0,
                            sM + reach,
                            0.0,
                            _subHits,
                            ref _treeLevel,
                            ref _treeNode
                        );

                        for (int h = 0; h < _subHits.Count; h++)
                        {
                            hits.Add(_slots[bucket.Start + _subHits[h]]);
                        }
                    }
                    else
                    {
                        double sM = i == 0 && firstIdx >= 0 ? firstSM : px * bucket.Ux + py * bucket.Uy;
                        int idx = i == 0 && firstIdx >= 0 ? firstIdx : LowerBound(bucket.SMin, sM);
                        double loS = sM - reach;
                        double hiS = sM + reach;

                        for (int k = idx; k < bucket.Count && bucket.SMin[k] <= hiS; k++)
                        {
                            hits.Add(_slots[bucket.Start + k]);
                        }

                        for (int k = idx - 1; k >= 0 && bucket.SMax[k] >= loS; k--)
                        {
                            hits.Add(_slots[bucket.Start + k]);
                        }
                    }
                }
            }

            private void ProbeSlot(
                int slot,
                double oux,
                double ouy,
                double mx,
                double my,
                double matchTol,
                ref double bestExcess
            )
            {
                if (
                    TryComputeOffsetLineMatch(
                        _srcLines[slot],
                        oux,
                        ouy,
                        mx,
                        my,
                        _offsetDist,
                        matchTol,
                        out _,
                        out double excess,
                        out _
                    )
                    && excess < bestExcess
                )
                {
                    bestExcess = excess;
                }
            }

            private static int AngleBin(double theta)
            {
                int bin = (int)(theta * AngleBinScale);
                return bin < 0 ? 0
                    : bin >= AngleBinCount ? AngleBinCount - 1
                    : bin;
            }

            private static int LowerBound(double[] values, double target)
            {
                int lo = 0;
                int hi = values.Length;

                while (lo < hi)
                {
                    int mid = lo + ((hi - lo) >> 1);

                    if (values[mid] < target)
                    {
                        lo = mid + 1;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                return lo;
            }
        }
    }
}
