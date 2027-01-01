using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// EXTRIM, the Express Tools command: one object is picked as the cutting edge, then the side to trim on, and every curve
    /// that crosses the edge, on a layer shown and not locked, loses its parts on that side. Picking a circle and then a
    /// point outside it keeps of each line through the circle only the chord inside.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Extrim(CadCommandContext c)
        {
            CadPrompt ask = CadPrompt.ForEntity(CadTexts.Get("cmd.extrim.pick-a-polyline-line-circle-arc"));
            DxfEntity picked = null;
            DxfCurve edge = null;

            while (edge == null)
            {
                yield return ask;

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                picked = c.Document.FindEntity(c.Input.Handles[0]);
                edge = EdgeOf(c, picked);
            }

            var sides = new EdgeSides(edge, Slack(c));

            if (sides.IsEmpty)
            {
                c.Write(CadTexts.Get("cmd.extrim.the-cutting-edge-has-no-length"));
                yield break;
            }

            c.Write(CadCommandContext.Found(1));
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.extrim.specify-the-side-to-trim-on"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 side = c.Input.Point;
            bool sideIsWithin = sides.IsWithin(side);
            string edgeHandle = picked.Handle;
            DisplayBox box = BoxOf(c, edge);

            foreach (DxfEntity near in Near(c, box, edgeHandle, null, false, null).ToList())
            {
                if (
                    !(near is DxfCurve curve)
                    || (curve is DxfHelix coil && coil.Turns <= 0.0)
                    || curve.Handle == edgeHandle
                )
                {
                    continue;
                }

                if (
                    !IsShownLayer(c, curve)
                    || c.Unlocked(new[] { curve.Handle }, out _, true).Count == 0
                    || TrimmedOnSide(c, curve, sides, sideIsWithin) is not List<DxfCurve> kept
                )
                {
                    continue;
                }

                string handle = curve.Handle;
                Splits(c, "trimmed", () =>
                    kept.Count == 0 ? EraseAll(c, new[] { handle }) : Replace(c, handle, kept, "Trim")
                );
            }
        }

        // Whether an object's layer is on and thawed, here and in the viewport worked through: a fence selects no other.
        private static bool IsShownLayer(CadCommandContext c, DxfEntity entity) =>
            !c.Document.IsLayerFrozenInWorkingSpace(entity.Layer)
            && !(c.Database.LayerTable.Has(entity.Layer) && c.Database.LayerTable[entity.Layer].IsOff);

        /// <summary>The curve an object cuts by: itself, or for a text or an image the frame round it; null for another object.</summary>
        private static DxfCurve EdgeOf(CadCommandContext c, DxfEntity picked)
        {
            if (
                picked is DxfLine
                || picked is DxfCircle
                || picked is DxfArc
                || picked is DxfEllipse
                || picked is DxfPolyline
                || picked is DxfPolyline2d
                || picked is DxfSpline
                || picked is DxfHelix
            )
            {
                return (DxfCurve)picked;
            }

            if (picked is DxfRasterImage image)
            {
                return FrameOf(image.GetVertices().Select(v => new GeoPoint2(v.X, v.Y)).ToList());
            }

            if (!(picked is DxfDBText || picked is DxfMText))
            {
                return null;
            }

            // The box of the words as they read level, turned back with them: the frame of a turned text turns with it.
            double turn = ReadingAngle(picked);
            var up = new GeoVector3(0, 0, 1);
            GeoAabb3 box;

            using (var measures = new CadDocument.TextMeasures(c.Document))
            {
                box = measures.ExtentsOf(picked, GeoTransform3.RotationAxis(GeoPoint3.Origin, up, -turn), c.Database);
            }

            if (box.IsEmpty || box.Max.X - box.Min.X <= Slack(c) || box.Max.Y - box.Min.Y <= Slack(c))
            {
                return null;
            }

            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            return FrameOf(
                new[]
                {
                    new GeoPoint2(box.Min.X, box.Min.Y),
                    new GeoPoint2(box.Max.X, box.Min.Y),
                    new GeoPoint2(box.Max.X, box.Max.Y),
                    new GeoPoint2(box.Min.X, box.Max.Y),
                }
                    .Select(at => new GeoPoint2(at.X * cos - at.Y * sin, at.X * sin + at.Y * cos))
                    .ToList()
            );
        }

        private static DxfPolyline FrameOf(IReadOnlyList<GeoPoint2> corners)
        {
            var frame = new DxfPolyline { Closed = true };

            for (int i = 0; i < corners.Count; i++)
            {
                frame.AddVertexAt(i, corners[i], 0.0, 0.0, 0.0);
            }

            return frame;
        }

        /// <summary>
        /// The straight sides and arcs of an edge, indexed by their boxes, so that a notch 10 wide in an outline 6000 wide is
        /// seen and 4 000 curves are trimmed by 5 000 sides in under a second. Of a closed edge the sides of it are within and
        /// without, of an open one left and right. An ellipse or a spline is followed by chords no further than a
        /// ten-thousandth from it.
        /// </summary>
        private sealed class EdgeSides
        {
            // Each side of the edge from A to B, an arc where the bulge is not 0.
            private readonly List<(GeoPoint2 A, GeoPoint2 B, double Bulge)> _sides =
                new List<(GeoPoint2 A, GeoPoint2 B, double Bulge)>();
            private readonly DxfCurve _edge;
            private readonly bool _closed;
            private readonly double _near;

            // Whether the sides are the edge itself, level, and not chords of it: then a curve is met side by side.
            private readonly bool _exact = true;
            private readonly CadRTree _tree;
            private readonly List<int> _hits = new List<int>();
            private readonly DxfCurve[] _entities;

            // How far the first look round a point goes: the size of a side on the average.
            private readonly double _reach;

            internal EdgeSides(DxfCurve edge, double near)
            {
                _edge = edge;
                _closed = edge.Closed;
                _near = near;
                DxfPolyline light = edge as DxfPolyline ?? (edge is DxfPolyline2d heavy ? LightweightOf(heavy) : null);

                if (light != null && Math.Abs(Math.Abs(light.Normal.Z) - 1.0) <= 1E-9)
                {
                    int count = light.NumberOfVertices;

                    for (int i = 0; i < (light.Closed ? count : count - 1); i++)
                    {
                        // A polyline seen from behind turns its arcs the other way.
                        double bulge = light.Normal.Z < 0.0 ? -light.GetBulgeAt(i) : light.GetBulgeAt(i);
                        Add(Flat(light.GetPoint3dAt(i)), Flat(light.GetPoint3dAt((i + 1) % count)), bulge);
                    }

                    _closed = light.Closed;
                }
                else if (edge is DxfCircle circle && Math.Abs(Math.Abs(circle.Normal.Z) - 1.0) <= 1E-9)
                {
                    var west = new GeoPoint2(circle.Center.X - circle.Radius, circle.Center.Y);
                    var east = new GeoPoint2(circle.Center.X + circle.Radius, circle.Center.Y);
                    Add(west, east, 1.0);
                    Add(east, west, 1.0);
                }
                else if (edge is DxfArc arc && Math.Abs(Math.Abs(arc.Normal.Z) - 1.0) <= 1E-9)
                {
                    double sweep = arc.EndAngle - arc.StartAngle;
                    sweep = sweep <= 0.0 ? sweep + 2.0 * Math.PI : sweep;
                    double bulge = Math.Tan(sweep / 4.0);
                    Add(
                        Flat(arc.GetPointAtDist(0.0)),
                        Flat(arc.GetPointAtDist(arc.GetDistanceAtParameter(arc.EndParam))),
                        arc.Normal.Z < 0.0 ? -bulge : bulge
                    );
                }
                else
                {
                    _exact = edge is DxfLine level && Math.Abs(level.StartPoint.Z - level.EndPoint.Z) <= near;
                    Follow(edge);
                }

                var boxes = new double[4 * _sides.Count];
                double sizes = 0.0;

                for (int i = 0; i < _sides.Count; i++)
                {
                    BoxOf(_sides[i], boxes, 4 * i);
                    sizes += boxes[4 * i + 2] - boxes[4 * i] + boxes[4 * i + 3] - boxes[4 * i + 1];
                }

                _tree = new CadRTree(boxes, _sides.Count);
                _entities = new DxfCurve[_sides.Count];
                _reach = _sides.Count == 0 ? 0.0 : Math.Max(near, sizes / _sides.Count);
            }

            internal bool IsEmpty => _sides.Count == 0;

            private static GeoPoint2 Flat(GeoPoint3 point) => new GeoPoint2(point.X, point.Y);

            private void Add(GeoPoint2 a, GeoPoint2 b, double bulge)
            {
                if (Math.Abs(a.X - b.X) > _near || Math.Abs(a.Y - b.Y) > _near)
                {
                    _sides.Add((a, b, bulge));
                }
            }

            private void Follow(DxfCurve edge)
            {
                double length = edge.GetDistanceAtParameter(edge.EndParam);

                if (edge is DxfLine)
                {
                    Add(Flat(edge.GetPointAtDist(0.0)), Flat(edge.GetPointAtDist(length)), 0.0);
                    return;
                }

                const int parts = 64;
                GeoPoint2 from = Flat(edge.GetPointAtDist(0.0));

                for (int i = 0; i < parts; i++)
                {
                    double end = i == parts - 1 ? length : length * (i + 1) / parts;
                    GeoPoint2 to = Flat(edge.GetPointAtDist(end));
                    Halve(edge, length * i / parts, from, end, to, 0);
                    from = to;
                }
            }

            private void Halve(DxfCurve edge, double start, GeoPoint2 from, double end, GeoPoint2 to, int depth)
            {
                double middle = (start + end) / 2.0;
                GeoPoint2 at = Flat(edge.GetPointAtDist(middle));
                double offX = at.X - (from.X + to.X) / 2.0;
                double offY = at.Y - (from.Y + to.Y) / 2.0;

                if (depth < 14 && offX * offX + offY * offY > 1E-8)
                {
                    Halve(edge, start, from, middle, at, depth + 1);
                    Halve(edge, middle, at, end, to, depth + 1);
                    return;
                }

                Add(from, to, 0.0);
            }

            private static void Circle(
                (GeoPoint2 A, GeoPoint2 B, double Bulge) side,
                out double centreX,
                out double centreY,
                out double radius
            )
            {
                double chordX = side.B.X - side.A.X;
                double chordY = side.B.Y - side.A.Y;
                double offset = (1.0 - side.Bulge * side.Bulge) / (4.0 * side.Bulge);
                centreX = (side.A.X + side.B.X) / 2.0 - chordY * offset;
                centreY = (side.A.Y + side.B.Y) / 2.0 + chordX * offset;
                radius = Math.Sqrt(
                    (side.A.X - centreX) * (side.A.X - centreX) + (side.A.Y - centreY) * (side.A.Y - centreY)
                );
            }

            // Whether a point of an arc's circle lies on the arc's side of its chord.
            private static bool OnArc((GeoPoint2 A, GeoPoint2 B, double Bulge) side, double x, double y) =>
                side.Bulge * ((side.B.X - side.A.X) * (y - side.A.Y) - (side.B.Y - side.A.Y) * (x - side.A.X)) <= 0.0;

            private static void BoxOf((GeoPoint2 A, GeoPoint2 B, double Bulge) side, double[] boxes, int at)
            {
                double minX = Math.Min(side.A.X, side.B.X);
                double minY = Math.Min(side.A.Y, side.B.Y);
                double maxX = Math.Max(side.A.X, side.B.X);
                double maxY = Math.Max(side.A.Y, side.B.Y);

                if (side.Bulge != 0.0)
                {
                    Circle(side, out double x, out double y, out double radius);
                    minX = OnArc(side, x - radius, y) ? x - radius : minX;
                    maxX = OnArc(side, x + radius, y) ? x + radius : maxX;
                    minY = OnArc(side, x, y - radius) ? y - radius : minY;
                    maxY = OnArc(side, x, y + radius) ? y + radius : maxY;
                }

                boxes[at] = minX;
                boxes[at + 1] = minY;
                boxes[at + 2] = maxX;
                boxes[at + 3] = maxY;
            }

            // The sides whose boxes meet a box, in the order of the edge.
            private List<int> Search(double minX, double minY, double maxX, double maxY)
            {
                _hits.Clear();
                _tree.Search(minX, minY, maxX, maxY, _hits);
                _hits.Sort();
                return _hits;
            }

            private List<int> Round(GeoPoint2 point, double reach) =>
                Search(point.X - reach, point.Y - reach, point.X + reach, point.Y + reach);

            /// <summary>Gets how far a point is from a side, and the point of the side nearest it.</summary>
            private static double Distance(
                (GeoPoint2 A, GeoPoint2 B, double Bulge) side,
                GeoPoint2 point,
                out GeoPoint2 on
            )
            {
                if (side.Bulge == 0.0)
                {
                    double chordX = side.B.X - side.A.X;
                    double chordY = side.B.Y - side.A.Y;
                    double t =
                        ((point.X - side.A.X) * chordX + (point.Y - side.A.Y) * chordY)
                        / (chordX * chordX + chordY * chordY);
                    t = Math.Max(0.0, Math.Min(1.0, t));
                    on = new GeoPoint2(side.A.X + chordX * t, side.A.Y + chordY * t);
                }
                else
                {
                    Circle(side, out double x, out double y, out double radius);
                    double outX = point.X - x;
                    double outY = point.Y - y;
                    double away = Math.Sqrt(outX * outX + outY * outY);

                    // From the centre every point of the arc is as near: its end does for one.
                    on = away > 0.0 ? new GeoPoint2(x + outX / away * radius, y + outY / away * radius) : side.A;

                    // Off the arc's side of its chord the foot is on the other part of the circle: an end is nearest.
                    if (!OnArc(side, on.X, on.Y))
                    {
                        on = Square(point, side.A) <= Square(point, side.B) ? side.A : side.B;
                    }
                }

                return Math.Sqrt(Square(point, on));
            }

            private static double Square(GeoPoint2 a, GeoPoint2 b) =>
                (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

            // The way a side runs at a point of it, of length 1.
            private static GeoVector2 Way((GeoPoint2 A, GeoPoint2 B, double Bulge) side, GeoPoint2 at)
            {
                if (side.Bulge == 0.0)
                {
                    double length = Math.Sqrt(Square(side.A, side.B));
                    return new GeoVector2((side.B.X - side.A.X) / length, (side.B.Y - side.A.Y) / length);
                }

                Circle(side, out double x, out double y, out double radius);
                double turn = side.Bulge > 0.0 ? 1.0 : -1.0;
                return new GeoVector2(-turn * (at.Y - y) / radius, turn * (at.X - x) / radius);
            }

            /// <summary>Gets whether a point is on the edge itself, and so on neither side of it.</summary>
            internal bool IsOn(GeoPoint2 point) =>
                Round(point, _near).Any(i => Distance(_sides[i], point, out _) <= _near);

            /// <summary>Gets whether a point is within a closed edge, or on the left of an open one.</summary>
            internal bool IsWithin(GeoPoint2 point)
            {
                if (!_closed)
                {
                    return IsLeft(point);
                }

                // Moved a hair off any line through two corners, which the ray and the chords cannot judge.
                var at = new GeoPoint2(point.X + 7.1E-8, point.Y + 6.3E-8);
                bool inside = false;

                // The even-odd rule on the chords to the right of the point, and each arc's part between it and its chord added
                // or taken away.
                foreach (int i in Search(at.X, at.Y, double.MaxValue, at.Y))
                {
                    (GeoPoint2 A, GeoPoint2 B, double Bulge) side = _sides[i];

                    if (
                        (side.A.Y > at.Y) != (side.B.Y > at.Y)
                        && at.X < (side.B.X - side.A.X) * (at.Y - side.A.Y) / (side.B.Y - side.A.Y) + side.A.X
                    )
                    {
                        inside = !inside;
                    }

                    if (side.Bulge == 0.0)
                    {
                        continue;
                    }

                    Circle(side, out double x, out double y, out double radius);

                    if (OnArc(side, at.X, at.Y) && Square(at, new GeoPoint2(x, y)) < radius * radius)
                    {
                        inside = !inside;
                    }
                }

                return inside;
            }

            // Judged by the one side nearest the point; where the nearest of it is a corner, with the side it shares it with.
            private bool IsLeft(GeoPoint2 point)
            {
                double reach = _reach;
                double least;

                while (true)
                {
                    List<int> hits = Round(point, reach);
                    least =
                        hits.Count == 0 ? double.PositiveInfinity : hits.Min(i => Distance(_sides[i], point, out _));

                    if (least <= reach)
                    {
                        break;
                    }

                    reach = double.IsPositiveInfinity(least) ? reach * 4.0 : least;
                }

                int nearest = Round(point, least + _near)
                    .First(i => Distance(_sides[i], point, out _) <= least + _near);
                (GeoPoint2 A, GeoPoint2 B, double Bulge) side = _sides[nearest];
                Distance(side, point, out GeoPoint2 foot);
                bool atStart = Square(foot, side.A) <= _near * _near;
                bool atEnd = Square(foot, side.B) <= _near * _near;

                if (side.Bulge != 0.0 && !atStart && !atEnd)
                {
                    // Left of an arc that runs anticlockwise is within its circle.
                    Circle(side, out double x, out double y, out double radius);
                    return side.Bulge > 0.0 == Square(point, new GeoPoint2(x, y)) < radius * radius;
                }

                GeoVector2 way = Way(side, foot);
                double leftX = -way.Y;
                double leftY = way.X;
                int other =
                    atStart ? nearest - 1
                    : atEnd ? nearest + 1
                    : -1;

                if (
                    other >= 0
                    && other < _sides.Count
                    && Square(atStart ? _sides[other].B : _sides[other].A, foot) <= _near * _near
                )
                {
                    GeoVector2 next = Way(_sides[other], foot);
                    leftX -= next.Y;
                    leftY += next.X;
                }

                return (point.X - foot.X) * leftX + (point.Y - foot.Y) * leftY > 0.0;
            }

            /// <summary>Gets where a curve meets the edge, seen from above: only the sides near the curve are asked.</summary>
            internal IReadOnlyList<GeoPoint3> Meetings(DxfCurve curve)
            {
                double? z = ConstantZOf(curve, null);

                if (!_exact || z == null || curve is DxfRay || curve is DxfXline)
                {
                    return Meet(curve, _edge, false, GeoVector3.ZAxis, null, z);
                }

                GeoAabb3 box = curve.GeometricExtents;
                var points = new List<GeoPoint3>();

                foreach (int i in Search(box.Min.X - _near, box.Min.Y - _near, box.Max.X + _near, box.Max.Y + _near))
                {
                    points.AddRange(Meet(curve, SideAt(i, z.Value), false));
                }

                return points;
            }

            // A side as a line or an arc of its own at a height, made once.
            private DxfCurve SideAt(int index, double z)
            {
                if (_entities[index] is DxfCurve made && made.GeometricExtents.Min.Z == z)
                {
                    return made;
                }

                (GeoPoint2 A, GeoPoint2 B, double Bulge) side = _sides[index];

                if (side.Bulge == 0.0)
                {
                    return _entities[index] = new DxfLine(
                        new GeoPoint3(side.A.X, side.A.Y, z),
                        new GeoPoint3(side.B.X, side.B.Y, z)
                    );
                }

                Circle(side, out double x, out double y, out double radius);
                double first = Math.Atan2(side.A.Y - y, side.A.X - x);
                double last = Math.Atan2(side.B.Y - y, side.B.X - x);
                return _entities[index] = new DxfArc(
                    new GeoPoint3(x, y, z),
                    radius,
                    side.Bulge > 0.0 ? first : last,
                    side.Bulge > 0.0 ? last : first
                );
            }
        }

        /// <summary>
        /// The pieces left of a curve once those on the side asked are taken out; null where nothing is taken out, or the
        /// curve cannot be cut. The side is judged once, right beside each place the curve passes through the edge: a piece
        /// goes where it starts or ends on the side asked there, wherever it wanders after. A piece that only touches the
        /// edge at both ends stays, as AutoCAD 2021 keeps the 0 to 5 of a line that touches a tip at 5 and crosses at 10.
        /// </summary>
        private static List<DxfCurve> TrimmedOnSide(CadCommandContext c, DxfCurve curve, EdgeSides sides, bool side)
        {
            double eps = Slack(c);
            IReadOnlyList<GeoPoint3> meetings = sides.Meetings(curve);
            Span(curve, out double start, out double length);
            var distances = new List<double>();

            foreach (GeoPoint3 meeting in meetings)
            {
                double? d = DistanceOf(curve, meeting);

                if (d.HasValue && (curve.Closed || (d.Value > start + eps && d.Value < length - eps)))
                {
                    distances.Add(curve.Closed && d.Value >= length - eps ? 0.0 : d.Value);
                }
            }

            distances.Sort();

            for (int i = distances.Count - 1; i > 0; i--)
            {
                if (distances[i] - distances[i - 1] <= eps)
                {
                    distances.RemoveAt(i);
                }
            }

            if (distances.Count < (curve.Closed ? 2 : 1))
            {
                return null;
            }

            try
            {
                int cuts = distances.Count;
                // Which side the curve is on just before and just after each cut: true within (or left), null on the edge.
                var before = new bool?[cuts];
                var after = new bool?[cuts];

                for (int i = 0; i < cuts; i++)
                {
                    double d = distances[i];
                    double back =
                        i > 0 ? d - distances[i - 1]
                        : curve.Closed ? d - distances[cuts - 1] + length
                        : d - start;
                    double forth =
                        i < cuts - 1 ? distances[i + 1] - d
                        : curve.Closed ? distances[0] + length - d
                        : length - d;
                    before[i] = Beside(curve, sides, d, -back / 2.0, length);
                    after[i] = Beside(curve, sides, d, forth / 2.0, length);
                }

                // A cut the curve only touches the edge at takes nothing out by itself.
                bool Takes(int cut, bool? here) =>
                    (before[cut] == null || after[cut] == null || before[cut] != after[cut]) && here == side;

                // Piece i of an open curve runs from cut i - 1 to cut i; of a closed one, from cut i to cut i + 1.
                int count = curve.Closed ? cuts : cuts + 1;
                var gone = new bool[count];

                for (int i = 0; i < count; i++)
                {
                    int from = curve.Closed ? i : i - 1;
                    int to = curve.Closed ? (i + 1) % cuts : i;
                    gone[i] = (from >= 0 && Takes(from, after[from])) || (to < cuts && Takes(to, before[to]));
                }

                // Pieces alike side by side stay one: the curve is cut only where one goes and the next stays.
                List<int> passed = Enumerable
                    .Range(0, cuts)
                    .Where(i => curve.Closed ? gone[(i + count - 1) % count] != gone[i] : gone[i] != gone[i + 1])
                    .ToList();

                if (passed.Count < (curve.Closed ? 2 : 1))
                {
                    // One piece alone: taken out whole, or kept whole.
                    return gone.All(g => g) ? new List<DxfCurve>() : null;
                }

                IReadOnlyList<DxfCurve> pieces = Cut(curve, passed.Select(i => distances[i]).ToList());
                var kept = new List<DxfCurve>();

                for (int j = 0; j < pieces.Count; j++)
                {
                    int first =
                        curve.Closed ? passed[j]
                        : j == 0 ? 0
                        : passed[j - 1] + 1;

                    if (!gone[first])
                    {
                        kept.Add(pieces[j]);
                    }
                }

                return kept.Count == pieces.Count ? null : kept;
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is ArgumentException
                )
            {
                return null;
            }
        }

        // The side of the point of a curve a little way from a cut (backwards for a negative reach), a hundredth of a
        // millimetre or half the piece where that is shorter; farther where that is still on the edge, as at a grazing cut.
        private static bool? Beside(DxfCurve curve, EdgeSides sides, double cut, double reach, double length)
        {
            double step = Math.Min(Math.Abs(reach), 0.01);

            while (true)
            {
                double d = cut + Math.Sign(reach) * step;

                if (curve.Closed)
                {
                    d =
                        d < 0.0 ? d + length
                        : d >= length ? d - length
                        : d;
                }

                GeoPoint3 point = curve.GetPointAtDist(d);
                var at = new GeoPoint2(point.X, point.Y);

                if (!sides.IsOn(at))
                {
                    return sides.IsWithin(at);
                }

                if (step >= Math.Abs(reach))
                {
                    return null;
                }

                step = Math.Min(Math.Abs(reach), step * 4.0);
            }
        }

        private static IReadOnlyList<DxfCurve> Cut(DxfCurve curve, IReadOnlyList<double> distances) =>
            curve.GetSplitCurves(distances.Select(curve.GetParameterAtDistance).ToList());
    }
}
