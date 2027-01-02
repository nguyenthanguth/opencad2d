using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The mass properties of regions lying flat on the XY plane, as AutoCAD 2021's MASSPROP gives them for a selection of
    /// regions: the area and perimeter, the box, the centroid, the moments of inertia and the product of inertia about the
    /// origin, the radii of gyration, and the principal moments and their directions about the centroid. The integrals are those
    /// of Green's theorem over the boundary of each face, taken by Gauss-Legendre quadrature in pieces of at most 30 degrees,
    /// so a circle's area and moments are exact to about 1E-12 of themselves; a hole is a loop that runs the other way round
    /// and takes away what its outer loop adds.
    /// </summary>
    internal sealed class CadMassProperties
    {
        // Gauss-Legendre, eight points: nodes on -1 to 1 and their weights.
        private static readonly double[] Nodes =
        {
            -0.9602898564975363,
            -0.7966664774136267,
            -0.5255324099163290,
            -0.1834346424956498,
            0.1834346424956498,
            0.5255324099163290,
            0.7966664774136267,
            0.9602898564975363,
        };

        private static readonly double[] Weights =
        {
            0.1012285362903763,
            0.2223810344533745,
            0.3137066458778873,
            0.3626837833783620,
            0.3626837833783620,
            0.3137066458778873,
            0.2223810344533745,
            0.1012285362903763,
        };

        private CadMassProperties() { }

        /// <summary>Gets whether the analysed regions lie on the XY plane (Z = 0, normal parallel to Z).</summary>
        internal bool IsOnXyPlane { get; private set; }

        /// <summary>Gets the least 3D corner of the box of the regions.</summary>
        internal GeoPoint3 BoxMin3 { get; private set; }

        /// <summary>Gets the greatest 3D corner of the box of the regions.</summary>
        internal GeoPoint3 BoxMax3 { get; private set; }

        /// <summary>Gets the 3D centroid of the regions.</summary>
        internal GeoPoint3 Centroid3 { get; private set; }

        /// <summary>Gets the area: that of the outer loops less that of the holes.</summary>
        internal double Area { get; private set; }

        /// <summary>Gets the length of every loop, holes too.</summary>
        internal double Perimeter { get; private set; }

        /// <summary>Gets the least corner of the box of the regions.</summary>
        internal GeoPoint2 BoxMin { get; private set; }

        /// <summary>Gets the greatest corner of the box of the regions.</summary>
        internal GeoPoint2 BoxMax { get; private set; }

        /// <summary>Gets the centroid.</summary>
        internal GeoPoint2 Centroid { get; private set; }

        /// <summary>Gets the moment of inertia about the X axis, the integral of y squared over the area.</summary>
        internal double MomentX { get; private set; }

        /// <summary>Gets the moment of inertia about the Y axis, the integral of x squared over the area.</summary>
        internal double MomentY { get; private set; }

        /// <summary>Gets the product of inertia XY as AutoCAD gives it: the integral of x times y, with the sign changed.</summary>
        internal double ProductXY { get; private set; }

        /// <summary>Gets the radius of gyration about the X axis.</summary>
        internal double RadiusX { get; private set; }

        /// <summary>Gets the radius of gyration about the Y axis.</summary>
        internal double RadiusY { get; private set; }

        /// <summary>Gets the principal moment I about the centroid.</summary>
        internal double PrincipalI { get; private set; }

        /// <summary>Gets the direction of the axis the principal moment I is about, a unit vector whose angle is between -45 and 45 degrees.</summary>
        internal GeoVector2 DirectionI { get; private set; }

        /// <summary>Gets the principal moment J about the centroid.</summary>
        internal double PrincipalJ { get; private set; }

        /// <summary>Gets the direction of the axis the principal moment J is about: that of I turned a quarter turn counter-clockwise.</summary>
        internal GeoVector2 DirectionJ { get; private set; }

        /// <summary>
        /// Works out the properties of coplanar regions.
        /// </summary>
        /// <param name="shapes">The coplanar regions.</param>
        /// <returns>The properties; null where the regions have no area.</returns>
        internal static CadMassProperties Of(IEnumerable<DxfRegionShape> shapes) => Of(shapes, Tolerance.Default);

        /// <summary>
        /// Works out the properties of coplanar regions: full 2D moments when they lie on the XY plane (Z = 0),
        /// or area, perimeter, 3D bounding box and 3D centroid when they lie on any other plane, as AutoCAD 2021 reports them.
        /// </summary>
        /// <param name="shapes">The coplanar regions.</param>
        /// <param name="tolerance">The tolerance used to test whether the plane lies at Z = 0.</param>
        /// <returns>The properties; null where the regions have no area.</returns>
        internal static CadMassProperties Of(IEnumerable<DxfRegionShape> shapes, Tolerance tolerance)
        {
            double area = 0.0,
                perimeter = 0.0,
                sx = 0.0,
                sy = 0.0,
                ixx = 0.0,
                iyy = 0.0,
                pxy = 0.0;
            double minX = double.PositiveInfinity,
                minY = double.PositiveInfinity,
                minZ = double.PositiveInfinity,
                maxX = double.NegativeInfinity,
                maxY = double.NegativeInfinity,
                maxZ = double.NegativeInfinity;
            bool hasOrigin = false;
            bool onXyPlane = true;
            GeoPoint3 origin = GeoPoint3.Origin;
            GeoVector3 uAxis = GeoVector3.XAxis;
            GeoVector3 vAxis = GeoVector3.YAxis;

            foreach (DxfRegionShape shape in shapes)
            {
                foreach (DxfRegionLoop loop in shape.Loops)
                {
                    if (!hasOrigin && loop.Curves != null && loop.Curves.Count > 0)
                    {
                        origin = loop.Curves[0].StartPoint;
                        GeoVector3 normal = shape.Normal;
                        double normalLen = normal.Length;

                        if (normalLen > 1E-12)
                        {
                            normal /= normalLen;
                        }
                        else
                        {
                            normal = GeoVector3.ZAxis;
                        }

                        onXyPlane = Math.Abs(normal.Z) >= 1.0 - 1E-9 && Math.Abs(origin.Z) <= tolerance.EqualPoint;

                        if (onXyPlane)
                        {
                            uAxis = GeoVector3.XAxis;
                            vAxis = GeoVector3.YAxis;
                        }
                        else
                        {
                            new GeoPlane3(origin, normal).GetAxes(out uAxis, out vAxis);
                        }

                        hasOrigin = true;
                    }

                    double[] sums = LoopIntegrals(loop.Curves, origin, uAxis, vAxis);

                    // An outer loop adds its area and a hole takes its area away, whichever way the curves were found to run.
                    if ((sums[0] < 0.0) != loop.IsHole)
                    {
                        for (int i = 0; i < sums.Length; i++)
                        {
                            sums[i] = -sums[i];
                        }
                    }

                    area += sums[0];
                    sx += sums[1];
                    sy += sums[2];
                    ixx += sums[4];
                    iyy += sums[3];
                    pxy += sums[5];
                    perimeter += loop.Perimeter;

                    foreach (DxfCurve curve in loop.Curves)
                    {
                        Extend(curve, ref minX, ref minY, ref minZ, ref maxX, ref maxY, ref maxZ);
                    }
                }
            }

            if (!(area > 0.0))
            {
                return null;
            }

            double cuLocal = sx / area;
            double cvLocal = sy / area;
            GeoPoint3 centroid3 = origin + uAxis * cuLocal + vAxis * cvLocal;

            if (!onXyPlane)
            {
                return new CadMassProperties
                {
                    IsOnXyPlane = false,
                    Area = area,
                    Perimeter = perimeter,
                    BoxMin = new GeoPoint2(minX, minY),
                    BoxMax = new GeoPoint2(maxX, maxY),
                    BoxMin3 = new GeoPoint3(minX, minY, minZ),
                    BoxMax3 = new GeoPoint3(maxX, maxY, maxZ),
                    Centroid = new GeoPoint2(centroid3.X, centroid3.Y),
                    Centroid3 = centroid3,
                };
            }

            double cx = centroid3.X;
            double cy = centroid3.Y;

            // About the centroid (computed in shifted coordinates to prevent cancellation at large coordinates).
            double ixc = ixx - area * cvLocal * cvLocal;
            double iyc = iyy - area * cuLocal * cuLocal;
            double pc = pxy - area * cuLocal * cvLocal;

            // World moments via the parallel-axis theorem from the centroidal moments.
            double worldIxx = ixc + area * cy * cy;
            double worldIyy = iyc + area * cx * cx;
            double worldPxy = pc + area * cx * cy;

            double scale = Math.Max(Math.Abs(iyc), Math.Abs(ixc));
            double turn =
                Math.Abs(iyc - ixc) <= 1E-12 * scale
                    ? (Math.Abs(pc) <= 1E-12 * scale ? 0.0 : Math.Sign(pc) * Math.PI / 4.0)
                    : 0.5 * Math.Atan(2.0 * pc / (iyc - ixc));
            double c = Math.Cos(turn);
            double s = Math.Sin(turn);
            return new CadMassProperties
            {
                IsOnXyPlane = true,
                Area = area,
                Perimeter = perimeter,
                BoxMin = new GeoPoint2(minX, minY),
                BoxMax = new GeoPoint2(maxX, maxY),
                BoxMin3 = new GeoPoint3(minX, minY, minZ),
                BoxMax3 = new GeoPoint3(maxX, maxY, maxZ),
                Centroid = new GeoPoint2(cx, cy),
                Centroid3 = centroid3,
                MomentX = worldIxx,
                MomentY = worldIyy,
                ProductXY = -worldPxy,
                RadiusX = Math.Sqrt(Math.Max(0.0, worldIxx / area)),
                RadiusY = Math.Sqrt(Math.Max(0.0, worldIyy / area)),
                PrincipalI = ixc * c * c + iyc * s * s - 2.0 * pc * s * c,
                DirectionI = new GeoVector2(c, s),
                PrincipalJ = ixc * s * s + iyc * c * c + 2.0 * pc * s * c,
                DirectionJ = new GeoVector2(-s, c),
            };
        }

        /// <summary>
        /// The centroid of a region in a UCS, as AutoCAD 2021 gives it to ActiveX and fields: (15, 25) for the square from
        /// (10, 20) to (20, 30) in the world, (10, 20) with the UCS moved to (5, 5). Null where the region does not lie in the
        /// UCS's XY plane, as where the UCS is raised 5 ("Region is not on the UCS plane"), and for one of no area.
        /// </summary>
        /// <param name="shape">The region's shape.</param>
        /// <param name="ucs">The UCS.</param>
        /// <param name="tolerance">The tolerance: how far off the plane the region may lie.</param>
        internal static GeoPoint2? CentroidInUcs(DxfRegionShape shape, CadUcs ucs, Tolerance tolerance)
        {
            GeoVector3 normal = shape.Normal;

            if (!(Math.Abs(normal.DotProduct(ucs.ZAxis)) >= (1.0 - 1E-9) * normal.Length))
            {
                return null;
            }

            if (!(Of(new[] { shape }, tolerance) is CadMassProperties found))
            {
                return null;
            }

            GeoPoint3 centroid = ucs.ToUcs(found.Centroid3);
            return Math.Abs(centroid.Z) <= tolerance.EqualPoint
                ? new GeoPoint2(centroid.X, centroid.Y)
                : (GeoPoint2?)null;
        }

        /// <summary>
        /// The report as MASSPROP writes it on the screen, one string to a line: the heading, the area and perimeter, the box, the
        /// centroid, the moments and product of inertia, the radii of gyration, and the principal moments with their directions.
        /// Numbers follow LUPREC (fixed decimal); Engineering and Architectural units (LUNITS 3 and 4) append inch suffixes.
        /// </summary>
        /// <param name="lunits">LUNITS (1 to 5).</param>
        /// <param name="luprec">LUPREC (0 to 8).</param>
        /// <returns>The lines.</returns>
        internal List<string> Lines(int lunits = 2, int luprec = 4)
        {
            int places = Math.Max(0, Math.Min(8, luprec));
            bool inches = lunits == 3 || lunits == 4;
            string lenUnit = inches ? " in" : string.Empty;
            string areaUnit = inches ? " sq in" : string.Empty; // not translated: a unit
            string momentUnit = inches ? " sq in sq in" : string.Empty; // not translated: a unit
            string N(double value) => CadCommandContext.FormatFixed(value, places);

            if (!IsOnXyPlane)
            {
                return new List<string>
                {
                    " ----------------   REGIONS   ----------------",
                    CadTexts.Format("cmd.mass-properties.area", N(Area), areaUnit),
                    CadTexts.Format("cmd.mass-properties.perimeter", N(Perimeter), lenUnit),
                    CadTexts.Format("cmd.mass-properties.bounding-box-x", N(BoxMin3.X), N(BoxMax3.X), lenUnit),
                    "                      Y: " + N(BoxMin3.Y) + "  --  " + N(BoxMax3.Y) + lenUnit,
                    "                      Z: " + N(BoxMin3.Z) + "  --  " + N(BoxMax3.Z) + lenUnit,
                    CadTexts.Format("cmd.mass-properties.centroid-x", N(Centroid3.X), lenUnit),
                    "                      Y: " + N(Centroid3.Y) + lenUnit,
                    "                      Z: " + N(Centroid3.Z) + lenUnit,
                };
            }

            return new List<string>
            {
                " ----------------   REGIONS   ----------------",
                CadTexts.Format("cmd.mass-properties.area", N(Area), areaUnit),
                CadTexts.Format("cmd.mass-properties.perimeter", N(Perimeter), lenUnit),
                CadTexts.Format("cmd.mass-properties.bounding-box-x", N(BoxMin.X), N(BoxMax.X), lenUnit),
                "                      Y: " + N(BoxMin.Y) + "  --  " + N(BoxMax.Y) + lenUnit,
                CadTexts.Format("cmd.mass-properties.centroid-x", N(Centroid.X), lenUnit),
                "                      Y: " + N(Centroid.Y) + lenUnit,
                CadTexts.Format("cmd.mass-properties.moments-of-inertia-x", N(MomentX), momentUnit),
                "                      Y: " + N(MomentY) + momentUnit,
                CadTexts.Format("cmd.mass-properties.product-of-inertia-xy", N(ProductXY), momentUnit),
                CadTexts.Format("cmd.mass-properties.radii-of-gyration-x", N(RadiusX), lenUnit),
                "                      Y: " + N(RadiusY) + lenUnit,
                inches
                    ? CadTexts.Get("cmd.mass-properties.principal-moments-sq-in-sq-in")
                    : CadTexts.Get("cmd.mass-properties.principal-moments-and-x-y-directions"),
                CadTexts.Format("cmd.mass-properties.i-along", N(PrincipalI), N(DirectionI.X), N(DirectionI.Y)),
                CadTexts.Format("cmd.mass-properties.j-along", N(PrincipalJ), N(DirectionJ.X), N(DirectionJ.Y)),
            };
        }

        /// <summary>
        /// The lines of the file MASSPROP writes, as AutoCAD writes it: an empty line, the heading, an empty line, then the report
        /// with the spaces AutoCAD leaves at the end of its first lines, each ending in a carriage return and a line feed.
        /// </summary>
        /// <param name="lunits">LUNITS (1 to 5).</param>
        /// <param name="luprec">LUPREC (0 to 8).</param>
        /// <returns>The text.</returns>
        internal string FileText(int lunits = 2, int luprec = 4)
        {
            List<string> lines = Lines(lunits, luprec);
            var text = new System.Text.StringBuilder("\r\n");

            for (int i = 0; i < lines.Count; i++)
            {
                int trailing = !IsOnXyPlane
                    ? 1
                    : (
                        i < 7 || i == 10 || i == 11 ? 1
                        : i >= 12 ? 0
                        : 2
                    );
                text.Append(lines[i]).Append(' ', trailing).Append("\r\n");

                if (i == 0)
                {
                    text.Append("\r\n");
                }
            }

            return text.ToString();
        }

        /// <summary>
        /// The integrals over the area a loop bounds, taken round its boundary with the curves in the order they run: the area, the
        /// integrals of x, of y, of x squared, of y squared and of x times y; the sign says which way round the curves were
        /// taken.
        /// </summary>
        private static double[] LoopIntegrals(
            IReadOnlyList<DxfCurve> curves,
            GeoPoint3 origin,
            GeoVector3 uAxis,
            GeoVector3 vAxis
        )
        {
            var sums = new double[6];

            if (curves == null || curves.Count == 0)
            {
                return sums;
            }

            // The way round the loop: each curve is taken from the end that meets the one before it; the first from the end that
            // meets the second.
            GeoPoint3 at;
            bool forward;

            if (curves.Count == 1)
            {
                forward = true;
                at = curves[0].EndPoint;
            }
            else
            {
                GeoPoint3 start = curves[0].StartPoint;
                GeoPoint3 end = curves[0].EndPoint;
                double toEnd = Math.Min(end.DistanceTo(curves[1].StartPoint), end.DistanceTo(curves[1].EndPoint));
                double toStart = Math.Min(start.DistanceTo(curves[1].StartPoint), start.DistanceTo(curves[1].EndPoint));
                forward = toEnd <= toStart;
                at = forward ? end : start;
            }

            GeoPoint3 first = forward ? curves[0].StartPoint : curves[0].EndPoint;
            Integrate(curves[0], forward, origin, uAxis, vAxis, sums);

            // A gap between a curve and the next, or the last and the first, is closed by its chord, as the region's own
            // area closes it: without it the sums would differ by the gap times the distance from the point they are about.
            for (int i = 1; i < curves.Count; i++)
            {
                forward = at.DistanceTo(curves[i].StartPoint) <= at.DistanceTo(curves[i].EndPoint);
                Chord(at, forward ? curves[i].StartPoint : curves[i].EndPoint, origin, uAxis, vAxis, sums);
                at = forward ? curves[i].EndPoint : curves[i].StartPoint;
                Integrate(curves[i], forward, origin, uAxis, vAxis, sums);
            }

            Chord(at, first, origin, uAxis, vAxis, sums);
            return sums;
        }

        // Adds the boundary integrals of a straight piece between two points that do not meet.
        private static void Chord(
            GeoPoint3 from,
            GeoPoint3 to,
            GeoPoint3 origin,
            GeoVector3 uAxis,
            GeoVector3 vAxis,
            double[] sums
        )
        {
            if (from.DistanceTo(to) > 1E-12)
            {
                Integrate(new DxfLine(from, to), true, origin, uAxis, vAxis, sums);
            }
        }

        /// <summary>Adds the boundary integrals of one curve to the sums, projected onto the local plane frame (<paramref name="origin"/>, <paramref name="uAxis"/>, <paramref name="vAxis"/>).</summary>
        private static void Integrate(
            DxfCurve curve,
            bool forward,
            GeoPoint3 origin,
            GeoVector3 uAxis,
            GeoVector3 vAxis,
            double[] sums
        )
        {
            double t0 = curve.StartParam;
            double t1 = curve.EndParam;
            double span = Math.Abs(t1 - t0);

            if (!(span > 1E-12) || double.IsInfinity(span))
            {
                return;
            }

            bool line = curve is DxfLine;
            var spline = curve as DxfSpline;

            // A spline is integrated knot span by knot span: it has a corner of some order at each knot, which the Gauss rule
            // must not have inside a piece.
            List<double> breaks = spline == null ? null : CadSplines.KnotBreaks(spline, t0, t1);
            int spans = breaks == null ? 1 : breaks.Count - 1;
            int pieces;

            if (line)
            {
                pieces = 1;
            }
            else if (spline != null)
            {
                pieces = spans >= 1024 ? 1 : 4;
            }
            else
            {
                bool angular = curve is DxfArc || curve is DxfCircle || curve is DxfEllipse;
                double rawPieces = angular ? Math.Ceiling(span / (Math.PI / 6.0) - 1E-9) : 64.0;
                pieces = rawPieces >= 4096.0 ? 4096 : Math.Max(1, (int)rawPieces);
            }

            // An arc, a circle or a piece of an ellipse is read once, as P(t0 + dt) = centre + u cos dt + v sin dt: a point asked of
            // the object costs some 0.7 us, and the union of 100 discs has 360 arcs of them.
            GeoPoint3? center = CenterOf(curve);
            GeoVector3 cosine = center.HasValue ? curve.GetPointAtParameter(t0) - center.Value : default(GeoVector3);
            GeoVector3 sine = center.HasValue ? curve.GetFirstDerivative(t0) : default(GeoVector3);
            double sign = forward ? 1.0 : -1.0;
            GeoVector3 straight = line ? (curve.EndPoint - curve.StartPoint) / span : default(GeoVector3);

            for (int p = 0; p < spans * pieces; p++)
            {
                double from = breaks == null ? t0 : breaks[p / pieces];
                double to = breaks == null ? t1 : breaks[p / pieces + 1];
                double a = from + (to - from) * (p % pieces) / pieces;
                double b = from + (to - from) * (p % pieces + 1) / pieces;
                double half = (b - a) / 2.0;
                double mid = (a + b) / 2.0;

                for (int k = 0; k < Nodes.Length; k++)
                {
                    double t = mid + half * Nodes[k];
                    GeoPoint3 point;
                    GeoVector3 tangent;

                    if (center.HasValue)
                    {
                        double cos = Math.Cos(t - t0);
                        double sin = Math.Sin(t - t0);
                        point = center.Value + cosine * cos + sine * sin;
                        tangent = sine * cos - cosine * sin;
                    }
                    else if (line)
                    {
                        point = curve.GetPointAtParameter(t);
                        tangent = straight;
                    }
                    else if (spline != null)
                    {
                        point = curve.GetPointAtParameter(t);
                        tangent = spline.GetFirstDerivative(t);
                    }
                    else
                    {
                        // The slope by the five-point stencil, a step that keeps the four points on the curve's own span.
                        point = curve.GetPointAtParameter(t);
                        double h = Math.Min(1E-3, 0.4 * half * (1.0 + Nodes[0]));
                        GeoPoint3 a2 = curve.GetPointAtParameter(t + 2.0 * h);
                        GeoPoint3 a1 = curve.GetPointAtParameter(t + h);
                        GeoPoint3 b1 = curve.GetPointAtParameter(t - h);
                        GeoPoint3 b2 = curve.GetPointAtParameter(t - 2.0 * h);
                        tangent = new GeoVector3(
                            (-a2.X + 8.0 * a1.X - 8.0 * b1.X + b2.X) / (12.0 * h),
                            (-a2.Y + 8.0 * a1.Y - 8.0 * b1.Y + b2.Y) / (12.0 * h),
                            (-a2.Z + 8.0 * a1.Z - 8.0 * b1.Z + b2.Z) / (12.0 * h)
                        );
                    }

                    double dx = tangent.DotProduct(uAxis);
                    double dy = tangent.DotProduct(vAxis);
                    double w = Weights[k] * half * sign;
                    GeoVector3 offset = point - origin;
                    double x = offset.DotProduct(uAxis);
                    double y = offset.DotProduct(vAxis);
                    sums[0] += 0.5 * (x * dy - y * dx) * w;
                    sums[1] += 0.5 * x * x * dy * w;
                    sums[2] -= 0.5 * y * y * dx * w;
                    sums[3] += x * x * x * dy / 3.0 * w;
                    sums[4] -= y * y * y * dx / 3.0 * w;
                    sums[5] += 0.5 * x * x * y * dy * w;
                }
            }
        }

        /// <summary>The centre of an arc, a circle or an ellipse; null of another curve.</summary>
        private static GeoPoint3? CenterOf(DxfCurve curve) =>
            curve is DxfArc arc ? arc.Center
            : curve is DxfCircle circle ? circle.Center
            : curve is DxfEllipse ellipse ? ellipse.Center
            : (GeoPoint3?)null;

        /// <summary>Takes the 3D box of a curve into the box so far: its ends and the places an arc reaches furthest along the axes; of a spline, its control points.</summary>
        private static void Extend(
            DxfCurve curve,
            ref double minX,
            ref double minY,
            ref double minZ,
            ref double maxX,
            ref double maxY,
            ref double maxZ
        )
        {
            var points = new List<GeoPoint3> { curve.StartPoint, curve.EndPoint };

            if (curve is DxfSpline spline)
            {
                // AutoCAD 2021's box of a region edged by a spline is that of its control points, not of the curve: the closed
                // spline through (0, 0), (20, 5), (25, 20), (10, 30) and (-5, 15) reaches x 25.4767 and its box 29.3815.
                points.AddRange(spline.ControlPoints);
            }
            else if (!(curve is DxfLine))
            {
                double t0 = curve.StartParam;
                double t1 = curve.EndParam;
                double span = Math.Abs(t1 - t0);

                // Analytical world-axis extremes along X, Y and Z for any 3D arc, circle or ellipse:
                // P(t0 + dt) = C + u * cos(dt) + v * sin(dt), where u = P(t0) - C and v = P'(t0),
                // so dP_k/d(dt) = 0 at dt = atan2(v_k, u_k) and dt + pi.
                GeoPoint3? center = CenterOf(curve);

                // With the ends, the extremes are the box of an arc: points along it are asked of other curves only, which
                // hundreds of arcs of a union are not.
                if (!center.HasValue && span > 1E-12 && !double.IsInfinity(span))
                {
                    for (int i = 1; i < 720; i++)
                    {
                        points.Add(curve.GetPointAtParameter(t0 + (t1 - t0) * i / 720));
                    }
                }

                if (center.HasValue)
                {
                    GeoVector3 u = curve.GetPointAtParameter(t0) - center.Value;
                    GeoVector3 v = curve.GetFirstDerivative(t0);
                    double lo = Math.Min(t0, t1);
                    double hi = Math.Max(t0, t1);

                    void AddAxisExtremes(double uk, double vk)
                    {
                        if (Math.Abs(uk) <= 1E-15 && Math.Abs(vk) <= 1E-15)
                        {
                            return;
                        }

                        double baseDt = Math.Atan2(vk, uk);

                        for (int half = 0; half < 2; half++)
                        {
                            double raw = t0 + baseDt + half * Math.PI;
                            double turns = Math.Ceiling((lo - raw) / (2.0 * Math.PI));

                            for (double p = raw + turns * 2.0 * Math.PI; p <= hi; p += 2.0 * Math.PI)
                            {
                                points.Add(curve.GetPointAtParameter(p));
                            }
                        }
                    }

                    AddAxisExtremes(u.X, v.X);
                    AddAxisExtremes(u.Y, v.Y);
                    AddAxisExtremes(u.Z, v.Z);
                }
            }

            foreach (GeoPoint3 point in points)
            {
                minX = Math.Min(minX, point.X);
                minY = Math.Min(minY, point.Y);
                minZ = Math.Min(minZ, point.Z);
                maxX = Math.Max(maxX, point.X);
                maxY = Math.Max(maxY, point.Y);
                maxZ = Math.Max(maxZ, point.Z);
            }
        }
    }
}
