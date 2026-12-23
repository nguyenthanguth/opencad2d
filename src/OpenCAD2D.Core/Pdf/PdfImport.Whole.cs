using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <content>What is done with the things of a page together: dashes, joining and the area asked.</content>
    internal sealed partial class PdfImport
    {
        #region Dashes

        /// <summary>A short line that may be one of the dashes of a longer one.</summary>
        private sealed class DashPiece
        {
            public int Index;
            public double Angle;
            public double Length;
            public PdfVertex From;
            public PdfVertex To;
            public double Along;
            public double Across;
        }

        /// <summary>Dashes found to follow each other on one line, from the first one's start to the last one's end.</summary>
        private sealed class DashChain
        {
            public DashPiece First;
            public PdfVertex To;
            public double Longest;
            public List<int> Others = new List<int>();
        }

        // How many chains beside a dash are looked at: lines drawn over each other are not followed without end.
        private const int ChainsLooked = 64;

        /// <summary>
        /// Makes one line of a linetype of three or more dashes on one straight line, evenly apart. A dash is measured against
        /// the line from the first dash to the last, not by its own angle, which the rounding of a short dash's ends turns.
        /// </summary>
        private void InferDashes()
        {
            var pieces = new List<DashPiece>();

            for (int i = 0; i < _things.Count; i++)
            {
                if (!(_things[i] is PdfImportPath p) || p.Closed || p.Vertices.Count != 2 || p.Vertices[0].Bulge != 0.0)
                {
                    continue;
                }

                PdfVertex a = p.Vertices[0];
                PdfVertex b = p.Vertices[1];
                double length = Distance(a.X, a.Y, b.X, b.Y);

                if (!(length > 1E-4 * Scale))
                {
                    continue;
                }

                double angle = Math.Atan2(b.Y - a.Y, b.X - a.X);

                // One way for a line, whichever way it was drawn.
                angle =
                    angle > Math.PI / 2.0 ? angle - Math.PI
                    : angle <= -Math.PI / 2.0 ? angle + Math.PI
                    : angle;
                pieces.Add(
                    new DashPiece
                    {
                        Index = i,
                        Angle = angle,
                        Length = length,
                        From = a,
                        To = b,
                    }
                );
            }

            int Look(DashPiece a, DashPiece b)
            {
                var p = (PdfImportPath)_things[a.Index];
                var q = (PdfImportPath)_things[b.Index];
                int by = p.Rgb.CompareTo(q.Rgb);
                by = by != 0 ? by : p.Width.CompareTo(q.Width);
                return by != 0 ? by : string.CompareOrdinal(p.Layer, q.Layer);
            }

            pieces.Sort(
                (a, b) =>
                {
                    int by = Look(a, b);
                    by = by != 0 ? by : a.Angle.CompareTo(b.Angle);
                    return by != 0 ? by : a.Index.CompareTo(b.Index);
                }
            );

            var gone = new bool[_things.Count];
            const double Apart = 0.01;

            for (int i = 0; i < pieces.Count; )
            {
                _stop.ThrowIfCancellationRequested();
                int end = i + 1;

                while (end < pieces.Count && Look(pieces[i], pieces[end]) == 0)
                {
                    end++;
                }

                // The dashes of one look, split into the ways they run; a way just short of upright is the one just past it.
                var ways = new List<List<DashPiece>>();

                for (int k = i; k < end; k++)
                {
                    if (ways.Count == 0 || pieces[k].Angle - pieces[k - 1].Angle > Apart)
                    {
                        ways.Add(new List<DashPiece>());
                    }

                    ways[ways.Count - 1].Add(pieces[k]);
                }

                if (ways.Count > 1 && pieces[i].Angle + Math.PI - pieces[end - 1].Angle <= Apart)
                {
                    ways[0].AddRange(ways[ways.Count - 1]);
                    ways.RemoveAt(ways.Count - 1);
                }

                foreach (List<DashPiece> way in ways)
                {
                    Chains(way, gone);
                }

                i = end;
            }

            Remove(gone);
        }

        /// <summary>Follows the dashes of one look and way along their direction, and makes a line of every three or more.</summary>
        private void Chains(List<DashPiece> way, bool[] gone)
        {
            if (way.Count < 3)
            {
                return;
            }

            double sin = 0.0;
            double cos = 0.0;
            double cx = 0.0;
            double cy = 0.0;

            foreach (DashPiece d in way)
            {
                sin += d.Length * Math.Sin(2.0 * d.Angle);
                cos += d.Length * Math.Cos(2.0 * d.Angle);
                cx += d.From.X / way.Count;
                cy += d.From.Y / way.Count;
            }

            double angle = Math.Atan2(sin, cos) / 2.0;
            double ux = Math.Cos(angle);
            double uy = Math.Sin(angle);

            foreach (DashPiece d in way)
            {
                if ((d.To.X - d.From.X) * ux + (d.To.Y - d.From.Y) * uy < 0.0)
                {
                    (d.From, d.To) = (d.To, d.From);
                }

                double mx = (d.From.X + d.To.X) / 2.0 - cx;
                double my = (d.From.Y + d.To.Y) / 2.0 - cy;
                d.Along = mx * ux + my * uy;
                d.Across = my * ux - mx * uy;
            }

            way.Sort(
                (a, b) =>
                {
                    int by = a.Along.CompareTo(b.Along);
                    return by != 0 ? by : a.Index.CompareTo(b.Index);
                }
            );

            double on = 0.05 * Scale;
            double wide = Scale;
            var rows = new Dictionary<double, List<DashChain>>();
            var chains = new List<DashChain>();

            for (int i = 0; i < way.Count; i++)
            {
                if ((i & 255) == 255)
                {
                    _stop.ThrowIfCancellationRequested();
                }

                DashPiece d = way[i];
                double row = Math.Floor(d.Across / wide);
                DashChain best = null;
                double bestRow = 0.0;
                double nearest = double.PositiveInfinity;

                for (int step = -1; step <= 1; step++)
                {
                    if (!rows.TryGetValue(row + step, out List<DashChain> list))
                    {
                        continue;
                    }

                    for (int k = list.Count - 1; k >= 0 && k >= list.Count - ChainsLooked; k--)
                    {
                        DashChain c = list[k];
                        PdfVertex a = c.First.From;
                        double length = Distance(a.X, a.Y, c.To.X, c.To.Y);
                        double vx = (c.To.X - a.X) / length;
                        double vy = (c.To.Y - a.Y) / length;
                        double off = Math.Max(
                            Math.Abs((d.From.Y - a.Y) * vx - (d.From.X - a.X) * vy),
                            Math.Abs((d.To.Y - a.Y) * vx - (d.To.X - a.X) * vy)
                        );
                        double gap = (d.From.X - c.To.X) * vx + (d.From.Y - c.To.Y) * vy;

                        if (
                            off <= on
                            && off < nearest
                            && gap > 1E-4 * Scale
                            && gap <= 1.5 * Math.Max(c.Longest, d.Length)
                        )
                        {
                            best = c;
                            bestRow = row + step;
                            nearest = off;
                        }
                    }
                }

                if (best == null)
                {
                    best = new DashChain { First = d, Longest = d.Length };
                    chains.Add(best);
                }
                else
                {
                    rows[bestRow].Remove(best);
                    best.Longest = Math.Max(best.Longest, d.Length);
                    best.Others.Add(d.Index);
                }

                best.To = d.To;

                if (!rows.TryGetValue(row, out List<DashChain> into))
                {
                    rows[row] = into = new List<DashChain>();
                }

                into.Add(best);
            }

            foreach (DashChain c in chains)
            {
                if (c.Others.Count < 2)
                {
                    continue;
                }

                var line = (PdfImportPath)_things[c.First.Index];
                line.Vertices = new List<PdfVertex> { c.First.From, c.To };
                line.Dash = c.Longest;

                foreach (int other in c.Others)
                {
                    gone[other] = true;
                }
            }
        }

        private void Remove(bool[] gone)
        {
            int kept = 0;

            for (int i = 0; i < _things.Count; i++)
            {
                if (!gone[i])
                {
                    _things[kept++] = _things[i];
                }
            }

            _things.RemoveRange(kept, _things.Count - kept);
        }

        #endregion

        #region Joining

        /// <summary>
        /// Joins polylines of one colour, width and layer whose ends meet, as AutoCAD 2021 does: in the order they are painted,
        /// each takes the first that meets its end, then the first that meets its start. A point three meet at joins two.
        /// </summary>
        private void Join()
        {
            double near = 1E-4 * Scale;

            if (!(near > 0.0))
            {
                return;
            }

            double cell = 4.0 * near;

            // By where an end lies and what the path looks like, so that only paths that may be joined are looked through.
            var ends = new Dictionary<(double, double, int, double, string), EndsAt>();

            bool Open(int i) => _things[i] is PdfImportPath p && !p.Closed && p.Dash == 0.0;

            void Note(PdfVertex at, PdfImportPath p, int i)
            {
                var key = (Math.Floor(at.X / cell), Math.Floor(at.Y / cell), p.Rgb, p.Width, p.Layer);

                if (!ends.TryGetValue(key, out EndsAt list))
                {
                    ends[key] = list = new EndsAt();
                }

                list.Add(i);
            }

            for (int i = 0; i < _things.Count; i++)
            {
                if (Open(i))
                {
                    var p = (PdfImportPath)_things[i];
                    Note(p.Vertices[0], p, i);
                    Note(p.Vertices[p.Vertices.Count - 1], p, i);
                }
            }

            var gone = new bool[_things.Count];
            var used = new bool[_things.Count];
            int looked = 0;

            // The first path painted, not yet used, with an end at a point.
            int Meeting(PdfVertex at, PdfImportPath with)
            {
                int best = -1;
                double x = Math.Floor(at.X / cell);
                double y = Math.Floor(at.Y / cell);

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!ends.TryGetValue((x + dx, y + dy, with.Rgb, with.Width, with.Layer), out EndsAt list))
                        {
                            continue;
                        }

                        for (int k = list.Free(0, used); k < list.Count; k = list.Free(k + 1, used))
                        {
                            if ((++looked & 4095) == 0)
                            {
                                _stop.ThrowIfCancellationRequested();
                            }

                            int i = list[k];

                            if (best >= 0 && i >= best)
                            {
                                break;
                            }

                            var p = (PdfImportPath)_things[i];
                            PdfVertex first = p.Vertices[0];
                            PdfVertex last = p.Vertices[p.Vertices.Count - 1];

                            if (
                                Distance(first.X, first.Y, at.X, at.Y) <= near
                                || Distance(last.X, last.Y, at.X, at.Y) <= near
                            )
                            {
                                best = i;
                                break;
                            }
                        }
                    }
                }

                return best;
            }

            for (int i = 0; i < _things.Count; i++)
            {
                if ((i & 1023) == 1023)
                {
                    _stop.ThrowIfCancellationRequested();
                }

                if (used[i] || !Open(i))
                {
                    continue;
                }

                var path = (PdfImportPath)_things[i];
                used[i] = true;
                List<PdfVertex> after = path.Vertices;
                var before = new List<PdfVertex>();

                // What follows its end.
                for (int other; (other = Meeting(after[after.Count - 1], path)) >= 0; )
                {
                    used[other] = gone[other] = true;
                    Append(after, ((PdfImportPath)_things[other]).Vertices, near);
                }

                // What leads to its start, gathered backwards from the start.
                before.Add(after[0]);
                before[0] = new PdfVertex(after[0].X, after[0].Y);

                for (int other; (other = Meeting(before[before.Count - 1], path)) >= 0; )
                {
                    used[other] = gone[other] = true;
                    Append(before, ((PdfImportPath)_things[other]).Vertices, near);
                }

                if (before.Count > 1)
                {
                    List<PdfVertex> whole = Reversed(before);
                    whole.RemoveAt(whole.Count - 1);
                    whole.AddRange(after);
                    path.Vertices = after = whole;
                }

                PdfVertex head = after[0];
                PdfVertex tail = after[after.Count - 1];

                if (
                    (after.Count > 3 || (after.Count == 3 && (head.Bulge != 0.0 || after[1].Bulge != 0.0)))
                    && Distance(head.X, head.Y, tail.X, tail.Y) <= near
                )
                {
                    after.RemoveAt(after.Count - 1);
                    path.Closed = true;
                }
            }

            Remove(gone);
        }

        /// <summary>
        /// The paths with an end in one place, in the order they are painted, with a jump over those already used, so that a
        /// point a hundred thousand lines meet at is not read through for each of them.
        /// </summary>
        private sealed class EndsAt
        {
            private readonly List<int> _paths = new List<int>(2);
            private readonly List<int> _next = new List<int>(2);

            public int Count => _paths.Count;

            public int this[int k] => _paths[k];

            public void Add(int path)
            {
                _paths.Add(path);
                _next.Add(_paths.Count);
            }

            /// <summary>The first place from k on whose path is not used.</summary>
            public int Free(int k, bool[] used)
            {
                int at = k;

                while (at < _paths.Count && used[_paths[at]])
                {
                    at = _next[at];
                }

                // What was jumped over jumps to the end of it next time.
                while (k < at)
                {
                    int next = _next[k];
                    _next[k] = at;
                    k = next;
                }

                return at;
            }
        }

        private static List<PdfVertex> Reversed(List<PdfVertex> vertices)
        {
            int n = vertices.Count;
            var reversed = new List<PdfVertex>(n);

            for (int i = n - 1; i >= 0; i--)
            {
                reversed.Add(new PdfVertex(vertices[i].X, vertices[i].Y, i > 0 ? -vertices[i - 1].Bulge : 0.0));
            }

            return reversed;
        }

        /// <summary>Adds to a path one that meets its end, turned round where it meets it with its own end.</summary>
        private static void Append(List<PdfVertex> path, List<PdfVertex> more, double near)
        {
            PdfVertex end = path[path.Count - 1];

            if (Distance(more[0].X, more[0].Y, end.X, end.Y) > near)
            {
                more = Reversed(more);
            }

            // The meeting point takes the bulge of the segment it now starts.
            path[path.Count - 1] = new PdfVertex(end.X, end.Y, more[0].Bulge);

            for (int i = 1; i < more.Count; i++)
            {
                path.Add(more[i]);
            }
        }

        #endregion

        #region The area

        private static void Extent(PdfImportThing thing, double[] box)
        {
            box[0] = box[1] = double.PositiveInfinity;
            box[2] = box[3] = double.NegativeInfinity;

            void Add(double x, double y)
            {
                box[0] = Math.Min(box[0], x);
                box[1] = Math.Min(box[1], y);
                box[2] = Math.Max(box[2], x);
                box[3] = Math.Max(box[3], y);
            }

            foreach (double[] outline in Outlines(thing))
            {
                for (int i = 0; i + 1 < outline.Length; i += 2)
                {
                    Add(outline[i], outline[i + 1]);
                }
            }
        }

        /// <summary>A thing as runs of points, x and y in turn, its arcs cut into pieces; an area's rings end where they began.</summary>
        private static IEnumerable<double[]> Outlines(PdfImportThing thing)
        {
            switch (thing)
            {
                case PdfImportPath path:
                    yield return Flat(path.Vertices, path.Closed);
                    break;
                case PdfImportArea area:
                    foreach (List<PdfVertex> ring in area.Rings)
                    {
                        yield return Flat(ring, true);
                    }

                    break;
                case PdfImportRound round:
                {
                    double sweep = round.IsCircle ? TwoPi : (round.End - round.Start + 2.0 * TwoPi) % TwoPi;
                    var points = new double[66];

                    for (int i = 0; i <= 32; i++)
                    {
                        double angle = round.Start + sweep * i / 32.0;
                        points[2 * i] = round.X + round.Radius * Math.Cos(angle);
                        points[2 * i + 1] = round.Y + round.Radius * Math.Sin(angle);
                    }

                    yield return points;
                    break;
                }

                case PdfImportCurve curve:
                {
                    var s = new Segment
                    {
                        X0 = curve.Points[0].X,
                        Y0 = curve.Points[0].Y,
                        Controls = new[] { curve.Points[1].X, curve.Points[1].Y, curve.Points[2].X, curve.Points[2].Y },
                        X1 = curve.Points[3].X,
                        Y1 = curve.Points[3].Y,
                    };
                    var points = new List<double> { s.X0, s.Y0 };
                    Pieces(s, points);
                    yield return points.ToArray();
                    break;
                }

                case PdfImportWords words:
                {
                    PdfImportRun last = words.Runs[words.Runs.Count - 1];
                    double length = last.At + last.Width;
                    double cos = Math.Cos(words.Rotation);
                    double sin = Math.Sin(words.Rotation);
                    double high = 0.72 * words.Size;
                    yield return new[]
                    {
                        words.X,
                        words.Y,
                        words.X + length * cos,
                        words.Y + length * sin,
                        words.X + length * cos - high * sin,
                        words.Y + length * sin + high * cos,
                        words.X - high * sin,
                        words.Y + high * cos,
                        words.X,
                        words.Y,
                    };
                    break;
                }

                case PdfImportPicture p:
                    yield return new[]
                    {
                        p.X,
                        p.Y,
                        p.X + p.Ux,
                        p.Y + p.Uy,
                        p.X + p.Ux + p.Vx,
                        p.Y + p.Uy + p.Vy,
                        p.X + p.Vx,
                        p.Y + p.Vy,
                        p.X,
                        p.Y,
                    };
                    break;
            }
        }

        private static double[] Flat(List<PdfVertex> vertices, bool closed)
        {
            var points = new List<double>(2 * vertices.Count + 2) { vertices[0].X, vertices[0].Y };
            int segments = closed ? vertices.Count : vertices.Count - 1;

            for (int i = 0; i < segments; i++)
            {
                PdfVertex a = vertices[i];
                PdfVertex b = vertices[(i + 1) % vertices.Count];

                if (a.Bulge != 0.0)
                {
                    double chord = Distance(a.X, a.Y, b.X, b.Y);

                    if (chord > 0.0)
                    {
                        double sweep = 4.0 * Math.Atan(a.Bulge);
                        double toCentre = chord / 2.0 / Math.Tan(sweep / 2.0);
                        double cx = (a.X + b.X) / 2.0 - (b.Y - a.Y) / chord * toCentre;
                        double cy = (a.Y + b.Y) / 2.0 + (b.X - a.X) / chord * toCentre;
                        Pieces(
                            new Segment
                            {
                                X0 = a.X,
                                Y0 = a.Y,
                                X1 = b.X,
                                Y1 = b.Y,
                                Cx = cx,
                                Cy = cy,
                                Radius = Distance(cx, cy, a.X, a.Y),
                                Sweep = sweep,
                            },
                            points
                        );
                        continue;
                    }
                }

                points.Add(b.X);
                points.Add(b.Y);
            }

            return points.ToArray();
        }

        /// <summary>Keeps what crosses the area asked or lies in it, each thing whole; an area inside a fill takes the fill.</summary>
        private void KeepArea()
        {
            if (Area == null)
            {
                return;
            }

            var gone = new bool[_things.Count];
            Extent(Area, out double x0, out double y0, out double x1, out double y1);
            var box = new double[4];
            var crossings = new List<double>();

            for (int i = 0; i < _things.Count; i++)
            {
                if ((i & 1023) == 1023)
                {
                    _stop.ThrowIfCancellationRequested();
                }

                PdfImportThing thing = _things[i];
                Extent(thing, box);

                if (box[0] > x1 || box[2] < x0 || box[1] > y1 || box[3] < y0)
                {
                    gone[i] = true;
                    continue;
                }

                bool taken = false;
                int inside = 0;

                foreach (double[] outline in Outlines(thing))
                {
                    for (int p = 0; p + 1 < outline.Length && !taken; p += 2)
                    {
                        taken = DisplayItem2.PointInRing(Area, outline[p], outline[p + 1]);

                        if (!taken && p + 3 < outline.Length)
                        {
                            crossings.Clear();
                            Crossings(Area, outline[p], outline[p + 1], outline[p + 2], outline[p + 3], crossings);
                            taken = crossings.Count > 0;
                        }
                    }

                    // The area wholly within a fill, or within the box of words or a picture.
                    if (DisplayItem2.PointInRing(outline, Area[0], Area[1]))
                    {
                        inside++;
                    }
                }

                bool surface = thing is PdfImportArea || thing is PdfImportWords || thing is PdfImportPicture;
                gone[i] = !taken && !(surface && inside % 2 == 1);
            }

            Remove(gone);
        }

        #endregion
    }
}
