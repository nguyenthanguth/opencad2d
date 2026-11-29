using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// OFFSET as AutoCAD 2021 asks it: a distance or Through, Erase and Layer, then an object and the side, again and again,
    /// with Multiple and Undo inside. The curve is the library's <c>GetOffsetCurves</c>, which keeps arcs, runs the corners
    /// of a polyline on until they meet (OFFSETGAPTYPE 0) and cuts away what comes nearer than the distance.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly GeoVector3 PlanUp = new GeoVector3(0.0, 0.0, 1.0);

        private static IEnumerable<CadPrompt> Offset(CadCommandContext c)
        {
            bool erase = c.Remembered("offset.erase", 0.0) != 0.0;
            bool current = c.Remembered("offset.layer", 0.0) != 0.0;
            double distance = c.Remembered("offset.distance", -1.0);
            c.Write(
                "Current settings: Erase source="
                    + (erase ? "Yes" : "No")
                    + "  Layer="
                    + (current ? "Current" : "Source")
                    + "  OFFSETGAPTYPE=0"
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
                    || !double.TryParse(c.Input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out typed)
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

                        if (!multiple)
                        {
                            break;
                        }

                        continue;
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
                    default:
                        // A line goes to the left of its way above nought, a polyline and a spline to the right, seen from above.
                        GeoVector3 way = Way(curve, near, session.Tolerance.EqualPoint);
                        double left = way.X * away.Y - way.Y * away.X;
                        double signed = straight ? (left > 0.0 ? length : -length) : (left < 0.0 ? length : -length);
                        made = curve.GetOffsetCurvesGivenPlaneNormal(PlanUp, signed);
                        break;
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
    }
}
