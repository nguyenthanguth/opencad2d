using System;
using System.Collections.Generic;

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

                return new[] { Curve3d.Wrap(run.Count == 1 ? run[0] : new ChainPath(run)) };
            }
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
                if (Cross(a.Offset, b.Offset, ref s, ref t) && s <= a.Offset.End + 1e-9 && t >= b.Offset.Start - 1e-9)
                {
                    a.Offset.End = s;
                    b.Offset.Start = t;
                    return null;
                }

                // They cross far from their ends, or not at all.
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
        private static bool Cross(Path a, Path b, ref double s, ref double t)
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
