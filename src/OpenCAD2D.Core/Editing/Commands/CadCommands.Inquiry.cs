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

            GeoPoint3 a3 = InputPoint3(c);
            GeoPoint2 a = P2(a3);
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
                c.Write("Distance = " + c.FormatLength(total.Value));
                yield break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            // AutoCAD 2021 leaves LASTPOINT on the first point after a two-point DIST (and MEASUREGEOM Distance).
            GeoPoint3 b3 = InputPoint3(c);
            c.Session.SetLastPoint(a3);

            // The distance, the angles and the deltas are along the axes of the UCS and in space, as AutoCAD reports them: from
            // (0, 0, 0) to (300, 400, 1200) the distance is 1300, with 1200 of Delta Z, at 67 degrees from the XY plane.
            CadUcs ucs = c.Session.Ucs;
            GeoVector3 world = b3 - a3;
            var d = new GeoVector3(
                world.DotProduct(ucs.XAxis),
                world.DotProduct(ucs.YAxis),
                world.DotProduct(ucs.ZAxis)
            );
            double plan = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            c.Remember(DistanceKey, d.Length);
            c.Write(
                "Distance = "
                    + c.FormatLength(d.Length)
                    + ",  Angle in XY Plane = "
                    + c.FormatAngle(c.Session.CountAngle(Math.Atan2(d.Y, d.X)))
                    + ",  Angle from XY Plane = "
                    + c.FormatAngle(c.Session.CountAngle(Math.Atan2(d.Z, plan)))
            );
            c.Write(
                "Delta X = "
                    + c.FormatLength(d.X)
                    + ",  Delta Y = "
                    + c.FormatLength(d.Y)
                    + ",   Delta Z = "
                    + c.FormatLength(d.Z)
            );
        }

        private static IEnumerable<CadPrompt> Id(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint("Specify point").SnappingFrom(c.Session.LastPoint);

            if (c.Input.IsPoint)
            {
                // In the coordinates of the UCS, as AutoCAD's ID.
                GeoPoint3 at = c.Session.Ucs.ToUcs(InputPoint3(c));
                c.Write(
                    " X = "
                        + c.FormatLength(at.X)
                        + "     Y = "
                        + c.FormatLength(at.Y)
                        + "     Z = "
                        + c.FormatLength(at.Z)
                );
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
                foreach (CadPrompt prompt in AreaOf(c, null, null, null))
                {
                    yield return prompt;
                }

                yield break;
            }

            double sum = 0.0;
            bool anyMeasured = false;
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
                    if (anyMeasured)
                    {
                        c.Write("Total area = " + c.FormatArea(sum));
                    }

                    yield break;
                }

                foreach (
                    CadPrompt prompt in AreaOf(
                        c,
                        adding ? "ADD" : "SUBTRACT",
                        area =>
                        {
                            anyMeasured = true;
                            sum += adding ? area : -area;
                            c.Write("Total area = " + c.FormatArea(sum));
                            c.Remember(AreaKey, sum);
                        },
                        () => c.Write("Total area = " + c.FormatArea(sum))
                    )
                )
                {
                    yield return prompt;
                }
            }
        }

        /// <summary>
        /// Measures from the answer given to "Specify first corner point": the points that follow it, or with Object the object
        /// picked; in a mode of AREA (ADD, SUBTRACT) its prompts say so, objects are picked until Enter, and each area is handed on.
        /// </summary>
        private static IEnumerable<CadPrompt> AreaOf(
            CadCommandContext c,
            string mode,
            Action<double> measured,
            Action totalAgain
        )
        {
            string before = mode == null ? string.Empty : "(" + mode + " mode) ";
            bool selecting = c.Input.Is("Object");
            string lastLine = null;

            while (selecting)
            {
                yield return CadPrompt.ForEntity(before + "Select objects");

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    // Enter, after an object of an ADD or SUBTRACT run, says the last area and the total once more, as AutoCAD does.
                    if (lastLine != null)
                    {
                        c.Write(lastLine);
                        totalAgain();
                    }

                    yield break;
                }

                DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                if (
                    !TryMeasureObjectArea(
                        picked,
                        out double area,
                        out double perimeter,
                        out string around,
                        out bool isRegion
                    )
                )
                {
                    c.Write("Selected object does not have an area");
                    continue;
                }

                lastLine = isRegion
                    ? "Area = "
                        + c.FormatArea(area)
                        + ", Trimmed area = "
                        + c.FormatLength(0.0)
                        + " , Perimeter = "
                        + c.FormatLength(perimeter)
                    : "Area = " + c.FormatArea(area) + ", " + around + " = " + c.FormatLength(perimeter);
                c.Write(lastLine);

                KeepArea(c, area, perimeter);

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
            c.Write("Area = " + c.FormatArea(pathArea) + ", Perimeter = " + c.FormatLength(pathPerimeter));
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
            var zValues = new List<double> { c.Session.LastPointZ };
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
                        .ForPoint(CadTexts.Join("Specify endpoint of arc", " ", HoldCtrl), last, arcKeywords)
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
                        c.Write("Distance = " + c.FormatLength(distance));
                    }

                    continue;
                }

                if (c.Input.Is("Line"))
                {
                    arcs = false;
                    bulges[bulges.Count - 1] = 0.0;

                    if (forDistance && segments >= 1)
                    {
                        c.Write("Distance = " + c.FormatLength(distance));
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    if (segments == 0)
                    {
                        c.Write("All segments already undone.");

                        if (!forDistance)
                        {
                            c.Write("Command has been completely undone.");
                        }

                        continue;
                    }

                    points.RemoveAt(points.Count - 1);
                    bulges.RemoveAt(bulges.Count - 1);
                    zValues.RemoveAt(zValues.Count - 1);
                    tangents.RemoveAt(tangents.Count - 1);
                    bulges[bulges.Count - 1] = 0.0;

                    if (forDistance)
                    {
                        // AutoCAD 2021 keeps LASTPOINT on the last picked point after DIST Multiple Undo.
                        distance = Math.Max(0.0, distance - lengths[lengths.Count - 1]);
                        lengths.RemoveAt(lengths.Count - 1);
                        totalDistance.Value = distance;
                        c.Write("Distance = " + c.FormatLength(distance));
                    }
                    else
                    {
                        c.Session.SetLastPoint(P3(points[points.Count - 1], zValues[zValues.Count - 1]));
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
                double nextZ = fromLength ? zValues[zValues.Count - 1] : c.Session.LastPointZ;
                bulges[bulges.Count - 1] = bulge;
                points.Add(next);
                bulges.Add(0.0);
                zValues.Add(nextZ);
                tangents.Add(span.Length > c.Session.Tolerance.EqualPoint ? LeavingTangent(span, arcs, sweep) : along);

                if (fromLength)
                {
                    c.Session.SetLastPoint(P3(next, nextZ));
                }

                if (forDistance)
                {
                    lengths.Add(segLen);
                    distance += segLen;
                    totalDistance.Value = distance;
                    c.Write("Distance = " + c.FormatLength(distance));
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
        private static bool TryMeasureObjectArea(DxfEntity entity, out double area) =>
            TryMeasureObjectArea(entity, out area, out _, out _, out _);

        /// <summary>Measures the area, perimeter/length and label of a single area-bearing entity (region, hatch or curve).</summary>
        private static bool TryMeasureObjectArea(
            DxfEntity entity,
            out double area,
            out double perimeter,
            out string around,
            out bool isRegion
        )
        {
            if (entity is DxfUnknownEntity region && region.GetRegionShape() is DxfRegionShape shape)
            {
                area = shape.Area;
                perimeter = shape.Perimeter;
                around = "Perimeter";
                isRegion = true;
                return true;
            }

            if (entity is DxfHatch hatch && TryMeasureHatch(hatch, out double hatchArea, out double hatchPerimeter))
            {
                area = hatchArea;
                perimeter = hatchPerimeter;
                around = "Perimeter";
                isRegion = false;
                return true;
            }

            // A flat helix has the area of its spline, closed by the chord (AutoCAD 2021: 4080.55 for one from radius 30 to
            // 10 in 3 turns); a raised one has none.
            if (entity is DxfHelix helix)
            {
                entity = CadHelix.IsFlat(helix) && CadHelix.Ends(helix).Count > 0 ? helix.Spline : null;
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
                perimeter = curve.GetDistanceAtParameter(curve.EndParam);
                around =
                    curve is DxfCircle ? "Circumference"
                    : curve.Closed ? "Perimeter"
                    : "Length";
                isRegion = false;
                return true;
            }

            area = 0.0;
            perimeter = 0.0;
            around = null;
            isRegion = false;
            return false;
        }

        /// <summary>DBLIST: lists every entity in the drawing, Model space first then each paper-space layout, as AutoCAD 2021 does.</summary>
        private static IEnumerable<CadPrompt> DbList(CadCommandContext c)
        {
            foreach (CadSpace space in c.Document.Spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    if (!string.IsNullOrEmpty(entity.Handle) && !CadTextBorders.IsBorder(entity))
                    {
                        WriteListedEntity(c, entity, entity.Handle, space);
                    }
                }
            }

            yield break;
        }

        private static int WriteListedEntity(CadCommandContext c, DxfEntity entity, string handle, CadSpace space)
        {
            if (CadObjectOverrules.Current is not { } overrules)
            {
                return ListedLines(c, entity, handle, space);
            }

            int own = 0;
            overrules.List(c.Document, entity, () => own += ListedLines(c, entity, handle, space));
            return own;
        }

        private static int ListedLines(CadCommandContext c, DxfEntity entity, string handle, CadSpace space)
        {
            int written = 0;
            DxfBlockReference arrayRef = entity as DxfBlockReference;
            CadArrays.Record arrayRecord = arrayRef == null ? null : CadArrays.Find(c.Database, arrayRef);
            CadAssocArray assocArray = arrayRecord == null ? null : CadArrays.ReadArray(c.Document, arrayRecord, out _);
            string kind = assocArray != null ? "ARRAY" : ListedKind(entity);

            foreach (
                string headerLine in ListedHeader(
                    kind,
                    entity.Layer,
                    space,
                    entity.Color,
                    entity.Linetype,
                    handle,
                    entity is DxfViewport ? "2D Wireframe" : null
                )
            )
            {
                c.Write(headerLine);
                written++;
            }

            IEnumerable<string> body =
                assocArray != null ? ListedArray(c, arrayRef, assocArray) : Listed(c, entity, handle, space);

            foreach (string line in body)
            {
                c.Write(line);
                written++;
            }

            return written;
        }

        /// <summary>LIST: each object selected as AutoCAD lists it, its kind, layer, space and handle, then its shape.</summary>
        private static IEnumerable<CadPrompt> ListObjects(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectFirst(CadPrompt.ForSelection()))
            {
                yield return prompt;
            }

            c.ClearsSelection = true;
            int written = 0;

            foreach (string handle in c.Input.Handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                CadSpace space = c.Document.FindSpace(handle);
                written += WriteListedEntity(c, entity, handle, space);
            }

            // A listing longer than a screen is read in the text window, as AutoCAD shows LIST's; a session with no window
            // has nowhere to open it and writes the lines alone.
            if (written > ListedScreen)
            {
                c.Session.Request("TEXTSCR", c.Document);
            }
        }

        /// <summary>The lines of a listing past which LIST opens the text window: a line object lists in 8, so three of them.</summary>
        private const int ListedScreen = 20;

        /// <summary>
        /// Writes the header lines AutoCAD 2021 writes for an object or sub-entity (VERTEX, ATTRIBUTE, END SEQUENCE):
        /// kind and layer, space, layout when in Paper space, Color and Linetype when either is not BYLAYER, optional
        /// Visual Style (VIEWPORT), and handle.
        /// </summary>
        private static IEnumerable<string> ListedHeader(
            string kind,
            string layer,
            CadSpace space,
            DxfColor color,
            string linetype,
            string handle,
            string visualStyle = null
        )
        {
            bool isModel = space == null || space.IsModel;
            yield return new string(' ', 18) + kind.PadRight(8) + "  Layer: \"" + (layer ?? "0") + "\"";
            yield return new string(' ', 28) + "Space: " + (isModel ? "Model space" : "Paper space");

            if (!isModel && !string.IsNullOrEmpty(space.Name))
            {
                yield return new string(' ', 27) + "Layout: " + space.Name;
            }

            if ((color != null && !color.IsByLayer) || !IsByLayerLinetype(linetype))
            {
                yield return new string(' ', 19)
                    + "Color: "
                    + ListedColor(color ?? DxfColor.FromColorIndex(DxfColorMethod.ByLayer, 256))
                    + "    Linetype: \""
                    + ListedLinetype(linetype)
                    + "\"";
            }

            if (visualStyle != null)
            {
                yield return new string(' ', 28) + "Visual Style: " + visualStyle;
            }

            if (!string.IsNullOrEmpty(handle))
            {
                yield return new string(' ', 19) + "Handle = " + handle.ToLowerInvariant();
            }
        }

        private static bool IsByLayerLinetype(string linetype) =>
            string.IsNullOrEmpty(linetype) || string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase);

        private static string ListedLinetype(string linetype) =>
            IsByLayerLinetype(linetype) ? "BYLAYER"
            : string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase) ? "BYBLOCK"
            : linetype;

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

        /// <summary>The lines LIST writes of an object's shape: AutoCAD 2021's format for each supported entity kind, with Properties fallback for any remaining kinds.</summary>
        private static IEnumerable<string> Listed(CadCommandContext c, DxfEntity entity, string handle, CadSpace space)
        {
            switch (entity)
            {
                case DxfLine line:
                    foreach (string l in ListedLine(c, line))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfCircle circle:
                    yield return "            center point, " + At(c, circle.Center);
                    yield return "            radius " + c.FormatLength(circle.Radius).PadLeft(9);
                    yield return "     circumference " + c.FormatLength(circle.Circumference).PadLeft(9);
                    yield return "              area " + c.FormatArea(circle.Area, CadCommandContext.AreaStyle.Circle);
                    yield break;
                case DxfArc arc:
                    yield return "            center point, " + At(c, arc.Center);
                    yield return "            radius " + c.FormatLength(arc.Radius).PadLeft(9);
                    yield return "             start angle "
                        + c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(arc.StartAngle))).PadLeft(6);
                    yield return "               end angle "
                        + c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(arc.EndAngle))).PadLeft(6);
                    yield return "            length " + c.FormatLength(arc.Length).PadLeft(9);
                    yield break;
                case DxfPolyline polyline:
                    foreach (string l in ListedLwPolyline(c, polyline))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfPolyline2d poly2d:
                    foreach (string l in ListedPolyline2d(c, poly2d, space))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfSpline spline when RunsOverAKnotSpan(spline):
                    foreach (string l in ListedSpline(c, spline))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfDBText text:
                    foreach (string l in ListedTextBody(c, text))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfMText mtext:
                    foreach (string l in ListedMText(c, mtext))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfBlockReference reference:
                    foreach (string l in ListedBlockReference(c, reference, space))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfViewport viewport:
                    foreach (string l in ListedViewport(c, viewport))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfRay ray:
                    foreach (string l in ListedRayOrXline(c, ray.BasePoint, ray.UnitDir))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfXline xline:
                    foreach (string l in ListedRayOrXline(c, xline.BasePoint, xline.UnitDir))
                    {
                        yield return l;
                    }

                    yield break;
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    foreach (string line in ListedRegion(c, region))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfUnknownEntity body when CadSolids.Is(body):
                    foreach (string line in ListedSolid(c, body))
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
                case DxfTolerance tolerance:
                    foreach (string line in ListedTolerance(c, tolerance))
                    {
                        yield return line;
                    }

                    yield break;
                // A wipeout is an image to the library, so it is asked first.
                case DxfWipeout wipeout:
                    foreach (string line in ListedBoundary(c, wipeout))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfRasterImage image:
                    foreach (string line in ListedImage(c, image))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfLeader leader:
                    foreach (string line in ListedLeader(c, leader))
                    {
                        yield return line;
                    }

                    yield break;
                case DxfMLeader mleader:
                    foreach (string line in ListedMLeader(c, mleader))
                    {
                        yield return line;
                    }

                    yield break;
            }

            foreach (
                CadPropertyGroup group in CadProperties
                    .Describe(c.Document, space, new[] { handle }, null, c.Session.Ucs)
                    .Groups
            )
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

        private static IEnumerable<string> ListedLine(CadCommandContext c, DxfLine line)
        {
            Tolerance tol = c.Session.Tolerance;
            GeoPoint3 startUcs = ToUcs(c, line.StartPoint);
            GeoPoint3 endUcs = ToUcs(c, line.EndPoint);
            GeoVector3 d = endUcs - startUcs;
            double xyLen = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            double len3d = d.Length;

            yield return "              from point, " + At(c, line.StartPoint);
            yield return "                to point, " + At(c, line.EndPoint);

            if (Math.Abs(d.Z) > tol.EqualPoint)
            {
                string ucsLine = "          In Current UCS, Length = " + c.FormatLength(xyLen).PadLeft(8);

                if (xyLen > tol.EqualPoint)
                {
                    ucsLine +=
                        ",  Angle in XY Plane = "
                        + c.FormatAngle(c.Session.CountAngle(Math.Atan2(d.Y, d.X))).PadLeft(6);
                }

                yield return ucsLine;
                yield return "                  3D Length  = "
                    + c.FormatLength(len3d).PadLeft(8)
                    + ",  Angle from XY Plane = "
                    + c.FormatAngle(c.Session.CountAngle(Math.Atan2(d.Z, xyLen))).PadLeft(6);
            }
            else
            {
                yield return "          Length = "
                    + c.FormatLength(len3d).PadLeft(8)
                    + ",  Angle in XY Plane = "
                    + c.FormatAngle(c.Session.CountAngle(Math.Atan2(d.Y, d.X))).PadLeft(6);
            }

            yield return "                  Delta X ="
                + c.FormatLength(d.X).PadLeft(9)
                + ", Delta Y ="
                + c.FormatLength(d.Y).PadLeft(10)
                + ", Delta Z ="
                + c.FormatLength(d.Z).PadLeft(9);
        }

        private static IEnumerable<string> ListedLwPolyline(CadCommandContext c, DxfPolyline polyline)
        {
            Tolerance tol = c.Session.Tolerance;
            int count = polyline.NumberOfVertices;
            bool constantWidth = true;
            double firstWidth = count > 0 ? polyline.GetStartWidthAt(0) : polyline.ConstantWidth;

            for (int i = 0; i < count; i++)
            {
                if (
                    Math.Abs(polyline.GetStartWidthAt(i) - firstWidth) > tol.EqualPoint
                    || Math.Abs(polyline.GetEndWidthAt(i) - firstWidth) > tol.EqualPoint
                )
                {
                    constantWidth = false;
                    break;
                }
            }

            yield return polyline.Closed ? "            Closed" : "              Open";

            if (constantWidth)
            {
                yield return "    Constant width " + c.FormatLength(firstWidth).PadLeft(9);
            }

            yield return "              area   " + c.FormatArea(polyline.Area, CadCommandContext.AreaStyle.Full);
            yield return (polyline.Closed ? "         perimeter   " : "            length   ")
                + c.FormatLength(polyline.Length);
            yield return string.Empty;

            for (int i = 0; i < count; i++)
            {
                GeoPoint3 pt = polyline.GetPoint3dAt(i);
                yield return "          at point  " + At(c, pt);

                if (!constantWidth && (polyline.Closed || i < count - 1))
                {
                    yield return "    starting width " + c.FormatLength(polyline.GetStartWidthAt(i)).PadLeft(9);
                    yield return "      ending width " + c.FormatLength(polyline.GetEndWidthAt(i)).PadLeft(9);
                }

                double bulge = polyline.GetBulgeAt(i);

                if (Math.Abs(bulge) > tol.EqualVector)
                {
                    yield return "             bulge " + c.FormatLength(bulge).PadLeft(9);

                    if (i + 1 < count || polyline.Closed)
                    {
                        GeoPoint3 next = polyline.GetPoint3dAt((i + 1) % count);

                        foreach (string arcLine in ListedBulgeArc(c, pt, next, bulge, true))
                        {
                            yield return arcLine;
                        }
                    }
                }
            }
        }

        private static IEnumerable<string> ListedPolyline2d(CadCommandContext c, DxfPolyline2d poly2d, CadSpace space)
        {
            Tolerance tol = c.Session.Tolerance;
            bool isSpline =
                poly2d.PolyType == DxfPoly2dType.QuadSplinePoly || poly2d.PolyType == DxfPoly2dType.CubicSplinePoly;
            yield return (poly2d.Closed ? "            Closed" : "              Open")
                + (isSpline ? " spline" : string.Empty);

            if (
                Math.Abs(poly2d.DefaultStartWidth) > tol.EqualPoint
                || Math.Abs(poly2d.DefaultEndWidth) > tol.EqualPoint
            )
            {
                yield return "    starting width " + c.FormatLength(poly2d.DefaultStartWidth).PadLeft(9);
                yield return "      ending width " + c.FormatLength(poly2d.DefaultEndWidth).PadLeft(9);
            }

            yield return "              area   " + c.FormatArea(poly2d.Area, CadCommandContext.AreaStyle.Full);
            yield return (poly2d.Closed ? "         perimeter   " : "            length   ")
                + c.FormatLength(poly2d.Length);

            var vertices = new List<DxfVertex2d>();

            foreach (DxfVertex2d v in poly2d)
            {
                vertices.Add(v);
            }
            var drawnIndexByRaw = new Dictionary<int, int>(vertices.Count);
            var drawn = new List<DxfVertex2d>(vertices.Count);

            for (int i = 0; i < vertices.Count; i++)
            {
                if (!(isSpline && vertices[i].VertexType == DxfVertex2dType.SplineControlVertex))
                {
                    drawnIndexByRaw.Add(i, drawn.Count);
                    drawn.Add(vertices[i]);
                }
            }

            bool anyWidth =
                Math.Abs(poly2d.DefaultStartWidth) > tol.EqualPoint
                || Math.Abs(poly2d.DefaultEndWidth) > tol.EqualPoint
                || vertices.Exists(v =>
                    Math.Abs(v.StartWidth) > tol.EqualPoint || Math.Abs(v.EndWidth) > tol.EqualPoint
                );

            for (int i = 0; i < vertices.Count; i++)
            {
                DxfVertex2d vertex = vertices[i];
                yield return string.Empty;

                foreach (
                    string headerLine in ListedHeader(
                        "VERTEX",
                        vertex.Layer ?? poly2d.Layer,
                        space,
                        vertex.Color,
                        vertex.Linetype,
                        vertex.Handle
                    )
                )
                {
                    yield return headerLine;
                }

                yield return "                at point, " + At(c, vertex.Position);

                if (anyWidth)
                {
                    yield return "    starting width " + c.FormatLength(vertex.StartWidth).PadLeft(9);
                    yield return "      ending width " + c.FormatLength(vertex.EndWidth).PadLeft(9);
                }

                if (vertex.VertexType == DxfVertex2dType.SplineControlVertex)
                {
                    yield return "                   (Spline control point)";
                }
                else if (vertex.VertexType == DxfVertex2dType.SplineFitVertex)
                {
                    yield return "                   (Inserted by spline fitting)";
                }
                else if (vertex.VertexType == DxfVertex2dType.CurveFitVertex)
                {
                    yield return "                   (Inserted by curve fitting)";
                }

                if (drawnIndexByRaw.TryGetValue(i, out int drawnIndex) && Math.Abs(vertex.Bulge) > tol.EqualVector)
                {
                    yield return "             bulge " + c.FormatLength(vertex.Bulge).PadLeft(9);

                    if (drawnIndex + 1 < drawn.Count || poly2d.Closed)
                    {
                        GeoPoint3 next = drawn[(drawnIndex + 1) % drawn.Count].Position;

                        foreach (string arcLine in ListedBulgeArc(c, vertex.Position, next, vertex.Bulge, false))
                        {
                            yield return arcLine;
                        }
                    }
                }

                if (vertex.TangentUsed)
                {
                    string tangentText = c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(vertex.Tangent)));
                    yield return "  Curve direction: " + tangentText.PadLeft(6);
                }
            }

            foreach (string seqLine in ListedEndSequence(c, poly2d, space))
            {
                yield return seqLine;
            }
        }

        private static IEnumerable<string> ListedBulgeArc(
            CadCommandContext c,
            GeoPoint3 startPt,
            GeoPoint3 endPt,
            double bulge,
            bool lwStyle
        )
        {
            if (
                !DisplayItem2.TryBulgeArc(
                    startPt.X,
                    startPt.Y,
                    endPt.X,
                    endPt.Y,
                    bulge,
                    out double cx,
                    out double cy,
                    out double radius,
                    out double startAngle,
                    out double sweep
                )
            )
            {
                yield break;
            }

            var center = new GeoPoint3(cx, cy, startPt.Z);
            string startText = c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(startAngle)));
            string endText = c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(startAngle + sweep)));
            yield return (lwStyle ? "            center  " : "            center ") + At(c, center);
            yield return "            radius " + c.FormatLength(radius).PadLeft(9);
            yield return "       start angle " + startText.PadLeft(lwStyle ? 9 : 8);
            yield return "         end angle " + endText.PadLeft(lwStyle ? 9 : 7);
        }

        private static IEnumerable<string> ListedEndSequence(CadCommandContext c, DxfEntity owner, CadSpace space)
        {
            string layer = owner.Layer;
            DxfColor color = owner.Color;
            string linetype = owner.Linetype;
            string seqHandle = null;
            DxfItem item = owner.Item;

            if (item != null && c.Database.File != null)
            {
                int records = c.Database.File.RecordCount(item);

                if (records > 1)
                {
                    DxfItem last = c.Database.File.FollowerOf(item, records - 1);

                    if (last != null && last.Type == "SEQEND")
                    {
                        seqHandle = last.Handle;
                        layer = last.Layer ?? layer;
                        linetype = last.Linetype ?? linetype;
                        color = ItemColor(last, color);
                    }
                }
            }

            yield return string.Empty;

            foreach (string headerLine in ListedHeader("END SEQUENCE", layer, space, color, linetype, seqHandle))
            {
                yield return headerLine;
            }
        }

        private static DxfColor ItemColor(DxfItem item, DxfColor fallback)
        {
            if (item.TrueColour.HasValue)
            {
                int rgb = item.TrueColour.Value;
                return DxfColor.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
            }

            if (item.Colour.HasValue)
            {
                int idx = Math.Abs(item.Colour.Value);
                return idx == 0 ? DxfColor.FromColorIndex(DxfColorMethod.ByBlock, 0)
                    : idx == 256 ? DxfColor.FromColorIndex(DxfColorMethod.ByLayer, 256)
                    : DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)idx);
            }

            return fallback;
        }

        private static bool IsSplinePlanar(DxfSpline spline, Tolerance tolerance)
        {
            if (spline.IsPlanar)
            {
                return true;
            }

            int n = spline.NumControlPoints;

            if (n <= 3)
            {
                return true;
            }

            GeoPoint3 p0 = spline.GetControlPointAt(0);
            GeoVector3 first = default;
            bool hasFirst = false;
            GeoVector3 normal = default;
            bool hasNormal = false;

            for (int i = 1; i < n; i++)
            {
                GeoVector3 v = spline.GetControlPointAt(i) - p0;

                if (!hasFirst)
                {
                    if (v.Length > tolerance.EqualPoint)
                    {
                        first = v;
                        hasFirst = true;
                    }

                    continue;
                }

                if (!hasNormal)
                {
                    GeoVector3 cross = first.CrossProduct(v);

                    if (cross.Length > tolerance.EqualPoint * first.Length)
                    {
                        normal = cross.Normalize();
                        hasNormal = true;
                    }

                    continue;
                }

                if (Math.Abs(v.DotProduct(normal)) > tolerance.EqualPlanar)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a spline's knots leave it a span to run over (the knot at its degree below the one as far from the end):
        /// one whose knots are all equal, as a damaged file can hold, is listed by its properties alone, with no *Error*.
        /// </summary>
        private static bool RunsOverAKnotSpan(DxfSpline spline)
        {
            IReadOnlyList<double> knots = spline.Knots;
            int degree = spline.Degree;
            return knots != null
                && degree >= 0
                && knots.Count - degree - 1 > degree
                && knots[knots.Count - degree - 1] > knots[degree];
        }

        private static IEnumerable<string> ListedSpline(CadCommandContext c, DxfSpline spline)
        {
            Tolerance tol = c.Session.Tolerance;
            bool planar = IsSplinePlanar(spline, tol);

            if (spline.Closed)
            {
                double area = spline.Area;

                if (planar && area > tol.EqualVector)
                {
                    yield return Labelled("Area", c.FormatArea(area, CadCommandContext.AreaStyle.Ellipse));
                }

                yield return Labelled("Circumference", c.FormatLength(spline.GetDistanceAtParameter(spline.EndParam)));
            }
            else
            {
                yield return Labelled("Length", c.FormatLength(spline.GetDistanceAtParameter(spline.EndParam)));
            }

            yield return Labelled("Order", (spline.Degree + 1).ToString(CultureInfo.InvariantCulture));
            yield return Labelled(
                "Properties",
                (planar ? "Planar" : "Non-Planar")
                    + ", "
                    + (spline.IsRational ? "Rational" : "Non-Rational")
                    + ", "
                    + (spline.IsPeriodic ? "Periodic" : "Non-Periodic")
            );
            yield return Labelled("Parametric Range", "Start " + c.FormatLength(spline.StartParam).PadLeft(8));
            yield return new string(' ', 37) + "End " + c.FormatLength(spline.EndParam).PadLeft(8);

            int ctrlCount = spline.NumControlPoints;
            yield return Labelled("Number of control points", ctrlCount.ToString(CultureInfo.InvariantCulture));

            for (int i = 0; i < ctrlCount; i++)
            {
                string ptText = Spaced(c, spline.GetControlPointAt(i), false);
                yield return i == 0 ? Labelled("Control Points", ptText) : new string(' ', 35) + ptText;

                if (spline.IsRational)
                {
                    yield return new string(' ', 35) + "Weight " + FixedScalar(c, spline.WeightAt(i)).PadLeft(8);
                    yield return string.Empty;
                }
            }

            if (spline.HasFitData)
            {
                int fitCount = spline.NumFitPoints;
                yield return Labelled("Number of fit points", fitCount.ToString(CultureInfo.InvariantCulture));
                yield return Labelled("User Data", "Fit Points");

                for (int i = 0; i < fitCount; i++)
                {
                    yield return new string(' ', 35) + Spaced(c, spline.GetFitPointAt(i), false);
                }

                yield return Labelled(
                    "Fit point tolerance",
                    spline.FitTolerance != 0.0 && Math.Abs(spline.FitTolerance) < 1E-4
                        ? spline.FitTolerance.ToString("0.0000E-00", CultureInfo.InvariantCulture)
                        : c.FormatLength(spline.FitTolerance).PadLeft(9)
                );

                if (spline.StartFitTangent.Length > tol.EqualVector)
                {
                    yield return string.Empty;
                    yield return new string(' ', 35) + "Start Tangent";
                    yield return new string(' ', 35) + SpacedVector(c, spline.StartFitTangent);
                }

                if (spline.EndFitTangent.Length > tol.EqualVector)
                {
                    yield return string.Empty;
                    yield return new string(' ', 35) + "End Tangent";
                    yield return new string(' ', 35) + SpacedVector(c, spline.EndFitTangent);
                }
            }
        }

        private static IEnumerable<string> ListedTextBody(CadCommandContext c, DxfDBText text)
        {
            string styleName = string.IsNullOrEmpty(text.TextStyleName) ? "Standard" : text.TextStyleName;
            string fontFile = text.TextStyle?.FileName;

            if (string.IsNullOrEmpty(fontFile) && c.Database.TextStyleTable.Has(styleName))
            {
                fontFile = c.Database.TextStyleTable[styleName].FileName;
            }

            if (string.IsNullOrEmpty(fontFile))
            {
                fontFile = "txt";
            }

            bool annotative = text.Annotative == DxfAnnotativeStates.True;
            yield return "             Style = \"" + styleName + "\"";
            yield return "        Annotative: " + (annotative ? "Yes" : "No");

            if (annotative)
            {
                DxfAnnotationScale active = CadProperties.ActiveAnnotationScale(c.Database, text);

                if (active != null)
                {
                    yield return "  Annotative scale:  " + active.Name;
                }
            }

            yield return "             Font file = " + fontFile;

            foreach (string ptLine in ListedTextPoints(c, text))
            {
                yield return ptLine;
            }

            if (
                annotative
                && CadProperties.TryAnnotativeTextHeights(
                    c.Database,
                    text,
                    out double paperHeight,
                    out double modelHeight,
                    out _,
                    out _
                )
            )
            {
                yield return " paper text height " + c.FormatLength(paperHeight).PadLeft(9);
                yield return " model text height " + c.FormatLength(modelHeight).PadLeft(9);
            }
            else
            {
                yield return "            height " + c.FormatLength(text.Height).PadLeft(9);
            }

            if (text is DxfAttributeDefinition attdef)
            {
                yield return "           default " + (attdef.TextString ?? string.Empty);
                yield return "            prompt " + (attdef.Prompt ?? string.Empty);
                yield return "               tag " + (attdef.Tag ?? string.Empty);
            }
            else if (text is DxfAttributeReference attr)
            {
                yield return "             value " + (attr.TextString ?? string.Empty);
                yield return "               tag " + (attr.Tag ?? string.Empty);
            }
            else
            {
                yield return "              text " + (text.TextString ?? string.Empty);
            }

            yield return "          rotation angle "
                + c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(text.Rotation))).PadLeft(6);
            yield return "             width scale factor " + FixedScalar(c, text.WidthFactor).PadLeft(9);
            yield return "         obliquing angle " + c.FormatAngle(c.Session.CountAngle(text.Oblique)).PadLeft(6);

            if (text is DxfAttributeDefinition attdefFlags)
            {
                yield return "             flags "
                    + AttributeFlagsText(
                        attdefFlags.Invisible,
                        attdefFlags.Constant,
                        attdefFlags.Verifiable,
                        attdefFlags.Preset
                    );
            }
            else if (text is DxfAttributeReference attrFlags)
            {
                yield return "             flags "
                    + AttributeFlagsText(
                        attrFlags.Invisible,
                        attrFlags.IsConstant,
                        attrFlags.IsVerifiable,
                        attrFlags.IsPreset
                    );
            }

            yield return "        generation " + TextGenerationText(text);
        }

        private static IEnumerable<string> ListedTextPoints(CadCommandContext c, DxfDBText text)
        {
            DxfTextHorizontalMode h = text.HorizontalMode;
            DxfTextVerticalMode v = text.VerticalMode;

            if (h == DxfTextHorizontalMode.TextAlign)
            {
                yield return "   aligned between point, " + At(c, text.Position);
                yield return "               and point, " + At(c, text.AlignmentPoint);
                yield break;
            }

            if (h == DxfTextHorizontalMode.TextFit)
            {
                yield return "       fit between point, " + At(c, text.Position);
                yield return "               and point, " + At(c, text.AlignmentPoint);
                yield break;
            }

            string label;
            GeoPoint3 point = text.IsDefaultAlignment ? text.Position : text.AlignmentPoint;

            if (v == DxfTextVerticalMode.TextTop)
            {
                label =
                    h == DxfTextHorizontalMode.TextCenter ? "top/center point"
                    : h == DxfTextHorizontalMode.TextRight ? "top/right point"
                    : "top/left point";
            }
            else if (v == DxfTextVerticalMode.TextVerticalMid)
            {
                label =
                    h == DxfTextHorizontalMode.TextCenter ? "mid point"
                    : h == DxfTextHorizontalMode.TextRight ? "mid/right point"
                    : "mid/left point";
            }
            else if (v == DxfTextVerticalMode.TextBottom)
            {
                label =
                    h == DxfTextHorizontalMode.TextCenter ? "bottom/center point"
                    : h == DxfTextHorizontalMode.TextRight ? "bottom/right point"
                    : "bottom/left point";
            }
            else
            {
                label =
                    h == DxfTextHorizontalMode.TextCenter ? "center point"
                    : h == DxfTextHorizontalMode.TextRight ? "end point"
                    : h == DxfTextHorizontalMode.TextMid ? "mid point"
                    : "start point";
            }

            yield return label.PadLeft(24) + ", " + At(c, point);
        }

        private static string AttributeFlagsText(bool invisible, bool constant, bool verifiable, bool preset)
        {
            var flags = new List<string>();

            if (invisible)
            {
                flags.Add("invisible");
            }

            if (constant)
            {
                flags.Add("constant");
            }

            if (verifiable)
            {
                flags.Add("verify");
            }

            if (preset)
            {
                flags.Add("preset");
            }

            return flags.Count == 0 ? "normal" : string.Join("  ", flags);
        }

        private static string TextGenerationText(DxfDBText text)
        {
            if (text.IsMirroredInX && text.IsMirroredInY)
            {
                return "backwards  upside-down";
            }

            if (text.IsMirroredInX)
            {
                return "backwards";
            }

            if (text.IsMirroredInY)
            {
                return "upside-down";
            }

            return "normal";
        }

        private static IEnumerable<string> ListedMText(CadCommandContext c, DxfMText mtext)
        {
            string styleName = string.IsNullOrEmpty(mtext.TextStyleName) ? "Standard" : mtext.TextStyleName;
            bool annotative = mtext.Annotative == DxfAnnotativeStates.True;
            yield return "             Style = \"" + styleName + "\"";
            yield return "        Annotative: " + (annotative ? "Yes" : "No");

            if (annotative)
            {
                DxfAnnotationScale active = CadProperties.ActiveAnnotationScale(c.Database, mtext);

                if (active != null)
                {
                    yield return "  Annotative scale:  " + active.Name;
                }
            }

            yield return "Location:        " + At(c, mtext.Location);
            yield return "Width:           " + c.FormatLength(mtext.Width).PadLeft(9);
            yield return "Normal:          " + AtVector(c, mtext.Normal);
            yield return "Rotation:        "
                + c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(mtext.Rotation))).PadLeft(9);

            double spacingBaseHeight = mtext.TextHeight;
            double spacingRatio = 1.0;

            if (
                annotative
                && CadProperties.TryAnnotativeTextHeights(
                    c.Database,
                    mtext,
                    out double paperHeight,
                    out double modelHeight,
                    out _,
                    out double shownRatio
                )
            )
            {
                spacingBaseHeight = paperHeight;
                spacingRatio = shownRatio;
                yield return "Paper text height:     " + c.FormatLength(paperHeight).PadLeft(9);
                yield return "Model text height:     " + c.FormatLength(modelHeight).PadLeft(9);
            }
            else
            {
                yield return "Text height:     " + c.FormatLength(mtext.TextHeight).PadLeft(9);
            }

            double factor = mtext.LineSpacingFactor > 0.0 ? mtext.LineSpacingFactor : 1.0;
            double distance =
                mtext.LineSpaceDistance > 0.0
                    ? (annotative ? mtext.LineSpaceDistance * spacingRatio : mtext.LineSpaceDistance)
                    : factor * spacingBaseHeight * 5.0 / 3.0;
            string spacingKind = mtext.LineSpacingStyle == DxfLineSpacingStyle.Exactly ? "Exactly" : "Multiple";
            string factorText = factor.ToString("0.####", CultureInfo.InvariantCulture);
            yield return "Line spacing:    "
                + spacingKind
                + " ("
                + factorText
                + "x = "
                + c.FormatLength(distance).PadLeft(9)
                + ")";
            yield return "Attachment:      " + MTextAttachmentText(mtext.Attachment);
            yield return "Flow direction:  " + MTextFlowDirectionText(mtext.FlowDirection);
            yield return "Contents:        " + (mtext.Contents ?? string.Empty);
        }

        private static string MTextAttachmentText(DxfAttachmentPoint attachment)
        {
            switch (attachment)
            {
                case DxfAttachmentPoint.TopLeft:
                    return "TopLeft";
                case DxfAttachmentPoint.TopCenter:
                    return "TopCenter";
                case DxfAttachmentPoint.TopRight:
                    return "TopRight";
                case DxfAttachmentPoint.MiddleLeft:
                    return "MiddleLeft";
                case DxfAttachmentPoint.MiddleCenter:
                    return "MiddleCenter";
                case DxfAttachmentPoint.MiddleRight:
                    return "MiddleRight";
                case DxfAttachmentPoint.BottomLeft:
                    return "BottomLeft";
                case DxfAttachmentPoint.BottomCenter:
                    return "BottomCenter";
                case DxfAttachmentPoint.BottomRight:
                    return "BottomRight";
                default:
                    return "TopLeft";
            }
        }

        private static string MTextFlowDirectionText(DxfFlowDirection flowDirection)
        {
            switch (flowDirection)
            {
                case DxfFlowDirection.LeftToRight:
                    return "LtoR";
                case DxfFlowDirection.RightToLeft:
                    return "RtoL";
                case DxfFlowDirection.TopToBottom:
                    return "TtoB";
                case DxfFlowDirection.BottomToTop:
                    return "BtoT";
                case DxfFlowDirection.ByStyle:
                default:
                    return "ByStyle";
            }
        }

        /// <summary>Formats an associative array for LIST / DBLIST matching AutoCAD 2021's column layout for Rectangular, Polar and Path arrays.</summary>
        private static IEnumerable<string> ListedArray(
            CadCommandContext c,
            DxfBlockReference reference,
            CadAssocArray array
        )
        {
            string ShortRow(string label, string value) => label.PadLeft(16) + ":  " + value.PadLeft(9);
            string PointRow(string label, GeoPoint3 world) => label.PadLeft(16) + ":  " + At(c, world);
            string PropRow(string label, string value) => label.PadLeft(25) + ":  " + value.PadLeft(9);
            string Whole(int n) => n.ToString(CultureInfo.InvariantCulture);

            GeoTransform3 world = reference.BlockTransform;

            switch (array.Kind)
            {
                case CadArrayKind.Rectangular:
                    yield return ShortRow("Array type", "Rectangular");
                    yield return PointRow("Base point", world.Transform(GeoPoint3.Origin));
                    yield return PropRow("Number of columns", Whole(array.Columns));
                    yield return PropRow("Column spacing", c.FormatLength(array.ColumnSpacing));
                    yield return PropRow("Number of rows", Whole(array.Rows));
                    yield return PropRow("Row spacing", c.FormatLength(array.RowSpacing));
                    yield return PropRow("Row elevation increment", c.FormatLength(array.RowElevation));
                    yield return PropRow("Number of levels", Whole(array.Levels));
                    yield return PropRow("Level spacing", c.FormatLength(array.LevelSpacing));
                    yield return PropRow("Included axis angle", c.FormatAngle(array.AxesAngle));
                    yield break;

                case CadArrayKind.Polar:
                    yield return ShortRow("Array type", "Polar");
                    yield return PointRow("Base point", world.Transform(array.BasePoint));
                    yield return PointRow("Center point", world.Transform(array.Origin));
                    yield return PropRow("Radius", c.FormatLength(array.Radius));
                    yield return PropRow("Direction", array.Clockwise ? "CW" : "CCW");
                    yield return PropRow("Number of items", Whole(array.Items));
                    yield return PropRow("Angle between items", c.FormatAngle(array.Between));
                    yield return PropRow("Fill angle", c.FormatAngle(Math.Abs(array.Fill)));
                    yield return PropRow("Number of rows", Whole(array.Rows));
                    yield return PropRow("Row spacing", c.FormatLength(array.RowSpacing));
                    yield return PropRow("Row elevation increment", c.FormatLength(array.RowElevation));
                    yield return PropRow("Number of levels", Whole(array.Levels));
                    yield return PropRow("Level spacing", c.FormatLength(array.LevelSpacing));
                    yield return PropRow("Rotate objects", array.Rotate ? "Yes" : "No");
                    yield break;

                default:
                    yield return ShortRow("Array type", "Path");
                    yield return ShortRow("Method", array.Divide ? "Divide" : "Measure");
                    yield return PointRow("Base point", world.Transform(array.BasePoint));
                    yield return PropRow("Number of items", Whole((int)array.AcrossItems));
                    yield return PropRow("Item spacing", c.FormatLength(array.Spacing));
                    yield return PropRow("Start offset", c.FormatLength(0.0));
                    yield return PropRow("End offset", c.FormatLength(0.0));
                    yield return PropRow("Number of rows", Whole(array.Rows));
                    yield return PropRow("Row spacing", c.FormatLength(array.RowSpacing));
                    yield return PropRow("Row elevation increment", c.FormatLength(array.RowElevation));
                    yield return PropRow("Number of levels", Whole(array.Levels));
                    yield return PropRow("Level spacing", c.FormatLength(array.LevelSpacing));
                    yield return PropRow("Align items", array.Align ? "Yes" : "No");
                    yield break;
            }
        }

        private static IEnumerable<string> ListedBlockReference(
            CadCommandContext c,
            DxfBlockReference reference,
            CadSpace space
        )
        {
            bool annotative = reference.Annotative == DxfAnnotativeStates.True;
            DxfAnnotationScale active = annotative ? CadProperties.ActiveAnnotationScale(c.Database, reference) : null;
            yield return "       Block Name: \"" + reference.Name + "\"";

            if (annotative)
            {
                yield return "        Annotative: Yes";

                if (active != null)
                {
                    yield return "  Annotative scale:  " + active.Name;
                }
            }

            GeoVector3 scales = reference.ScaleFactors;

            if (annotative && active != null && active.Scale > 0.0)
            {
                reference.TryInsertFactorAt(active, true, out double insertFactor);
                double paperFactor =
                    (insertFactor > 0.0 && !double.IsInfinity(insertFactor) ? insertFactor : 1.0) * active.Scale;
                scales = new GeoVector3(scales.X * paperFactor, scales.Y * paperFactor, scales.Z * paperFactor);
            }

            yield return "                at point, " + At(c, reference.Position);
            yield return "   X scale factor: " + FixedScalar(c, scales.X).PadLeft(9);
            yield return "   Y scale factor: " + FixedScalar(c, scales.Y).PadLeft(9);
            yield return "   rotation angle: "
                + c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(reference.Rotation))).PadLeft(6);
            yield return "   Z scale factor: " + FixedScalar(c, scales.Z).PadLeft(9);

            DxfBlockTableRecord record = reference.DynamicBlockTableRecord ?? reference.BlockTableRecord;

            if (!annotative)
            {
                yield return "         InsUnits: " + UnitName(reference.BlockUnit);
                yield return "  Unit conversion: " + FixedScalar(c, reference.UnitFactor).PadLeft(9);
            }

            yield return "  Scale uniformly: "
                + (record != null && record.BlockScaling == DxfBlockScaling.Uniform ? "Yes" : "No");
            yield return "  Allow exploding: " + (record == null || record.Explodable ? "Yes" : "No");

            if (reference.AttributeCollection != null && reference.AttributeCollection.Count > 0)
            {
                foreach (DxfAttributeReference attr in reference.AttributeCollection)
                {
                    yield return string.Empty;

                    foreach (
                        string headerLine in ListedHeader(
                            "ATTRIBUTE",
                            attr.Layer ?? reference.Layer,
                            space,
                            attr.Color,
                            attr.Linetype,
                            attr.Handle
                        )
                    )
                    {
                        yield return headerLine;
                    }

                    foreach (string bodyLine in ListedTextBody(c, attr))
                    {
                        yield return bodyLine;
                    }
                }

                foreach (string seqLine in ListedEndSequence(c, reference, space))
                {
                    yield return seqLine;
                }
            }
        }

        private static IEnumerable<string> ListedViewport(CadCommandContext c, DxfViewport viewport)
        {
            yield return "                            Status: " + (viewport.On ? "On and Active" : "Off");
            yield return "                            Scale relative to Paper space: "
                + FixedScalar(c, viewport.CustomScale).PadLeft(9)
                + "xp";
            string annoScale = CadAnnotationScale.ViewportScaleName(c.Database, viewport)
                ?? CadViewports.ScaleName(viewport.CustomScale);
            yield return "                            Annotation Scale: " + annoScale;

            if (viewport.Locked)
            {
                yield return "                            View lock is on";
            }

            yield return "            center point, " + At(c, viewport.CenterPoint);
            yield return "             width " + c.FormatLength(viewport.Width).PadLeft(9);
            yield return "            height " + c.FormatLength(viewport.Height).PadLeft(9);
        }

        private static IEnumerable<string> ListedRayOrXline(
            CadCommandContext c,
            GeoPoint3 basePoint,
            GeoVector3 unitDir
        )
        {
            GeoVector3 dir = ToUcsVector(c, unitDir);
            double xyLen = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
            yield return "                   base point, " + At(c, basePoint);
            yield return "                   unit direction, " + AtVector(c, unitDir);
            yield return "                   angle in XY plane = "
                + c.FormatAngle(c.Session.CountAngle(Math.Atan2(dir.Y, dir.X))).PadLeft(9);

            if (Math.Abs(dir.Z) > c.Session.Tolerance.EqualVector)
            {
                yield return "                   angle from XY plane = "
                    + c.FormatAngle(c.Session.CountAngle(Math.Atan2(dir.Z, xyLen))).PadLeft(9);
            }
        }

        private static string ListedTextPointLabel(DxfAttachmentPoint justify)
        {
            switch (justify)
            {
                case DxfAttachmentPoint.BaseCenter:
                    return "center point,";
                case DxfAttachmentPoint.BaseRight:
                    return "end point,";
                case DxfAttachmentPoint.BaseMid:
                case DxfAttachmentPoint.MiddleCenter:
                    return "mid point,";
                case DxfAttachmentPoint.TopLeft:
                    return "top/left point,";
                case DxfAttachmentPoint.TopCenter:
                    return "top/center point,";
                case DxfAttachmentPoint.TopRight:
                    return "top/right point,";
                case DxfAttachmentPoint.MiddleLeft:
                    return "mid/left point,";
                case DxfAttachmentPoint.MiddleRight:
                    return "mid/right point,";
                case DxfAttachmentPoint.BottomLeft:
                    return "bottom/left point,";
                case DxfAttachmentPoint.BottomCenter:
                    return "bottom/center point,";
                case DxfAttachmentPoint.BottomRight:
                    return "bottom/right point,";
                default:
                    return "start point,";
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

            yield return new string(' ', 29) + "Area: " + c.FormatArea(shape.Area, CadCommandContext.AreaStyle.Region);
            yield return new string(' ', 24) + "Perimeter: " + c.FormatLength(shape.Perimeter);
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

            foreach (string line in ListedBox(c, low, high))
            {
                yield return line;
            }
        }

        private static IEnumerable<string> ListedBox(CadCommandContext c, double[] low, double[] high)
        {
            string Bound(double[] v) =>
                "X = "
                + c.FormatLength(v[0]).PadRight(9)
                + ", Y = "
                + c.FormatLength(v[1]).PadRight(9)
                + ", Z = "
                + c.FormatLength(v[2]);

            yield return "   Bounding Box: Lower Bound " + Bound(low);
            yield return new string(' ', 17) + "Upper Bound " + Bound(high);
        }

        // Of a 3DSOLID, a BODY or a surface: its history, which AutoCAD writes first, and the box of its faces.
        private static IEnumerable<string> ListedSolid(CadCommandContext c, DxfUnknownEntity body)
        {
            if (body.DxfName == "3DSOLID")
            {
                yield return new string(' ', 9) + "History = " + (CadSolids.HasHistory(body) ? "Record" : "None");
            }

            if (!(CadSolids.BoxOf(body) is GeoAabb3 box))
            {
                yield break;
            }

            CadUcs ucs = c.Session.Ucs;

            // In a turned UCS the box is that of the corners of the world's box.
            if (!ucs.IsWorld)
            {
                GeoAabb3 turned = GeoAabb3.Empty;

                for (int i = 0; i < 8; i++)
                {
                    GeoPoint3 corner = ucs.ToUcs(
                        new GeoPoint3(
                            (i & 1) == 0 ? box.Min.X : box.Max.X,
                            (i & 2) == 0 ? box.Min.Y : box.Max.Y,
                            (i & 4) == 0 ? box.Min.Z : box.Max.Z
                        )
                    );
                    turned = turned.Union(new GeoAabb3(corner, corner));
                }

                box = turned;
            }

            foreach (
                string line in ListedBox(
                    c,
                    new[] { box.Min.X, box.Min.Y, box.Min.Z },
                    new[] { box.Max.X, box.Max.Y, box.Max.Z }
                )
            )
            {
                yield return line;
            }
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
                yield return Labelled("Area", c.FormatArea(ellipse.Area, CadCommandContext.AreaStyle.Ellipse));
                yield return Labelled(
                    "Circumference",
                    c.FormatLength(ellipse.GetDistanceAtParameter(ellipse.EndParam))
                );
            }
            else
            {
                yield return Labelled("Length", c.FormatLength(ellipse.GetDistanceAtParameter(ellipse.EndParam)));
            }

            yield return Labelled("Center", Spaced(c, ellipse.Center, false));
            yield return Labelled("Major Axis", Spaced(c, ellipse.Center + ellipse.MajorAxis, true, ellipse.Center));
            yield return Labelled("Minor Axis", Spaced(c, ellipse.Center + ellipse.MinorAxis, true, ellipse.Center));

            if (!whole)
            {
                yield return Labelled("Start Point", Spaced(c, ellipse.StartPoint, false));
                yield return Labelled("End Point", Spaced(c, ellipse.EndPoint, false));
                yield return Labelled("Start Angle", c.FormatAngle(c.Session.CountAngle(ellipse.StartAngle)));
                yield return Labelled("End Angle", c.FormatAngle(c.Session.CountAngle(ellipse.EndAngle)));
            }

            yield return Labelled("Radius Ratio", FixedScalar(c, ellipse.RadiusRatio));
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

            return "X = "
                + c.FormatLength(p.X).PadRight(9)
                + ", Y = "
                + c.FormatLength(p.Y).PadRight(9)
                + ", Z = "
                + c.FormatLength(p.Z);
        }

        private static string SpacedVector(CadCommandContext c, GeoVector3 world)
        {
            GeoVector3 v = ToUcsVector(c, world);
            return "X = "
                + c.FormatLength(v.X).PadRight(9)
                + ", Y = "
                + c.FormatLength(v.Y).PadRight(9)
                + ", Z = "
                + c.FormatLength(v.Z);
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
        // Measured in AutoCAD 2021: 0.00005 deg (8.73E-7 rad) lists as horizontal; 0.00006 deg (1.05E-6 rad) lists as rotated.
        private const double DimensionAngleToleranceRad = 1E-6;

        private static IEnumerable<string> ListedDimension(CadCommandContext c, DxfDimension dimension)
        {
            const double tolerance = DimensionAngleToleranceRad;
            CadDimAssociation.AssociativityState state = CadDimAssociation.StateOf(dimension);
            yield return "associative: "
                + (
                    state == CadDimAssociation.AssociativityState.Full ? "yes"
                    : state == CadDimAssociation.AssociativityState.Partial ? "partial"
                    : "no"
                );
            double oblique = 0.0;

            // An annotative dimension is listed as the annotation scale of its space shows it (AutoCAD 2021).
            ScaleState shown = ShownState(c.Document, dimension);
            GeoPoint3 Shown(int code, GeoPoint3 record) => shown?.Point(code, record) ?? record;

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
                        yield return " rotation: " + c.FormatAngle(c.Database.Angdir ? -turn : turn).PadLeft(6);
                    }

                    yield return "1st extension  defining point: " + At(c, rotated.XLine1Point);
                    yield return "2nd extension  defining point: " + At(c, rotated.XLine2Point);
                    yield return "dimension line defining point: " + At(c, Shown(10, rotated.DimLinePoint));
                    oblique = rotated.Oblique;
                    break;
                case DxfAlignedDimension aligned:
                    yield return "type: aligned";
                    yield return "1st extension  defining point: " + At(c, aligned.XLine1Point);
                    yield return "2nd extension  defining point: " + At(c, aligned.XLine2Point);
                    yield return "dimension line defining point: " + At(c, Shown(10, aligned.DimLinePoint));
                    oblique = aligned.Oblique;
                    break;
                case DxfLineAngularDimension2 lines:
                    yield return "type: angular";
                    yield return "first line     defining point: " + At(c, lines.XLine1Start);
                    yield return "first line     defining point: " + At(c, lines.XLine1End);
                    yield return "second line    defining point: " + At(c, lines.XLine2Start);
                    yield return "second line    defining point: " + At(c, lines.XLine2End);
                    yield return "dimension arc defining point: " + At(c, Shown(16, lines.ArcPoint));
                    break;
                case DxfPoint3AngularDimension three:
                    yield return "type: arc";
                    yield return "1st extension defining point: " + At(c, three.XLine1Point);
                    yield return "2nd extension defining point: " + At(c, three.XLine2Point);
                    yield return "arc center    defining point: " + At(c, three.CenterPoint);
                    yield return "dimension arc defining point: " + At(c, Shown(10, three.ArcPoint));
                    break;
                case DxfArcDimension arc:
                    yield return "type: arc";
                    yield return "1st extension defining point: " + At(c, arc.XLine1Point);
                    yield return "2nd extension defining point: " + At(c, arc.XLine2Point);
                    yield return "arc center    defining point: " + At(c, arc.CenterPoint);
                    yield return "dimension arc defining point: " + At(c, Shown(10, arc.ArcPoint));
                    break;
                case DxfRadialDimensionLarge jogged:
                    yield return "type: jogged";
                    yield return "center defining point:          " + At(c, jogged.Center);
                    yield return "chord point defining point:     " + At(c, Shown(15, jogged.ChordPoint));
                    yield return "override center defining point: " + At(c, Shown(13, jogged.OverrideCenter));
                    yield return "jog point defining point:       " + At(c, Shown(14, jogged.JogPoint));
                    break;
                case DxfRadialDimension radial:
                    yield return "type: radial";
                    yield return "center defining point: " + At(c, radial.Center);
                    yield return "defining point:        " + At(c, Shown(15, radial.ChordPoint));
                    break;
                case DxfDiametricDimension diametric:
                    yield return "type: diameter";
                    yield return "       defining point: " + At(c, Shown(10, diametric.FarChordPoint));
                    yield return "defining point:        " + At(c, Shown(15, diametric.ChordPoint));
                    break;
                case DxfOrdinateDimension ordinate:
                    yield return "type: " + (ordinate.UsingXAxis ? "X" : "Y") + " ordinate";
                    yield return "feature      defining point: " + At(c, ordinate.DefiningPoint);
                    yield return "leader       defining point: " + At(c, Shown(14, ordinate.LeaderEndPoint));
                    yield return "feature UCS  defining point: " + At(c, ordinate.Origin);
                    break;
            }

            if (Math.Abs(Math.IEEERemainder(oblique, 2.0 * Math.PI)) > tolerance)
            {
                yield return "obliquing angle: "
                    + c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(oblique))).PadLeft(6);
            }

            double turned = shown?.Rotation ?? dimension.TextRotation;

            if (Math.Abs(Math.IEEERemainder(turned, 2.0 * Math.PI)) > tolerance)
            {
                yield return "text angle: " + c.FormatAngle(c.Session.CountAngle(turned)).PadLeft(6);
            }

            bool placed = shown?.Placed ?? !dimension.UsingDefaultTextPosition;
            yield return (placed ? "user specified" : "default")
                + " text position: "
                + At(c, shown?.Words ?? dimension.TextPosition);
            yield return string.IsNullOrEmpty(dimension.DimensionText)
                ? "default text"
                : "dimension text modifier: " + dimension.DimensionText;
            yield return "dimension style: \"" + dimension.DimensionStyleName + "\"";

            foreach (string line in ListedOverrides(c, dimension))
            {
                yield return line;
            }

            bool annotative = dimension.Annotative == DxfAnnotativeStates.True;
            yield return "Annotative: " + (annotative ? "Yes" : "No");

            if (annotative)
            {
                DxfAnnotationScale active = CadProperties.ActiveAnnotationScale(c.Database, dimension);

                if (active != null)
                {
                    yield return "Annotative scale: " + active.Name;
                }
            }
        }

        /// <summary>
        /// The lines LIST writes of a TOLERANCE, as AutoCAD 2021 writes them: its place in the UCS, its text as it is kept, its
        /// dimension style with the overrides of it, and whether it is annotative.
        /// </summary>
        private static IEnumerable<string> ListedTolerance(CadCommandContext c, DxfTolerance frame)
        {
            yield return new string(' ', 19) + "location " + At(c, CadProperties.ToleranceAt(c.Database, frame));
            yield return new string(' ', 19) + "text " + frame.Text;
            string styleName = string.IsNullOrEmpty(frame.DimensionStyleName) ? "Standard" : frame.DimensionStyleName;
            yield return "dimension style: \"" + styleName + "\"";

            foreach (string line in ListedStyleOverrides(c, frame))
            {
                yield return line;
            }

            yield return new string(' ', 19)
                + "Annotative: "
                + (frame.Annotative == DxfAnnotativeStates.True ? "Yes" : "No");
        }

        /// <summary>
        /// The lines LIST writes of an image, as AutoCAD 2021 writes them: the labels set in 25 places, the insertion point and
        /// the turn in the UCS, the image settings and the boundary it is shown by.
        /// </summary>
        private static IEnumerable<string> ListedImage(CadCommandContext c, DxfRasterImage image)
        {
            string Line(string label, string value) => (label + ":").PadRight(25) + value;
            string OnOff(bool on) => on ? "On" : "Off";
            string YesNo(bool yes) => yes ? "Yes" : "No";

            yield return Line("Image", image.Name ?? string.Empty);
            yield return Line("Insertion", AtCommas(c, CadProperties.ImageOrigin(image)));
            yield return Line("Scale", c.FormatLength(CadProperties.ImageScale(c.Database, image)));
            yield return Line(
                "Rotation angle",
                c.FormatAngle(c.Session.CountAngle(c.Session.Ucs.AngleToUcs(image.Rotation)))
            );
            yield return Line("Brightness", image.Brightness.ToString(CultureInfo.InvariantCulture));
            yield return Line("Contrast", image.Contrast.ToString(CultureInfo.InvariantCulture));
            yield return Line("Fade", image.Fade.ToString(CultureInfo.InvariantCulture));
            yield return Line("Show image", YesNo(image.ShowImage));
            yield return Line(
                "Show non-ortho",
                YesNo((image.DisplayOptions & DxfImageDisplayOptions.ShowUnaligned) != 0)
            );
            yield return Line("Background Transparency", OnOff(image.ImageTransparency));
            yield return Line("Clipping", OnOff(image.IsClipped));
            yield return Line(
                "Clip boundary type",
                image.ClipBoundaryType == DxfClipBoundaryType.Poly ? "Polygonal" : "Rectangular"
            );

            foreach (string line in ListedBoundary(c, image))
            {
                yield return line;
            }
        }

        /// <summary>The corners an image or a wipeout is shown by, the closing one not written again, as AutoCAD 2021's LIST.</summary>
        private static IEnumerable<string> ListedBoundary(CadCommandContext c, DxfRasterImage image)
        {
            IReadOnlyList<GeoPoint3> corners = image.GetVertices();
            int count = corners.Count;

            if (count > 1 && corners[0].IsEqualTo(corners[count - 1], c.Session.Tolerance))
            {
                count--;
            }

            yield return "Number of boundary points: " + count.ToString(CultureInfo.InvariantCulture);

            for (int i = 0; i < count; i++)
            {
                yield return "       at point, " + AtCommas(c, corners[i]);
            }
        }

        // As At, with the commas LIST sets between an image's numbers.
        private static string AtCommas(CadCommandContext c, GeoPoint3 world) =>
            At(c, world).Replace("  Y=", ",  Y=").Replace("  Z=", ",  Z=");

        /// <summary>Formats a LEADER for LIST / DBLIST matching AutoCAD 2021's exact output.</summary>
        private static IEnumerable<string> ListedLeader(CadCommandContext c, DxfLeader leader)
        {
            yield return "associative: no";
            yield return "Normal:               " + AtVector(c, leader.Normal);
            yield return "Horizontal direction: " + AtVector(c, LeaderHorizontalDirection(leader));

            int count = leader.NumVertices;
            int hook = HookLineStart(c, leader);

            for (int i = 0; i < count; i++)
            {
                if (i != hook)
                {
                    yield return "Vertex:        " + At(c, leader.VertexAt(i));
                }
            }

            yield return "Hook Line: " + (leader.HasHookLine ? "On" : "Off");
            yield return "Arrow:     " + (leader.HasArrowHead ? "On" : "Off");
            yield return "Path type: " + (leader.IsSplined ? "Spline" : "Straight");

            DxfEntity annotation = leader.Annotation;

            if (annotation != null && !annotation.IsErased)
            {
                yield return "Associated to:   "
                    + ListedKind(annotation)
                    + "    Handle = "
                    + (annotation.Handle ?? string.Empty).ToUpperInvariant();
            }

            string styleName = string.IsNullOrEmpty(leader.DimensionStyleName) ? "Standard" : leader.DimensionStyleName;
            yield return "dimension style: \"" + styleName + "\"";

            foreach (string line in ListedStyleOverrides(c, leader))
            {
                yield return line;
            }

            bool annotative = leader.Annotative == DxfAnnotativeStates.True;
            yield return "        Annotative: " + (annotative ? "Yes" : "No");

            if (annotative)
            {
                DxfAnnotationScale active = CadProperties.ActiveAnnotationScale(c.Database, leader);

                if (active != null)
                {
                    yield return "  Annotative scale:  " + active.Name;
                }
            }
        }

        // The vertex where a leader's hook line starts, which AutoCAD 2021's LIST leaves out; -1 where it has none, or the
        // last side does not run along the leader's horizontal direction.
        private static int HookLineStart(CadCommandContext c, DxfLeader leader)
        {
            int count = leader.NumVertices;

            if (!leader.HasHookLine || count < 3)
            {
                return -1;
            }

            GeoVector3 last = leader.VertexAt(count - 1) - leader.VertexAt(count - 2);

            return
                last.Length > c.Session.Tolerance.EqualPoint
                && last.IsParallelTo(LeaderHorizontalDirection(leader), c.Session.Tolerance)
                ? count - 2
                : -1;
        }

        private static GeoVector3 LeaderHorizontalDirection(DxfLeader leader)
        {
            double x = 1.0;
            double y = 0.0;
            double z = 0.0;
            bool found = false;

            if (leader.Item != null)
            {
                foreach (DxfTypedValue group in leader.Item.File.ObjectGroupsOf(leader.Item))
                {
                    if (
                        group.TypeCode == 211
                        && double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double gx)
                    )
                    {
                        x = gx;
                        found = true;
                    }
                    else if (
                        group.TypeCode == 221
                        && double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double gy)
                    )
                    {
                        y = gy;
                        found = true;
                    }
                    else if (
                        group.TypeCode == 231
                        && double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double gz)
                    )
                    {
                        z = gz;
                        found = true;
                    }
                }
            }

            return found ? new GeoVector3(x, y, z) : GeoVector3.XAxis;
        }

        // The overrides of its dimension style that a leader or a tolerance keeps in its ACAD xdata.
        private static IEnumerable<string> ListedStyleOverrides(CadCommandContext c, DxfEntity entity)
        {
            IReadOnlyList<DxfTypedValue> xdata = entity.GetXDataForApplication("ACAD");

            if (!TryFindDstyleBlock(xdata, out int open, out int close))
            {
                yield break;
            }

            var lines = new List<KeyValuePair<string, string>>();

            foreach (KeyValuePair<int, int> entry in DstyleOverrideEntries(xdata, open, close))
            {
                string raw = xdata[entry.Value + 1].Value;
                DxfDimVariable variable = DxfDimVariable.OfCode(entry.Key, false);

                if (variable != null)
                {
                    object value = variable.IsReference
                        ? DxfDimStyleTableRecord.Resolve(entity.Item.File, variable, raw)
                        : variable.FromOverride(raw);
                    lines.Add(
                        new KeyValuePair<string, string>(
                            DimVariableDisplayName(variable),
                            Overridden(c, variable, value)
                        )
                    );
                }
            }

            foreach (string line in FormatOverrideLines(lines))
            {
                yield return line;
            }
        }

        /// <summary>Formats a MULTILEADER for LIST / DBLIST matching AutoCAD 2021's exact output.</summary>
        private static IEnumerable<string> ListedMLeader(CadCommandContext c, DxfMLeader mleader)
        {
            yield return "Leader Type:        " + mleader.LeaderLineType;
            yield return "Content Type:       " + mleader.ContentType;
            yield return "Landing:            " + (mleader.EnableLanding ? "ON" : "OFF");

            foreach (int leaderIndex in mleader.GetLeaderIndexes())
            {
                yield return "Leader Number:      " + leaderIndex.ToString(CultureInfo.InvariantCulture);

                foreach (int lineIndex in mleader.GetLeaderLineIndexes(leaderIndex))
                {
                    int vertexCount = mleader.VerticesCount(lineIndex);

                    for (int i = 0; i < vertexCount; i++)
                    {
                        GeoPoint3 p = ToUcs(c, mleader.GetVertex(lineIndex, i));
                        yield return "Vertex:             X = "
                            + c.FormatLength(p.X).PadLeft(9)
                            + ", Y = "
                            + c.FormatLength(p.Y).PadLeft(9)
                            + ", Z = "
                            + c.FormatLength(p.Z).PadLeft(9);
                    }
                }
            }

            string styleName = string.IsNullOrEmpty(mleader.MLeaderStyle) ? "Standard" : mleader.MLeaderStyle;
            yield return "Multileader style:  " + styleName;
            bool annotative = mleader.Annotative == DxfAnnotativeStates.True;
            yield return "Annotative:         " + (annotative ? "YES" : "NO");

            if (annotative)
            {
                DxfAnnotationScale active = CadProperties.ActiveAnnotationScale(c.Database, mleader);

                if (active != null)
                {
                    yield return "  Annotative scale:  " + active.Name;
                }
            }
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
                lines.Add(
                    new KeyValuePair<string, string>(
                        DimVariableDisplayName(pair.Key),
                        Overridden(c, pair.Key, pair.Value)
                    )
                );
            }

            return FormatOverrideLines(lines);
        }

        private static string DimVariableDisplayName(DxfDimVariable variable) =>
            variable.Name == "Dimfxlen" ? "DIMFXL"
            : variable.Name == "DimfxlenOn" ? "DIMFXLON"
            : variable.Name.ToUpperInvariant();

        private static IEnumerable<string> FormatOverrideLines(List<KeyValuePair<string, string>> lines)
        {
            if (lines.Count == 0)
            {
                yield break;
            }

            lines.Sort(
                (a, b) =>
                {
                    int byName = string.CompareOrdinal(a.Key, b.Key);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Value, b.Value);
                }
            );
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
            GeoPoint3 p = ToUcs(c, world);
            return "X="
                + c.FormatLength(p.X).PadLeft(9)
                + "  Y="
                + c.FormatLength(p.Y).PadLeft(9)
                + "  Z="
                + c.FormatLength(p.Z).PadLeft(9);
        }

        /// <summary>A direction vector in UCS as LIST writes one: "X=   0.0000  Y=   0.0000  Z=   1.0000".</summary>
        private static string AtVector(CadCommandContext c, GeoVector3 world)
        {
            GeoVector3 v = ToUcsVector(c, world);
            return "X="
                + c.FormatLength(v.X).PadLeft(9)
                + "  Y="
                + c.FormatLength(v.Y).PadLeft(9)
                + "  Z="
                + c.FormatLength(v.Z).PadLeft(9);
        }

        private static GeoPoint3 ToUcs(CadCommandContext c, GeoPoint3 world) =>
            c.Session.Ucs.IsWorld ? world : c.Session.Ucs.ToUcs(world);

        private static GeoVector3 ToUcsVector(CadCommandContext c, GeoVector3 world)
        {
            if (c.Session.Ucs.IsWorld)
            {
                return world;
            }

            GeoPoint3 o = c.Session.Ucs.ToUcs(new GeoPoint3(0.0, 0.0, 0.0));
            GeoPoint3 p = c.Session.Ucs.ToUcs(new GeoPoint3(world.X, world.Y, world.Z));
            return p - o;
        }

        /// <summary>A dimensionless scalar (scale factor, radius ratio, weight) written in fixed decimal to LUPREC places.</summary>
        private static string FixedScalar(CadCommandContext c, double value) =>
            CadCommandContext.FormatFixed(value, Math.Max(0, Math.Min(8, c.Database.Luprec)));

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
                yield return pad + "Gradient Angle " + c.FormatAngle(hatch.GradientAngle).PadLeft(6);
                yield return pad + (hatch.GradientShift == 0.0f ? "Gradient Centered" : "Gradient Not Centered");
            }
            else if (!hatch.IsSolidFill)
            {
                if (hatch.PatternType == DxfHatchPatternType.UserDefined)
                {
                    yield return pad
                        + "Hatch spacing for user pattern "
                        + c.FormatLength(hatch.PatternSpace).PadLeft(9);
                }
                else
                {
                    yield return pad + "Hatch scale " + FixedScalar(c, hatch.PatternScale).PadLeft(9);
                }

                yield return pad + "Hatch angle " + c.FormatAngle(hatch.PatternAngle).PadLeft(6);
            }

            yield return pad + (hatch.Associative ? "Associative" : "Not associative");

            if (hatch.NumberOfLoops > 0)
            {
                double? area = null;

                try
                {
                    area = CadHatchBoundaries.MeasureArea(hatch);
                }
                catch (InvalidOperationException)
                {
                    // A hatch with an invalid edge has no area to report.
                }

                if (area.HasValue)
                {
                    yield return pad + "Area      " + c.FormatArea(area.Value, CadCommandContext.AreaStyle.Hatch);
                }
            }

            GeoPoint2 origin = CadHatchOrigin.Of(hatch, c.Document);
            yield return pad
                + "Origin    X="
                + c.FormatLength(origin.X).PadLeft(9)
                + "  Y="
                + c.FormatLength(origin.Y).PadLeft(9)
                + "  Z="
                + c.FormatLength(hatch.Elevation).PadLeft(9);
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
                area = CadHatchBoundaries.MeasureArea(hatch);
            }
            catch (InvalidOperationException)
            {
                return false;
            }

            var loops = new DxfHatchLoop[count];
            var lengths = new double[count];
            var isTextbox = new bool[count];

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

                isTextbox[i] = (loops[i].LoopType & DxfHatchLoopTypes.Textbox) != 0;
                lengths[i] = isTextbox[i] ? 0.0 : HatchLoopLength(loops[i]);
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
                if (!isTextbox[i])
                {
                    outlines[i] = HatchLoopOutline2d(loops[i], plane);
                }
            }

            int maxDepth = hatch.HatchStyle == DxfHatchStyle.Ignore ? 0 : 1;

            for (int i = 0; i < count; i++)
            {
                if (isTextbox[i])
                {
                    continue;
                }

                int depth = 0;

                for (int j = 0; j < count; j++)
                {
                    if (j != i && !isTextbox[j] && HatchOutlineWithin(outlines[i], outlines[j]))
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

        internal static List<GeoPoint2> HatchLoopOutline2d(DxfHatchLoop loop, GeoPlane3 plane)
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
