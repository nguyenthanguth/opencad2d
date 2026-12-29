using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Geometry
{
    // The trimmed offset of a chain that holds an ellipse, a spline or an offset curve: each piece offset by itself, then
    // two in a row joined where they meet, as AutoCAD 2021 joins them. A corner that closes is trimmed to where the pieces
    // cross; one that opens is filled with an arc about the corner, with the arc's tangent at its middle (chamfer), or by
    // carrying both pieces on until they meet (extend).
    internal static class ChainJoin
    {
        // A piece of the offset, and the given piece it was made of.
        private sealed class Piece
        {
            internal Path Offset;
            internal Path Given;
        }

        internal static Curve3d[] Of(
            List<Path> parts,
            Vector3d normal,
            double distance,
            OffsetCurveExtensionType extensionType,
            Tolerance tolerance
        )
        {
            double near = tolerance.EqualPoint;
            double level = parts[0].Point(parts[0].Start).GetAsVector().DotProduct(normal);
            Point3d last = parts[0].Point(parts[0].Start);
            foreach (Path part in parts)
            {
                // Nothing for a curve with a gap, or one that does not lie square to the normal, as for segments and arcs.
                if (last.DistanceTo(part.Point(part.Start)) > near)
                {
                    return Array.Empty<Curve3d>();
                }

                last = part.Point(part.End);
                foreach (double t in part.Breaks())
                {
                    if (Math.Abs(part.Point(t).GetAsVector().DotProduct(normal) - level) > Math.Max(near, 1e-8))
                    {
                        return Array.Empty<Curve3d>();
                    }
                }
            }

            bool closed = last.DistanceTo(parts[0].Point(parts[0].Start)) <= near;

            // A piece that the corners beside it leave nothing of is taken out, and the others joined again.
            var gone = new HashSet<int>();
            while (true)
            {
                var pieces = new List<Piece>();
                var from = new List<int>();
                for (int i = 0; i < parts.Count; i++)
                {
                    foreach (Path offset in Offset(parts[i], normal, distance, near))
                    {
                        if (!gone.Contains(from.Count))
                        {
                            pieces.Add(new Piece { Offset = offset, Given = parts[i] });
                        }

                        from.Add(i);
                    }
                }

                if (pieces.Count == 0)
                {
                    return Array.Empty<Curve3d>();
                }

                var run = new List<Path>();
                var fills = new List<Path>[pieces.Count];
                int count = closed && pieces.Count > 1 ? pieces.Count : pieces.Count - 1;
                List<(double Start, double End)> whole = pieces.ConvertAll(p => (p.Offset.Start, p.Offset.End));
                for (int i = 0; i < count; i++)
                {
                    fills[i] = Corner(pieces[i], pieces[(i + 1) % pieces.Count], normal, distance, extensionType, near);
                }

                int spent = pieces.FindIndex(p => !(p.Offset.End - p.Offset.Start > 1e-9));
                if (spent >= 0 && pieces.Count > 1)
                {
                    // Its place among all the pieces, those already taken out counted.
                    for (int i = 0, kept = 0; i < from.Count; i++)
                    {
                        if (!gone.Contains(i) && kept++ == spent)
                        {
                            gone.Add(i);
                            break;
                        }
                    }

                    continue;
                }

                for (int i = 0; i < pieces.Count; i++)
                {
                    run.Add(pieces[i].Offset);
                    if (fills[i] != null)
                    {
                        run.AddRange(fills[i]);
                    }
                }

                // Where pieces are swallowed, joining two in a row leaves gaps, or runs nearer to the chain than the
                // distance, which no offset of AutoCAD 2021's does.
                if (gone.Count > 0 || !Sound(run, parts, distance, closed))
                {
                    return Cut(parts, normal, distance, extensionType, closed, near);
                }

                if (closed)
                {
                    var sources = new Dictionary<Path, Source>();
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        Path offset = pieces[i].Offset;
                        sources[offset] = new Source(
                            parts.IndexOf(pieces[i].Given),
                            offset.Start > whole[i].Start + 1e-9,
                            offset.End < whole[i].End - 1e-9
                        );
                    }

                    Begin(run, sources);
                }

                return new[] { Curve3d.Wrap(run.Count == 1 ? run[0] : new ChainPath(run)) };
            }
        }

        // Where a piece of the offset comes from: the given piece, and whether a corner trimmed its start or its end.
        private readonly record struct Source(int Part, bool FromTrimmed, bool ToTrimmed);

        // A closed offset begins, as AutoCAD 2021's, after the last corner trimmed, counted from the start of the chain; where
        // the only corner trimmed is the one that closes the chain, with the last piece. What fills a corner has no source.
        private static void Begin(List<Path> run, Dictionary<Path, Source> sources)
        {
            if (run.Count < 2 || !Meets(run[^1], run[0]))
            {
                return;
            }

            bool Trimmed(Path before, Path after) =>
                sources.TryGetValue(before, out Source a)
                && sources.TryGetValue(after, out Source b)
                && a.Part != b.Part
                && (a.ToTrimmed || b.FromTrimmed);

            int first = run.Count - 1;
            while (first > 0 && !Trimmed(run[first - 1], run[first]))
            {
                first--;
            }

            if (first == 0 && Trimmed(run[^1], run[0]))
            {
                first = run.FindLastIndex(sources.ContainsKey);
            }

            List<Path> head = run.GetRange(0, first);
            run.RemoveRange(0, first);
            run.AddRange(head);
        }

        private static bool Meets(Path before, Path after) =>
            before.Point(before.End).DistanceTo(after.Point(after.Start)) <= 1e-6;

        // An end that leads nowhere from a crossing that is passed through without it goes: a corner carried on crosses the
        // piece after it, whose start before the crossing is as far away as the rest and no part of the offset.
        private static void Prune(List<Path> kept)
        {
            for (int i = 0; i < kept.Count; i++)
            {
                Path piece = kept[i];
                Path next = kept.Find(other => other != piece && Meets(piece, other));
                Path last = kept.Find(other => other != piece && Meets(other, piece));
                bool head =
                    last == null
                    && next != null
                    && kept.Exists(other => other != piece && other != next && Meets(other, next));
                bool tail =
                    next == null
                    && last != null
                    && kept.Exists(other => other != piece && other != last && Meets(last, other));
                if (head || tail)
                {
                    kept.RemoveAt(i);
                    i = -1;
                }
            }
        }

        // Whether pieces follow each other end to end and stay the distance away from every piece given.
        private static bool Sound(List<Path> run, List<Path> parts, double distance, bool closed)
        {
            int joints = closed && run.Count > 1 ? run.Count : run.Count - 1;
            for (int i = 0; i < joints; i++)
            {
                Path next = run[(i + 1) % run.Count];
                if (run[i].Point(run[i].End).DistanceTo(next.Point(next.Start)) > 1e-6)
                {
                    return false;
                }
            }

            List<Func<Point3d, double, bool>> given = parts.ConvertAll(Nearer);
            return run.TrueForAll(piece => Clear(piece, given, distance));
        }

        // Whether a point is nearer to a piece than a distance: a segment or an arc of a circle says how far it is, another
        // curve is walked once.
        private static Func<Point3d, double, bool> Nearer(Path part)
        {
            if (part is LinePath || (part is ConicPath arc && arc.A == arc.B))
            {
                return (point, limit) => part.DistanceFrom(point) < limit;
            }

            return new OffsetLoops.Distance(part).Under;
        }

        // Whether five places along a piece are no nearer to any piece given than the distance.
        private static bool Clear(Path piece, List<Func<Point3d, double, bool>> given, double distance)
        {
            double far = Math.Abs(distance);
            for (int k = 0; k < 5; k++)
            {
                Point3d point = piece.Point(piece.Start + ((piece.End - piece.Start) * (k + 0.5) / 5.0));
                double limit = far - (1e-8 * Math.Max(1.0, far));
                if (given.Exists(nearer => nearer(point, limit)))
                {
                    return false;
                }
            }

            return true;
        }

        // The offset by what stays the distance away: every piece moved and every corner that opens filled, cut where they
        // cross one another, the parts too near dropped and the rest joined end to end. Beside a piece of which nothing is
        // left, the corners are round.
        private static Curve3d[] Cut(
            List<Path> parts,
            Vector3d normal,
            double distance,
            OffsetCurveExtensionType extensionType,
            bool closed,
            double near
        )
        {
            List<List<Path>> moved = parts.ConvertAll(part => new List<Path>(Offset(part, normal, distance, near)));
            var raw = new List<Path>();
            var origin = new Dictionary<Path, int>();
            for (int i = 0; i < parts.Count; i++)
            {
                raw.AddRange(moved[i]);
                moved[i].ForEach(piece => origin[piece] = i);
                if (i + 1 == parts.Count && !(closed && parts.Count > 1))
                {
                    break;
                }

                int next = (i + 1) % parts.Count;
                Path a = parts[i];
                Path b = parts[next];
                Vector3d into = a.Derivative(a.End, 1).GetNormal();
                Vector3d out_ = b.Derivative(b.Start, 1).GetNormal();
                double turn = into.CrossProduct(out_).DotProduct(normal);
                bool back = Math.Abs(turn) <= 1e-9 && into.DotProduct(out_) < 0.0;
                if (!back && !(turn * distance < 0.0 && Math.Abs(turn) > 1e-9))
                {
                    continue;
                }

                if (extensionType != OffsetCurveExtensionType.Fillet && moved[i].Count > 0 && moved[next].Count > 0)
                {
                    var before = new Piece { Offset = moved[i][^1], Given = a };
                    var after = new Piece { Offset = moved[next][0], Given = b };
                    raw.AddRange(
                        Corner(before, after, normal, distance, extensionType, near) ?? Enumerable.Empty<Path>()
                    );
                }
                else
                {
                    Vector3d about = (back ? distance > 0.0 : turn < 0.0) ? -normal : normal;
                    Vector3d first = normal.CrossProduct(into) * Math.Sign(distance);
                    Vector3d second = normal.CrossProduct(out_) * Math.Sign(distance);
                    double sweep = Math.Atan2(about.CrossProduct(first).DotProduct(second), first.DotProduct(second));
                    sweep += sweep < 0.0 ? Path.TwoPi : 0.0;
                    raw.Add(Conics.Arc(a.Point(a.End), about, first, Math.Abs(distance), 0.0, sweep));
                }
            }

            var cuts = raw.ConvertAll(piece => new List<double> { piece.Start, piece.End });
            var tolerance = new Tolerance(1e-10, Math.Max(near, 1e-10));
            for (int i = 0; i < raw.Count; i++)
            {
                for (int j = i + 1; j < raw.Count; j++)
                {
                    foreach (Meet.Hit hit in Meet.Of(raw[i], raw[j], tolerance).Hits)
                    {
                        cuts[i].Add(raw[i].Clamp(hit.A));
                        cuts[j].Add(raw[j].Clamp(hit.B));
                    }
                }
            }

            List<Func<Point3d, double, bool>> given = parts.ConvertAll(Nearer);
            var kept = new List<Path>();
            var sources = new Dictionary<Path, Source>();
            for (int i = 0; i < raw.Count; i++)
            {
                cuts[i].Sort();
                double from = cuts[i][0];
                foreach (double to in cuts[i])
                {
                    if (!(to - from > 1e-9))
                    {
                        continue;
                    }

                    Path piece = raw[i].Clone();
                    piece.Start = from;
                    piece.End = to;
                    if (Clear(piece, given, distance))
                    {
                        kept.Add(piece);
                        if (origin.TryGetValue(raw[i], out int part))
                        {
                            sources[piece] = new Source(part, from > raw[i].Start + 1e-9, to < raw[i].End - 1e-9);
                        }
                    }

                    from = to;
                }
            }

            Prune(kept);
            var runs = new List<List<Path>>();
            foreach (Path piece in kept)
            {
                List<Path> run = runs.Find(r => Meets(r[^1], piece));
                if (run == null)
                {
                    runs.Add(new List<Path> { piece });
                }
                else
                {
                    run.Add(piece);
                }
            }

            // A run that ends where an earlier one starts goes before it.
            for (int i = 0; i < runs.Count; i++)
            {
                for (int j = i + 1; j < runs.Count; j++)
                {
                    if (Meets(runs[j][^1], runs[i][0]))
                    {
                        runs[j].AddRange(runs[i]);
                        runs[i] = runs[j];
                        runs.RemoveAt(j);
                        j = i;
                    }
                }
            }

            if (closed)
            {
                runs.ForEach(run => Begin(run, sources));
            }

            return runs.ConvertAll(run => Curve3d.Wrap(run.Count == 1 ? run[0] : new ChainPath(run))).ToArray();
        }

        // One piece of a chain a distance beside it: a segment moved, an arc of another radius, else the offset curve with its
        // loops cut off. None where nothing is left.
        private static IEnumerable<Path> Offset(Path part, Vector3d normal, double distance, double near)
        {
            if (part is LinePath line)
            {
                var moved = (LinePath)line.Clone();
                moved.Origin += normal.CrossProduct(line.Vector.GetNormal()) * distance;
                yield return moved;
            }
            else if (part is ConicPath arc && arc.A == arc.B)
            {
                var round = (ConicPath)arc.Clone();
                double radius = arc.A - (normal.DotProduct(arc.Normal) < 0.0 ? -distance : distance);
                if (radius > near)
                {
                    round.A = radius;
                    round.B = radius;
                    yield return round;
                }
            }
            else
            {
                foreach (List<OffsetPath> run in OffsetLoops.Of(new OffsetPath(part.Clone(), normal, distance)))
                {
                    foreach (OffsetPath piece in run)
                    {
                        yield return piece;
                    }
                }
            }
        }

        // Joins the end of one piece to the start of the next: trims the two, and gives what lies between them.
        private static List<Path> Corner(
            Piece a,
            Piece b,
            Vector3d normal,
            double distance,
            OffsetCurveExtensionType extensionType,
            double near
        )
        {
            Point3d end = a.Offset.Point(a.Offset.End);
            Point3d start = b.Offset.Point(b.Offset.Start);
            if (end.DistanceTo(start) <= Math.Max(near, 1e-7))
            {
                return null;
            }

            Point3d corner = a.Given.Point(a.Given.End);
            Vector3d into = a.Given.Derivative(a.Given.End, 1).GetNormal();
            Vector3d out_ = b.Given.Derivative(b.Given.Start, 1).GetNormal();
            double turn = into.CrossProduct(out_).DotProduct(normal);
            bool back = Math.Abs(turn) <= 1e-9 && into.DotProduct(out_) < 0.0;
            if (!back && turn * distance > 0.0)
            {
                // The corner closes: the pieces cross.
                double s = a.Offset.End;
                double t = b.Offset.Start;
                bool crossed =
                    Cross(a.Offset, b.Offset, ref s, ref t) && s <= a.Offset.End + 1e-9 && t >= b.Offset.Start - 1e-9;
                if (crossed && s >= a.Offset.Start - 1e-9 && t <= b.Offset.End + 1e-9)
                {
                    a.Offset.End = s;
                    b.Offset.Start = t;
                    return null;
                }

                // They cross far from their ends, or not at all. Beside a cusp, where the offset hardly moves, the search
                // from the ends can run past one piece to another crossing.
                Meet.Result meet = Meet.Of(a.Offset, b.Offset, new Tolerance(1e-10, Math.Max(near, 1e-10)));
                if (meet.Hits.Count > 0)
                {
                    Meet.Hit best = meet.Hits[0];
                    foreach (Meet.Hit hit in meet.Hits)
                    {
                        if (hit.Point.DistanceTo(corner) < best.Point.DistanceTo(corner))
                        {
                            best = hit;
                        }
                    }

                    a.Offset.End = best.A;
                    b.Offset.Start = best.B;
                    return null;
                }

                // Carried on past its other end: one of the two is passed over whole, and has no length left.
                if (crossed)
                {
                    a.Offset.End = s;
                    b.Offset.Start = t;
                    return null;
                }

                // One of the two is passed over whole: the shorter goes.
                Path shorter =
                    Math.Abs(a.Offset.Length(a.Offset.Start, a.Offset.End))
                    < Math.Abs(b.Offset.Length(b.Offset.Start, b.Offset.End))
                        ? a.Offset
                        : b.Offset;
                shorter.End = shorter.Start;
                return null;
            }

            if (extensionType == OffsetCurveExtensionType.Extend && !back)
            {
                double s = a.Offset.End;
                double t = b.Offset.Start;
                if (Cross(a.Offset, b.Offset, ref s, ref t) && s >= a.Offset.End - 1e-9 && t <= b.Offset.Start + 1e-9)
                {
                    a.Offset.End = s;
                    b.Offset.Start = t;
                    return null;
                }
            }

            // An arc about the corner, the way the chain turns.
            Vector3d about = (back ? distance > 0.0 : turn < 0.0) ? -normal : normal;
            Vector3d first = (end - corner).GetNormal();
            Vector3d second = (start - corner).GetNormal();
            double sweep = Math.Atan2(about.CrossProduct(first).DotProduct(second), first.DotProduct(second));
            sweep += sweep < 0.0 ? Path.TwoPi : 0.0;
            ConicPath arc = Conics.Arc(corner, about, first, Math.Abs(distance), 0.0, sweep);
            if (extensionType != OffsetCurveExtensionType.Chamfer)
            {
                return new List<Path> { arc };
            }

            Point3d middle = arc.Point(0.5 * sweep);
            var flat = new LinePath(middle, arc.Derivative(0.5 * sweep, 1).GetNormal(), 0.0, 0.0);
            double s1 = a.Offset.End;
            double u = 0.0;
            double t1 = b.Offset.Start;
            double v = 0.0;
            if (!Cross(a.Offset, flat, ref s1, ref u) || !Cross(b.Offset, flat, ref t1, ref v) || !(v > u))
            {
                return new List<Path> { arc };
            }

            a.Offset.End = s1;
            b.Offset.Start = t1;
            flat.Start = u;
            flat.End = v;
            return new List<Path> { flat };
        }

        // Where two pieces, carried on past their ends if need be, cross: Newton from the parameters given.
        internal static bool Cross(Path a, Path b, ref double s, ref double t)
        {
            double u = s;
            double v = t;
            for (int i = 0; i < 50; i++)
            {
                Point3d point = a.Point(u);
                Vector3d gap = point - b.Point(v);
                if (gap.Length <= 1e-11 * Math.Max(1.0, point.GetAsVector().Length))
                {
                    s = u;
                    t = v;
                    return true;
                }

                Vector3d va = a.Derivative(u, 1);
                Vector3d vb = b.Derivative(v, 1);
                double aa = va.LengthSqrd;
                double bb = vb.LengthSqrd;
                double ab = va.DotProduct(vb);
                double det = (aa * bb) - (ab * ab);
                if (!(det > 1e-18 * aa * bb))
                {
                    return false;
                }

                double ga = gap.DotProduct(va);
                double gb = gap.DotProduct(vb);
                u -= ((bb * ga) - (ab * gb)) / det;
                v -= ((ab * ga) - (aa * gb)) / det;
                if (!double.IsFinite(u) || !double.IsFinite(v))
                {
                    return false;
                }
            }

            return false;
        }
    }
}
