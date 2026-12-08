using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The inquiry commands: DIST, AREA (with its Add area and Subtract area modes), ID and LIST, which measure and change
    /// nothing, writing what they find on the command line in AutoCAD's words: DIST from (0, 0) to (100, 100) writes "Distance
    /// = 141.4214,  Angle in XY Plane = 45,  Angle from XY Plane = 0" in a drawing whose angles are shown to whole degrees
    /// ($AUPREC 0), its angles to that precision.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Dist(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint("Specify first point");

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 a = c.Input.Point;
            yield return CadPrompt.ForPoint("Specify second point", a, new[] { "Multiple points" });

            if (c.Input.Is("Multiple points"))
            {
                var points = new List<GeoPoint2>();
                var bulges = new List<double>();
                var closed = new Ref<bool>();
                var total = new Ref<double>();

                foreach (CadPrompt prompt in TraceMeasurePath(c, a, string.Empty, true, points, bulges, closed, total))
                {
                    yield return prompt;
                }

                c.Remember(DistanceKey, total.Value);
                c.Write("Distance = " + Length(total.Value));
                yield break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            // AutoCAD 2021 leaves LASTPOINT on the first point after a two-point DIST (and MEASUREGEOM Distance).
            GeoPoint2 b = c.Input.Point;
            c.Session.LastPoint = a;

            // The angle and the deltas are along the axes of the UCS, as AutoCAD reports them.
            GeoVector2 d = c.Session.Ucs.ToUcs(b - a);
            c.Remember(DistanceKey, d.Length);
            c.Write(
                "Distance = "
                    + Length(d.Length)
                    + ",  Angle in XY Plane = "
                    + Degrees(c, c.Session.CountAngle(Math.Atan2(d.Y, d.X)))
                    + ",  Angle from XY Plane = "
                    + Degrees(c, c.Session.CountAngle(0.0))
            );
            c.Write("Delta X = " + Length(d.X) + ",  Delta Y = " + Length(d.Y) + ",  Delta Z = " + Length(0.0));
        }

        private static IEnumerable<CadPrompt> Id(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint("Specify point");

            if (c.Input.IsPoint)
            {
                // In the coordinates of the UCS, as AutoCAD's ID.
                GeoPoint2 at = c.Session.Ucs.ToUcs(c.Input.Point);
                c.Write("X = " + Length(at.X) + "     Y = " + Length(at.Y) + "     Z = " + Length(0.0));
            }
        }

        /// <summary>
        /// AREA of points picked, closed back to the first, or of a closed object: a circle, a closed polyline, an ellipse; or,
        /// after Add area or Subtract area, a total each area measured is added to or taken from until Enter: a rectangle 100 by
        /// 50 added and a circle of radius 10 taken out leave "Total area = 4685.8407".
        /// </summary>
        private static IEnumerable<CadPrompt> Area(CadCommandContext c) => AreaBody(c, false);

        private static IEnumerable<CadPrompt> AreaBody(CadCommandContext c, bool allowExit)
        {
            string[] firstKeywords = allowExit
                ? new[] { "Object", "Add area", "Subtract area", "eXit" }
                : new[] { "Object", "Add area", "Subtract area" };
            yield return CadPrompt.ForPoint("Specify first corner point", null, firstKeywords, "Object");

            if (c.Input.Is("eXit"))
            {
                yield break;
            }

            if (!c.Input.Is("Add area") && !c.Input.Is("Subtract area"))
            {
                foreach (CadPrompt prompt in AreaOf(c, null, null))
                {
                    yield return prompt;
                }

                yield break;
            }

            double sum = 0.0;
            bool adding = c.Input.Is("Add area");

            while (true)
            {
                string other = adding ? "Subtract area" : "Add area";
                string[] modeKeywords = allowExit ? new[] { "Object", other, "eXit" } : new[] { "Object", other };
                yield return CadPrompt.ForPoint("Specify first corner point", null, modeKeywords);

                if (c.Input.Is("Add area") || c.Input.Is("Subtract area"))
                {
                    adding = c.Input.Is("Add area");
                    continue;
                }

                if (c.Input.Is("eXit") || (!c.Input.IsPoint && !c.Input.Is("Object")))
                {
                    yield break;
                }

                foreach (CadPrompt prompt in AreaOf(c, adding ? "ADD" : "SUBTRACT", area =>
                    {
                        sum += adding ? area : -area;
                        c.Write("Total area = " + Length(sum));
                        c.Remember(AreaKey, sum);
                    }))
                {
                    yield return prompt;
                }
            }
        }

        /// <summary>
        /// Measures from the answer given to "Specify first corner point": the points that follow it, or with Object the object
        /// picked; in a mode of AREA (ADD, SUBTRACT) its prompts say so, objects are picked until Enter, and each area is handed on.
        /// </summary>
        private static IEnumerable<CadPrompt> AreaOf(CadCommandContext c, string mode, Action<double> measured)
        {
            string before = mode == null ? string.Empty : "(" + mode + " mode) ";

            while (c.Input.Is("Object") || (mode != null && c.Input.Kind == CadInputKind.Selection))
            {
                yield return CadPrompt.ForEntity(before + "Select objects");

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                // A region gives its area and perimeter, holes taken away, as AutoCAD's AREA gives them.
                if (
                    c.Document.FindEntity(c.Input.Handles[0]) is DxfUnknownEntity region
                    && region.GetRegionShape() is DxfRegionShape shape
                )
                {
                    c.Write("Area = " + Length(shape.Area) + ", Perimeter = " + Length(shape.Perimeter));
                    KeepArea(c, shape.Area, shape.Perimeter);

                    if (mode == null)
                    {
                        yield break;
                    }

                    measured(shape.Area);
                    continue;
                }

                // A hatch gives its filled area and the perimeter of the loops active under its island style, as AutoCAD 2021's AREA gives them.
                if (
                    c.Document.FindEntity(c.Input.Handles[0]) is DxfHatch hatch
                    && TryMeasureHatch(hatch, out double hatchArea, out double hatchPerimeter)
                )
                {
                    c.Write("Area = " + Length(hatchArea) + ", Perimeter = " + Length(hatchPerimeter));
                    KeepArea(c, hatchArea, hatchPerimeter);

                    if (mode == null)
                    {
                        yield break;
                    }

                    measured(hatchArea);
                    continue;
                }

                if (
                    !(c.Document.FindEntity(c.Input.Handles[0]) is DxfCurve curve)
                    || curve is DxfLine
                    || curve is DxfArc
                    || curve is DxfXline
                    || curve is DxfRay
                )
                {
                    c.Write("Selected object does not have an area.");

                    if (mode == null)
                    {
                        yield break;
                    }

                    continue;
                }

                double length = curve.GetDistanceAtParameter(curve.EndParam);
                string around =
                    curve is DxfCircle ? "Circumference"
                    : curve.Closed ? "Perimeter"
                    : "Length";
                double area = curve.Area;
                c.Write("Area = " + Length(area) + ", " + around + " = " + Length(length));
                KeepArea(c, area, length);

                if (mode == null)
                {
                    yield break;
                }

                measured(area);
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            var points = new List<GeoPoint2>();
            var bulges = new List<double>();
            var closed = new Ref<bool>();
            var ignored = new Ref<double>();

            foreach (
                CadPrompt prompt in TraceMeasurePath(c, c.Input.Point, before, false, points, bulges, closed, ignored)
            )
            {
                yield return prompt;
            }

            if (points.Count < 2)
            {
                yield break;
            }

            MeasureClosedPath(points, bulges, out double pathArea, out double pathPerimeter);
            c.Write("Area = " + Length(pathArea) + ", Perimeter = " + Length(pathPerimeter));
            KeepArea(c, pathArea, pathPerimeter);
            measured?.Invoke(pathArea);
        }

        /// <summary>
        /// Traces a sequence of straight and arc segments for DIST Multiple points, AREA and MEASUREGEOM Volume, reusing
        /// PLINE's arc sub-options (<see cref="PlineArc"/>), tangent sweep (<see cref="SweepLeaving"/>) and leaving-tangent
        /// math. Undo stays in the active mode (Line or Arc) as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> TraceMeasurePath(
            CadCommandContext c,
            GeoPoint2 start,
            string before,
            bool forDistance,
            List<GeoPoint2> points,
            List<double> bulges,
            Ref<bool> closed,
            Ref<double> totalDistance
        )
        {
            points.Add(start);
            bulges.Add(0.0);
            var tangents = new List<GeoVector2> { c.Session.LastSegment ?? new GeoVector2(1.0, 0.0) };
            var lengths = new List<double>();
            double distance = 0.0;
            bool arcs = false;
            var plain = new[] { 0.0, 0.0 };

            while (true)
            {
                GeoPoint2 last = points[points.Count - 1];
                GeoVector2 along = tangents[tangents.Count - 1];
                int segments = points.Count - 1;

                if (arcs)
                {
                    string[] arcKeywords =
                        segments >= 1
                            ? new[] { "Angle", "CEnter", "CLose", "Direction", "Line", "Radius", "Second pt", "Undo" }
                            : new[] { "Angle", "CEnter", "Direction", "Line", "Radius", "Second pt", "Undo" };
                    yield return CadPrompt
                        .ForPoint("Specify endpoint of arc" + HoldCtrl, last, arcKeywords)
                        .BreakingBeforeKeywords()
                        .Refusing("2D point or option keyword required.");
                }
                else if (forDistance)
                {
                    string[] lineKeywords =
                        segments >= 1
                            ? new[] { "Arc", "Close", "Length", "Undo", "Total" }
                            : new[] { "Arc", "Length", "Undo", "Total" };
                    yield return CadPrompt.ForPoint("Specify next point", last, lineKeywords, "Total");
                }
                else
                {
                    bool offerTotal = points.Count >= 3;
                    yield return CadPrompt.ForPoint(
                        before + "Specify next point",
                        last,
                        offerTotal ? new[] { "Arc", "Length", "Undo", "Total" } : new[] { "Arc", "Length", "Undo" },
                        offerTotal ? "Total" : null
                    );
                }

                if (c.Input.Is("Arc"))
                {
                    arcs = true;

                    if (forDistance && segments >= 1)
                    {
                        c.Write("Distance = " + Length(distance));
                    }

                    continue;
                }

                if (c.Input.Is("Line"))
                {
                    arcs = false;
                    bulges[bulges.Count - 1] = 0.0;

                    if (forDistance && segments >= 1)
                    {
                        c.Write("Distance = " + Length(distance));
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    if (segments == 0)
                    {
                        c.Write("All segments already undone.");
                        continue;
                    }

                    points.RemoveAt(points.Count - 1);
                    bulges.RemoveAt(bulges.Count - 1);
                    tangents.RemoveAt(tangents.Count - 1);
                    bulges[bulges.Count - 1] = 0.0;
                    c.Session.LastPoint = points[points.Count - 1];

                    if (forDistance)
                    {
                        distance = Math.Max(0.0, distance - lengths[lengths.Count - 1]);
                        lengths.RemoveAt(lengths.Count - 1);
                        totalDistance.Value = distance;
                        c.Write("Distance = " + Length(distance));
                    }

                    continue;
                }

                if (c.Input.Is("Total") || c.Input.IsNone)
                {
                    if (forDistance)
                    {
                        totalDistance.Value = distance;
                        yield break;
                    }

                    if (points.Count < 2)
                    {
                        points.Clear();
                        bulges.Clear();
                    }

                    yield break;
                }

                bool close = c.Input.Is("Close") || c.Input.Is("CLose");
                bool fromLength = false;
                GeoPoint2 next;
                double sweep = 0.0;

                if (close || c.Input.IsPoint)
                {
                    next = close ? points[0] : c.Input.Point;

                    if (arcs)
                    {
                        sweep = SweepLeaving(c.Session.Tolerance, c.Input.Control ? along * -1.0 : along, next - last);
                    }
                }
                else if (!arcs && c.Input.Is("Length"))
                {
                    yield return CadPrompt.ForDistance("Specify length of line", last);

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        continue;
                    }

                    next = last + along * c.Input.Number;
                    fromLength = true;
                }
                else if (arcs && !c.Input.IsNone)
                {
                    var end = new PlineArcEnd();

                    foreach (CadPrompt prompt in PlineArc(c, c.Input.Text, last, along, end, plain))
                    {
                        yield return prompt;
                    }

                    if (!end.Done)
                    {
                        continue;
                    }

                    next = end.End;
                    sweep = end.Sweep;
                }
                else
                {
                    yield break;
                }

                if (!Guard.IsFinite(next.X) || !Guard.IsFinite(next.Y))
                {
                    c.Write("*Invalid*");
                    continue;
                }

                if (arcs && NoArc(c, sweep))
                {
                    continue;
                }

                GeoVector2 span = next - last;

                if (close)
                {
                    if (arcs && Math.Abs(sweep) <= AngleEpsilon)
                    {
                        c.Write("*Invalid*");
                        continue;
                    }

                    double closeBulge = span.Length > c.Session.Tolerance.EqualPoint ? Math.Tan(sweep / 4.0) : 0.0;

                    if (!Guard.IsFinite(closeBulge))
                    {
                        c.Write("*Invalid*");
                        continue;
                    }

                    bulges[bulges.Count - 1] = closeBulge;
                    distance += MeasureSegmentLength(last, next, closeBulge);
                    totalDistance.Value = distance;
                    closed.Value = true;
                    yield break;
                }

                if (arcs && (span.Length <= c.Session.Tolerance.EqualPoint || Math.Abs(sweep) <= AngleEpsilon))
                {
                    c.Write("*Invalid*");
                    continue;
                }

                double bulge = arcs ? Math.Tan(sweep / 4.0) : 0.0;

                if (!Guard.IsFinite(bulge))
                {
                    c.Write("*Invalid*");
                    continue;
                }

                double segLen = MeasureSegmentLength(last, next, bulge);
                bulges[bulges.Count - 1] = bulge;
                points.Add(next);
                bulges.Add(0.0);
                tangents.Add(span.Length > c.Session.Tolerance.EqualPoint ? LeavingTangent(span, arcs, sweep) : along);

                if (fromLength)
                {
                    c.Session.LastPoint = next;
                }

                if (forDistance)
                {
                    lengths.Add(segLen);
                    distance += segLen;
                    totalDistance.Value = distance;
                    c.Write("Distance = " + Length(distance));
                }
            }
        }

        private static double MeasureSegmentLength(GeoPoint2 from, GeoPoint2 to, double bulge)
        {
            double chord = (to - from).Length;

            if (Math.Abs(bulge) <= 1E-12 || chord <= 0.0)
            {
                return chord;
            }

            double sweep = 4.0 * Math.Atan(Math.Abs(bulge));
            double sinHalf = Math.Sin(sweep / 2.0);
            return sinHalf > 1E-12 ? (chord / (2.0 * sinHalf)) * sweep : chord;
        }

        /// <summary>
        /// Measures the closed area and perimeter of a bulge path shifted to its first vertex to avoid cancellation at
        /// large coordinates, reusing <see cref="DxfPolyline"/> for exact arc-bulge area and length.
        /// </summary>
        private static void MeasureClosedPath(
            IReadOnlyList<GeoPoint2> points,
            IReadOnlyList<double> bulges,
            out double area,
            out double perimeter
        )
        {
            if (points.Count < 2)
            {
                area = 0.0;
                perimeter = 0.0;
                return;
            }

            GeoPoint2 origin = points[0];
            var poly = new DxfPolyline { Closed = true };

            for (int i = 0; i < points.Count; i++)
            {
                GeoPoint2 p = points[i];
                poly.AddVertexAt(i, new GeoPoint2(p.X - origin.X, p.Y - origin.Y), bulges[i], 0.0, 0.0);
            }

            area = poly.Area;
            perimeter = poly.GetDistanceAtParameter(poly.EndParam);
        }

        /// <summary>Measures the area of a single entity (region, hatch or closed/open area-bearing curve) for AREA and MEASUREGEOM Volume.</summary>
        private static bool TryMeasureObjectArea(DxfEntity entity, out double area)
        {
            if (entity is DxfUnknownEntity region && region.GetRegionShape() is DxfRegionShape shape)
            {
                area = shape.Area;
                return true;
            }

            if (entity is DxfHatch hatch && TryMeasureHatch(hatch, out double hatchArea, out _))
            {
                area = hatchArea;
                return true;
            }

            if (
                entity is DxfCurve curve
                && !(curve is DxfLine)
                && !(curve is DxfArc)
                && !(curve is DxfXline)
                && !(curve is DxfRay)
            )
            {
                area = curve.Area;
                return true;
            }

            area = 0.0;
            return false;
        }

        /// <summary>DBLIST: lists every entity in the drawing, Model space first then each paper-space layout, as AutoCAD 2021 does.</summary>
        private static IEnumerable<CadPrompt> DbList(CadCommandContext c)
        {
            foreach (CadSpace space in c.Document.Spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    if (!string.IsNullOrEmpty(entity.Handle))
                    {
                        WriteListedEntity(c, entity, entity.Handle, space);
                    }
                }
            }

            yield break;
        }

        private static void WriteListedEntity(CadCommandContext c, DxfEntity entity, string handle, CadSpace space)
        {
            // The kind set in eight places and two more before its layer, as AutoCAD 2021 writes it: "LINE      Layer:",
            // "DIMENSION  Layer:", "MULTILEADER  Layer:".
            c.Write(new string(' ', 18) + ListedKind(entity).PadRight(8) + "  Layer: \"" + entity.Layer + "\"");
            c.Write(new string(' ', 28) + "Space: " + (space == null || space.IsModel ? "Model space" : "Paper space"));
            c.Write(new string(' ', 19) + "Handle = " + handle.ToLowerInvariant());

            foreach (string line in Listed(c, entity, handle, space))
            {
                c.Write(line);
            }
        }

        /// <summary>LIST: each object selected as AutoCAD lists it, its kind, layer, space and handle, then its shape.</summary>
        private static IEnumerable<CadPrompt> ListObjects(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectFirst(CadPrompt.ForSelection()))
            {
                yield return prompt;
            }

            c.ClearsSelection = true;

            foreach (string handle in c.Input.Handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                CadSpace space = c.Document.FindSpace(handle);
                WriteListedEntity(c, entity, handle, space);
            }
        }

        /// <summary>
        /// The kind LIST names an object by, as AutoCAD 2021 names it: DIMENSION for a dimension of any type, BLOCK REFERENCE
        /// for an INSERT or a MINSERT, ATTRIBUTE DEFINITION, 3D FACE, and the type of its record for the others (LWPOLYLINE,
        /// POLYLINE, MULTILEADER, ACAD_TABLE, IMAGE).
        /// </summary>
        private static string ListedKind(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfDimension _:
                    return "DIMENSION";
                case DxfBlockReference _:
                    return "BLOCK REFERENCE";
                case DxfAttributeDefinition _:
                    return "ATTRIBUTE DEFINITION";
                case DxfFace _:
                    return "3D FACE";
                default:
                    return entity.Item?.Type ?? CadProperties.KindOf(entity).ToUpperInvariant();
            }
        }

        /// <summary>The lines LIST writes of an object's shape: AutoCAD's for a line, a circle, an arc, a polyline, a point, an ellipse and a dimension, the rows Properties shows for the others.</summary>
        private static IEnumerable<string> Listed(CadCommandContext c, DxfEntity entity, string handle, CadSpace space)
        {
            switch (entity)
            {
                case DxfLine line:
                    GeoVector3 delta = line.Delta;
                    GeoVector2 flat = c.Session.Ucs.ToUcs(new GeoVector2(delta.X, delta.Y));
                    var d = new GeoVector3(flat.X, flat.Y, delta.Z);
                    yield return "              from point, " + At(c, line.StartPoint);
                    yield return "                to point, " + At(c, line.EndPoint);
                    yield return "          Length = "
                        + Length(line.Length)
                        + ",  Angle in XY Plane = "
                        + Degrees(c, c.Session.CountAngle(Math.Atan2(d.Y, d.X))).PadLeft(6);
                    yield return "                  Delta X = "
                        + Length(d.X)
                        + ", Delta Y = "
                        + Length(d.Y)
                        + ", Delta Z = "
                        + Length(d.Z);
                    yield break;
                case DxfCircle circle:
                    yield return "            center point, " + At(c, circle.Center);
                    yield return "            radius " + Length(circle.Radius).PadLeft(9);
                    yield return "     circumference " + Length(circle.Circumference).PadLeft(9);
                    yield return "              area " + Length(circle.Area).PadLeft(9);
                    yield break;
                case DxfArc arc:
                    yield return "            center point, " + At(c, arc.Center);
                    yield return "            radius " + Length(arc.Radius).PadLeft(9);
                    yield return "             start angle "
                        + Degrees(c, c.Session.CountAngle(c.Session.Ucs.AngleToUcs(arc.StartAngle))).PadLeft(6);
                    yield return "               end angle "
                        + Degrees(c, c.Session.CountAngle(c.Session.Ucs.AngleToUcs(arc.EndAngle))).PadLeft(6);
                    yield return "                  length " + Length(arc.Length).PadLeft(9);
                    yield break;
                case DxfPolyline polyline:
                    yield return "                            " + (polyline.Closed ? "Closed" : "Open");
                    yield return "                    area   " + Length(polyline.Area);
                    yield return "                "
                        + (polyline.Closed ? "perimeter " : "   length ")
                        + Length(polyline.Length);

                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        yield return "                at point  " + At(c, polyline.GetPoint3dAt(i));
                    }

                    yield break;
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    foreach (string line in ListedRegion(c, region))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfDBPoint point:
                    yield return "                at point, " + At(c, point.Position);
                    yield break;
                case DxfEllipse ellipse:
                    foreach (string line in ListedEllipse(c, ellipse))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfDimension dimension:
                    foreach (string line in ListedDimension(c, dimension))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfHatch hatch:
                    foreach (string line in ListedHatch(c, hatch))
                    {
                        yield return line;
                    }

                    yield break;
            }

            foreach (CadPropertyGroup group in CadProperties.Describe(c.Document, space, new[] { handle }).Groups)
            {
                if (group.Title == "General" || group.Title == "Plot style" || group.Title == "View")
                {
                    continue;
                }

                foreach (CadPropertyRow row in group.Rows)
                {
                    yield return "                  " + row.Label + " = " + row.Value;
                }
            }
        }

        /// <summary>
        /// The lines LIST writes of a region, as AutoCAD 2021 writes them: its area and perimeter, holes taken away, and the box
        /// round it, lower and upper bound with each number set to a width of 9 (a box 40 by 30 reads "Lower Bound X = 0.0000   , Y =
        /// 0.0000   , Z = 0.0000"); none for a region whose ACIS data the library cannot read.
        /// </summary>
        private static IEnumerable<string> ListedRegion(CadCommandContext c, DxfUnknownEntity region)
        {
            DxfRegionShape shape = region.GetRegionShape();

            if (shape == null)
            {
                yield break;
            }

            yield return new string(' ', 29) + "Area: " + Length(shape.Area);
            yield return new string(' ', 24) + "Perimeter: " + Length(shape.Perimeter);
            double[] low = { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] high = { double.MinValue, double.MinValue, double.MinValue };
            bool any = false;
            CadUcs ucs = c.Session.Ucs;

            foreach (DxfRegionLoop loop in shape.Loops)
            {
                foreach (DxfCurve curve in loop.Curves)
                {
                    GeoAabb3 box = curve.GeometricExtents;
                    double[] xs = { box.Min.X, box.Max.X };
                    double[] ys = { box.Min.Y, box.Max.Y };
                    double[] zs = { box.Min.Z, box.Max.Z };

                    foreach (double x in xs)
                    {
                        foreach (double y in ys)
                        {
                            foreach (double z in zs)
                            {
                                GeoPoint3 corner = new GeoPoint3(x, y, z);
                                GeoPoint3 p = ucs.IsWorld ? corner : ucs.ToUcs(corner);
                                low[0] = Math.Min(low[0], p.X);
                                low[1] = Math.Min(low[1], p.Y);
                                low[2] = Math.Min(low[2], p.Z);
                                high[0] = Math.Max(high[0], p.X);
                                high[1] = Math.Max(high[1], p.Y);
                                high[2] = Math.Max(high[2], p.Z);
                                any = true;
                            }
                        }
                    }
                }
            }

            if (!any)
            {
                yield break;
            }

            string Bound(double[] v) =>
                "X = " + Length(v[0]).PadRight(9) + ", Y = " + Length(v[1]).PadRight(9) + ", Z = " + Length(v[2]);

            yield return "   Bounding Box: Lower Bound " + Bound(low);
            yield return new string(' ', 17) + "Upper Bound " + Bound(high);
        }

        /// <summary>
        /// The lines LIST writes of an ellipse, as AutoCAD 2021 writes them: its area and circumference whole, else its length,
        /// its ends and its start and end angles, these counted as the drawing counts angles (an arc from 30 to 120 degrees reads
        /// 60 and 330 with ANGBASE 90 and ANGDIR 1); its centre, axes and radius ratio either way.
        /// </summary>
        private static IEnumerable<string> ListedEllipse(CadCommandContext c, DxfEllipse ellipse)
        {
            bool whole = ellipse.Closed;

            if (whole)
            {
                yield return Labelled("Area", Length(ellipse.Area));
                yield return Labelled("Circumference", Length(ellipse.GetDistanceAtParameter(ellipse.EndParam)));
            }
            else
            {
                yield return Labelled("Length", Length(ellipse.GetDistanceAtParameter(ellipse.EndParam)));
            }

            yield return Labelled("Center", Spaced(c, ellipse.Center, false));
            yield return Labelled("Major Axis", Spaced(c, ellipse.Center + ellipse.MajorAxis, true, ellipse.Center));
            yield return Labelled("Minor Axis", Spaced(c, ellipse.Center + ellipse.MinorAxis, true, ellipse.Center));

            if (!whole)
            {
                yield return Labelled("Start Point", Spaced(c, ellipse.StartPoint, false));
                yield return Labelled("End Point", Spaced(c, ellipse.EndPoint, false));
                yield return Labelled("Start Angle", Degrees(c, c.Session.CountAngle(ellipse.StartAngle)));
                yield return Labelled("End Angle", Degrees(c, c.Session.CountAngle(ellipse.EndAngle)));
            }

            yield return Labelled("Radius Ratio", Length(ellipse.RadiusRatio));
        }

        /// <summary>A line of an ellipse's list, its label set right to end at the 34th place: "             Center: X = ...".</summary>
        private static string Labelled(string label, string value) => label.PadLeft(33) + ": " + value;

        /// <summary>
        /// A point, or a vector from another point, as LIST writes those of an ellipse: "X = 600.0000 , Y = -300.0000, Z = 0.0000",
        /// in the UCS.
        /// </summary>
        private static string Spaced(CadCommandContext c, GeoPoint3 world, bool vector, GeoPoint3 from = default)
        {
            CadUcs ucs = c.Session.Ucs;
            GeoPoint3 p = ucs.IsWorld ? world : ucs.ToUcs(world);

            if (vector)
            {
                GeoPoint3 o = ucs.IsWorld ? from : ucs.ToUcs(from);
                p = new GeoPoint3(p.X - o.X, p.Y - o.Y, p.Z - o.Z);
            }

            return "X = " + Length(p.X).PadRight(9) + ", Y = " + Length(p.Y).PadRight(9) + ", Z = " + Length(p.Z);
        }

        /// <summary>
        /// The lines LIST writes of a dimension, as AutoCAD 2021 writes them: whether it is associative, its type, its defining
        /// points, its obliquing and text angles where it has them, its text position and text, its style, the overrides of
        /// its style (<see cref="ListedOverrides"/>) and whether it is annotative. The rotation of a rotated dimension is an
        /// amount turned, counted the way ANGDIR counts from the X axis (30 reads 330 with ANGDIR 1, whatever ANGBASE is); the
        /// obliquing and text angles are directions, counted from ANGBASE (30 reads 60 with ANGBASE 90 and ANGDIR 1), as AutoCAD
        /// writes them. In a turned UCS the points are the UCS's and the rotation and obliquing angle are counted from its X axis
        /// (a dimension turned 30 is horizontal in a UCS turned 30), the text angle left as it is. A jogged radius writes its centre, chord point, override centre and jog point.
        /// </summary>
        private static IEnumerable<string> ListedDimension(CadCommandContext c, DxfDimension dimension)
        {
            double tolerance = c.Session.Tolerance.EqualAngleRad;
            yield return "associative: " + (dimension.DimAssoc != null ? "yes" : "no");
            double oblique = 0.0;

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    // Counted from the UCS's X axis: one turned 30 is horizontal in a UCS turned 30, as AutoCAD 2021 lists it.
                    double turn = c.Session.Ucs.AngleToUcs(rotated.Rotation);
                    bool horizontal = Math.Abs(Math.IEEERemainder(turn, 2.0 * Math.PI)) <= tolerance;
                    bool vertical = Math.Abs(Math.IEEERemainder(turn - Math.PI / 2.0, 2.0 * Math.PI)) <= tolerance;
                    yield return "type: "
                        + (
                            horizontal ? "horizontal"
                            : vertical ? "vertical"
                            : "rotated"
                        );

                    if (!horizontal && !vertical)
                    {
                        yield return " rotation:" + Degrees(c, c.Database.Angdir ? -turn : turn).PadLeft(7);
                    }

                    yield return "1st extension  defining point: " + At(c, rotated.XLine1Point);
                    yield return "2nd extension  defining point: " + At(c, rotated.XLine2Point);
                    yield return "dimension line defining point: " + At(c, rotated.DimLinePoint);
                    oblique = rotated.Oblique;
                    break;
                case DxfAlignedDimension aligned:
                    yield return "type: aligned";
                    yield return "1st extension  defining point: " + At(c, aligned.XLine1Point);
                    yield return "2nd extension  defining point: " + At(c, aligned.XLine2Point);
                    yield return "dimension line defining point: " + At(c, aligned.DimLinePoint);
                    oblique = aligned.Oblique;
                    break;
                case DxfLineAngularDimension2 lines:
                    yield return "type: angular";
                    yield return "first line     defining point: " + At(c, lines.XLine1Start);
                    yield return "first line     defining point: " + At(c, lines.XLine1End);
                    yield return "second line    defining point: " + At(c, lines.XLine2Start);
                    yield return "second line    defining point: " + At(c, lines.XLine2End);
                    yield return "dimension arc defining point: " + At(c, lines.ArcPoint);
                    break;
                case DxfPoint3AngularDimension three:
                    yield return "type: arc";
                    yield return "1st extension defining point: " + At(c, three.XLine1Point);
                    yield return "2nd extension defining point: " + At(c, three.XLine2Point);
                    yield return "arc center    defining point: " + At(c, three.CenterPoint);
                    yield return "dimension arc defining point: " + At(c, three.ArcPoint);
                    break;
                case DxfArcDimension arc:
                    yield return "type: arc";
                    yield return "1st extension defining point: " + At(c, arc.XLine1Point);
                    yield return "2nd extension defining point: " + At(c, arc.XLine2Point);
                    yield return "arc center    defining point: " + At(c, arc.CenterPoint);
                    yield return "dimension arc defining point: " + At(c, arc.ArcPoint);
                    break;
                case DxfRadialDimensionLarge jogged:
                    yield return "type: jogged";
                    yield return "center defining point:          " + At(c, jogged.Center);
                    yield return "chord point defining point:     " + At(c, jogged.ChordPoint);
                    yield return "override center defining point: " + At(c, jogged.OverrideCenter);
                    yield return "jog point defining point:       " + At(c, jogged.JogPoint);
                    break;
                case DxfRadialDimension radial:
                    yield return "type: radial";
                    yield return "center defining point: " + At(c, radial.Center);
                    yield return "defining point:        " + At(c, radial.ChordPoint);
                    break;
                case DxfDiametricDimension diametric:
                    yield return "type: diameter";
                    yield return "       defining point: " + At(c, diametric.FarChordPoint);
                    yield return "defining point:        " + At(c, diametric.ChordPoint);
                    break;
                case DxfOrdinateDimension ordinate:
                    yield return "type: " + (ordinate.UsingXAxis ? "X" : "Y") + " ordinate";
                    yield return "feature      defining point: " + At(c, ordinate.DefiningPoint);
                    yield return "leader       defining point: " + At(c, ordinate.LeaderEndPoint);
                    yield return "feature UCS  defining point: " + At(c, ordinate.Origin);
                    break;
            }

            if (Math.Abs(Math.IEEERemainder(oblique, 2.0 * Math.PI)) > tolerance)
            {
                yield return "obliquing angle:"
                    + Degrees(c, c.Session.CountAngle(c.Session.Ucs.AngleToUcs(oblique))).PadLeft(7);
            }

            if (Math.Abs(Math.IEEERemainder(dimension.TextRotation, 2.0 * Math.PI)) > tolerance)
            {
                yield return "text angle:" + Degrees(c, c.Session.CountAngle(dimension.TextRotation)).PadLeft(7);
            }

            yield return (dimension.UsingDefaultTextPosition ? "default" : "user specified")
                + " text position: "
                + At(c, dimension.TextPosition);
            yield return string.IsNullOrEmpty(dimension.DimensionText)
                ? "default text"
                : "dimension text modifier: " + dimension.DimensionText;
            yield return "dimension style: \"" + dimension.DimensionStyleName + "\"";

            foreach (string line in ListedOverrides(c, dimension))
            {
                yield return line;
            }

            yield return "Annotative: " + (dimension.Annotative == DxfAnnotativeStates.True ? "Yes" : "No");
        }

        // The variables whose real values LIST writes as plain numbers, not as distances in the drawing's units.
        private static readonly HashSet<string> Scalars = new HashSet<string>(StringComparer.Ordinal)
        {
            "Dimscale",
            "Dimaltf",
            "Dimlfac",
            "Dimtvp",
            "Dimtfac",
        };

        private static readonly string[] ColourNames = { "red", "yellow", "green", "cyan", "blue", "magenta", "white" };

        /// <summary>
        /// The lines LIST writes of the overrides of a dimension's style, as AutoCAD 2021 writes them: "dimension style
        /// overrides:", then one line for each variable overridden, by name in alphabetical order, the name set in twelve places
        /// after a space: " DIMASZ      5.0000". Distances in the drawing's units, nought feet and nought inches after whole
        /// feet left out (5", 1', 1'-3 1/2"); DIMSCALE, DIMALTF, DIMLFAC, DIMTVP and DIMTFAC as numbers to $LUPREC places;
        /// DIMJOGANG in the drawing's angle units; colours as "1 (red)", "8", BYBLOCK or BYLAYER; flags On or Off; arrowheads
        /// by AutoCAD's names (Dot, ArchTick, ClosedFilled for none); linetypes and text styles by name; lineweights and whole
        /// numbers as numbers. None where the dimension overrides nothing.
        /// </summary>
        private static IEnumerable<string> ListedOverrides(CadCommandContext c, DxfDimension dimension)
        {
            var lines = new List<KeyValuePair<string, string>>();

            foreach (KeyValuePair<DxfDimVariable, object> pair in dimension.OverriddenVariables())
            {
                string name =
                    pair.Key.Name == "Dimfxlen" ? "DIMFXL"
                    : pair.Key.Name == "DimfxlenOn" ? "DIMFXLON"
                    : pair.Key.Name.ToUpperInvariant();
                lines.Add(new KeyValuePair<string, string>(name, Overridden(c, pair.Key, pair.Value)));
            }

            if (lines.Count == 0)
            {
                yield break;
            }

            lines.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            yield return "dimension style overrides:";

            foreach (KeyValuePair<string, string> line in lines)
            {
                yield return line.Value.Length == 0 ? " " + line.Key : " " + line.Key.PadRight(12) + line.Value;
            }
        }

        /// <summary>The value of an override as LIST writes it, by what the variable holds.</summary>
        private static string Overridden(CadCommandContext c, DxfDimVariable variable, object value)
        {
            DxfDatabase database = c.Database;

            switch (variable.Kind)
            {
                case DxfDimKind.Real:
                    return Scalars.Contains(variable.Name)
                        ? Capped(
                            ((double)value).ToString(
                                "F" + Math.Max(0, Math.Min(8, database.Luprec)).ToString(CultureInfo.InvariantCulture),
                                CultureInfo.InvariantCulture
                            ),
                            (double)value,
                            database.Luprec
                        )
                        : Distance(c, (double)value);
                case DxfDimKind.Angle:
                    return CadUnits.Angle((double)value, database.Aunits, database.Auprec);
                case DxfDimKind.Flag:
                    return (bool)value ? "On" : "Off";
                case DxfDimKind.Text:
                    return (string)value;
                case DxfDimKind.Colour:
                    int index = ((DxfColor)value).ColorIndex;
                    return index == 0 ? "BYBLOCK"
                        : index == 256 ? "BYLAYER"
                        : index >= 1 && index <= 7
                            ? index.ToString(CultureInfo.InvariantCulture) + " (" + ColourNames[index - 1] + ")"
                        : index.ToString(CultureInfo.InvariantCulture);
                case DxfDimKind.Weight:
                    return ((int)(DxfLineWeight)value).ToString(CultureInfo.InvariantCulture);
                case DxfDimKind.Letter:
                    return ((char)value).ToString();
                case DxfDimKind.Block:
                    return CadArrowheads.ListedName(value as DxfBlockTableRecord);
                case DxfDimKind.Linetype:
                    // A linetype of none, or of an object that is none, is BYBLOCK as AutoCAD lists it.
                    return (value as DxfSymbolTableRecord)?.Name ?? "BYBLOCK";
                case DxfDimKind.TextStyle:
                    return (value as DxfSymbolTableRecord)?.Name ?? string.Empty;
                default:
                    return ((int)value).ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// A distance of an override as LIST writes it, in the drawing's units ($LUNITS, $LUPREC); in engineering and
        /// architectural units nought feet left out, and nought inches after whole feet: 5", 1', -1 1/4", 1'-3 1/2", 0".
        /// </summary>
        private static string Distance(CadCommandContext c, double value)
        {
            int units = c.Database.Lunits;
            string text = CadUnits.Length(value, units, c.Database.Luprec);
            int mark = text.IndexOf("'-", StringComparison.Ordinal);

            if ((units != 3 && units != 4) || mark < 0 || !text.EndsWith("\"", StringComparison.Ordinal))
            {
                return units == 4 || units == 5 ? text : Capped(text, value, c.Database.Luprec);
            }

            string sign = text.StartsWith("-", StringComparison.Ordinal) ? "-" : string.Empty;
            string feet = text.Substring(sign.Length, mark - sign.Length);
            string inches = text.Substring(mark + 2, text.Length - mark - 3);
            bool noFeet = feet.TrimStart('0').Length == 0;
            bool noInches = inches.IndexOfAny("123456789".ToCharArray()) < 0;

            // A fraction of no whole inch is written alone: 1/16", not 0 1/16".
            string written =
                noFeet
                    ? sign + (inches.StartsWith("0 ", StringComparison.Ordinal) ? inches.Substring(2) : inches) + "\""
                : noInches ? sign + feet + "'"
                : text;
            return units == 4 ? written : Capped(written, value, c.Database.Luprec);
        }

        /// <summary>
        /// A number as AutoCAD 2021's LIST writes it: the text where it is twelve characters or fewer, else the number in
        /// scientific form with six places (five for a negative one, to keep to twelve) or the drawing's where that is fewer:
        /// 1 000.5 at 8 places is 1.000500E+03, minus 100.5 is -1.00500E+02, 1 000.5 at 4 places stays 1000.5000.
        /// </summary>
        private static string Capped(string text, double value, int luprec)
        {
            if (text.Length <= 12)
            {
                return text;
            }

            int places = Math.Max(0, Math.Min(Math.Min(8, luprec), value < 0.0 ? 5 : 6));
            string format = (places == 0 ? "0" : "0." + new string('0', places)) + "E+00";
            return (value < 0.0 ? "-" : string.Empty) + Math.Abs(value).ToString(format, CultureInfo.InvariantCulture);
        }

        /// <summary>A point as LIST writes one: "X= 100.0000  Y=   0.0000  Z=   0.0000".</summary>
        private static string At(CadCommandContext c, GeoPoint3 world)
        {
            GeoPoint3 p = c.Session.Ucs.IsWorld ? world : c.Session.Ucs.ToUcs(world);
            return "X=" + Length(p.X).PadLeft(9) + "  Y=" + Length(p.Y).PadLeft(9) + "  Z=" + Length(p.Z).PadLeft(9);
        }

        /// <summary>An angle in degrees from 0 to 360, to the places of the drawing's $AUPREC: 45 at 0, as AutoCAD's template has it, 45.00 at 2.</summary>
        private static string Degrees(CadCommandContext c, double radians)
        {
            string format = "F" + Math.Max(0, Math.Min(8, c.Database.Auprec)).ToString(CultureInfo.InvariantCulture);
            double degrees = radians * 180.0 / Math.PI % 360.0;

            // Nought added makes -0 nought; a turn that rounds to 360 is written as nought, as AutoCAD writes it.
            degrees = (degrees < 0.0 ? degrees + 360.0 : degrees) + 0.0;
            string text = degrees.ToString(format, CultureInfo.InvariantCulture);
            return text == 360.0.ToString(format, CultureInfo.InvariantCulture)
                ? 0.0.ToString(format, CultureInfo.InvariantCulture)
                : text;
        }

        /// <summary>
        /// The lines LIST writes of a hatch, as AutoCAD 2021 writes them: pattern name (or GRADIENT / SOLID / U), annotative
        /// state, scale/spacing/angle or gradient angle/centring, associativity, filled area, and OCS origin.
        /// </summary>
        private static IEnumerable<string> ListedHatch(CadCommandContext c, DxfHatch hatch)
        {
            const string pad = "                 ";
            string patternName =
                hatch.IsGradient ? "GRADIENT"
                : hatch.IsSolidFill ? "SOLID"
                : hatch.PatternType == DxfHatchPatternType.UserDefined ? "U"
                : hatch.PatternName;
            yield return pad + "Hatch pattern " + patternName;

            bool annotative = hatch.Annotative == DxfAnnotativeStates.True;

            if (!hatch.IsSolidFill || hatch.IsGradient || annotative)
            {
                yield return pad + "Annotative: " + (annotative ? "Yes" : "No");

                if (annotative)
                {
                    foreach (var scale in hatch.GetContexts())
                    {
                        yield return pad + "Annotative scale:  " + scale.Name;
                    }
                }
            }

            if (hatch.IsGradient)
            {
                yield return pad + "Gradient Angle " + Degrees(c, hatch.GradientAngle).PadLeft(6);
                yield return pad + (hatch.GradientShift == 0.0f ? "Gradient Centered" : "Gradient Not Centered");
            }
            else if (!hatch.IsSolidFill)
            {
                if (hatch.PatternType == DxfHatchPatternType.UserDefined)
                {
                    yield return pad + "Hatch spacing for user pattern " + Length(hatch.PatternSpace).PadLeft(9);
                }
                else
                {
                    yield return pad + "Hatch scale " + Length(hatch.PatternScale).PadLeft(9);
                }

                yield return pad + "Hatch angle " + Degrees(c, hatch.PatternAngle).PadLeft(6);
            }

            yield return pad + (hatch.Associative ? "Associative" : "Not associative");

            if (hatch.NumberOfLoops > 0)
            {
                double? area = null;

                try
                {
                    area = hatch.Area;
                }
                catch (InvalidOperationException)
                {
                    // A hatch with an invalid edge has no area to report.
                }

                if (area.HasValue)
                {
                    yield return pad + "Area      " + Length(area.Value);
                }
            }

            GeoPoint2 origin = CadHatchOrigin.Of(hatch, c.Document);
            yield return pad
                + "Origin    X="
                + Length(origin.X).PadLeft(9)
                + "  Y="
                + Length(origin.Y).PadLeft(9)
                + "  Z="
                + Length(hatch.Elevation).PadLeft(9);
        }

        /// <summary>
        /// Measures a hatch's filled area and the perimeter of the loops active under its island style (Normal: all loops,
        /// Outer: depth 0 and 1, Ignore: depth 0 only), as AutoCAD 2021's AREA reports them.
        /// </summary>
        private static bool TryMeasureHatch(DxfHatch hatch, out double area, out double perimeter)
        {
            area = 0.0;
            perimeter = 0.0;
            int count = hatch.NumberOfLoops;

            if (count == 0)
            {
                return false;
            }

            try
            {
                area = hatch.Area;
            }
            catch (InvalidOperationException)
            {
                return false;
            }

            var loops = new DxfHatchLoop[count];
            var lengths = new double[count];

            for (int i = 0; i < count; i++)
            {
                try
                {
                    loops[i] = hatch.GetLoopAt(i);
                }
                catch (InvalidOperationException)
                {
                    return false;
                }

                lengths[i] = HatchLoopLength(loops[i]);
            }

            if (hatch.HatchStyle == DxfHatchStyle.Normal || count == 1)
            {
                for (int i = 0; i < count; i++)
                {
                    perimeter += lengths[i];
                }

                return true;
            }

            GeoPlane3 plane = hatch.GetPlane();
            var outlines = new List<GeoPoint2>[count];

            for (int i = 0; i < count; i++)
            {
                outlines[i] = HatchLoopOutline2d(loops[i], plane);
            }

            int maxDepth = hatch.HatchStyle == DxfHatchStyle.Ignore ? 0 : 1;

            for (int i = 0; i < count; i++)
            {
                int depth = 0;

                for (int j = 0; j < count; j++)
                {
                    if (j != i && HatchOutlineWithin(outlines[i], outlines[j]))
                    {
                        depth++;
                    }
                }

                if (depth <= maxDepth)
                {
                    perimeter += lengths[i];
                }
            }

            return true;
        }

        private static double HatchLoopLength(DxfHatchLoop loop)
        {
            if (loop.IsPolyline)
            {
                return loop.Polyline is GeoPolygonArc3 polygon ? polygon.Length
                    : loop.Polyline is GeoPolylineArc3 polyline ? polyline.Length
                    : 0.0;
            }

            double total = 0.0;

            foreach (object curve in loop.Curves)
            {
                switch (curve)
                {
                    case GeoLine3 line:
                        total += line.Length;
                        break;
                    case GeoArc3 arc:
                        total += arc.Length;
                        break;
                    case GeoCircle3 circle:
                        total += circle.Length;
                        break;
                    case GeoEllipse3 ellipse:
                        total += ellipse.Length;
                        break;
                    case GeoSpline3 spline:
                        total += spline.Length;
                        break;
                    case GeoEdge3 edge:
                        total += edge.Length;
                        break;
                }
            }

            return total;
        }

        private static List<GeoPoint2> HatchLoopOutline2d(DxfHatchLoop loop, GeoPlane3 plane)
        {
            var points = new List<GeoPoint2>();
            plane.GetAxes(out GeoVector3 xAxis, out GeoVector3 yAxis);

            void Add(GeoPoint3 world)
            {
                GeoVector3 v = world - plane.Origin;
                points.Add(new GeoPoint2(v.DotProduct(xAxis), v.DotProduct(yAxis)));
            }

            void AddEdge(GeoEdge3 edge)
            {
                if (edge.IsArc)
                {
                    GeoArc3 arc = edge.ToArc();
                    int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(arc.SweptAngle) / (Math.PI / 18.0)));

                    for (int s = 0; s < steps; s++)
                    {
                        Add(arc.GetPointAtParameter((double)s / steps));
                    }
                }
                else
                {
                    Add(edge.StartPoint);
                }
            }

            if (loop.IsPolyline)
            {
                if (loop.Polyline is GeoPolygonArc3 polygon)
                {
                    for (int i = 0; i < polygon.EdgeCount; i++)
                    {
                        AddEdge(polygon.GetEdgeAt(i));
                    }
                }
                else if (loop.Polyline is GeoPolylineArc3 polyline)
                {
                    foreach (GeoPoint3 vertex in polyline.Vertices)
                    {
                        Add(vertex);
                    }
                }

                return points;
            }

            foreach (object curve in loop.Curves)
            {
                switch (curve)
                {
                    case GeoLine3 line:
                        Add(line.StartPoint);
                        break;
                    case GeoEdge3 edge:
                        AddEdge(edge);
                        break;
                    case GeoArc3 arc:
                    {
                        int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(arc.SweptAngle) / (Math.PI / 18.0)));

                        for (int s = 0; s < steps; s++)
                        {
                            Add(arc.GetPointAtParameter((double)s / steps));
                        }

                        break;
                    }

                    case GeoCircle3 circle:
                        for (int s = 0; s < 36; s++)
                        {
                            Add(circle.GetPointAtParameter(s / 36.0));
                        }

                        break;
                    case GeoEllipse3 ellipse:
                        for (int s = 0; s < 36; s++)
                        {
                            Add(ellipse.GetPointAtAngle(2.0 * Math.PI * s / 36.0));
                        }

                        break;
                    case GeoSpline3 spline:
                        for (int s = 0; s < 36; s++)
                        {
                            Add(spline.GetPointAtParameter(s / 36.0));
                        }

                        break;
                }
            }

            return points;
        }

        private static bool HatchOutlineWithin(IReadOnlyList<GeoPoint2> inner, IReadOnlyList<GeoPoint2> outer)
        {
            if (inner.Count < 3 || outer.Count < 3)
            {
                return false;
            }

            int inside = 0;
            int outside = 0;

            for (int i = 0; i < inner.Count; i++)
            {
                GeoPoint2 a = inner[i];
                GeoPoint2 b = inner[(i + 1) % inner.Count];
                GeoPoint2 mid = new GeoPoint2((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);

                if (CadBoundaryFinder.Inside(outer, a))
                {
                    inside++;
                }
                else
                {
                    outside++;
                }

                if (CadBoundaryFinder.Inside(outer, mid))
                {
                    inside++;
                }
                else
                {
                    outside++;
                }
            }

            return inside > outside;
        }
    }
}
