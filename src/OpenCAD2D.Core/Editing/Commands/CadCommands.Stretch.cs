using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// STRETCH and ALIGN as AutoCAD 2021 asks them. STRETCH takes its objects by crossing windows and polygons drawn at its own
    /// "Select objects:", moves the ends and vertices inside them, moves whole what lies wholly inside or was picked by itself,
    /// and keeps an arc's height off its chord. ALIGN moves, turns and, asked, scales objects by one, two or three pairs of points.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Stretch(CadCommandContext c)
        {
            var boxes = new List<DisplayBox>();
            var polygons = new List<List<GeoPoint2>>();
            var gathered = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var single = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            string mode = null;

            // Objects selected before the command are taken whole, as AutoCAD moves them: no window is asked.
            IReadOnlyList<string> before = c.TakePreSelection();

            foreach (string handle in before)
            {
                gathered.Add(handle);
                single.Add(handle);
            }

            if (before.Count == 0)
            {
                c.Write("Select objects to stretch by crossing-window or crossing-polygon...");
            }

            while (before.Count == 0)
            {
                yield return CadPrompt.ForPoint(
                    mode == null ? "Select objects" : "Specify first corner",
                    null,
                    null,
                    null,
                    true
                );

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string typed = c.Input.Text.Trim().ToUpperInvariant();

                    if (typed == "C" || typed == "W")
                    {
                        mode = typed;
                        continue;
                    }

                    if (typed != "CP")
                    {
                        c.Write("*Invalid selection*");
                        c.Write("Expects a point or Window/Crossing/CPolygon");
                        continue;
                    }

                    var ring = new List<GeoPoint2>();
                    yield return CadPrompt.ForPoint("First polygon point");

                    if (c.Input.IsPoint)
                    {
                        ring.Add(c.Input.Point);
                    }

                    while (ring.Count > 0)
                    {
                        yield return CadPrompt
                            .ForPoint("Specify endpoint of line", ring[ring.Count - 1], new[] { "Undo" })
                            .Banding(CadSelectionBandKind.CrossingPolygon, ring);

                        if (c.Input.Is("Undo"))
                        {
                            ring.RemoveAt(ring.Count - 1);
                        }
                        else if (c.Input.IsPoint)
                        {
                            ring.Add(c.Input.Point);
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (ring.Count < 3)
                    {
                        c.Write("A polygon needs three points.");
                        continue;
                    }

                    polygons.Add(ring);
                    Found(c, gathered, c.Document.GetPickIndex(c.Space).CrossingPolygon(ring));
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 first = c.Input.Point;

                if (mode == null)
                {
                    IReadOnlyList<string> hit = c
                        .Document.GetPickIndex(c.Space)
                        .Pick(first.X, first.Y, c.Session.PickAperture);

                    if (hit.Count > 0)
                    {
                        if (!gathered.Contains(hit[0]))
                        {
                            single.Add(hit[0]);
                        }

                        Found(c, gathered, new[] { hit[0] });
                        continue;
                    }
                }

                // The box of a window or a crossing drawn as at "Select objects:": a plain click takes it by the way it is dragged.
                yield return CadPrompt
                    .ForPoint("Specify opposite corner", first)
                    .Banding(
                        mode == "C" ? CadSelectionBandKind.Crossing
                            : mode == "W" ? CadSelectionBandKind.Window
                            : CadSelectionBandKind.Box,
                        new[] { first }
                    );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 second = c.Input.Point;
                var box = new DisplayBox(
                    Math.Min(first.X, second.X),
                    Math.Min(first.Y, second.Y),
                    Math.Max(first.X, second.X),
                    Math.Max(first.Y, second.Y)
                );
                bool crossing = mode == "C" || (mode == null && second.X < first.X);
                PickIndex index = c.Document.GetPickIndex(c.Space);
                IReadOnlyList<string> found;

                if (crossing)
                {
                    boxes.Add(box);
                    found = index.Crossing(box);
                }
                else
                {
                    found = index.Window(box);

                    // A duplicate keeps how it was first selected, as AutoCAD 2021 does (C then W stretches; W then C moves whole).
                    foreach (string handle in found)
                    {
                        if (!gathered.Contains(handle))
                        {
                            single.Add(handle);
                        }
                    }
                }

                Found(c, gathered, found);
                mode = null;
            }

            var selected = gathered.ToList();

            if (before.Count == 0)
            {
                c.Session.RememberSelection(selected);
            }

            IReadOnlyList<string> handles = c.Unlocked(selected);

            if (handles.Count == 0)
            {
                yield break;
            }

            c.ClearsSelection = true;
            var move = new Ref<GeoVector2?>();
            Func<GeoPoint3, bool> inside = p => InAny(boxes, polygons, p);

            // The objects as the displacement to the cursor would leave them: copies moved whole or stretched by the points the
            // windows hold, as AutoCAD 2021 drags them; those of the model that cannot be stretched left out.
            IEnumerable<DxfEntity> Stretched(GeoVector2 by)
            {
                var copies = new List<DxfEntity>();

                foreach (string handle in handles)
                {
                    DxfEntity entity = c.Document.FindEntity(handle);
                    bool[] held = single.Contains(handle) ? null : Held(entity, inside);

                    if (
                        (held != null && !Array.Exists(held, h => h))
                        || (
                            held != null
                            && !Array.TrueForAll(held, h => h)
                            && c.Document.Owners.GetEditRule(entity) != CadEditRule.Free
                        )
                    )
                    {
                        continue;
                    }

                    if (held != null && !Array.TrueForAll(held, h => h) && CadMlineEdit.IsMline(entity))
                    {
                        // A multiline stretched is previewed by the lines it would break into, its style read from the drawing.
                        copies.AddRange(StretchedMline((DxfUnknownEntity)entity, held, by));
                        continue;
                    }

                    var copy = (DxfEntity)entity.Clone();

                    if (held == null || Array.TrueForAll(held, h => h))
                    {
                        copy.TransformBy(GeoTransform3.Translation(new GeoVector3(by.X, by.Y, 0.0)));
                    }
                    else
                    {
                        StretchPoints(copy, held, by);
                    }

                    copies.Add(copy);
                }

                return copies;
            }

            foreach (CadPrompt prompt in Displacement(c, move, Stretched))
            {
                yield return prompt;
            }

            if (!move.Value.HasValue)
            {
                yield break;
            }

            GeoVector2 by = move.Value.Value;
            var planned = new List<CadEditRecord>();
            var stretched = new List<KeyValuePair<string, bool[]>>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                bool[] held = single.Contains(handle) ? null : Held(entity, inside);

                if (held != null && held.Length == 0)
                {
                    continue;
                }

                if (held == null || Array.TrueForAll(held, h => h))
                {
                    planned.Add(
                        new CadEditRecord(CadEditRecordKind.Transformed, handle, "Move", null, Values(by.X, by.Y))
                    );
                    stretched.Add(new KeyValuePair<string, bool[]>(handle, null));
                    continue;
                }

                if (!Array.Exists(held, h => h))
                {
                    continue;
                }

                if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
                {
                    c.Write(
                        "This "
                            + CadOwnerEditGate.Describe(entity)
                            + " belongs to the model and cannot be stretched here."
                    );
                    continue;
                }

                if (CadMlineEdit.IsMline(entity) && !StretchedMline((DxfUnknownEntity)entity, held, by).Any())
                {
                    continue;
                }

                planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, handle, "STRETCH"));
                stretched.Add(new KeyValuePair<string, bool[]>(handle, held));
            }

            if (planned.Count == 0)
            {
                yield break;
            }

            c.Apply(planned, s =>
            {
                foreach (KeyValuePair<string, bool[]> one in stretched)
                {
                    if (s.IsHandled(one.Key))
                    {
                        continue;
                    }

                    DxfEntity entity = s.Document.FindEntity(one.Key);

                    if (one.Value == null)
                    {
                        entity.TransformBy(GeoTransform3.Translation(new GeoVector3(by.X, by.Y, 0.0)));
                    }
                    else
                    {
                        if (entity is DxfRotatedDimension dimension)
                        {
                            OwnPicture(s.Database, dimension);
                            StretchPoints(entity, one.Value, by);
                            Redraw(dimension);
                            continue;
                        }

                        StretchPoints(entity, one.Value, by);
                    }
                }
            });
        }

        /// <summary>Adds what a selection found and says so as AutoCAD does: "2 found", with the total after the first, and any on a locked layer right after.</summary>
        private static void Found(CadCommandContext c, SortedSet<string> gathered, IReadOnlyList<string> found)
        {
            int before = gathered.Count;

            foreach (string handle in found)
            {
                gathered.Add(handle);
            }

            string line = CadCommandContext.Found(found.Count);

            if (before > 0)
            {
                line += ", " + gathered.Count.ToString(CultureInfo.InvariantCulture) + " total";
            }

            c.Write(line);
            c.ReportLocked(found);
        }

        /// <summary>Whether a point lies inside one of the windows or the polygons of STRETCH.</summary>
        private static bool InAny(List<DisplayBox> boxes, List<List<GeoPoint2>> polygons, GeoPoint3 point)
        {
            foreach (DisplayBox box in boxes)
            {
                if (box.Contains(point.X, point.Y))
                {
                    return true;
                }
            }

            foreach (List<GeoPoint2> ring in polygons)
            {
                bool odd = false;

                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    if (
                        (ring[i].Y > point.Y) != (ring[j].Y > point.Y)
                        && point.X
                            < (ring[j].X - ring[i].X) * (point.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X
                    )
                    {
                        odd = !odd;
                    }
                }

                if (odd)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Which points of an entity STRETCH moves, each true where it lies in a window: a line's two ends, a polyline's
        /// vertices, an arc's two ends, a linear dimension's two origins and the point of its line, a viewport's four corners; one point for an entity
        /// moved whole by it (a circle's or an ellipse's centre, the point a text, a block or a point is placed by); for any
        /// other entity one point, true where all of its box lies inside.
        /// </summary>
        private static bool[] Held(DxfEntity entity, Func<GeoPoint3, bool> inside)
        {
            switch (entity)
            {
                case DxfLine line:
                    return new[] { inside(line.StartPoint), inside(line.EndPoint) };
                case DxfPolyline polyline
                    when Math.Abs(Math.Abs(polyline.Normal.Z) - 1.0) <= Tolerance.Default.EqualVector:
                    var vertices = new bool[polyline.NumberOfVertices];

                    for (int i = 0; i < vertices.Length; i++)
                    {
                        vertices[i] = inside(polyline.GetPoint3dAt(i));
                    }

                    return vertices;
                case DxfArc arc when Math.Abs(Math.Abs(arc.Normal.Z) - 1.0) <= Tolerance.Default.EqualVector:
                    return new[] { inside(arc.StartPoint), inside(arc.EndPoint) };
                case DxfCircle circle:
                    return new[] { inside(circle.Center) };
                case DxfEllipse ellipse:
                    return new[] { inside(ellipse.Center) };
                case DxfDBText text:
                    return new[] { inside(text.Position) };
                case DxfMText mtext:
                    return new[] { inside(mtext.Location) };
                case DxfBlockReference insert:
                    return new[] { inside(insert.Position) };
                case DxfRotatedDimension rotated:
                    return new[]
                    {
                        inside(rotated.XLine1Point),
                        inside(rotated.XLine2Point),
                        inside(rotated.DimLinePoint),
                    };
                case DxfDBPoint point:
                    return new[] { inside(point.Position) };
                case DxfViewport frame when frame.NonRectClipEntity == null && !(frame.On && frame.Number == 1):
                {
                    // The four corners of its frame, from the lower left round counter-clockwise, as its grips lie.
                    GeoPoint3[] corners = FrameCorners(frame);
                    return new[] { inside(corners[0]), inside(corners[1]), inside(corners[2]), inside(corners[3]) };
                }

                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                {
                    IList<GeoPoint3> points = new DxfMlineBuilder(mline).Points;
                    var held = new bool[points.Count];

                    for (int i = 0; i < held.Length; i++)
                    {
                        held[i] = inside(points[i]);
                    }

                    return held;
                }

                case DxfUnknownEntity region
                    when region.DxfName == "REGION" && region.GetRegionShape() is DxfRegionShape shape:
                    // The stretch points of a region are the start of each curve of its loops (the centre of a whole circle or
                    // ellipse); AutoCAD moves the whole region where any one lies in a window, as it moves a circle by its centre.
                    return new[] { shape.Loops.SelectMany(l => l.Curves).Any(curve => inside(StretchPoint(curve))) };
                default:
                    GeoAabb3 box;

                    try
                    {
                        box = entity.GeometricExtents;
                    }
                    catch (Exception exception)
                        when (exception is InvalidOperationException || exception is NotSupportedException)
                    {
                        return new bool[0];
                    }

                    if (box.IsEmpty)
                    {
                        return new bool[0];
                    }

                    return new[]
                    {
                        inside(box.Min)
                            && inside(box.Max)
                            && inside(new GeoPoint3(box.Min.X, box.Max.Y, 0.0))
                            && inside(new GeoPoint3(box.Max.X, box.Min.Y, 0.0)),
                    };
            }
        }

        /// <summary>The corners of a viewport's frame, from the lower left round counter-clockwise.</summary>
        private static GeoPoint3[] FrameCorners(DxfViewport frame)
        {
            GeoPoint3 c = frame.CenterPoint;
            double w = frame.Width / 2.0;
            double h = frame.Height / 2.0;
            return new[]
            {
                new GeoPoint3(c.X - w, c.Y - h, 0.0),
                new GeoPoint3(c.X + w, c.Y - h, 0.0),
                new GeoPoint3(c.X + w, c.Y + h, 0.0),
                new GeoPoint3(c.X - w, c.Y + h, 0.0),
            };
        }

        /// <summary>The point of a curve of a region's loop that STRETCH holds: the centre of a whole circle or ellipse, else where the curve starts.</summary>
        private static GeoPoint3 StretchPoint(DxfCurve curve)
        {
            switch (curve)
            {
                case DxfCircle circle:
                    return circle.Center;
                case DxfEllipse ellipse when ellipse.Closed:
                    return ellipse.Center;
                default:
                    return curve.StartPoint;
            }
        }

        /// <summary>The lines a multiline stretched by the vertices held would break into, for the preview; none where two vertices would meet.</summary>
        private static IEnumerable<DxfEntity> StretchedMline(DxfUnknownEntity mline, bool[] held, GeoVector2 by)
        {
            var builder = new DxfMlineBuilder(mline);
            var moves = new Dictionary<int, GeoPoint3>();

            for (int i = 0; i < held.Length; i++)
            {
                if (held[i])
                {
                    GeoPoint3 at = builder.Points[i];
                    moves[i] = new GeoPoint3(at.X + by.X, at.Y + by.Y, at.Z);
                }
            }

            builder.MoveVertices(moves);

            try
            {
                return builder.Explode(builder.Build());
            }
            catch (ArgumentException)
            {
                return Array.Empty<DxfEntity>();
            }
        }

        /// <summary>Moves the points STRETCH holds of an entity it stretches: a line's ends, a polyline's vertices, an arc's ends, a linear dimension's points, a multiline's vertices.</summary>
        private static void StretchPoints(DxfEntity entity, bool[] held, GeoVector2 by)
        {
            switch (entity)
            {
                case DxfLine line:
                    if (held[0])
                    {
                        line.StartPoint = new GeoPoint3(
                            line.StartPoint.X + by.X,
                            line.StartPoint.Y + by.Y,
                            line.StartPoint.Z
                        );
                    }

                    if (held[1])
                    {
                        line.EndPoint = new GeoPoint3(line.EndPoint.X + by.X, line.EndPoint.Y + by.Y, line.EndPoint.Z);
                    }

                    break;
                case DxfPolyline polyline:
                {
                    // In the plane of a polyline whose normal points down, x runs along the world's -x.
                    double across = polyline.Normal.Z < 0.0 ? -by.X : by.X;
                    int count = polyline.NumberOfVertices;
                    var chords = new double[count];

                    for (int i = 0; i < count; i++)
                    {
                        chords[i] = (polyline.GetPoint2dAt((i + 1) % count) - polyline.GetPoint2dAt(i)).Length;
                    }

                    for (int i = 0; i < held.Length; i++)
                    {
                        if (held[i])
                        {
                            GeoPoint2 at = polyline.GetPoint2dAt(i);
                            polyline.SetPointAt(i, new GeoPoint2(at.X + across, at.Y + by.Y));
                        }
                    }

                    // An arc with one end moved keeps its height off its chord, as AutoCAD 2021 stretches one: the half
                    // circle from (100, 200) to (100, 300) whose end goes to (100, 320) takes a bulge of 100 / 120.
                    for (int i = 0; i < (polyline.Closed ? count : count - 1); i++)
                    {
                        double bulge = polyline.GetBulgeAt(i);

                        if (bulge == 0.0 || held[i] == held[(i + 1) % count])
                        {
                            continue;
                        }

                        double chord = (polyline.GetPoint2dAt((i + 1) % count) - polyline.GetPoint2dAt(i)).Length;

                        if (chord <= 1E-12)
                        {
                            polyline.SetBulgeAt(i, 0.0);
                            continue;
                        }

                        double scaled = bulge * chords[i] / chord;
                        polyline.SetBulgeAt(i, double.IsNaN(scaled) || double.IsInfinity(scaled) ? 0.0 : scaled);
                    }

                    break;
                }

                case DxfRotatedDimension rotated:
                {
                    var step = new GeoVector3(by.X, by.Y, 0.0);
                    rotated.XLine1Point = held[0] ? rotated.XLine1Point + step : rotated.XLine1Point;
                    rotated.XLine2Point = held[1] ? rotated.XLine2Point + step : rotated.XLine2Point;
                    GeoPoint3 line = held[2] ? rotated.DimLinePoint + step : rotated.DimLinePoint;

                    // The dimension line's point kept where AutoCAD 2021 keeps it, square across from the second origin.
                    var square = new GeoVector3(-Math.Sin(rotated.Rotation), Math.Cos(rotated.Rotation), 0.0);
                    double off = (line - rotated.XLine2Point).X * square.X + (line - rotated.XLine2Point).Y * square.Y;
                    rotated.DimLinePoint = rotated.XLine2Point + square * off;
                    break;
                }

                case DxfArc arc:
                    StretchArc(arc, held[0] ? by : default, held[1] ? by : default);
                    break;
                case DxfViewport frame:
                {
                    // The frame becomes the box of its corners as moved, the model standing still on the sheet (AutoCAD 2021): a
                    // window about one corner, or the two on one side, resizes it; one about all four moves it whole, elsewhere.
                    GeoPoint3[] corners = FrameCorners(frame);
                    double minX = double.MaxValue,
                        minY = double.MaxValue,
                        maxX = double.MinValue,
                        maxY = double.MinValue;

                    for (int i = 0; i < corners.Length; i++)
                    {
                        double x = corners[i].X + (held[i] ? by.X : 0.0);
                        double y = corners[i].Y + (held[i] ? by.Y : 0.0);
                        minX = Math.Min(minX, x);
                        minY = Math.Min(minY, y);
                        maxX = Math.Max(maxX, x);
                        maxY = Math.Max(maxY, y);
                    }

                    double least = Tolerance.Default.EqualPoint;

                    if (maxX - minX > least && maxY - minY > least)
                    {
                        frame.FitFrame(minX, minY, maxX, maxY);
                    }

                    break;
                }
                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                {
                    // The vertices inside move together, as AutoCAD 2021's MoveVertexAt moves each: cuts kept where a segment keeps its way.
                    var builder = new DxfMlineBuilder(mline);
                    var moves = new Dictionary<int, GeoPoint3>();

                    for (int i = 0; i < held.Length; i++)
                    {
                        if (held[i])
                        {
                            GeoPoint3 at = builder.Points[i];
                            moves[i] = new GeoPoint3(at.X + by.X, at.Y + by.Y, at.Z);
                        }
                    }

                    builder.MoveVertices(moves);
                    builder.Rebuild(mline);
                    break;
                }
            }
        }

        /// <summary>
        /// Moves the ends of an arc, drawing it anew through them in its plane and its sense with the height of its middle off its
        /// chord kept, as AutoCAD 2021 stretches one: the arc of radius 10 from (100, 25) to (90, 35) whose start goes to
        /// (150, 25) keeps 2.929 and takes a radius of 159.37. An arc whose ends would meet moves whole by its start's move.
        /// </summary>
        private static void StretchArc(DxfArc arc, GeoVector2 start, GeoVector2 end)
        {
            GeoPoint3 from = arc.StartPoint;
            GeoPoint3 to = arc.EndPoint;
            GeoPoint3 middle = arc.GetPointAtParameter((arc.StartParam + arc.EndParam) / 2.0);
            double cx = to.X - from.X,
                cy = to.Y - from.Y;
            double chord = Math.Sqrt(cx * cx + cy * cy);
            var a = new GeoPoint3(from.X + start.X, from.Y + start.Y, from.Z);
            var b = new GeoPoint3(to.X + end.X, to.Y + end.Y, to.Z);
            double nx = b.X - a.X,
                ny = b.Y - a.Y;
            double reach = Math.Sqrt(nx * nx + ny * ny);

            if (!(chord > 0.0) || !(reach > Tolerance.Default.EqualPoint))
            {
                arc.TransformBy(GeoTransform3.Translation(new GeoVector3(start.X, start.Y, 0.0)));
                return;
            }

            // The height of the middle off the chord, signed to the left of the chord from the start to the end, kept.
            double height =
                ((middle.X - (from.X + to.X) / 2.0) * -cy + (middle.Y - (from.Y + to.Y) / 2.0) * cx) / chord;
            double absHeight = Math.Abs(height);
            double half = reach / 2.0;
            double radius = absHeight > 0.0 ? (half * half + height * height) / (2.0 * absHeight) : double.NaN;
            double lx = -ny / reach,
                ly = nx / reach;
            double off = height - Math.Sign(height) * radius;
            double centreX = (a.X + b.X) / 2.0 + lx * off;
            double centreY = (a.Y + b.Y) / 2.0 + ly * off;

            if (
                !(radius > 0.0)
                || double.IsNaN(radius)
                || double.IsInfinity(radius)
                || double.IsNaN(centreX)
                || double.IsInfinity(centreX)
                || double.IsNaN(centreY)
                || double.IsInfinity(centreY)
            )
            {
                arc.TransformBy(GeoTransform3.Translation(new GeoVector3(start.X, start.Y, 0.0)));
                return;
            }

            var centre = new GeoPoint2(centreX, centreY);
            double startAngle = Math.Atan2(a.Y - centre.Y, a.X - centre.X);
            double endAngle = Math.Atan2(b.Y - centre.Y, b.X - centre.X);
            arc.Center = new GeoPoint3(centre.X, centre.Y, arc.Center.Z);
            arc.Radius = radius;

            if (arc.Normal.Z < 0.0)
            {
                // About a normal pointing down the plane's x is the world's -x: an angle there is a half turn less the world's.
                arc.StartAngle = Turn(Math.PI - startAngle);
                arc.EndAngle = Turn(Math.PI - endAngle);
            }
            else
            {
                arc.StartAngle = Turn(startAngle);
                arc.EndAngle = Turn(endAngle);
            }
        }

        private static IEnumerable<CadPrompt> Align(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsWithEcho(false))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint("Specify first source point");

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 p1 = c.Input.Point;

            // The objects moved by the one pair, as they are moved where no second pair is given.
            yield return CadPrompt
                .ForPoint("Specify first destination point", p1)
                .Previewing(
                    CadPreview.MovingOne(
                        c,
                        c.Selected,
                        input =>
                            CadPreview.Flat(
                                GeoTransform3.Translation(
                                    new GeoVector3(input.Point.X - p1.X, input.Point.Y - p1.Y, 0.0)
                                )
                            ),
                        true
                    )
                );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 q1 = c.Input.Point;
            yield return CadPrompt.ForPoint("Specify second source point");

            if (!c.Input.IsPoint)
            {
                // One pair moves the objects, as MOVE does.
                Transform(
                    c,
                    c.Selected,
                    GeoTransform3.Translation(new GeoVector3(q1.X - p1.X, q1.Y - p1.Y, 0.0)),
                    false,
                    "Move",
                    Values(q1.X - p1.X, q1.Y - p1.Y)
                );
                yield break;
            }

            GeoPoint2 p2 = c.Input.Point;
            double tolerance = c.Session.Tolerance.EqualPoint;

            // The objects moved and turned by the two pairs, as they are where the third is not given and they are not scaled.
            yield return CadPrompt
                .ForPoint("Specify second destination point", p2)
                .Previewing(
                    CadPreview.MovingOne(
                        c,
                        c.Selected,
                        input =>
                            (p2 - p1).Length > tolerance && (input.Point - q1).Length > tolerance
                                ? CadPreview.Flat(Aligned(p1, q1, p2, input.Point))
                                : (Affine2?)null,
                        true
                    )
                );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 q2 = c.Input.Point;

            if ((p2 - p1).Length <= tolerance || (q2 - q1).Length <= tolerance)
            {
                c.Write("The source and destination points of a pair cannot be one point.");
                yield break;
            }

            GeoTransform3 moved = Aligned(p1, q1, p2, q2);
            yield return CadPrompt.ForPoint("Specify third source point or", null, null, "continue");

            if (c.Input.IsPoint)
            {
                GeoPoint2 p3 = c.Input.Point;
                yield return CadPrompt.ForPoint("Specify third destination point", p3);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 q3 = c.Input.Point;
                double sourceDist = Cross(p2 - p1, p3 - p1) / (p2 - p1).Length;
                double targetDist = Cross(q2 - q1, q3 - q1) / (q2 - q1).Length;

                // Three pairs in the plan turn the objects over the line of the first two where the third lies across it.
                if (
                    Math.Abs(sourceDist) > tolerance
                    && Math.Abs(targetDist) > tolerance
                    && sourceDist * targetDist < 0.0
                )
                {
                    GeoVector2 axis = q2 - q1;
                    moved =
                        GeoTransform3.RotationAxis(P3(q1), new GeoVector3(axis.X, axis.Y, 0.0).Normalize(), Math.PI)
                        * moved;
                }
            }
            else if (c.Input.IsNone)
            {
                yield return CadPrompt.ForKeyword(
                    "Scale objects based on alignment points?",
                    new[] { "Yes", "No" },
                    "N"
                );

                if (c.Input.Is("Yes"))
                {
                    moved = GeoTransform3.Scaling(P3(q1), (q2 - q1).Length / (p2 - p1).Length) * moved;
                }
            }
            else
            {
                yield break;
            }

            var free = new List<string>();

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
                {
                    c.Write(
                        "This "
                            + CadOwnerEditGate.Describe(entity)
                            + " belongs to the model and cannot be aligned here."
                    );
                    continue;
                }

                free.Add(handle);
            }

            if (free.Count > 0)
            {
                Transform(c, free, moved, false, "Align");
            }
        }

        /// <summary>The move ALIGN makes of two pairs of points: the first source onto the first destination, then turned about it so that the line of the sources lies along the line of the destinations.</summary>
        private static GeoTransform3 Aligned(GeoPoint2 p1, GeoPoint2 q1, GeoPoint2 p2, GeoPoint2 q2)
        {
            double turn = Math.Atan2((q2 - q1).Y, (q2 - q1).X) - Math.Atan2((p2 - p1).Y, (p2 - p1).X);
            return GeoTransform3.RotationAxis(P3(q1), Up, turn)
                * GeoTransform3.Translation(new GeoVector3(q1.X - p1.X, q1.Y - p1.Y, 0.0));
        }
    }
}
