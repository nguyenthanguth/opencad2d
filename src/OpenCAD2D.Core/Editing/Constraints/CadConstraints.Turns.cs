using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // The turns AutoCAD 2021 makes before a solve, measured in accoreconsole. A row that asks for a direction has no slope
    // where the object stands at right angles to it, and Newton's method finds no way to go: a line from (200, 100) to
    // (200, 180) asked to be level was refused. The solve starts from the objects turned instead.
    internal static partial class CadConstraints
    {
        // The cosine of the error of a direction below which the solver has no way to tell which way to turn.
        private const double NoWay = 1E-3;

        // How far from the way asked a direction may be, as the sine of the angle, and be taken to run that way.
        private const double Aligned = 1E-9;

        // The sine of the angle of a corner at or below which its two sides run one line.
        private const double Straight = 1E-6;

        /// <summary>A line, the segment of a polyline, the baseline of a text or the major axis of an ellipse: where its two points stand in the numbers of its object.</summary>
        private readonly struct Axis
        {
            internal Axis(string handle, int segment, int start, int end)
            {
                Handle = handle;
                Segment = segment;
                Start = start;
                End = end;
            }

            internal string Handle { get; }

            internal int Segment { get; }

            internal int Start { get; }

            internal int End { get; }
        }

        private static bool TryAxis(Work work, CadRef r, out Axis axis)
        {
            axis = default;

            if (!work.Shapes.TryGetValue(r.Handle, out CadShape shape))
            {
                return false;
            }

            switch (shape.Kind)
            {
                case CadShapeKind.Line:
                case CadShapeKind.Text:
                case CadShapeKind.Ellipse:
                    axis = new Axis(r.Handle, -1, 0, 2);
                    return true;
                case CadShapeKind.Polyline:
                    if (r.Segment < 0 || r.Segment >= shape.Segments || shape.IsArc(r.Segment))
                    {
                        return false;
                    }

                    axis = new Axis(r.Handle, r.Segment, 2 * r.Segment, 2 * ((r.Segment + 1) % shape.Vertices));
                    return true;
                default:
                    return false;
            }
        }

        private static GeoPoint2 PointAt(Work work, string handle, int index)
        {
            double[] v = work.Shapes[handle].Values;
            return new GeoPoint2(v[index], v[index + 1]);
        }

        private static GeoVector2 DirectionOf(Work work, Axis axis) =>
            PointAt(work, axis.Handle, axis.End) - PointAt(work, axis.Handle, axis.Start);

        // The angle from one direction to another, the sense of the second left to the nearer of the two; a right angle where
        // neither is nearer goes to the second as it is given.
        private static double TurnTo(GeoVector2 from, GeoVector2 to)
        {
            double cross = from.X * to.Y - from.Y * to.X;
            double dot = from.X * to.X + from.Y * to.Y;

            if (dot < -NoWay * from.Length * to.Length)
            {
                cross = -cross;
                dot = -dot;
            }

            return Math.Abs(cross) <= Aligned * from.Length * to.Length ? 0.0 : Math.Atan2(cross, dot);
        }

        private static bool NoWayTo(GeoVector2 from, GeoVector2 to) =>
            Math.Abs(from.X * to.X + from.Y * to.Y) <= NoWay * from.Length * to.Length;

        // Puts the points at the indices given where they stand turned about a point, and keeps what stood there before.
        private static void Rotate(
            Work work,
            Dictionary<string, CadShape> before,
            string handle,
            IEnumerable<int> indices,
            GeoPoint2 about,
            double angle
        )
        {
            CadShape shape = work.Shapes[handle];
            var values = (double[])shape.Values.Clone();
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);

            foreach (int i in indices)
            {
                double x = shape.Values[i] - about.X;
                double y = shape.Values[i + 1] - about.Y;
                values[i] = about.X + x * cos - y * sin;
                values[i + 1] = about.Y + x * sin + y * cos;
            }

            Replace(work, before, handle, shape.WithValues(values));
        }

        private static void Replace(Work work, Dictionary<string, CadShape> before, string handle, CadShape shape)
        {
            if (!before.ContainsKey(handle))
            {
                before.Add(handle, work.Shapes[handle]);
            }

            work.Shapes[handle] = shape;
        }

        /// <summary>Puts back the objects a turn replaced, once the solve is made.</summary>
        internal static void RestoreTurned(Work work, Dictionary<string, CadShape> before)
        {
            foreach (KeyValuePair<string, CadShape> pair in before)
            {
                work.Shapes[pair.Key] = pair.Value;
            }
        }

        // The numbers of an object that are the x of a point, the y following.
        private static IEnumerable<int> PointsOfShape(CadShape shape)
        {
            switch (shape.Kind)
            {
                case CadShapeKind.Line:
                    return new[] { 0, 2 };
                case CadShapeKind.Circle:
                    return new[] { 0 };
                case CadShapeKind.Arc:
                    return new[] { 0, 3, 5 };
                case CadShapeKind.Polyline:
                    return Enumerable.Range(0, shape.Vertices).Select(i => 2 * i);
                case CadShapeKind.Ellipse when shape.Values.Length > 5:
                    return new[] { 0, 2, 5, 7 };
                case CadShapeKind.Ellipse:
                case CadShapeKind.Text:
                    return new[] { 0, 2 };
                default:
                    return Enumerable.Range(0, shape.Values.Length / 2).Select(i => 2 * i);
            }
        }

        private static bool On(CadRef r, Axis axis) =>
            string.Equals(r.Handle, axis.Handle, StringComparison.OrdinalIgnoreCase)
            && (axis.Segment < 0 || r.Segment == axis.Segment);

        // Whether a level or upright constraint holds the direction of an axis.
        private static bool IsLevelled(Work work, Axis axis, CadGeoConstraint but) =>
            work.Set.Geometric.Any(g =>
                g != but
                && (g.Kind == CadGeoKind.Horizontal || g.Kind == CadGeoKind.Vertical)
                && g.Refs.Any(r => On(r, axis))
            );

        private static bool IsFixedAnywhere(Work work, string handle) =>
            work.Set.Geometric.Any(g =>
                g.Kind == CadGeoKind.Fix && string.Equals(g.Refs[0].Handle, handle, StringComparison.OrdinalIgnoreCase)
            ) || (work.Locked != null && work.Locked.Contains(handle));

        // The points joined to one by GCCOINCIDENT of two points, directly or through others, the point itself among them.
        // The joints are read once for a turn: a chain of 500 lines asks for each of its 1000 ends.
        private static List<(string Handle, int Index)> JoinedPoints(Work work, string handle, int index)
        {
            work.Joints ??= JointsOf(work);
            return work.Joints.TryGetValue(PointKey(handle, index), out List<(string Handle, int Index)> joined)
                ? joined
                : new List<(string Handle, int Index)> { (handle, index) };
        }

        private static string PointKey(string handle, int index) =>
            handle.ToUpperInvariant() + ":" + index.ToString(CultureInfo.InvariantCulture);

        // Each joined point to all those of its joint, in the order the constraints name them.
        private static Dictionary<string, List<(string Handle, int Index)>> JointsOf(Work work)
        {
            var joints = new Dictionary<string, List<(string Handle, int Index)>>(StringComparer.Ordinal);

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (g.Kind != CadGeoKind.Coincident || !g.Refs.TrueForAll(r => r.IsPoint))
                {
                    continue;
                }

                List<(string Handle, int Index)> joint = null;

                foreach (CadRef r in g.Refs)
                {
                    int index = work.Shapes.TryGetValue(r.Handle, out CadShape shape) ? PointIndex(shape, r) : -1;

                    if (index < 0)
                    {
                        continue;
                    }

                    string key = PointKey(r.Handle, index);

                    if (!joints.TryGetValue(key, out List<(string Handle, int Index)> own))
                    {
                        if (joint == null)
                        {
                            joint = new List<(string Handle, int Index)>();
                        }

                        joint.Add((r.Handle, index));
                        joints.Add(key, joint);
                    }
                    else if (joint == null)
                    {
                        joint = own;
                    }
                    else if (own != joint)
                    {
                        // Two joints meet: they are one.
                        foreach ((string h, int i) in own)
                        {
                            joint.Add((h, i));
                            joints[PointKey(h, i)] = joint;
                        }
                    }
                }
            }

            return joints;
        }

        // Whether GCFIX holds a point where it is: of it, of a point joined to it, or of the whole object either is on.
        private static bool IsFixedPoint(Work work, string handle, int index) =>
            JoinedPoints(work, handle, index)
                .Any(p =>
                    work.Set.Geometric.Any(g =>
                    {
                        CadRef r = g.Refs[0];

                        if (
                            g.Kind != CadGeoKind.Fix
                            || !string.Equals(r.Handle, p.Handle, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            return false;
                        }

                        CadShape shape = work.Shapes[r.Handle];
                        return r.IsPoint
                            ? PointIndex(shape, r) == p.Index
                            : TryAxis(work, r, out Axis axis) && (axis.Start == p.Index || axis.End == p.Index);
                    })
                );

        // The end of an axis a turn leaves where it is: the one picked, else the start; the other where GCFIX holds that one.
        private static int PivotOf(Work work, Axis axis, IReadOnlyDictionary<string, HashSet<int>> picked)
        {
            CadShapeKind kind = work.Shapes[axis.Handle].Kind;

            // A text turns about where it stands, an ellipse about its centre.
            if (kind == CadShapeKind.Text || kind == CadShapeKind.Ellipse)
            {
                return axis.Start;
            }

            int pivot =
                picked != null && picked.TryGetValue(axis.Handle, out HashSet<int> at) && at.Contains(axis.End)
                    ? axis.End
                    : axis.Start;
            int other = pivot == axis.Start ? axis.End : axis.Start;

            return IsFixedPoint(work, axis.Handle, other) && !IsFixedPoint(work, axis.Handle, pivot) ? other : pivot;
        }

        // Turns an axis about one of its ends, and takes along what is joined to the other end. Where that other end is the
        // axis's own end, what is joined there turns about the same point by the same angle, and so does what is joined to
        // that: a level or upright object, and one GCEQUAL holds, is not turned but goes where its joint goes, with all that
        // hangs on it. Where it is the axis's start, all of it moves bodily with the joint. Of a body GCFIX holds somewhere
        // what stands before the fixed object goes with the joint the way it ran (from the axis's end only), and a closed
        // figure that comes round to the pivot again is left where it would be turned. A circle GCTANGENT alone ties to the
        // axis turns with it. All as AutoCAD 2021 takes them.
        private static void TurnAxis(
            Work work,
            Dictionary<string, CadShape> before,
            HashSet<string> turned,
            Axis axis,
            int pivot,
            double angle,
            CadGeoConstraint added
        )
        {
            int moving = pivot == axis.Start ? axis.End : axis.Start;
            GeoPoint2 about = PointAt(work, axis.Handle, pivot);
            var body = new List<string>();
            var inBody = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var held = new HashSet<string>(
                JoinedPoints(work, axis.Handle, pivot).Select(p => p.Handle),
                StringComparer.OrdinalIgnoreCase
            );

            held.Add(axis.Handle);

            foreach ((string handle, int _) in JoinedPoints(work, axis.Handle, moving))
            {
                if (!held.Contains(handle) && inBody.Add(handle))
                {
                    body.Add(handle);
                }
            }

            var unturned = new HashSet<string>(
                work.Set.Geometric.Where(g =>
                        g != added
                        && (
                            g.Kind == CadGeoKind.Horizontal
                            || g.Kind == CadGeoKind.Vertical
                            || g.Kind == CadGeoKind.EqualLength
                        )
                    )
                    .SelectMany(g => g.Refs)
                    .Select(r => r.Handle),
                StringComparer.OrdinalIgnoreCase
            );
            var fixedOnes = new HashSet<string>(
                work.Set.Geometric.Where(g => g.Kind == CadGeoKind.Fix)
                    .Select(g => g.Refs[0].Handle)
                    .Concat(work.Locked ?? Enumerable.Empty<string>()),
                StringComparer.OrdinalIgnoreCase
            );

            for (int at = 0; at < body.Count; at++)
            {
                foreach (int point in PointsOfShape(work.Shapes[body[at]]))
                {
                    foreach ((string handle, int _) in JoinedPoints(work, body[at], point))
                    {
                        if (!held.Contains(handle) && inBody.Add(handle))
                        {
                            body.Add(handle);
                        }
                    }
                }
            }

            GeoPoint2 was = PointAt(work, axis.Handle, moving);
            Rotate(work, before, axis.Handle, new[] { moving }, about, angle);
            turned.Add(axis.Handle + "#" + axis.Segment);
            GeoVector2 gone = PointAt(work, axis.Handle, moving) - was;
            CarryTangents(work, before, axis, about, angle);

            if (body.Any(fixedOnes.Contains))
            {
                if (moving == axis.End)
                {
                    Carry(work, before, axis, moving, held, fixedOnes, gone);
                }

                return;
            }

            if (moving == axis.Start)
            {
                foreach (string handle in body)
                {
                    Shift(work, before, handle, gone);
                }

                return;
            }

            if (ComesRound(work, axis, moving, body, held))
            {
                return;
            }

            var seen = new HashSet<string>(held, StringComparer.OrdinalIgnoreCase);
            var next = new Queue<(string Handle, int Index, GeoVector2? By)>();

            foreach ((string handle, int index) in JoinedPoints(work, axis.Handle, moving))
            {
                next.Enqueue((handle, index, null));
            }

            // Each object joined on is turned as the one before it was; a level or upright one, and one GCEQUAL holds, goes
            // where its joint goes the way it ran, and so does all that hangs on it.
            while (next.Count > 0)
            {
                (string handle, int joint, GeoVector2? by) = next.Dequeue();

                if (!seen.Add(handle))
                {
                    continue;
                }

                CadShape shape = work.Shapes[handle];
                GeoVector2? go = by;

                if (go == null && unturned.Contains(handle))
                {
                    GeoPoint2 p = PointAt(work, handle, joint);
                    double x = p.X - about.X;
                    double y = p.Y - about.Y;
                    double cos = Math.Cos(angle);
                    double sin = Math.Sin(angle);
                    go = new GeoVector2(x * cos - y * sin - x, x * sin + y * cos - y);
                }

                List<int> points = PointsOfShape(shape).ToList();
                var on = points
                    .SelectMany(point => JoinedPoints(work, handle, point))
                    .Where(p => !seen.Contains(p.Handle))
                    .ToList();

                if (go == null)
                {
                    Rotate(work, before, handle, points, about, angle);
                    turned.Add(handle + "#-1");
                }
                else
                {
                    Shift(work, before, handle, go.Value);
                }

                foreach ((string other, int index) in on)
                {
                    next.Enqueue((other, index, go));
                }
            }
        }

        // A GCFIX down the chain: what stands before it goes along with the joint the way it ran, and of the fixed object
        // only the point joined to that moves.
        private static void Carry(
            Work work,
            Dictionary<string, CadShape> before,
            Axis axis,
            int moving,
            HashSet<string> held,
            HashSet<string> fixedOnes,
            GeoVector2 by
        )
        {
            var seen = new HashSet<string>(held, StringComparer.OrdinalIgnoreCase);
            var next = new Queue<(string Handle, int Index)>(JoinedPoints(work, axis.Handle, moving));
            var moves = new List<(string Handle, int Index, bool Whole)>();

            // The joints are told where the objects stand before any of them goes.
            while (next.Count > 0)
            {
                (string handle, int joint) = next.Dequeue();

                if (!seen.Add(handle))
                {
                    continue;
                }

                if (fixedOnes.Contains(handle))
                {
                    if (!IsFixedPoint(work, handle, joint))
                    {
                        moves.Add((handle, joint, false));
                    }

                    continue;
                }

                moves.Add((handle, joint, true));

                foreach (int point in PointsOfShape(work.Shapes[handle]))
                {
                    foreach ((string other, int index) in JoinedPoints(work, handle, point))
                    {
                        next.Enqueue((other, index));
                    }
                }
            }

            foreach ((string handle, int joint, bool whole) in moves)
            {
                if (whole)
                {
                    Shift(work, before, handle, by);
                    continue;
                }

                var values = (double[])work.Shapes[handle].Values.Clone();
                values[joint] += by.X;
                values[joint + 1] += by.Y;
                Replace(work, before, handle, work.Shapes[handle].WithValues(values));
            }
        }

        // A circle or an arc that GCTANGENT alone ties to a turned line goes round with it, its radius kept, as AutoCAD
        // 2021 takes it: of the line (100, 50) (180, 80) made level the circle of 20 above it ends at (171.98, 70).
        private static void CarryTangents(
            Work work,
            Dictionary<string, CadShape> before,
            Axis axis,
            GeoPoint2 about,
            double angle
        )
        {
            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (g.Kind != CadGeoKind.Tangent || g.Refs.Count != 2)
                {
                    continue;
                }

                for (int i = 0; i < 2; i++)
                {
                    string round = g.Refs[1 - i].Handle;

                    if (
                        On(g.Refs[i], axis)
                        && work.Shapes.TryGetValue(round, out CadShape shape)
                        && (shape.Kind == CadShapeKind.Circle || shape.Kind == CadShapeKind.Arc)
                        && !before.ContainsKey(round)
                        && (work.Locked == null || !work.Locked.Contains(round))
                        && !work.Set.Geometric.Any(o =>
                            o != g
                            && o.Refs.Any(r => string.Equals(r.Handle, round, StringComparison.OrdinalIgnoreCase))
                        )
                    )
                    {
                        Rotate(work, before, round, PointsOfShape(shape).ToList(), about, angle);
                    }
                }
            }
        }

        /// <summary>
        /// Whether a solve would bring a corner of a rectangle of lines to a straight line, a fold or a side of no length. A
        /// rectangle whose upright side is asked to be level has no answer that keeps its corners: AutoCAD 2021 brings its
        /// lines to points there. A side of the rectangle may be of several lines. Any other figure is answered: AutoCAD 2021
        /// makes the upright side of a right trapezoid, or of a figure in an L, level.
        /// </summary>
        /// <param name="work">The work, its objects where they stand or as turned for the solve.</param>
        /// <param name="added">The new constraint.</param>
        /// <param name="result">Where the solve puts them.</param>
        /// <param name="turned">The objects turned for the solve as they stood.</param>
        /// <returns>True where GCHORIZONTAL, GCVERTICAL, GCPARALLEL or GCPERPENDICULAR would do that.</returns>
        internal static bool BreaksFigure(
            Work work,
            CadGeoConstraint added,
            CadSolveResult result,
            IReadOnlyDictionary<string, CadShape> turned
        )
        {
            if (
                added.Kind != CadGeoKind.Horizontal
                && added.Kind != CadGeoKind.Vertical
                && added.Kind != CadGeoKind.Parallel
                && added.Kind != CadGeoKind.Perpendicular
            )
            {
                return false;
            }

            work.Joints = null;

            foreach (List<(string Handle, int Index)> corners in Figures(work))
            {
                GeoPoint2 Was(int i)
                {
                    (string handle, int index) = corners[i];
                    double[] v = (turned.TryGetValue(handle, out CadShape stood) ? stood : work.Shapes[handle]).Values;
                    return new GeoPoint2(v[index], v[index + 1]);
                }

                GeoPoint2 Now(int i) =>
                    result.Values.TryGetValue(corners[i].Handle, out double[] v)
                        ? new GeoPoint2(v[corners[i].Index], v[corners[i].Index + 1])
                        : PointAt(work, corners[i].Handle, corners[i].Index);

                List<int> square = RightCorners(corners.Count, Was);

                if (
                    square != null
                    && square.Exists(i =>
                        RunsOneLine(Now((i + corners.Count - 1) % corners.Count), Now(i), Now((i + 1) % corners.Count))
                    )
                )
                {
                    return true;
                }
            }

            return false;
        }

        // The four right corners of a rectangle: every other corner of it runs straight on, and the four turn one way. Null
        // for a figure that is no rectangle.
        private static List<int> RightCorners(int count, Func<int, GeoPoint2> at)
        {
            var square = new List<int>();
            int way = 0;

            for (int i = 0; i < count; i++)
            {
                GeoVector2 into = at(i) - at((i + count - 1) % count);
                GeoVector2 on = at((i + 1) % count) - at(i);
                double along = into.X * on.X + into.Y * on.Y;
                double across = into.X * on.Y - into.Y * on.X;
                double least = Straight * into.Length * on.Length;

                if (least <= 0.0)
                {
                    return null;
                }

                if (Math.Abs(along) <= least)
                {
                    int turn = Math.Sign(across);

                    if (way != 0 && turn != way)
                    {
                        return null;
                    }

                    way = turn;
                    square.Add(i);
                }
                else if (Math.Abs(across) > least || along < 0.0)
                {
                    return null;
                }
            }

            return square.Count == 4 ? square : null;
        }

        // Whether the two sides of a corner run one line, one of them may be of no length.
        private static bool RunsOneLine(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c)
        {
            GeoVector2 into = b - a;
            GeoVector2 on = c - b;
            return Math.Abs(into.X * on.Y - into.Y * on.X) <= Straight * into.Length * on.Length;
        }

        // The closed figures of the constrained lines, each as its corners in order: a ring of lines joined end to end where no
        // third one meets. A rectangle drawn as one polyline AutoCAD 2021 answers with a straight corner, so it is left out.
        private static IEnumerable<List<(string Handle, int Index)>> Figures(Work work)
        {
            var at = new Dictionary<string, List<(string Handle, int Index)>>(StringComparer.Ordinal);
            var lines = new List<string>();

            string Corner(string handle, int index)
            {
                (string first, int number) = JoinedPoints(work, handle, index)[0];
                return PointKey(first, number);
            }

            foreach (string handle in work.Shapes.Keys.OrderBy(h => h, StringComparer.OrdinalIgnoreCase))
            {
                CadShape shape = work.Shapes[handle];

                if (shape.Kind == CadShapeKind.Line)
                {
                    lines.Add(handle);

                    foreach (int index in new[] { 0, 2 })
                    {
                        string key = Corner(handle, index);

                        if (!at.TryGetValue(key, out List<(string Handle, int Index)> ends))
                        {
                            at.Add(key, ends = new List<(string Handle, int Index)>());
                        }

                        ends.Add((handle, index));
                    }
                }
            }

            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string start in lines)
            {
                if (taken.Contains(start))
                {
                    continue;
                }

                var corners = new List<(string Handle, int Index)>();
                string handle = start;
                int from = 0;

                while (taken.Add(handle))
                {
                    corners.Add((handle, from));
                    List<(string Handle, int Index)> ends = at[Corner(handle, 2 - from)];

                    if (ends.Count != 2)
                    {
                        break;
                    }

                    (string other, int index) =
                        ends[0].Handle == handle && ends[0].Index == 2 - from ? ends[1] : ends[0];
                    handle = other;
                    from = index;
                }

                // Round again to the line and the end it was started from.
                if (handle == start && from == 0 && corners.Count > 2)
                {
                    yield return corners;
                }
            }
        }

        // Whether what is joined to the moving end leads back to what holds the pivot, other than through that joint.
        private static bool ComesRound(Work work, Axis axis, int moving, List<string> body, HashSet<string> held)
        {
            var joint = new HashSet<string>(
                JoinedPoints(work, axis.Handle, moving).Select(p => PointKey(p.Handle, p.Index)),
                StringComparer.Ordinal
            );
            var seen = new HashSet<string>(body, StringComparer.OrdinalIgnoreCase);
            var queue = new List<string>(body);

            for (int at = 0; at < queue.Count; at++)
            {
                foreach (int point in PointsOfShape(work.Shapes[queue[at]]))
                {
                    if (joint.Contains(PointKey(queue[at], point)))
                    {
                        continue;
                    }

                    foreach ((string handle, int _) in JoinedPoints(work, queue[at], point))
                    {
                        if (held.Contains(handle))
                        {
                            return true;
                        }

                        if (seen.Add(handle))
                        {
                            queue.Add(handle);
                        }
                    }
                }
            }

            return false;
        }

        private static void Shift(Work work, Dictionary<string, CadShape> before, string handle, GeoVector2 by)
        {
            CadShape shape = work.Shapes[handle];
            var values = (double[])shape.Values.Clone();

            foreach (int i in PointsOfShape(shape))
            {
                values[i] += by.X;
                values[i + 1] += by.Y;
            }

            Replace(work, before, handle, shape.WithValues(values));
        }

        // Turns an axis about the vertex of a polyline it shares with another, else about its start.
        private static void TurnAbout(
            Work work,
            Dictionary<string, CadShape> before,
            Axis axis,
            Axis beside,
            double angle
        )
        {
            bool atEnd =
                string.Equals(axis.Handle, beside.Handle, StringComparison.OrdinalIgnoreCase)
                && (axis.End == beside.Start || axis.End == beside.End);
            Rotate(
                work,
                before,
                axis.Handle,
                new[] { atEnd ? axis.Start : axis.End },
                PointAt(work, axis.Handle, atEnd ? axis.End : axis.Start),
                angle
            );
        }

        // What GCPARALLEL, GCPERPENDICULAR or GCCOLLINEAR ties to a turned axis turns by the same angle about its own start,
        // and so on from there: a second line parallel to one made level turns level with it.
        private static void TurnPartners(
            Work work,
            Dictionary<string, CadShape> before,
            HashSet<string> turned,
            Axis axis,
            double angle,
            CadGeoConstraint added
        )
        {
            var queue = new List<Axis> { axis };

            bool Turned(Axis a) => turned.Contains(a.Handle + "#" + a.Segment) || turned.Contains(a.Handle + "#-1");

            for (int at = 0; at < queue.Count; at++)
            {
                foreach (CadGeoConstraint g in work.Set.Geometric)
                {
                    if (
                        g == added
                        || g.Refs.Count != 2
                        || (
                            g.Kind != CadGeoKind.Parallel
                            && g.Kind != CadGeoKind.Perpendicular
                            && g.Kind != CadGeoKind.Collinear
                        )
                    )
                    {
                        continue;
                    }

                    for (int i = 0; i < 2; i++)
                    {
                        if (
                            !On(g.Refs[i], queue[at])
                            || !TryAxis(work, g.Refs[1 - i], out Axis partner)
                            || Turned(partner)
                            || IsLevelled(work, partner, added)
                            || IsFixedAnywhere(work, partner.Handle)
                        )
                        {
                            continue;
                        }

                        TurnAbout(work, before, partner, queue[at], angle);
                        turned.Add(partner.Handle + "#" + partner.Segment);
                        queue.Add(partner);
                    }
                }
            }
        }

        /// <summary>
        /// Turns or moves what a new constraint asks to run or stand another way, where AutoCAD 2021 does so as a whole:
        /// GCHORIZONTAL and GCVERTICAL turn the segment, with what is joined to the end that moves; GCPARALLEL,
        /// GCPERPENDICULAR and GCCOLLINEAR at right angles to what is asked turn the second to the way of the first, a
        /// perpendicular one 90 degrees counterclockwise of it; two segments of one polyline move one vertex of the second;
        /// two points of two objects asked to be level or upright move the second object bodily. The solve starts from what
        /// is given here.
        /// </summary>
        /// <param name="work">The work, the constraint already among its own.</param>
        /// <param name="added">The new constraint.</param>
        /// <param name="picked">The ends picked, by handle; null where the command takes none.</param>
        /// <returns>The objects replaced as they were, for <see cref="RestoreTurned"/>; empty where nothing is turned.</returns>
        internal static Dictionary<string, CadShape> TurnAsAdded(
            Work work,
            CadGeoConstraint added,
            IReadOnlyDictionary<string, HashSet<int>> picked
        )
        {
            var before = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);
            var turned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<CadRef> refs = added.Refs;
            work.Joints = null;

            switch (added.Kind)
            {
                case CadGeoKind.Horizontal:
                case CadGeoKind.Vertical:
                {
                    bool horizontal = added.Kind == CadGeoKind.Horizontal;
                    var way = horizontal ? new GeoVector2(1.0, 0.0) : new GeoVector2(0.0, 1.0);
                    Axis axis;

                    if (refs.Count == 1)
                    {
                        if (!TryAxis(work, refs[0], out axis))
                        {
                            break;
                        }
                    }
                    else if (refs.Count == 2 && refs[0].SameObject(refs[1]))
                    {
                        // The two ends of one segment are the segment.
                        if (
                            !TryAxis(work, refs[0].Of(CadPart.Whole), out axis)
                            || refs[0].Part == CadPart.Mid
                            || refs[1].Part == CadPart.Mid
                        )
                        {
                            break;
                        }
                    }
                    else
                    {
                        MoveSecondPoint(work, before, added, horizontal);
                        break;
                    }

                    double angle = TurnTo(DirectionOf(work, axis), way);

                    if (angle == 0.0 || IsFixedAnywhere(work, axis.Handle) && HeldBothEnds(work, axis))
                    {
                        break;
                    }

                    TurnAxis(work, before, turned, axis, PivotOf(work, axis, picked), angle, added);
                    TurnPartners(work, before, turned, axis, angle, added);
                    break;
                }

                case CadGeoKind.Parallel:
                case CadGeoKind.Perpendicular:
                case CadGeoKind.Collinear:
                {
                    if (
                        refs.Count != 2
                        || !TryAxis(work, refs[0], out Axis first)
                        || !TryAxis(work, refs[1], out Axis second)
                    )
                    {
                        break;
                    }

                    bool perpendicular = added.Kind == CadGeoKind.Perpendicular;

                    if (
                        added.Kind != CadGeoKind.Collinear
                        && first.Segment >= 0
                        && string.Equals(first.Handle, second.Handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        TurnSegmentOf(work, before, first, second, perpendicular, added);
                        break;
                    }

                    GeoVector2 along = DirectionOf(work, first);
                    var way = perpendicular ? new GeoVector2(-along.Y, along.X) : along;
                    Axis mover = second;

                    if (!NoWayTo(DirectionOf(work, second), way))
                    {
                        break;
                    }

                    // The first turns where the second may not.
                    if (IsLevelled(work, second, added) || HeldBothEnds(work, second))
                    {
                        mover = first;
                        GeoVector2 other = DirectionOf(work, second);
                        way = perpendicular ? new GeoVector2(other.Y, -other.X) : other;

                        if (IsLevelled(work, first, added) || HeldBothEnds(work, first))
                        {
                            break;
                        }
                    }

                    double angle = TurnTo(DirectionOf(work, mover), way);

                    if (angle != 0.0)
                    {
                        TurnAxis(
                            work,
                            before,
                            turned,
                            mover,
                            JoinedEnd(work, mover, mover.Handle == second.Handle ? first : second)
                                ?? PivotOf(work, mover, added.Kind == CadGeoKind.Collinear ? null : picked),
                            angle,
                            added
                        );
                    }

                    break;
                }
            }

            return before;
        }

        // The end of an axis joined to the object it is turned to, which stays where that holds it.
        private static int? JoinedEnd(Work work, Axis axis, Axis to)
        {
            foreach (int end in new[] { axis.Start, axis.End })
            {
                if (
                    JoinedPoints(work, axis.Handle, end)
                        .Any(p => string.Equals(p.Handle, to.Handle, StringComparison.OrdinalIgnoreCase))
                )
                {
                    return end;
                }
            }

            return null;
        }

        private static bool HeldBothEnds(Work work, Axis axis) =>
            IsFixedPoint(work, axis.Handle, axis.Start) && IsFixedPoint(work, axis.Handle, axis.End);

        // Two segments of one polyline: the first stands. The second turns about its start, its length kept; where it runs
        // into the first, its start slides to the line through the shared vertex, and of a perpendicular one that vertex goes
        // to the foot on the first's line. Of the polyline (10, 20) (110, 35) (90, 100) (-5, 70), closed, the last segment
        // made parallel to the first ends with (-5, 70) at (2.665, 18.9).
        private static void TurnSegmentOf(
            Work work,
            Dictionary<string, CadShape> before,
            Axis first,
            Axis second,
            bool perpendicular,
            CadGeoConstraint added
        )
        {
            string handle = first.Handle;
            GeoVector2 along = DirectionOf(work, first);

            if (!(along.Length > 0.0) || work.Set.Geometric.Any(g => g != added && g.Kind == CadGeoKind.Fix))
            {
                return;
            }

            var way = perpendicular ? new GeoVector2(-along.Y, along.X) : along;

            if (second.End != first.Start && second.End != first.End)
            {
                double angle = TurnTo(DirectionOf(work, second), way);

                if (angle != 0.0)
                {
                    Rotate(work, before, handle, new[] { second.End }, PointAt(work, handle, second.Start), angle);
                }

                return;
            }

            GeoPoint2 shared = PointAt(work, handle, second.End);
            GeoPoint2 start = PointAt(work, handle, second.Start);
            var unit = new GeoVector2(along.X / along.Length, along.Y / along.Length);
            double reach = (start.X - shared.X) * unit.X + (start.Y - shared.Y) * unit.Y;
            var foot = new GeoPoint2(shared.X + reach * unit.X, shared.Y + reach * unit.Y);
            int moved = perpendicular ? second.End : second.Start;
            var values = (double[])work.Shapes[handle].Values.Clone();
            values[moved] = foot.X;
            values[moved + 1] = foot.Y;
            Replace(work, before, handle, work.Shapes[handle].WithValues(values));
        }

        // Two points of two objects asked to be level or upright: the second object goes there bodily, as for GCCOINCIDENT.
        private static void MoveSecondPoint(
            Work work,
            Dictionary<string, CadShape> before,
            CadGeoConstraint added,
            bool horizontal
        )
        {
            List<CadRef> refs = added.Refs;

            if (
                refs.Count != 2
                || string.Equals(refs[0].Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase)
                || work.Set.Geometric.Any(g =>
                    g != added
                    && g.Refs.Any(r => string.Equals(r.Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase))
                )
                || work.Set.Dimensional.Any(d =>
                    d.Refs.Any(r => string.Equals(r.Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase))
                )
                || !(CadConstraintShapes.PointOf(work.Shapes[refs[0].Handle], refs[0]) is GeoPoint2 to)
                || !(CadConstraintShapes.PointOf(work.Shapes[refs[1].Handle], refs[1]) is GeoPoint2 from)
            )
            {
                return;
            }

            CadShape shape = work.Shapes[refs[1].Handle];

            if (shape.Kind != CadShapeKind.Line && shape.Kind != CadShapeKind.Circle && shape.Kind != CadShapeKind.Arc)
            {
                return;
            }

            Shift(
                work,
                before,
                refs[1].Handle,
                horizontal ? new GeoVector2(0.0, to.Y - from.Y) : new GeoVector2(to.X - from.X, 0.0)
            );
        }

        /// <summary>
        /// Turns back what an edit laid across a constraint of its own direction, as AutoCAD 2021 does: a level or upright
        /// line rotated turns back about its start, its length kept, and what is parallel or perpendicular to what was
        /// rotated turns to it about its own start.
        /// </summary>
        /// <param name="work">The work, its objects where the edit left them.</param>
        /// <param name="rotated">The handles of the objects the edit placed anew other than by a step.</param>
        /// <param name="byEnd">Those of them that are lines the edit left the start of, which turn about their ends.</param>
        /// <returns>The objects replaced as they were, for <see cref="RestoreTurned"/>; empty where nothing is turned.</returns>
        private static Dictionary<string, CadShape> TurnEdited(
            Work work,
            IEnumerable<string> rotated,
            ISet<string> byEnd
        )
        {
            var before = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);
            var turned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            work.Joints = null;
            List<string> handles = rotated.OrderBy(h => h, StringComparer.OrdinalIgnoreCase).ToList();
            var placed = new List<Axis>();

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                foreach (CadRef r in g.Refs)
                {
                    if (
                        !r.IsPoint
                        && handles.Contains(r.Handle, StringComparer.OrdinalIgnoreCase)
                        && TryAxis(work, r, out Axis axis)
                        && !placed.Any(p => p.Segment == axis.Segment && On(r, p))
                    )
                    {
                        placed.Add(axis);
                        turned.Add(axis.Handle + "#" + axis.Segment);
                    }
                }
            }

            foreach (Axis axis in placed)
            {
                foreach (CadGeoConstraint g in work.Set.Geometric)
                {
                    if (
                        (g.Kind != CadGeoKind.Horizontal && g.Kind != CadGeoKind.Vertical)
                        || g.Refs.Count != 1
                        || !On(g.Refs[0], axis)
                    )
                    {
                        continue;
                    }

                    double angle = TurnTo(
                        DirectionOf(work, axis),
                        g.Kind == CadGeoKind.Horizontal ? new GeoVector2(1.0, 0.0) : new GeoVector2(0.0, 1.0)
                    );

                    if (angle != 0.0 && !IsFixedAnywhere(work, axis.Handle))
                    {
                        bool atEnd = byEnd.Contains(axis.Handle);
                        Rotate(
                            work,
                            before,
                            axis.Handle,
                            new[] { atEnd ? axis.Start : axis.End },
                            PointAt(work, axis.Handle, atEnd ? axis.End : axis.Start),
                            angle
                        );
                    }

                    break;
                }
            }

            foreach (Axis axis in placed)
            {
                foreach (CadGeoConstraint g in work.Set.Geometric)
                {
                    if (g.Refs.Count != 2 || (g.Kind != CadGeoKind.Parallel && g.Kind != CadGeoKind.Perpendicular))
                    {
                        continue;
                    }

                    for (int i = 0; i < 2; i++)
                    {
                        if (
                            !On(g.Refs[i], axis)
                            || !TryAxis(work, g.Refs[1 - i], out Axis partner)
                            || handles.Contains(partner.Handle, StringComparer.OrdinalIgnoreCase)
                            || turned.Contains(partner.Handle + "#" + partner.Segment)
                            || IsLevelled(work, partner, null)
                            || IsFixedAnywhere(work, partner.Handle)
                        )
                        {
                            continue;
                        }

                        GeoVector2 along = DirectionOf(work, axis);
                        double angle = TurnTo(
                            DirectionOf(work, partner),
                            g.Kind == CadGeoKind.Parallel ? along : new GeoVector2(-along.Y, along.X)
                        );

                        if (angle != 0.0)
                        {
                            TurnAbout(work, before, partner, axis, angle);
                            turned.Add(partner.Handle + "#" + partner.Segment);
                            TurnPartners(work, before, turned, partner, angle, g);
                        }
                    }
                }
            }

            return before;
        }

        // A line and a circle or an arc tangent to it, one of which an edit took past the other, stay on the sides they now
        // have, the nearer of the two: AutoCAD 2021 does not take the other across.
        private static void KeepSides(Work work, HashSet<string> edited)
        {
            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (g.Kind != CadGeoKind.Tangent || g.Refs.Count != 2)
                {
                    continue;
                }

                for (int i = 0; i < 2; i++)
                {
                    CadRef line = g.Refs[i];
                    CadRef round = g.Refs[1 - i];

                    if (
                        edited.Contains(line.Handle) == edited.Contains(round.Handle)
                        || !TryAxis(work, line, out Axis axis)
                        || !work.Shapes.TryGetValue(round.Handle, out CadShape shape)
                    )
                    {
                        continue;
                    }

                    CadShape circle = shape.RoundOf(round);

                    if (circle.Kind != CadShapeKind.Circle && circle.Kind != CadShapeKind.Arc)
                    {
                        continue;
                    }

                    GeoPoint2 p = PointAt(work, axis.Handle, axis.Start);
                    GeoVector2 along = DirectionOf(work, axis);
                    double across = along.X * (circle.Values[1] - p.Y) - along.Y * (circle.Values[0] - p.X);

                    if (Math.Abs(across) > Aligned * along.Length)
                    {
                        g.Side = across > 0.0 ? 1 : -1;
                    }
                }
            }
        }
    }
}
