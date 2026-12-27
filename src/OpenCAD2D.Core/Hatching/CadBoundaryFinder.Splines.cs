using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public static partial class CadBoundaryFinder
    {
        // The chords of one knot span that places where a spline crosses itself are looked for between.
        private const int SpanSamples = 16;

        /// <summary>
        /// The loops a face traced is made of where it passes a corner more than once and an ellipse or a spline edges it: the
        /// face itself where it passes each corner once, or is edged by lines, arcs and polylines alone. The pieces of the
        /// walk between two visits of one corner are a loop of their own; one of no area, a line walked there and back, is
        /// left out.
        /// </summary>
        private static List<Cycle> SimpleLoops(Cycle face, double tol)
        {
            var whole = new List<Cycle> { face };

            if (!face.Steps.Exists(s => s.Piece.Curve != null))
            {
                return whole;
            }

            var walk = new List<int>(face.Steps.Count);
            var at = new Dictionary<int, int>(face.Steps.Count);
            var loops = new List<List<int>>();

            for (int i = 0; i < face.Steps.Count; i++)
            {
                int from = From(i);

                if (at.TryGetValue(from, out int since))
                {
                    List<int> loop = walk.GetRange(since, walk.Count - since);
                    walk.RemoveRange(since, loop.Count);
                    loop.ForEach(step => at.Remove(From(step)));
                    loops.Add(loop);
                }

                at[from] = walk.Count;
                walk.Add(i);
            }

            if (loops.Count == 0)
            {
                return whole;
            }

            loops.Add(walk);
            var cycles = new List<Cycle>(loops.Count);

            foreach (List<int> loop in loops)
            {
                var cycle = new Cycle { Component = face.Component };

                foreach (int step in loop)
                {
                    cycle.Vertices.Add(face.Vertices[step]);
                    cycle.Bulges.Add(face.Bulges[step]);
                    cycle.Sources.Add(face.Sources[step]);
                    cycle.Steps.Add(face.Steps[step]);
                }

                cycle.Area = Signed(cycle.Vertices, cycle.Bulges);

                if (Math.Abs(cycle.Area) > tol * tol)
                {
                    cycle.Outline = Corners(cycle.Vertices, cycle.Bulges, Array.Empty<string>()).Outline;
                    cycles.Add(cycle);
                }
            }

            return cycles.Count == 0 ? whole : cycles;

            int From(int step) => face.Steps[step].Forward ? face.Steps[step].Piece.A : face.Steps[step].Piece.B;
        }

        // The chords of each span of a spline of many spans.
        private const int SpanChords = 4;

        /// <summary>
        /// The chords a curve is drawn with where faces are traced: <see cref="CurvePoints"/>, or four to each span of a
        /// spline of more than 16, so that they follow it. With 64 chords a wheel of 100 teeth, 200 spans, was drawn past its
        /// teeth, and a point 52 out in one of them was taken to be outside it.
        /// </summary>
        private static int ChordsOf(CurveSource curve) =>
            curve.Spline2 == null ? CurvePoints : ChordsOf(curve.Spline2.ControlPoints.Count, curve.Spline2.Degree);

        // The chords of a spline of so many control points and this degree.
        private static int ChordsOf(int controlPoints, int degree) =>
            Math.Max(CurvePoints, SpanChords * (controlPoints - degree));

        /// <summary>
        /// Leaves out an even parameter whose point lies as near a place the curve is met as corners are told apart. The two
        /// are one corner, and another edge within the tolerance of the sample alone would be cut there at a parameter worked
        /// out along a chord: a region of the loop of a spline that crosses itself 0.0003 from one of its 64 points had ends
        /// 0.000007 apart, and could not be read back. <paramref name="parameters"/> is sorted.
        /// </summary>
        private static void DropNearSamples(CurveSource curve, List<double> parameters, int chords, double tol)
        {
            double near = 4.0 * tol;
            var drop = new List<int>();

            for (int i = 0; i < parameters.Count; i++)
            {
                if (IsEven(parameters[i], chords))
                {
                    continue;
                }

                GeoPoint2 place = curve.PointAt(parameters[i]);

                for (int j = i - 1; j <= i + 1; j += 2)
                {
                    if (
                        j > 0
                        && j < parameters.Count - 1
                        && parameters[j] > 0.0
                        && parameters[j] < 1.0
                        && IsEven(parameters[j], chords)
                        && place.DistanceTo(curve.PointAt(parameters[j])) <= near
                    )
                    {
                        drop.Add(j);
                    }
                }
            }

            drop.Sort();

            for (int i = drop.Count - 1; i >= 0; i--)
            {
                if (i == 0 || drop[i] != drop[i - 1])
                {
                    parameters.RemoveAt(drop[i]);
                }
            }
        }

        // Whether a parameter is one of the even ones a curve is drawn with.
        private static bool IsEven(double u, int chords) => Math.Abs(u * chords - Math.Round(u * chords)) <= 1E-9;

        /// <summary>
        /// Gives two places where a curve is met that lie within one of its chords a corner of the curve between them, so that
        /// the thin area between the curve and a line that crosses it twice 2 apart is not lost: without it the chord between
        /// the two places lies on the line. <paramref name="parameters"/> holds the even parameters and those of the places,
        /// sorted.
        /// </summary>
        private static void PartPlaces(List<double> parameters, int chords)
        {
            int count = parameters.Count;

            for (int i = 1; i < count; i++)
            {
                double from = parameters[i - 1];
                double to = parameters[i];

                if (to - from > 1E-9 && !IsEven(from, chords) && !IsEven(to, chords))
                {
                    parameters.Add((from + to) / 2.0);
                }
            }

            if (parameters.Count > count)
            {
                parameters.Sort();
            }
        }

        /// <summary>Whether two edges cross at a place that is a corner of neither.</summary>
        private static bool CrossBetweenCorners(Raw a, Raw b, Tolerance tolerance)
        {
            if (a.MaxX < b.MinX || b.MaxX < a.MinX || a.MaxY < b.MinY || b.MaxY < a.MinY)
            {
                return false;
            }

            double tol = tolerance.EqualPoint;

            // Two chords, which most are: they cross where each one's ends lie further than the tolerance either side of the
            // other's line.
            if (!a.IsArc && !b.IsArc)
            {
                return Apart(a, b) && Apart(b, a);

                bool Apart(Raw line, Raw other)
                {
                    double dx = line.End.X - line.Start.X;
                    double dy = line.End.Y - line.Start.Y;
                    double slack = tol * Math.Sqrt(dx * dx + dy * dy);
                    double p = dx * (other.Start.Y - line.Start.Y) - dy * (other.Start.X - line.Start.X);
                    double q = dx * (other.End.Y - line.Start.Y) - dy * (other.End.X - line.Start.X);
                    return (p > slack && q < -slack) || (p < -slack && q > slack);
                }
            }

            foreach (GeoPoint2 point in a.Edge.GetIntersections(b.Edge, tolerance))
            {
                if (
                    point.DistanceTo(a.Start) > tol
                    && point.DistanceTo(a.End) > tol
                    && point.DistanceTo(b.Start) > tol
                    && point.DistanceTo(b.End) > tol
                )
                {
                    return true;
                }
            }

            return false;
        }

        internal sealed partial class Cycle
        {
            /// <summary>
            /// Brings two runs of splines that follow each other to where the curves meet. The place a curve is cut is worked
            /// out on the curve where the library gives the crossing; where it gives none, as between two splines that lie on
            /// each other in part, it is worked out along a chord and may miss by more than the edges of a loop may: the area
            /// was then kept on chords, and BOUNDARY refused it.
            /// </summary>
            private static void MeetSplines(List<CycleRun> runs)
            {
                for (int i = 0; runs.Count > 1 && i < runs.Count; i++)
                {
                    CycleRun before = runs[i];
                    CycleRun after = runs[(i + 1) % runs.Count];

                    if (before.Curve?.Spline2 is not GeoSpline2 first || after.Curve?.Spline2 is not GeoSpline2 second)
                    {
                        continue;
                    }

                    // A closed spline's run may be told a turn below nought or above one.
                    double turnBefore = before.U1 < 0.0 || before.U1 > 1.0 ? Math.Floor(before.U1) : 0.0;
                    double turnAfter = after.U0 < 0.0 || after.U0 > 1.0 ? Math.Floor(after.U0) : 0.0;
                    double a = first.GetKnotAtParameter(before.U1 - turnBefore);
                    double b = second.GetKnotAtParameter(after.U0 - turnAfter);
                    GeoPoint2 end = first.GetPointAtKnot(a);
                    double missed = end.DistanceTo(second.GetPointAtKnot(b));

                    if (missed <= 1E-7)
                    {
                        continue;
                    }

                    Newton(first, second, a, b, out double u, out double v);
                    GeoPoint2 met = first.GetPointAtKnot(u);

                    // Met, and no further off than the two ends were apart, many times over at a flat angle.
                    if (met.DistanceTo(second.GetPointAtKnot(v)) <= 1E-8 && met.DistanceTo(end) <= 100.0 * missed)
                    {
                        before.U1 = turnBefore + first.GetParameterAtKnot(u);
                        after.U0 = turnAfter + second.GetParameterAtKnot(v);
                    }
                }
            }
        }

        private sealed partial class Graph
        {
            // The most times a chord of a curve is halved to part it from what the curve does not cross.
            private const int MostHalvings = 8;

            /// <summary>
            /// Halves the chords of curves that cross where their curves do not, and cuts the edges again: every true crossing
            /// is a corner of the curve's chords already, so a chord that crosses an edge between their corners stands for a
            /// curve that only passes close by, and a face traced through that crossing would have edges that do not meet. Two
            /// loops of one spline 0.2 apart, drawn with chords 3 long, are parted so. Where no chord crosses so, as nearly
            /// everywhere, nothing is done.
            /// </summary>
            private void PartChords(List<Raw> raws, bool alongX)
            {
                for (int round = 0; round < MostHalvings && raws.Exists(r => r.Crossed); round++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    var parted = new List<Raw>(raws.Count + 16);

                    foreach (Raw raw in raws)
                    {
                        // A chord no longer than the tolerance four times over is as near its curve as corners are told apart.
                        if (!raw.Crossed || raw.Start.DistanceTo(raw.End) <= 4.0 * _tol)
                        {
                            raw.Cuts.Clear();
                            raw.Crossed = false;
                            parted.Add(raw);
                            continue;
                        }

                        double middle = (raw.Param0 + raw.Param1) / 2.0;
                        GeoPoint2 point = raw.Curve.PointAt(middle);
                        parted.Add(new Raw(raw.Start, point, 0.0, raw.Source, raw.Curve, raw.Param0, middle));
                        parted.Add(new Raw(point, raw.End, 0.0, raw.Source, raw.Curve, middle, raw.Param1));
                    }

                    raws.Clear();
                    raws.AddRange(parted);
                    Cut(raws, alongX);
                }
            }
        }

        // Where a spline turns more than 15 degrees between two samples they are halved, ten times at most: a loop too small for
        // the samples of its span, 0.2 high on a span 40 long, turns right round between two of them.
        private const int MostSampleHalvings = 10;

        private static readonly double LeastAlong = Math.Cos(Math.PI / 12.0);

        // Adds the knot values after "from" up to "to" that the chords of a spline go between.
        private static void SampleTurns(
            GeoSpline2 spline,
            double from,
            GeoVector2 leaving,
            double to,
            GeoVector2 arriving,
            int halvings,
            List<double> into
        )
        {
            // The tangents at the two ends alone: round a loop the curve leaves and arrives at a slant.
            double along = leaving.X * arriving.X + leaving.Y * arriving.Y;
            double lengths =
                (leaving.X * leaving.X + leaving.Y * leaving.Y) * (arriving.X * arriving.X + arriving.Y * arriving.Y);

            if (halvings > 0 && along < LeastAlong * Math.Sqrt(lengths))
            {
                double middle = (from + to) / 2.0;
                GeoVector2 through = spline.GetDerivativeAtKnot(middle, 1);
                SampleTurns(spline, from, leaving, middle, through, halvings - 1, into);
                SampleTurns(spline, middle, through, to, arriving, halvings - 1, into);
                return;
            }

            into.Add(to);
        }

        /// <summary>
        /// Adds the parameters where a spline crosses itself, both of each crossing, so that it is cut there as it is where
        /// another object crosses it: the library gives the meetings of two splines and none of one with itself. A spline of
        /// control points (0, 0), (60, 30), (-30, 30) and (30, 0) crosses itself at (15, 9), and the area picked
        /// in its loop is cut there. The places are found between <see cref="SpanSamples"/> chords of each knot span, more where
        /// the spline turns sharply, and then on the curve itself by Newton's method, so two crossings as near each other as
        /// the curve is to such a chord may not be found.
        /// </summary>
        private static void AddSelfCrossings(GeoSpline2 spline, double tol, List<double> into)
        {
            if (CannotCrossItself(spline))
            {
                return;
            }

            IReadOnlyList<double> knots = spline.Knots;
            double start = spline.DomainStart;
            double end = spline.DomainEnd;
            var at = new List<double> { start };

            GeoVector2 leaving = spline.GetDerivativeAtKnot(start, 1);

            for (int i = 0; i + 1 < knots.Count; i++)
            {
                double from = Math.Max(start, knots[i]);
                double to = Math.Min(end, knots[i + 1]);

                for (int k = 1; to > from && k <= SpanSamples; k++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    double next = k == SpanSamples ? to : from + (to - from) * k / SpanSamples;
                    GeoVector2 arriving = spline.GetDerivativeAtKnot(next, 1);
                    SampleTurns(spline, at[at.Count - 1], leaving, next, arriving, MostSampleHalvings, at);
                    leaving = arriving;
                }
            }

            int count = at.Count - 1;
            var points = new GeoPoint2[at.Count];
            double minX = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity;
            double maxY = double.NegativeInfinity;

            for (int i = 0; i < at.Count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                points[i] = spline.GetPointAtKnot(at[i]);
                minX = Math.Min(minX, points[i].X);
                maxX = Math.Max(maxX, points[i].X);
                minY = Math.Min(minY, points[i].Y);
                maxY = Math.Max(maxY, points[i].Y);
            }

            // The chords are swept along the axis the spline spreads over more, the fewer pairs.
            bool alongX = maxX - minX >= maxY - minY;
            var low = new double[count];
            var order = new int[count];

            for (int i = 0; i < count; i++)
            {
                low[i] = alongX ? Math.Min(points[i].X, points[i + 1].X) : Math.Min(points[i].Y, points[i + 1].Y);
                order[i] = i;
            }

            Array.Sort(order, (a, b) => low[a] != low[b] ? low[a].CompareTo(low[b]) : a.CompareTo(b));
            bool closed = points[0].DistanceTo(points[count]) <= tol;
            var found = new List<(double A, double B)>();

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                int a = order[i];
                double high = alongX ? Math.Max(points[a].X, points[a + 1].X) : Math.Max(points[a].Y, points[a + 1].Y);

                for (int j = i + 1; j < count && low[order[j]] <= high + tol; j++)
                {
                    int first = Math.Min(a, order[j]);
                    int second = Math.Max(a, order[j]);

                    // Neighbouring chords share an end, which is no crossing.
                    if (
                        second - first < 2
                        || !ChordsCross(
                            points[first],
                            points[first + 1],
                            points[second],
                            points[second + 1],
                            out double s,
                            out double t
                        )
                        || !Refine(
                            spline,
                            at[first] + s * (at[first + 1] - at[first]),
                            at[second] + t * (at[second + 1] - at[second]),
                            tol,
                            out double u,
                            out double v
                        )
                    )
                    {
                        continue;
                    }

                    // The two ends of a closed spline are one point of it and not a crossing.
                    double near = (end - start) * 1E-6;

                    if (v - u <= near || (closed && u - start <= near && end - v <= near))
                    {
                        continue;
                    }

                    found.Add((u, v));
                }
            }

            // One crossing is met by more than one pair of chords, and is taken once.
            found.Sort((x, y) => x.A != y.A ? x.A.CompareTo(y.A) : x.B.CompareTo(y.B));
            double same = (end - start) * 1E-7;

            for (int i = found.Count - 1; i > 0; i--)
            {
                if (found[i].A - found[i - 1].A <= same && Math.Abs(found[i].B - found[i - 1].B) <= same)
                {
                    found.RemoveAt(i);
                }
            }

            foreach ((double u, double v) in found)
            {
                double p = spline.GetParameterAtKnot(u);
                double q = spline.GetParameterAtKnot(v);
                AddInside(p, into);
                AddInside(q, into);

                // A small loop keeps two corners of its own, or its chord would run from the crossing to the crossing.
                if (q - p < 4.0 / CurvePoints)
                {
                    AddInside(p + (q - p) / 3.0, into);
                    AddInside(q - (q - p) / 3.0, into);
                }
                else if (closed && 1.0 - (q - p) < 4.0 / CurvePoints)
                {
                    AddInside(p / 2.0, into);
                    AddInside(q + (1.0 - q) / 2.0, into);
                }
            }

            void AddInside(double parameter, List<double> list)
            {
                if (parameter > 1E-9 && parameter < 1.0 - 1E-9)
                {
                    list.Add(parameter);
                }
            }
        }

        /// <summary>
        /// Whether the control points alone say that a spline does not cross itself. A spline crosses a line no more often
        /// than the polygon of its control points does, so it does not cross itself where that polygon goes on one way (each
        /// side of a wavy room), goes once round a middle always the same way (a wheel of 1,000 teeth), turns by less than
        /// half a turn in all, or closed by its chord is convex. No point of such a spline is worked out.
        /// </summary>
        private static bool CannotCrossItself(GeoSpline2 spline)
        {
            IReadOnlyList<GeoPoint2> points = spline.ControlPoints;

            if (GoesOneWay(points) || GoesOnceRound(points))
            {
                return true;
            }

            var edges = new List<(double X, double Y)>(points.Count + 1);

            for (int i = 1; i < points.Count; i++)
            {
                Add(points[i - 1], points[i]);
            }

            double open = 0.0;

            for (int i = 1; i < edges.Count; i++)
            {
                open += Math.Abs(Turn(edges[i - 1], edges[i]));
            }

            if (open < Math.PI - 1E-6)
            {
                return true;
            }

            Add(points[points.Count - 1], points[0]);
            double all = 0.0;
            double whole = 0.0;

            for (int i = 0; i < edges.Count; i++)
            {
                double turn = Turn(edges[i], edges[(i + 1) % edges.Count]);
                all += turn;
                whole += Math.Abs(turn);
            }

            return whole - Math.Abs(all) <= 1E-9 && whole <= 2.0 * Math.PI + 1E-6;

            void Add(GeoPoint2 from, GeoPoint2 to)
            {
                double x = to.X - from.X;
                double y = to.Y - from.Y;

                if (x != 0.0 || y != 0.0)
                {
                    edges.Add((x, y));
                }
            }

            double Turn((double X, double Y) a, (double X, double Y) b) =>
                Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y);
        }

        // Whether every side of the control polygon goes forward along the way from its first point to its last.
        private static bool GoesOneWay(IReadOnlyList<GeoPoint2> points)
        {
            double x = points[points.Count - 1].X - points[0].X;
            double y = points[points.Count - 1].Y - points[0].Y;

            for (int i = 1; i < points.Count; i++)
            {
                if (!((points[i].X - points[i - 1].X) * x + (points[i].Y - points[i - 1].Y) * y > 0.0))
                {
                    return false;
                }
            }

            return true;
        }

        // Whether a closed control polygon goes round the middle of its points once, every side of it the same way.
        private static bool GoesOnceRound(IReadOnlyList<GeoPoint2> points)
        {
            int count = points.Count - 1;

            if (count < 3 || points[0].X != points[count].X || points[0].Y != points[count].Y)
            {
                return false;
            }

            double middleX = 0.0;
            double middleY = 0.0;

            for (int i = 0; i < count; i++)
            {
                middleX += points[i].X / count;
                middleY += points[i].Y / count;
            }

            double round = 0.0;
            int way = 0;

            for (int i = 0; i < count; i++)
            {
                double ax = points[i].X - middleX;
                double ay = points[i].Y - middleY;
                double bx = points[i + 1].X - middleX;
                double by = points[i + 1].Y - middleY;
                double cross = ax * by - ay * bx;
                int side = Math.Sign(cross);

                if (side == 0 || (way != 0 && side != way))
                {
                    return false;
                }

                way = side;
                round += Math.Atan2(cross, ax * bx + ay * by);
            }

            return Math.Abs(round) < 3.0 * Math.PI;
        }

        /// <summary>Whether two chords cross, and the share of each where they do; chords along one line do not.</summary>
        private static bool ChordsCross(
            GeoPoint2 a0,
            GeoPoint2 a1,
            GeoPoint2 b0,
            GeoPoint2 b1,
            out double s,
            out double t
        )
        {
            double ax = a1.X - a0.X;
            double ay = a1.Y - a0.Y;
            double bx = b1.X - b0.X;
            double by = b1.Y - b0.Y;
            double det = ax * by - ay * bx;
            s = t = 0.0;

            if (det == 0.0)
            {
                return false;
            }

            s = ((b0.X - a0.X) * by - (b0.Y - a0.Y) * bx) / det;
            t = ((b0.X - a0.X) * ay - (b0.Y - a0.Y) * ax) / det;

            // A little past an end, as the curve bows away from its chord: Newton's method settles what is there.
            return s >= -0.01 && s <= 1.01 && t >= -0.01 && t <= 1.01;
        }

        /// <summary>The two knot values near the two given where the spline passes one point, by Newton's method.</summary>
        private static bool Refine(GeoSpline2 spline, double a, double b, double tol, out double u, out double v)
        {
            Newton(spline, spline, a, b, out u, out v);

            if (u > v)
            {
                (u, v) = (v, u);
            }

            return spline.GetPointAtKnot(u).DistanceTo(spline.GetPointAtKnot(v)) <= tol;
        }

        /// <summary>The knot values of two splines near the two given where they pass one point, as near as Newton's method gets.</summary>
        private static void Newton(GeoSpline2 first, GeoSpline2 second, double a, double b, out double u, out double v)
        {
            u = Math.Max(first.DomainStart, Math.Min(first.DomainEnd, a));
            v = Math.Max(second.DomainStart, Math.Min(second.DomainEnd, b));

            for (int step = 0; step < 32; step++)
            {
                GeoPoint2 p = first.GetPointAtKnot(u);
                GeoPoint2 q = second.GetPointAtKnot(v);
                double fx = p.X - q.X;
                double fy = p.Y - q.Y;

                if (fx * fx + fy * fy <= 1E-18)
                {
                    break;
                }

                GeoVector2 d = first.GetDerivativeAtKnot(u, 1);
                GeoVector2 e = second.GetDerivativeAtKnot(v, 1);
                double det = d.Y * e.X - d.X * e.Y;

                if (det == 0.0)
                {
                    break;
                }

                double du = (fx * e.Y - fy * e.X) / det;
                double dv = (fx * d.Y - fy * d.X) / det;
                u = Math.Max(first.DomainStart, Math.Min(first.DomainEnd, u + du));
                v = Math.Max(second.DomainStart, Math.Min(second.DomainEnd, v + dv));
            }
        }
    }
}
