using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Analytical snap metadata kept on rare <see cref="DisplayItem2"/> instances (ellipses, elliptical arcs, splines,
    /// and closed polylines with bulge arcs) via <see cref="DisplayLook"/>, incurring zero per-item memory or CPU cost on
    /// ordinary straight lines, arcs and circles.
    /// </summary>
    internal sealed class DisplaySnapMeta
    {
        /// <summary>Analytical area centroid for a closed polyline containing bulge arcs (Row 3 GCE).</summary>
        public GeoPoint2? GeometricCenter { get; set; }

        /// <summary>Analytical parametric ellipse (full or elliptical arc) for CEN, QUA, MID, PER, TAN and NEA snaps.</summary>
        public DisplaySnapEllipse Ellipse { get; set; }

        /// <summary>Analytical spline curve for MID, PER, TAN and NEA snaps.</summary>
        public DisplaySnapSpline Spline { get; set; }

        /// <summary>
        /// The CEN snap of a curve drawn in pieces, from any point of it: the centre of a helix's base. That of a circle drawn
        /// as an ellipse is read from its points (<see cref="DisplayPolyline2.IsOval"/>), and an arc's is in <see cref="Arcs"/>.
        /// </summary>
        public GeoPoint2? CurveCenter { get; set; }

        /// <summary>
        /// The arcs of a chain drawn in pieces, an ARC's one or those of a polyline, in their order, each with its END, MID,
        /// CEN and QUA; the segments of the chain that are of none are straight ones of the polyline. Null where it has none.
        /// </summary>
        public DisplaySnapArc[] Arcs { get; set; }

        /// <summary>Returns a copy shifted by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
        public DisplaySnapMeta Moved(double dx, double dy) =>
            new DisplaySnapMeta
            {
                GeometricCenter = GeometricCenter.HasValue
                    ? new GeoPoint2(GeometricCenter.Value.X + dx, GeometricCenter.Value.Y + dy)
                    : (GeoPoint2?)null,
                Ellipse = Ellipse?.Moved(dx, dy),
                CurveCenter = CurveCenter.HasValue
                    ? new GeoPoint2(CurveCenter.Value.X + dx, CurveCenter.Value.Y + dy)
                    : (GeoPoint2?)null,
                Arcs = Arcs == null ? null : Array.ConvertAll(Arcs, arc => arc.Moved(dx, dy)),
                Spline = Spline?.Moved(dx, dy),
            };

        /// <summary>
        /// Exact analytical area centroid of a closed polyline containing straight edges and circular bulge arcs,
        /// combining the polygon shoelace area/moment with each circular segment's exact signed area and first moment.
        /// Works for any closed loop of two or more vertices, with positive or negative bulges.
        /// </summary>
        public static bool TryClosedBulgeCentroid(
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            IReadOnlyList<GeoVector3> normals,
            GeoPolygonArc3 loop,
            Affine2 m,
            out GeoPoint2 centroid
        )
        {
            centroid = default;
            int n = vertices.Count;

            if (n < 2)
            {
                return false;
            }

            double ox = vertices[0].X;
            double oy = vertices[0].Y;
            double area = 0.0;
            double mx = 0.0;
            double my = 0.0;
            double perimeter = 0.0;

            for (int i = 0; i < n; i++)
            {
                GeoPoint3 p0 = vertices[i];
                GeoPoint3 p1 = vertices[(i + 1) % n];
                double ax = p0.X - ox;
                double ay = p0.Y - oy;
                double bx = p1.X - ox;
                double by = p1.Y - oy;
                double cross = ax * by - bx * ay;
                area += 0.5 * cross;
                mx += (ax + bx) * cross / 6.0;
                my += (ay + by) * cross / 6.0;

                double bulge = bulges[i];
                GeoVector3 normal =
                    normals != null ? normals[i]
                    : loop != null ? loop.GetNormalAt(i)
                    : new GeoVector3(0.0, 0.0, 1.0);
                double chord = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));

                if (
                    Math.Abs(bulge) >= 1E-12
                    && !double.IsInfinity(bulge)
                    && Math.Abs(Math.Abs(normal.Z) - normal.Length) <= 1E-9 * Math.Max(1.0, normal.Length)
                )
                {
                    if (normal.Z < 0.0)
                    {
                        bulge = -bulge;
                    }

                    if (
                        DisplayItem2.TryBulgeArc(
                            p0.X,
                            p0.Y,
                            p1.X,
                            p1.Y,
                            bulge,
                            out double cx,
                            out double cy,
                            out double radius,
                            out double start,
                            out double sweep
                        )
                    )
                    {
                        // Signed circular segment area A = 0.5 * R^2 * (theta - sin(theta)).
                        // Signed first moment relative to C along mid-angle: A * d = (2/3) * R^3 * sin^3(theta / 2),
                        // avoiding 0/0 cancellation for small sweep angles and preserving sign for CW/CCW bulges.
                        double segArea = 0.5 * radius * radius * (sweep - Math.Sin(sweep));
                        double halfSin = Math.Sin(0.5 * sweep);
                        double momentMag = (2.0 / 3.0) * radius * radius * radius * halfSin * halfSin * halfSin;
                        double midAngle = start + 0.5 * sweep;
                        area += segArea;
                        mx += segArea * (cx - ox) + momentMag * Math.Cos(midAngle);
                        my += segArea * (cy - oy) + momentMag * Math.Sin(midAngle);
                        perimeter += radius * Math.Abs(sweep);
                        continue;
                    }
                }

                perimeter += chord;
            }

            if (Math.Abs(area) <= 1E-9 * Math.Max(1.0, perimeter))
            {
                return false;
            }

            // Any invertible 2D affine map preserves planar area centroids: centroid(m(S)) = m(centroid(S)).
            double lx = ox + mx / area;
            double ly = oy + my / area;
            centroid = new GeoPoint2(m.X(lx, ly), m.Y(lx, ly));
            return true;
        }

        private static bool IsTilted(GeoVector3 normal) =>
            Math.Abs(Math.Abs(normal.Z) - normal.Length) > 1E-9 * Math.Max(1.0, normal.Length);

        /// <summary>
        /// The centroid, seen from above, of a closed loop whose plane (given by <paramref name="normal"/>) is tilted out of
        /// the plan: its arcs are circles in that plane and ellipses in the plan, so the centroid is found in the plane, where
        /// the formula holds, and carried back to the world. The vertices are given in the world, as the loop keeps them.
        /// </summary>
        private static bool TryTiltedBulgeCentroid(
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            GeoVector3 normal,
            out GeoPoint2 centroid
        )
        {
            var axes = new DxfOcsTransform.Axes(normal);
            var flat = new GeoPoint3[vertices.Count];

            for (int i = 0; i < flat.Length; i++)
            {
                GeoVector3 own = axes.FromWorld(new GeoVector3(vertices[i].X, vertices[i].Y, vertices[i].Z));
                flat[i] = new GeoPoint3(own.X, own.Y, own.Z);
            }

            if (!TryClosedBulgeCentroid(flat, bulges, null, null, Affine2.Identity, out GeoPoint2 inPlane))
            {
                centroid = default;
                return false;
            }

            GeoVector3 world = axes.ToWorld(new GeoVector3(inPlane.X, inPlane.Y, flat[0].Z));
            centroid = new GeoPoint2(world.X, world.Y);
            return true;
        }

        /// <summary>
        /// Computes the analytical area centroid of a closed <see cref="DxfPolyline"/> or <see cref="DxfPolyline2d"/>
        /// on demand at snap time, avoiding any display-list allocation during rendering.
        /// </summary>
        public static bool TryEntityBulgeCentroid(DxfEntity entity, out GeoPoint2 centroid)
        {
            centroid = default;

            if (entity is DxfPolyline lw && lw.Closed && lw.NumberOfVertices >= 2)
            {
                int n = lw.NumberOfVertices;
                var verts = new GeoPoint3[n];
                var bulges = new double[n];
                var normals = new GeoVector3[n];
                GeoVector3 normal = lw.Normal;

                for (int i = 0; i < n; i++)
                {
                    verts[i] = lw.GetPoint3dAt(i);
                    bulges[i] = lw.GetBulgeAt(i);
                    normals[i] = normal;
                }

                if (IsTilted(normal))
                {
                    return TryTiltedBulgeCentroid(verts, bulges, normal, out centroid);
                }

                return TryClosedBulgeCentroid(verts, bulges, normals, null, Affine2.Identity, out centroid);
            }

            if (entity is DxfPolyline2d heavy && heavy.Closed)
            {
                IReadOnlyList<object> shapes = heavy.GeometryOrOne(out object one);
                GeoPolygonArc3 loop = one as GeoPolygonArc3;

                if (loop == null && shapes != null && shapes.Count > 0)
                {
                    loop = shapes[0] as GeoPolygonArc3;
                }

                if (loop != null && loop.Vertices.Count >= 2)
                {
                    // A straight edge keeps no plane: the loop's plane is the one an arc edge is read about.
                    for (int i = 0; i < loop.Bulges.Count; i++)
                    {
                        GeoVector3 plane = loop.GetNormalAt(i);

                        if (Math.Abs(loop.Bulges[i]) >= 1E-12 && plane.Length > 0.0 && IsTilted(plane))
                        {
                            return TryTiltedBulgeCentroid(loop.Vertices, loop.Bulges, plane, out centroid);
                        }
                    }

                    return TryClosedBulgeCentroid(
                        loop.Vertices,
                        loop.Bulges,
                        null,
                        loop,
                        Affine2.Identity,
                        out centroid
                    );
                }
            }

            return false;
        }
    }

    /// <summary>
    /// An arc drawn in pieces: the pieces it is, its centre, the point half way round its angle, and its quadrants where
    /// AutoCAD 2021 gives them, in a reference tilted and uniformly scaled.
    /// </summary>
    internal sealed class DisplaySnapArc
    {
        public DisplaySnapArc(
            int firstSegment,
            int lastSegment,
            GeoPoint2 center,
            GeoPoint2 middle,
            GeoPoint2[] quadrants
        )
        {
            FirstSegment = firstSegment;
            LastSegment = lastSegment;
            Center = center;
            Middle = middle;
            Quadrants = quadrants;
        }

        public int FirstSegment { get; }

        public int LastSegment { get; }

        public GeoPoint2 Center { get; }

        public GeoPoint2 Middle { get; }

        public GeoPoint2[] Quadrants { get; }

        public DisplaySnapArc Moved(double dx, double dy) =>
            new DisplaySnapArc(
                FirstSegment,
                LastSegment,
                new GeoPoint2(Center.X + dx, Center.Y + dy),
                new GeoPoint2(Middle.X + dx, Middle.Y + dy),
                Quadrants == null ? null : Array.ConvertAll(Quadrants, q => new GeoPoint2(q.X + dx, q.Y + dy))
            );
    }

    /// <summary>
    /// 2D parametric ellipse <c>P(t) = Center + U * cos(t) + V * sin(t)</c> for <c>t</c> in [<see cref="StartParam"/>, <see cref="EndParam"/>].
    /// Supports exact Center, Quadrant (at axis parameters 0, pi/2, pi, 3*pi/2), Endpoint, arc-length Midpoint,
    /// closed-form Tangent, Perpendicular, and Nearest snaps.
    /// </summary>
    internal sealed class DisplaySnapEllipse
    {
        private static readonly double[] GaussNodes =
        {
            -0.9061798459386640,
            -0.5384693101056831,
            0.0,
            0.5384693101056831,
            0.9061798459386640,
        };

        private static readonly double[] GaussWeights =
        {
            0.2369268850561891,
            0.4786286704993665,
            0.5688888888888889,
            0.4786286704993665,
            0.2369268850561891,
        };

        private GeoPoint2? _midpoint;

        public DisplaySnapEllipse(
            GeoPoint2 center,
            GeoVector2 u,
            GeoVector2 v,
            double startParam,
            double endParam,
            bool isClosed
        )
        {
            Center = center;
            U = u;
            V = v;
            IsClosed = isClosed;
            StartParam = startParam;

            if (isClosed)
            {
                StartParam = 0.0;
                EndParam = 2.0 * Math.PI;
            }
            else
            {
                double sweep = endParam - startParam;

                while (sweep <= 0.0)
                {
                    sweep += 2.0 * Math.PI;
                }

                if (sweep >= 2.0 * Math.PI - 1E-9)
                {
                    IsClosed = true;
                    StartParam = 0.0;
                    EndParam = 2.0 * Math.PI;
                }
                else
                {
                    EndParam = startParam + sweep;
                }
            }
        }

        public GeoPoint2 Center { get; }

        public GeoVector2 U { get; }

        public GeoVector2 V { get; }

        public double StartParam { get; }

        public double EndParam { get; }

        public bool IsClosed { get; }

        /// <summary>Whether it gives no QUA: that of a reference not uniformly scaled, as AutoCAD 2021 gives none.</summary>
        public bool HasNoQuadrants { get; set; }

        public DisplaySnapEllipse Moved(double dx, double dy) =>
            new DisplaySnapEllipse(new GeoPoint2(Center.X + dx, Center.Y + dy), U, V, StartParam, EndParam, IsClosed)
            {
                HasNoQuadrants = HasNoQuadrants,
            };

        public GeoPoint2 PointAt(double t)
        {
            double c = Math.Cos(t);
            double s = Math.Sin(t);
            return new GeoPoint2(Center.X + U.X * c + V.X * s, Center.Y + U.Y * c + V.Y * s);
        }

        public GeoVector2 DerivativeAt(double t)
        {
            double c = Math.Cos(t);
            double s = Math.Sin(t);
            return new GeoVector2(-U.X * s + V.X * c, -U.Y * s + V.Y * c);
        }

        public bool Covers(double t)
        {
            if (IsClosed)
            {
                return true;
            }

            double twoPi = 2.0 * Math.PI;
            double sweep = EndParam - StartParam;
            double delta = t - StartParam;
            delta -= Math.Floor(delta / twoPi) * twoPi;
            return delta <= sweep + 1E-7 || delta >= twoPi - 1E-7;
        }

        /// <summary>Exact arc-length midpoint of an elliptical arc.</summary>
        public GeoPoint2 Midpoint()
        {
            if (_midpoint.HasValue)
            {
                return _midpoint.Value;
            }

            double total = ArcLength(StartParam, EndParam);
            double half = 0.5 * total;
            double lo = StartParam;
            double hi = EndParam;

            for (int iter = 0; iter < 40; iter++)
            {
                double mid = 0.5 * (lo + hi);

                if (ArcLength(StartParam, mid) < half)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            GeoPoint2 result = PointAt(0.5 * (lo + hi));
            _midpoint = result;
            return result;
        }

        private double ArcLength(double a, double b)
        {
            const int panels = 16;
            double h = (b - a) / panels;
            double sum = 0.0;

            for (int p = 0; p < panels; p++)
            {
                double t0 = a + p * h;
                double halfH = 0.5 * h;
                double mid = t0 + halfH;

                for (int k = 0; k < GaussNodes.Length; k++)
                {
                    GeoVector2 d = DerivativeAt(mid + halfH * GaussNodes[k]);
                    sum += GaussWeights[k] * Math.Sqrt(d.X * d.X + d.Y * d.Y) * halfH;
                }
            }

            return sum;
        }

        /// <summary>Quadrant points on the ellipse (axis parameters 0, pi/2, pi, 3*pi/2) covered by the arc.</summary>
        public List<GeoPoint2> Quadrants()
        {
            var result = new List<GeoPoint2>(4);

            for (int q = 0; q < 4 && !HasNoQuadrants; q++)
            {
                double t = q * Math.PI * 0.5;

                if (Covers(t))
                {
                    result.Add(PointAt(t));
                }
            }

            return result;
        }

        /// <summary>Exact closed-form tangent points from <paramref name="from"/> to the ellipse.</summary>
        public List<GeoPoint2> TangentsFrom(GeoPoint2 from)
        {
            var result = new List<GeoPoint2>(2);
            double det = U.X * V.Y - U.Y * V.X;

            if (Math.Abs(det) < 1E-18)
            {
                return result;
            }

            double dx = from.X - Center.X;
            double dy = from.Y - Center.Y;
            double alpha = (dx * V.Y - dy * V.X) / det;
            double beta = (U.X * dy - U.Y * dx) / det;
            double r = Math.Sqrt(alpha * alpha + beta * beta);

            if (r <= 1.0 + 1E-9)
            {
                return result;
            }

            double phi = Math.Atan2(beta, alpha);
            double delta = Math.Acos(Math.Min(1.0, 1.0 / r));

            foreach (double t in new[] { phi + delta, phi - delta })
            {
                if (Covers(t))
                {
                    result.Add(PointAt(t));
                }
            }

            return result;
        }

        /// <summary>Exact perpendicular feet from <paramref name="from"/> onto the ellipse.</summary>
        public List<GeoPoint2> PerpendicularsFrom(GeoPoint2 from)
        {
            var roots = new List<double>(4);
            const int samples = 36;
            double span = EndParam - StartParam;
            double prevT = StartParam;
            double prevF = NormalDot(prevT, from);

            for (int i = 1; i <= samples; i++)
            {
                double curT = StartParam + span * i / samples;
                double curF = NormalDot(curT, from);

                if (Math.Abs(prevF) <= 1E-12)
                {
                    AddUniqueRoot(roots, prevT);
                }
                else if (prevF * curF <= 0.0)
                {
                    double root = BisectNormal(prevT, curT, prevF, from);
                    AddUniqueRoot(roots, root);
                }

                prevT = curT;
                prevF = curF;
            }

            if (Math.Abs(prevF) <= 1E-12)
            {
                AddUniqueRoot(roots, prevT);
            }

            var points = new List<GeoPoint2>(roots.Count);

            foreach (double t in roots)
            {
                points.Add(PointAt(t));
            }

            return points;
        }

        /// <summary>Closest point on the ellipse (or elliptical arc) to <paramref name="cursor"/>.</summary>
        public GeoPoint2 NearestTo(GeoPoint2 cursor)
        {
            GeoPoint2 best = PointAt(StartParam);
            double bestDist2 = Dist2(best, cursor);

            if (!IsClosed)
            {
                GeoPoint2 end = PointAt(EndParam);
                double d2 = Dist2(end, cursor);

                if (d2 < bestDist2)
                {
                    bestDist2 = d2;
                    best = end;
                }
            }

            foreach (GeoPoint2 foot in PerpendicularsFrom(cursor))
            {
                double d2 = Dist2(foot, cursor);

                if (d2 < bestDist2)
                {
                    bestDist2 = d2;
                    best = foot;
                }
            }

            return best;
        }

        private double NormalDot(double t, GeoPoint2 from)
        {
            GeoPoint2 p = PointAt(t);
            GeoVector2 d = DerivativeAt(t);
            return (p.X - from.X) * d.X + (p.Y - from.Y) * d.Y;
        }

        private double BisectNormal(double lo, double hi, double fLo, GeoPoint2 from)
        {
            for (int iter = 0; iter < 42; iter++)
            {
                double mid = 0.5 * (lo + hi);
                double fMid = NormalDot(mid, from);

                if (fLo * fMid <= 0.0)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                    fLo = fMid;
                }
            }

            return 0.5 * (lo + hi);
        }

        private static void AddUniqueRoot(List<double> roots, double t)
        {
            foreach (double existing in roots)
            {
                if (Math.Abs(existing - t) < 1E-6)
                {
                    return;
                }
            }

            roots.Add(t);
        }

        private static double Dist2(GeoPoint2 a, GeoPoint2 b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }
    }

    /// <summary>
    /// 2D projected spline curve for exact arc-length Midpoint, Perpendicular, Tangent, and Nearest snaps.
    /// </summary>
    internal sealed class DisplaySnapSpline
    {
        private readonly GeoSpline3 _spline;
        private readonly Affine2 _m;
        private GeoPoint2? _midpoint;
        private double[] _sampleParams;

        public DisplaySnapSpline(GeoSpline3 spline, Affine2 m, bool isClosed)
        {
            _spline = spline;
            _m = m;
            IsClosed = isClosed;
        }

        public bool IsClosed { get; }

        /// <summary>
        /// The MID point where it is not half way along the curve as seen from above: a helix's, half way along its length.
        /// </summary>
        public GeoPoint2? Middle
        {
            set => _midpoint = value;
        }

        public DisplaySnapSpline Moved(double dx, double dy)
        {
            var moved = new DisplaySnapSpline(_spline, _m.Then(Affine2.Translation(dx, dy)), IsClosed);

            if (_midpoint is GeoPoint2 kept)
            {
                moved.Middle = new GeoPoint2(kept.X + dx, kept.Y + dy);
            }

            return moved;
        }

        public GeoPoint2 PointAt(double t)
        {
            GeoPoint3 p = _spline.GetPointAtParameter(t);
            return new GeoPoint2(_m.X(p.X, p.Y), _m.Y(p.X, p.Y));
        }

        public GeoVector2 TangentAt(double t)
        {
            GeoVector3 d = _spline.GetTangentAtParameter(t);
            return new GeoVector2(_m.A * d.X + _m.C * d.Y, _m.B * d.X + _m.D * d.Y);
        }

        /// <summary>
        /// Sample parameters covering every distinct knot span (at least 4 subdivisions per span, minimum 64 total)
        /// so high-knot zig-zag splines never hide sign changes inside a coarse interval.
        /// </summary>
        private double[] SampleParameters()
        {
            if (_sampleParams != null)
            {
                return _sampleParams;
            }

            var spans = new List<double>();
            double domStart = _spline.DomainStart;
            double domSpan = _spline.DomainEnd - domStart;

            if (domSpan > 1E-12 && _spline.Knots != null && _spline.Knots.Count > 0)
            {
                foreach (double k in _spline.Knots)
                {
                    double t = (k - domStart) / domSpan;

                    if (t < -1E-12 || t > 1.0 + 1E-12)
                    {
                        continue;
                    }

                    t = Math.Max(0.0, Math.Min(1.0, t));

                    if (spans.Count == 0 || t - spans[spans.Count - 1] > 1E-9)
                    {
                        spans.Add(t);
                    }
                }
            }

            if (spans.Count < 2)
            {
                spans.Clear();
                spans.Add(0.0);
                spans.Add(1.0);
            }
            else
            {
                spans[0] = 0.0;
                spans[spans.Count - 1] = 1.0;
            }

            int spanCount = spans.Count - 1;
            int subPerSpan = Math.Max(4, (64 + spanCount - 1) / spanCount);
            var list = new List<double>(spanCount * subPerSpan + 1) { 0.0 };

            for (int s = 0; s < spanCount; s++)
            {
                double a = spans[s];
                double b = spans[s + 1];

                for (int k = 1; k <= subPerSpan; k++)
                {
                    list.Add(a + (b - a) * k / subPerSpan);
                }
            }

            _sampleParams = list.ToArray();
            return _sampleParams;
        }

        /// <summary>Chord-length refined midpoint of an open spline in the 2D display plane.</summary>
        public GeoPoint2 Midpoint()
        {
            if (_midpoint.HasValue)
            {
                return _midpoint.Value;
            }

            // Use at least 128 intervals (and at least 4 per knot span) so high-knot splines stay accurate.
            double[] grid = SampleParameters();
            int n = Math.Max(128, grid.Length - 1);
            var ts = new double[n + 1];

            if (n == grid.Length - 1)
            {
                Array.Copy(grid, ts, n + 1);
            }
            else
            {
                for (int i = 0; i <= n; i++)
                {
                    ts[i] = (double)i / n;
                }
            }

            var cum = new double[n + 1];
            GeoPoint2 prev = PointAt(ts[0]);

            for (int i = 1; i <= n; i++)
            {
                GeoPoint2 cur = PointAt(ts[i]);
                cum[i] = cum[i - 1] + (cur - prev).Length;
                prev = cur;
            }

            double half = 0.5 * cum[n];
            int idx = 1;

            while (idx < n && cum[idx] < half)
            {
                idx++;
            }

            double tStart = ts[idx - 1];
            double t0 = tStart;
            double t1 = ts[idx];
            double target = half - cum[idx - 1];

            for (int iter = 0; iter < 24; iter++)
            {
                double mid = 0.5 * (t0 + t1);
                double len = SubLength(tStart, mid);

                if (len < target)
                {
                    t0 = mid;
                }
                else
                {
                    t1 = mid;
                }
            }

            GeoPoint2 result = PointAt(0.5 * (t0 + t1));
            _midpoint = result;
            return result;
        }

        private double SubLength(double a, double b)
        {
            const int steps = 8;
            double sum = 0.0;
            GeoPoint2 prev = PointAt(a);

            for (int i = 1; i <= steps; i++)
            {
                GeoPoint2 cur = PointAt(a + (b - a) * i / steps);
                sum += (cur - prev).Length;
                prev = cur;
            }

            return sum;
        }

        public List<GeoPoint2> PerpendicularsFrom(GeoPoint2 from) => SolveRoots(t => Dot(t, from), from, false);

        public List<GeoPoint2> TangentsFrom(GeoPoint2 from) => SolveRoots(t => Cross(t, from), from, true);

        /// <summary>
        /// Refines the nearest point on the spline within the parameter window <c>[tStart, tEnd]</c> surrounding the
        /// closest hit display segment, comparing against <paramref name="fallbackFoot"/> so the result is both O(1)
        /// fast and never farther from <paramref name="cursor"/> than the segment foot.
        /// </summary>
        public GeoPoint2 NearestNearSegment(
            GeoPoint2 cursor,
            double tStart,
            double tEnd,
            GeoPoint2 fallbackFoot,
            double fallbackReach
        )
        {
            GeoPoint2 best = fallbackFoot;
            double bestDist2 = fallbackReach * fallbackReach;

            void Consider(GeoPoint2 candidate)
            {
                double d2 = Dist2(candidate, cursor);

                if (d2 < bestDist2)
                {
                    bestDist2 = d2;
                    best = candidate;
                }
            }

            double loT = Math.Max(0.0, tStart);
            double hiT = Math.Min(1.0, tEnd);

            if (hiT <= loT)
            {
                return best;
            }

            const int localSamples = 12;
            double prevT = loT;
            double prevF = Dot(prevT, cursor);
            Consider(PointAt(prevT));

            for (int i = 1; i <= localSamples; i++)
            {
                double curT = loT + (hiT - loT) * i / localSamples;
                double curF = Dot(curT, cursor);
                Consider(PointAt(curT));

                if (prevF * curF <= 0.0)
                {
                    double a = prevT;
                    double b = curT;
                    double fA = prevF;

                    for (int iter = 0; iter < 24; iter++)
                    {
                        double mid = 0.5 * (a + b);
                        double fMid = Dot(mid, cursor);

                        if (fA * fMid <= 0.0)
                        {
                            b = mid;
                        }
                        else
                        {
                            a = mid;
                            fA = fMid;
                        }
                    }

                    Consider(PointAt(0.5 * (a + b)));
                }

                prevT = curT;
                prevF = curF;
            }

            return best;
        }

        public GeoPoint2 NearestTo(GeoPoint2 cursor)
        {
            GeoPoint2 best = PointAt(0.0);
            double bestDist2 = Dist2(best, cursor);
            GeoPoint2 end = PointAt(1.0);
            double endDist2 = Dist2(end, cursor);

            if (endDist2 < bestDist2)
            {
                bestDist2 = endDist2;
                best = end;
            }

            foreach (GeoPoint2 foot in PerpendicularsFrom(cursor))
            {
                double d2 = Dist2(foot, cursor);

                if (d2 < bestDist2)
                {
                    bestDist2 = d2;
                    best = foot;
                }
            }

            return best;
        }

        private double Dot(double t, GeoPoint2 from)
        {
            GeoPoint2 p = PointAt(t);
            GeoVector2 d = TangentAt(t);
            return (p.X - from.X) * d.X + (p.Y - from.Y) * d.Y;
        }

        private double Cross(double t, GeoPoint2 from)
        {
            GeoPoint2 p = PointAt(t);
            GeoVector2 d = TangentAt(t);
            return (p.X - from.X) * d.Y - (p.Y - from.Y) * d.X;
        }

        private List<GeoPoint2> SolveRoots(Func<double, double> fn, GeoPoint2 from, bool skipFrom)
        {
            var points = new List<GeoPoint2>();
            double[] grid = SampleParameters();
            double prevT = grid[0];
            double prevF = fn(prevT);

            void TryAdd(double t)
            {
                GeoPoint2 p = PointAt(t);

                if (skipFrom && Dist2(p, from) <= 1E-12)
                {
                    return;
                }

                foreach (GeoPoint2 existing in points)
                {
                    if (Dist2(existing, p) <= 1E-10)
                    {
                        return;
                    }
                }

                points.Add(p);
            }

            for (int i = 1; i < grid.Length; i++)
            {
                double curT = grid[i];
                double curF = fn(curT);

                if (Math.Abs(prevF) <= 1E-12)
                {
                    TryAdd(prevT);
                }
                else if (prevF * curF <= 0.0)
                {
                    double lo = prevT;
                    double hi = curT;
                    double fLo = prevF;

                    for (int iter = 0; iter < 36; iter++)
                    {
                        double mid = 0.5 * (lo + hi);
                        double fMid = fn(mid);

                        if (fLo * fMid <= 0.0)
                        {
                            hi = mid;
                        }
                        else
                        {
                            lo = mid;
                            fLo = fMid;
                        }
                    }

                    TryAdd(0.5 * (lo + hi));
                }

                prevT = curT;
                prevF = curF;
            }

            if (Math.Abs(prevF) <= 1E-12)
            {
                TryAdd(prevT);
            }

            return points;
        }

        private static double Dist2(GeoPoint2 a, GeoPoint2 b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }
    }
}
