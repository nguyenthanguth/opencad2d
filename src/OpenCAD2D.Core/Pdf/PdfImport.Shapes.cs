using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <content>The fills, the pictures and the words of a page, and what is done to the things once all are read.</content>
    internal sealed partial class PdfImport
    {
        #region Fills and pictures

        // The areas left out for want of three distinct points.
        private int _tooSmall;

        private void Fill(PdfFill fill, string layer)
        {
            var rings = new List<List<PdfVertex>>();
            var outlines = new List<double[]>();
            bool similar = Similar;

            for (int i = 0; i < fill.Rings.Count; i++)
            {
                if ((i & 255) == 255)
                {
                    _stop.ThrowIfCancellationRequested();
                }

                double[] points = fill.Rings[i];

                if (points.Length < 4 || !Sound(points))
                {
                    continue;
                }

                List<Segment> segments = SegmentsOf(points, fill.Curves?[i], true);

                foreach (Segment s in segments)
                {
                    Recognise(s);
                }

                segments = Merged(segments);
                var flat = new List<double> { points[0], points[1] };

                foreach (Segment s in segments)
                {
                    Pieces(s, flat);
                }

                if (!NeedsNoCut(fill.Clip, segments, flat))
                {
                    double turn = SignedArea(flat.ToArray()) < 0.0 ? -1.0 : 1.0;

                    foreach (KeyValuePair<List<double>, bool> part in ClipRing(fill.Clip, flat))
                    {
                        List<double> clipped = part.Key;

                        // An outer ring turns as the ring cut did and a hole the other way, for the fill's rule.
                        if ((SignedArea(clipped.ToArray()) < 0.0 ? -1.0 : 1.0) != (part.Value ? -turn : turn))
                        {
                            Reverse(clipped);
                        }

                        var cut = new List<PdfVertex>(clipped.Count / 2);

                        for (int p = 0; p + 1 < clipped.Count; p += 2)
                        {
                            cut.Add(World(clipped[p], clipped[p + 1]));
                        }

                        Distinct(cut);

                        if (cut.Count >= 3)
                        {
                            Add(rings, outlines, cut, clipped);
                        }
                    }

                    continue;
                }

                var ring = new List<PdfVertex>();

                foreach (Segment s in segments)
                {
                    if (s.Sweep != 0.0 && similar)
                    {
                        // More than three quarters of a turn is made of quarters: a circle is four arcs, as AutoCAD's.
                        int arcs =
                            Math.Abs(s.Sweep) <= 1.5 * Math.PI
                                ? 1
                                : (int)Math.Ceiling(Math.Abs(s.Sweep) / (Math.PI / 2.0) - 0.01);
                        double bulge = Math.Tan((Determinant > 0.0 ? s.Sweep : -s.Sweep) / arcs / 4.0);

                        for (int a = 0; a < arcs; a++)
                        {
                            PointAt(s, (double)a / arcs, out double x, out double y);
                            ring.Add(World(x, y, bulge));
                        }
                    }
                    else if (s.Controls == null && s.Sweep == 0.0)
                    {
                        ring.Add(World(s.X0, s.Y0));
                    }
                    else
                    {
                        var pieces = new List<double> { s.X0, s.Y0 };
                        Pieces(s, pieces);

                        for (int p = 0; p + 3 < pieces.Count; p += 2)
                        {
                            ring.Add(World(pieces[p], pieces[p + 1]));
                        }
                    }
                }

                Distinct(ring);

                if (ring.Count == 2 && (ring[0].Bulge != 0.0 || ring[1].Bulge != 0.0))
                {
                    Halve(ring);
                }

                if (ring.Count < 3 || OnOneLine(ring))
                {
                    _tooSmall++;
                    continue;
                }

                Add(rings, outlines, ring, flat);
            }

            Areas(rings, outlines, fill, layer);
        }

        private void Add(List<List<PdfVertex>> rings, List<double[]> outlines, List<PdfVertex> ring, List<double> flat)
        {
            var outline = new double[flat.Count];

            for (int p = 0; p + 1 < flat.Count; p += 2)
            {
                PdfVertex at = World(flat[p], flat[p + 1]);
                outline[p] = at.X;
                outline[p + 1] = at.Y;
            }

            rings.Add(ring);
            outlines.Add(outline);
        }

        /// <summary>Drops the vertices that lie on the one before them, the last on the first too.</summary>
        private static void Distinct(List<PdfVertex> ring)
        {
            const double Near = 1E-6;
            int kept = 0;

            for (int i = 0; i < ring.Count; i++)
            {
                if (kept > 0 && Distance(ring[kept - 1].X, ring[kept - 1].Y, ring[i].X, ring[i].Y) <= Near)
                {
                    // The vertex kept takes the edge that runs on from the one dropped.
                    ring[kept - 1] = new PdfVertex(ring[kept - 1].X, ring[kept - 1].Y, ring[i].Bulge);
                    continue;
                }

                ring[kept++] = ring[i];
            }

            while (kept > 1 && Distance(ring[kept - 1].X, ring[kept - 1].Y, ring[0].X, ring[0].Y) <= Near)
            {
                kept--;
            }

            ring.RemoveRange(kept, ring.Count - kept);
        }

        /// <summary>Makes two arcs of each arc: a ring of two vertices is no loop of a hatch.</summary>
        private static void Halve(List<PdfVertex> ring)
        {
            var made = new List<PdfVertex>(4);

            for (int i = 0; i < ring.Count; i++)
            {
                PdfVertex a = ring[i];
                PdfVertex c = ring[(i + 1) % ring.Count];

                if (a.Bulge == 0.0)
                {
                    made.Add(a);
                    continue;
                }

                double half = Math.Tan(Math.Atan(a.Bulge) / 2.0);
                made.Add(new PdfVertex(a.X, a.Y, half));
                made.Add(
                    new PdfVertex(
                        (a.X + c.X) / 2.0 + (c.Y - a.Y) * a.Bulge / 2.0,
                        (a.Y + c.Y) / 2.0 - (c.X - a.X) * a.Bulge / 2.0,
                        half
                    )
                );
            }

            ring.Clear();
            ring.AddRange(made);
        }

        /// <summary>Whether a ring of straight sides has no width: every vertex on the line through two of them.</summary>
        private static bool OnOneLine(List<PdfVertex> ring)
        {
            if (ring.Exists(v => v.Bulge != 0.0))
            {
                return false;
            }

            PdfVertex a = ring[0];
            PdfVertex far = a;

            foreach (PdfVertex v in ring)
            {
                if (Distance(a.X, a.Y, v.X, v.Y) > Distance(a.X, a.Y, far.X, far.Y))
                {
                    far = v;
                }
            }

            double length = Distance(a.X, a.Y, far.X, far.Y);
            return ring.TrueForAll(v =>
                Math.Abs((far.X - a.X) * (v.Y - a.Y) - (far.Y - a.Y) * (v.X - a.X)) <= 1E-6 * length
            );
        }

        /// <summary>Whether a ring lies clear inside every clip and no corner of a clip lies in it.</summary>
        private bool NeedsNoCut(PdfClip clip, List<Segment> segments, List<double> flat)
        {
            if (clip == null && Boundary == null)
            {
                return true;
            }

            if (Boundary == null && segments.TrueForAll(s => Whole(clip, s)))
            {
                return true;
            }

            double[] ring = flat.ToArray();
            var at = new List<double>();

            bool Touches(double[] edge)
            {
                for (int p = 0; p + 1 < edge.Length; p += 2)
                {
                    if (DisplayItem2.PointInRing(ring, edge[p], edge[p + 1]))
                    {
                        return true;
                    }
                }

                for (int p = 0; p + 3 < ring.Length; p += 2)
                {
                    at.Clear();
                    Crossings(edge, ring[p], ring[p + 1], ring[p + 2], ring[p + 3], at);

                    if (at.Count > 0)
                    {
                        return true;
                    }
                }

                return false;
            }

            for (int p = 0; p + 3 < ring.Length; p += 2)
            {
                if (
                    !Kept(clip, ring[p], ring[p + 1])
                    || !Kept(clip, (ring[p] + ring[p + 2]) / 2.0, (ring[p + 1] + ring[p + 3]) / 2.0)
                )
                {
                    return false;
                }
            }

            for (PdfClip c = clip; c != null; c = c.Parent)
            {
                _stop.ThrowIfCancellationRequested();

                if (!c.IsBox && Touches(c.Ring))
                {
                    return false;
                }
            }

            return Boundary == null || !Touches(Boundary.Length == 4 ? BoxOf(Boundary) : Boundary);
        }

        /// <summary>
        /// A ring cut by the clips themselves: the rings that are left, each said to be a hole or not. A clip that is convex
        /// cuts the ring edge by edge; a concave one and a clip turned inside out by the areas the two cover.
        /// </summary>
        private List<KeyValuePair<List<double>, bool>> ClipRing(PdfClip clip, List<double> ring)
        {
            var rings = new List<KeyValuePair<List<double>, bool>>
            {
                new KeyValuePair<List<double>, bool>(ring, false),
            };

            void By(double[] other, bool out_)
            {
                bool convex = !out_ && IsConvex(other);
                var next = new List<KeyValuePair<List<double>, bool>>(rings.Count);

                foreach (KeyValuePair<List<double>, bool> part in rings)
                {
                    _stop.ThrowIfCancellationRequested();

                    if (convex)
                    {
                        next.Add(new KeyValuePair<List<double>, bool>(ClipBy(other, part.Key), part.Value));
                        continue;
                    }

                    foreach (GeoFace2 face in Combine(part.Key, other, out_))
                    {
                        next.Add(new KeyValuePair<List<double>, bool>(Flat(face.Boundary), part.Value));

                        foreach (GeoPolygon2 hole in face.Holes)
                        {
                            next.Add(new KeyValuePair<List<double>, bool>(Flat(hole), !part.Value));
                        }
                    }
                }

                rings = next;
            }

            for (PdfClip c = clip; c != null; c = c.Parent)
            {
                By(c.IsBox ? Box(c.MinX, c.MinY, c.MaxX, c.MaxY) : c.Ring, false);
            }

            if (Boundary != null)
            {
                By(Boundary.Length == 4 ? BoxOf(Boundary) : Boundary, BoundaryInverted);
            }

            return rings;
        }

        /// <summary>What two rings both cover, or what the first covers and the second does not; nothing for a ring of no area.</summary>
        private static GeoFace2[] Combine(List<double> ring, double[] other, bool subtract)
        {
            var tolerance = new Tolerance(1E-6, 1E-6);

            GeoPolygon2 Of(IReadOnlyList<double> points)
            {
                var made = new List<GeoPoint2>(points.Count / 2);

                for (int i = 0; i + 1 < points.Count; i += 2)
                {
                    made.Add(new GeoPoint2(points[i], points[i + 1]));
                }

                return new GeoPolygon2(made);
            }

            try
            {
                GeoPolygon2 subject = Of(ring);
                return subtract ? subject.Subtract(Of(other), tolerance) : subject.Intersect(Of(other), tolerance);
            }
            catch (ArgumentException)
            {
                return Array.Empty<GeoFace2>();
            }
        }

        private static List<double> Flat(GeoPolygon2 polygon)
        {
            var points = new List<double>(2 * polygon.Vertices.Count);

            foreach (GeoPoint2 vertex in polygon.Vertices)
            {
                points.Add(vertex.X);
                points.Add(vertex.Y);
            }

            return points;
        }

        private static void Reverse(List<double> points)
        {
            for (int i = 0, j = points.Count - 2; i < j; i += 2, j -= 2)
            {
                (points[i], points[j]) = (points[j], points[i]);
                (points[i + 1], points[j + 1]) = (points[j + 1], points[i + 1]);
            }
        }

        private static double[] Box(double x0, double y0, double x1, double y1) =>
            new[] { x0, y0, x1, y0, x1, y1, x0, y1 };

        private static double[] BoxOf(double[] ring)
        {
            Extent(ring, out double x0, out double y0, out double x1, out double y1);
            return Box(x0, y0, x1, y1);
        }

        private static void Extent(double[] ring, out double x0, out double y0, out double x1, out double y1)
        {
            x0 = y0 = double.PositiveInfinity;
            x1 = y1 = double.NegativeInfinity;

            for (int i = 0; i + 1 < ring.Length; i += 2)
            {
                x0 = Math.Min(x0, ring[i]);
                y0 = Math.Min(y0, ring[i + 1]);
                x1 = Math.Max(x1, ring[i]);
                y1 = Math.Max(y1, ring[i + 1]);
            }
        }

        private static double SignedArea(double[] ring)
        {
            double area = 0.0;

            for (int i = 0, j = ring.Length - 2; i + 1 < ring.Length; j = i, i += 2)
            {
                area += (ring[j] - ring[0]) * (ring[i + 1] - ring[1]) - (ring[i] - ring[0]) * (ring[j + 1] - ring[1]);
            }

            return area / 2.0;
        }

        private static bool IsConvex(double[] ring)
        {
            int n = ring.Length / 2;
            int sign = 0;

            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                int k = (i + 2) % n;
                double cross =
                    (ring[2 * j] - ring[2 * i]) * (ring[2 * k + 1] - ring[2 * j + 1])
                    - (ring[2 * j + 1] - ring[2 * i + 1]) * (ring[2 * k] - ring[2 * j]);

                if (Math.Abs(cross) > 1E-9)
                {
                    if (sign != 0 && Math.Sign(cross) != sign)
                    {
                        return false;
                    }

                    sign = Math.Sign(cross);
                }
            }

            return true;
        }

        private static List<double> ClipBy(double[] convex, List<double> ring)
        {
            double turn = SignedArea(convex) < 0.0 ? -1.0 : 1.0;

            for (int i = 0, j = convex.Length - 2; i + 1 < convex.Length && ring.Count > 0; j = i, i += 2)
            {
                double ax = convex[j];
                double ay = convex[j + 1];
                double ex = convex[i] - ax;
                double ey = convex[i + 1] - ay;
                var next = new List<double>(ring.Count + 8);

                for (int p = 0, q = ring.Count - 2; p + 1 < ring.Count; q = p, p += 2)
                {
                    double before = turn * (ex * (ring[q + 1] - ay) - ey * (ring[q] - ax));
                    double here = turn * (ex * (ring[p + 1] - ay) - ey * (ring[p] - ax));

                    if ((before >= -1E-9) != (here >= -1E-9))
                    {
                        double t = before / (before - here);
                        next.Add(ring[q] + (ring[p] - ring[q]) * t);
                        next.Add(ring[q + 1] + (ring[p + 1] - ring[q + 1]) * t);
                    }

                    if (here >= -1E-9)
                    {
                        next.Add(ring[p]);
                        next.Add(ring[p + 1]);
                    }
                }

                ring = next;
            }

            return ring;
        }

        /// <summary>
        /// Whether a ring lies in another, by the middle of the side farthest from the other's outline, or the first that is
        /// farther than <paramref name="enough"/>: a clip gives a hole and the ring around it sides in common, whose middles say
        /// nothing. A ring that stands out of the other, crossing it, does not lie in it.
        /// </summary>
        private bool LiesIn(double[] ring, double[] outer, double enough)
        {
            double far = -1.0;
            double x = 0.0;
            double y = 0.0;

            for (int a = ring.Length - 2, b = 0; b + 1 < ring.Length && far < enough; a = b, b += 2)
            {
                double mx = (ring[a] + ring[b]) / 2.0;
                double my = (ring[a + 1] + ring[b + 1]) / 2.0;
                double near = Near(outer, mx, my, far, b);

                if (near > far)
                {
                    far = near;
                    x = mx;
                    y = my;
                }
            }

            if (!DisplayItem2.PointInRing(outer, x, y))
            {
                return false;
            }

            for (int a = ring.Length - 2, b = 0; b + 1 < ring.Length; a = b, b += 2)
            {
                double mx = (ring[a] + ring[b]) / 2.0;
                double my = (ring[a + 1] + ring[b + 1]) / 2.0;

                if (!DisplayItem2.PointInRing(outer, mx, my) && Near(outer, mx, my, enough, b) > enough)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>How far a point is from the outline of a ring, or a distance not above <paramref name="least"/> as soon as it is known to be no more.</summary>
        private double Near(double[] ring, double x, double y, double least, int turn)
        {
            if ((turn & 510) == 510)
            {
                _stop.ThrowIfCancellationRequested();
            }

            double near = double.MaxValue;

            for (int a = ring.Length - 2, b = 0; b + 1 < ring.Length && near > least; a = b, b += 2)
            {
                near = Math.Min(near, DisplayItem2.SegmentDistance(x, y, ring[a], ring[a + 1], ring[b], ring[b + 1]));
            }

            return near;
        }

        /// <summary>Sorts the rings of one fill into areas with their holes, by the fill's rule.</summary>
        private void Areas(List<List<PdfVertex>> rings, List<double[]> outlines, PdfFill fill, string layer)
        {
            int n = rings.Count;
            var size = new double[n];
            var box = new double[n][];
            var order = new int[n];

            for (int i = 0; i < n; i++)
            {
                size[i] = SignedArea(outlines[i]);
                Extent(outlines[i], out double x0, out double y0, out double x1, out double y1);
                box[i] = new[] { x0, y0, x1, y1 };
                order[i] = i;
            }

            if (n > 4000)
            {
                Notes.Add(
                    "A fill of more than 4000 rings came in without its holes: they are not looked for among so many."
                );
            }

            // The largest first: a ring's parent is the smallest ring before it that holds it.
            Array.Sort(order, (a, b) =>
            {
                int by = Math.Abs(size[b]).CompareTo(Math.Abs(size[a]));
                return by != 0 ? by : a.CompareTo(b);
            });

            var parent = new int[n];
            var depth = new int[n];
            var winding = new int[n];
            var area = new PdfImportArea[n];

            for (int k = 0; k < n; k++)
            {
                if ((k & 63) == 63)
                {
                    _stop.ThrowIfCancellationRequested();
                }

                int i = order[k];
                parent[i] = -1;

                // An arc of the clip is parted unlike in the hole and in the ring around it: the hole may stand out by a hair.
                double slack = 1E-3 * Math.Max(box[i][2] - box[i][0], box[i][3] - box[i][1]);

                // A fill of very many rings is not looked through for holes: they would take the square of their number.
                for (int j = k - 1; j >= 0 && n <= 4000; j--)
                {
                    int o = order[j];

                    if (
                        box[i][0] >= box[o][0] - slack
                        && box[i][1] >= box[o][1] - slack
                        && box[i][2] <= box[o][2] + slack
                        && box[i][3] <= box[o][3] + slack
                        && LiesIn(outlines[i], outlines[o], slack)
                    )
                    {
                        parent[i] = o;
                        break;
                    }
                }

                int outer = parent[i] < 0 ? 0 : winding[parent[i]];
                // A bow tie has no area by its signs, and still paints: it counts as turning one way.
                winding[i] = fill.EvenOdd ? 1 - outer : outer + (size[i] < 0.0 ? -1 : 1);

                if (outer == 0 && winding[i] != 0)
                {
                    area[i] = new PdfImportArea
                    {
                        Rgb = fill.Rgb,
                        Layer = layer,
                        Width = fill.LineWidth,
                    };
                    area[i].Rings.Add(rings[i]);
                }
                else if (outer != 0 && winding[i] == 0)
                {
                    // A hole belongs to the area that started around it.
                    for (int p = parent[i]; p >= 0; p = parent[p])
                    {
                        if (area[p] != null)
                        {
                            area[p].Rings.Add(rings[i]);
                            break;
                        }
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (area[i] != null)
                {
                    _things.Add(area[i]);
                }
            }
        }

        private void Picture(PdfPicture picture, string layer)
        {
            double[] m = picture.Matrix;
            var corners = new[] { m[4], m[5], m[4] + m[0], m[5] + m[1], m[4] + m[2], m[5] + m[3] };

            if (!Sound(corners))
            {
                return;
            }

            // A picture is left out only where no corner and not its middle is in the clips.
            if (
                !Kept(picture.Clip, m[4] + (m[0] + m[2]) / 2.0, m[5] + (m[1] + m[3]) / 2.0)
                && !Kept(picture.Clip, m[4], m[5])
                && !Kept(picture.Clip, m[4] + m[0] + m[2], m[5] + m[1] + m[3])
            )
            {
                return;
            }

            PdfVertex at = World(m[4], m[5]);
            _things.Add(
                new PdfImportPicture
                {
                    X = at.X,
                    Y = at.Y,
                    Ux = A * m[0] + C * m[1],
                    Uy = B * m[0] + D * m[1],
                    Vx = A * m[2] + C * m[3],
                    Vy = B * m[2] + D * m[3],
                    Bytes = picture.Bytes,
                    Layer = layer,
                    Width = picture.LineWidth,
                }
            );
        }

        #endregion

        #region Words

        private void Words(List<PdfWords> words, List<string> layers)
        {
            int n = words.Count;
            var along = new double[n];
            var across = new double[n];
            var turn = new int[n];
            var order = new List<int>(n);

            for (int i = 0; i < n; i++)
            {
                PdfWords w = words[i];
                double cos = Math.Cos(w.Rotation);
                double sin = Math.Sin(w.Rotation);
                along[i] = w.X * cos + w.Y * sin;
                across[i] = w.Y * cos - w.X * sin;
                turn[i] = (int)Math.Round(w.Rotation * 1000.0);

                PdfVertex at = World(w.X, w.Y);

                if (
                    Sound(at.X)
                    && Sound(at.Y)
                    && w.Size > 0.0
                    && (
                        Kept(w.Clip, w.X, w.Y)
                        || Kept(w.Clip, w.X + w.Width * cos / 2.0, w.Y + w.Width * sin / 2.0)
                        || Kept(w.Clip, w.X + w.Width * cos, w.Y + w.Width * sin)
                    )
                )
                {
                    order.Add(i);
                }
            }

            int Alike(int a, int b)
            {
                int by = turn[a].CompareTo(turn[b]);
                by = by != 0 ? by : string.CompareOrdinal(words[a].Font, words[b].Font);
                by = by != 0 ? by : Math.Round(words[a].Size, 2).CompareTo(Math.Round(words[b].Size, 2));
                by = by != 0 ? by : words[a].Rgb.CompareTo(words[b].Rgb);
                return by != 0 ? by : string.CompareOrdinal(layers[a], layers[b]);
            }

            order.Sort(
                (a, b) =>
                {
                    int by = Alike(a, b);
                    by = by != 0 ? by : across[a].CompareTo(across[b]);
                    by = by != 0 ? by : along[a].CompareTo(along[b]);
                    return by != 0 ? by : a.CompareTo(b);
                }
            );

            var lines = new List<List<int>>();

            for (int i = 0; i < order.Count; )
            {
                _stop.ThrowIfCancellationRequested();

                // The words of one baseline, then from left to right.
                int first = order[i];
                var line = new List<int> { first };
                double near = 0.1 * words[first].Size;

                for (i++; i < order.Count; i++)
                {
                    int next = order[i];

                    if (Alike(first, next) != 0 || across[next] - across[first] > near)
                    {
                        break;
                    }

                    line.Add(next);
                }

                line.Sort(
                    (a, b) =>
                    {
                        int by = along[a].CompareTo(along[b]);
                        return by != 0 ? by : a.CompareTo(b);
                    }
                );

                var text = new List<int> { line[0] };

                for (int j = 1; j < line.Count; j++)
                {
                    int before = text[text.Count - 1];
                    double gap = along[line[j]] - (along[before] + words[before].Width);

                    // AutoCAD 2021 makes one text of words 2 ems apart and two of words 2.25 apart.
                    if (gap > 2.15 * words[first].Size || gap < -0.5 * words[first].Size)
                    {
                        lines.Add(text);
                        text = new List<int>();
                    }

                    text.Add(line[j]);
                }

                lines.Add(text);
            }

            // In the order the page paints the first of each.
            var painted = new List<KeyValuePair<int, List<int>>>(lines.Count);

            foreach (List<int> line in lines)
            {
                int least = int.MaxValue;

                foreach (int i in line)
                {
                    least = Math.Min(least, i);
                }

                painted.Add(new KeyValuePair<int, List<int>>(least, line));
            }

            painted.Sort((a, b) => a.Key.CompareTo(b.Key));

            foreach (KeyValuePair<int, List<int>> entry in painted)
            {
                List<int> line = entry.Value;
                PdfWords first = words[line[0]];
                double cos = Math.Cos(first.Rotation);
                double sin = Math.Sin(first.Rotation);

                // The baseline's way in the drawing, and how much the drawing stretches along it and across it.
                double ux = A * cos + C * sin;
                double uy = B * cos + D * sin;
                double stretch = Math.Sqrt(ux * ux + uy * uy);

                if (!(stretch > 0.0))
                {
                    continue;
                }

                PdfVertex at = World(first.X, first.Y);
                var made = new PdfImportWords
                {
                    X = at.X,
                    Y = at.Y,
                    Rotation = Math.Atan2(uy, ux),
                    Size = first.Size * Math.Abs(Determinant) / stretch,
                    Font = first.Font,
                    Family = first.Family,
                    Rgb = first.Rgb,
                    Layer = layers[line[0]],
                };

                foreach (int i in line)
                {
                    made.Runs.Add(
                        new PdfImportRun
                        {
                            Text = words[i].Text,
                            At = (along[i] - along[line[0]]) * stretch,
                            Width = words[i].Width * stretch,
                        }
                    );
                }

                _things.Add(made);
            }
        }

        #endregion
    }
}
