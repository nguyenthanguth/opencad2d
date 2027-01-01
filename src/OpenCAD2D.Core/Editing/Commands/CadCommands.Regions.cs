using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// REGION, and the regions -BOUNDARY makes: the loops of the objects chosen, each made a region of ACIS data as AutoCAD 2021
    /// writes it (<see cref="DxfUnknownEntity.CreateRegion"/>).
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// REGION: "Select objects:", then every closed loop the objects make: a circle, a whole ellipse, a closed spline or a
        /// closed polyline (lightweight or heavy 2D, including curve-fitted and spline-fitted) alone, and coplanar lines, arcs,
        /// elliptical arcs, open splines and open polylines that close simple planar faces after pruning dangling tails, each loop a region of its own (a
        /// circle inside a rectangle is a second region, not a hole), with AutoCAD 2021's loop extraction and rejection counts,
        /// the regions made as one undo step. Objects that close no loop, and a closed spline that crosses itself or has a
        /// cusp, make none.
        /// </summary>
        private static IEnumerable<CadPrompt> Region(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            List<List<DxfCurve>> loops = RegionLoops(
                c.Document,
                c.Selected,
                c.Session.Tolerance,
                out int splines,
                out bool allOpenCollinear,
                out bool openNonCoplanar,
                out int closedLoopCount
            );

            if (splines > 0)
            {
                c.Write(CadTexts.Plural("cmd.regions.unsupported-rejected", splines));
            }

            if (allOpenCollinear)
            {
                c.Write(CadTexts.Get("cmd.regions.all-open-edges-cannot-be-colinear"));
            }

            if (openNonCoplanar)
            {
                c.Write(CadTexts.Get("cmd.regions.open-objects-must-be-coplanar"));
            }
            else
            {
                c.Write(CadTexts.Plural("cmd.regions.loops-extracted", loops.Count));
            }

            int made = MakeRegions(
                c,
                loops.Select(l => new KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>(l, null)),
                eraseSources: EraseDefiningObjects(c.Session),
                checkSelfIntersection: true,
                closedLoopCount: closedLoopCount,
                out int selfIntersections,
                out int degreeGreaterThanTwo,
                out int unableToCover
            );

            int rejected = selfIntersections + degreeGreaterThanTwo + unableToCover;

            if (rejected > 0)
            {
                c.Write(CadTexts.Plural("cmd.regions.loops-rejected", rejected));

                if (selfIntersections > 0)
                {
                    c.Write(RejectedReason(CadTexts.Get("cmd.regions.self-intersections"), selfIntersections));
                }

                if (degreeGreaterThanTwo > 0)
                {
                    c.Write(
                        RejectedReason(
                            CadTexts.Get("cmd.regions.vertex-with-degree-greater-than-two"),
                            degreeGreaterThanTwo
                        )
                    );
                }

                if (unableToCover > 0)
                {
                    c.Write(RejectedReason(CadTexts.Get("cmd.regions.unable-to-cover-wire"), unableToCover));
                }
            }

            c.Write(CadTexts.Plural("cmd.regions.regions-created", made));
        }

        /// <summary>
        /// The shape of a region of a loop the boundary finder traced, which crosses itself nowhere. The library refuses a
        /// loop with a spline that comes back to within the tolerance of where it has been with a sharp turn between, as the
        /// tip of a thin area or of the loop of a spline that crosses itself does: AutoCAD 2021 makes those regions, and they
        /// are read once more at <see cref="TracedTolerance"/>.
        /// </summary>
        internal static DxfRegionShape TracedShape(
            List<DxfCurve> outer,
            List<List<DxfCurve>> holes,
            Tolerance tolerance
        )
        {
            try
            {
                return DxfRegionShape.Create(outer, holes, tolerance);
            }
            catch (ArgumentException)
                when (tolerance.EqualPoint > TracedTolerance.EqualPoint && outer.Exists(c => c is DxfSpline))
            {
                return DxfRegionShape.Create(outer, holes, TracedTolerance);
            }
        }

        private static readonly Tolerance TracedTolerance = new Tolerance(1E-7, 1E-9);

        private static string RejectedReason(string label, int count) =>
            CadTexts.Join(
                CadTexts.Join("    ", label),
                new string(' ', Math.Max(0, 39 - label.Length)) + ": ",
                CadTexts.Plural("cmd.regions.reason-loops", count)
            );

        /// <summary>
        /// Makes a region of each loop, the loops of the holes of it given with it, on the current layer, as one undo step; says why
        /// where the drawing's version has no regions. How many were made. A loop without holes whose shape
        /// <paramref name="shaped"/> holds is not shaped again.
        /// </summary>
        private static int MakeRegions(
            CadCommandContext c,
            IEnumerable<KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>> loops,
            bool eraseSources = false,
            IReadOnlyDictionary<List<DxfCurve>, DxfRegionShape> shaped = null
        ) =>
            MakeRegions(
                c,
                loops,
                eraseSources,
                checkSelfIntersection: false,
                closedLoopCount: int.MaxValue,
                out _,
                out _,
                out _,
                shaped
            );

        private static int MakeRegions(
            CadCommandContext c,
            IEnumerable<KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>> loops,
            bool eraseSources,
            bool checkSelfIntersection,
            int closedLoopCount,
            out int selfIntersections,
            out int degreeGreaterThanTwo,
            out int unableToCover,
            IReadOnlyDictionary<List<DxfCurve>, DxfRegionShape> shaped = null
        )
        {
            selfIntersections = 0;
            degreeGreaterThanTwo = 0;
            unableToCover = 0;
            var shapes = new List<DxfRegionShape>();
            var sourceHandles = eraseSources ? new List<string>() : null;
            var seenSources = eraseSources ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;
            Tolerance tolerance = c.Session.Tolerance;
            int loopIndex = 0;

            foreach (KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>> loop in loops)
            {
                bool fromOpenSet = loopIndex >= closedLoopCount;
                loopIndex++;

                // Remove when Lib carries ghfu24's AcisBody check.
                if (checkSelfIntersection && loop.Value == null && HasSelfIntersection(loop.Key, tolerance))
                {
                    if (fromOpenSet)
                    {
                        degreeGreaterThanTwo++;
                    }
                    else
                    {
                        selfIntersections++;
                    }

                    continue;
                }

                try
                {
                    List<DxfCurve> outerCurves = ExpandForRegion(loop.Key);
                    List<List<DxfCurve>> holeCurves = loop.Value?.Select(ExpandForRegion).ToList();
                    shapes.Add(
                        checkSelfIntersection ? DxfRegionShape.Create(outerCurves, holeCurves, tolerance)
                        : holeCurves == null && shaped != null && shaped.TryGetValue(loop.Key, out DxfRegionShape ready)
                            ? ready
                        : TracedShape(outerCurves, holeCurves, tolerance)
                    );

                    if (eraseSources)
                    {
                        foreach (DxfCurve curve in loop.Key)
                        {
                            if (!string.IsNullOrEmpty(curve.Handle) && seenSources.Add(curve.Handle))
                            {
                                sourceHandles.Add(curve.Handle);
                            }
                        }
                    }
                }
                catch (ArgumentException)
                {
                    // A loop out of one plane, or a degenerate wire enclosing no area, makes no region.
                    unableToCover++;
                }
            }

            if (shapes.Count == 0)
            {
                return 0;
            }

            var regions = new List<DxfUnknownEntity>();

            try
            {
                foreach (DxfRegionShape shape in shapes)
                {
                    regions.Add(Current(c, DxfUnknownEntity.CreateRegion(shape, c.Database)));
                }
            }
            catch (NotSupportedException e)
            {
                c.Write(e.Message);
                return 0;
            }

            List<CadEditRecord> planned = null;

            if (eraseSources && sourceHandles.Count > 0)
            {
                planned = new List<CadEditRecord>(sourceHandles.Count);

                foreach (string handle in sourceHandles)
                {
                    planned.Add(new CadEditRecord(CadEditRecordKind.Erased, handle));
                }
            }

            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (DxfUnknownEntity region in regions)
                {
                    s.Append(c.Space, region);
                }

                if (eraseSources)
                {
                    foreach (string handle in sourceHandles)
                    {
                        if (!s.IsHandled(handle) && s.Document.FindEntity(handle) is DxfEntity source)
                        {
                            source.Erase();
                        }
                    }
                }
            });

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                return 0;
            }

            return regions.Count;
        }

        /// <summary>
        /// The closed loops of the objects: each circle, whole ellipse and closed polyline alone, and each simple planar face
        /// closed by coplanar lines, arcs, elliptical arcs and open polylines after pruning dangling tails. In the order the
        /// objects were chosen.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the objects.</param>
        /// <param name="tolerance">The tolerance: ends within its point tolerance meet.</param>
        /// <param name="splines">How many splines closed on themselves bound no region, as one that crosses itself.</param>
        internal static List<List<DxfCurve>> RegionLoops(
            CadDocument document,
            IEnumerable<string> handles,
            Tolerance tolerance,
            out int splines
        ) => RegionLoops(document, handles, tolerance, out splines, out _, out _, out _);

        internal static List<List<DxfCurve>> RegionLoops(
            CadDocument document,
            IEnumerable<string> handles,
            Tolerance tolerance,
            out int splines,
            out bool allOpenCollinear,
            out bool openNonCoplanar,
            out int closedLoopCount
        ) =>
            RegionLoops(
                handles.Select(document.FindEntity),
                tolerance,
                out splines,
                out allOpenCollinear,
                out openNonCoplanar,
                out closedLoopCount
            );

        /// <summary>
        /// The closed loops of some entities, in a drawing or in none, as <see cref="RegionLoops(CadDocument,
        /// IEnumerable{string}, Tolerance, out int)"/> gives them: what <c>Region.CreateFromCurves</c> of OpenCAD2D.Mgd is made of.
        /// </summary>
        internal static List<List<DxfCurve>> RegionLoops(
            IEnumerable<DxfEntity> entities,
            Tolerance tolerance,
            out int splines,
            out bool allOpenCollinear,
            out bool openNonCoplanar,
            out int closedLoopCount
        )
        {
            var loops = new List<List<DxfCurve>>();
            var open = new List<DxfCurve>();
            splines = 0;
            openNonCoplanar = false;

            foreach (DxfEntity entity in entities)
            {
                switch (entity)
                {
                    case DxfCircle circle:
                        loops.Add(new List<DxfCurve> { circle });
                        break;
                    case DxfEllipse ellipse when ellipse.Closed:
                        loops.Add(new List<DxfCurve> { ellipse });
                        break;
                    case DxfPolyline closed when closed.Closed && closed.NumberOfVertices > 1:
                        loops.Add(new List<DxfCurve> { closed });
                        break;
                    case DxfPolyline2d old when old.Closed && old.Cast<DxfVertex2d>().Skip(1).Any():
                        loops.Add(new List<DxfCurve> { old });
                        break;
                    case DxfSpline spline when spline.Closed || spline.StartPoint.IsEqualTo(spline.EndPoint, tolerance):
                        // A spline closed on itself is a loop of its own, where it makes one: one that crosses itself does not.
                        if (BoundsRegion(spline, tolerance))
                        {
                            loops.Add(new List<DxfCurve> { spline });
                        }
                        else
                        {
                            splines++;
                        }

                        break;
                    case DxfSpline curve:
                        open.Add(curve);
                        break;
                    case DxfLine line:
                        // A line whose ends meet bounds nothing, and both its ends at one corner would make that corner a meeting of
                        // four: AutoCAD 2021 rejects it as degenerate and still makes the region of the others.
                        if (line.StartPoint.DistanceTo(line.EndPoint) > tolerance.EqualPoint)
                        {
                            open.Add(line);
                        }

                        break;
                    case DxfArc arc:
                        open.Add(arc);
                        break;
                    case DxfEllipse piece:
                        open.Add(piece);
                        break;
                    case DxfPolyline chain when !chain.Closed && chain.NumberOfVertices > 1:
                        open.Add(chain);
                        break;
                    case DxfPolyline2d heavy when !heavy.Closed && heavy.Cast<DxfVertex2d>().Skip(1).Any():
                        open.Add(heavy);
                        break;
                }
            }

            closedLoopCount = loops.Count;
            allOpenCollinear = AllCollinearLines(open, tolerance);

            if (open.Count > 0 && !allOpenCollinear)
            {
                if (!TryOpenPlane(open, tolerance, out GeoPoint3 planeOrigin, out GeoVector3 planeNormal))
                {
                    openNonCoplanar = true;
                }
                else
                {
                    loops.AddRange(Joined(open, planeOrigin, planeNormal, tolerance));
                }
            }

            return loops;
        }

        /// <summary>Whether the library makes a region of the spline alone; a spline that crosses itself or has a cusp makes none.</summary>
        private static bool BoundsRegion(DxfSpline spline, Tolerance tolerance)
        {
            try
            {
                DxfRegionShape.Create(new[] { spline }, null, tolerance);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Expands spline-fitted or curve-fitted heavy 2D polylines into their drawn <see cref="DxfLine"/> and <see cref="DxfArc"/>
        /// segments so <see cref="DxfRegionShape.Create"/> accepts them (its converter rejects spline-fitted heavy polylines).
        /// Remove when Lib carries ghfu24's AcisInput reading fit and spline heavy polylines through Model().
        /// </summary>
        internal static List<DxfCurve> ExpandForRegion(List<DxfCurve> loop)
        {
            var expanded = new List<DxfCurve>(loop.Count);

            foreach (DxfCurve curve in loop)
            {
                if (curve is DxfPolyline2d poly2d && poly2d.PolyType != DxfPoly2dType.SimplePoly)
                {
                    expanded.AddRange(poly2d.Explode().OfType<DxfCurve>());
                }
                else
                {
                    expanded.Add(curve);
                }
            }

            return expanded;
        }

        /// <summary>True when there is at least one curve and every curve is a <see cref="DxfLine"/> or a spline on one 3D line.</summary>
        private static bool AllCollinearLines(IReadOnlyList<DxfCurve> open, Tolerance tolerance)
        {
            if (open.Count == 0 || !(open[0] is DxfLine || open[0] is DxfSpline))
            {
                return false;
            }

            GeoPoint3 origin = open[0].StartPoint;
            GeoVector3 span = open[0].EndPoint - origin;
            double length = span.Length;

            if (!(length > tolerance.EqualPoint))
            {
                return false;
            }

            GeoVector3 dir = span / length;

            foreach (DxfCurve curve in open)
            {
                if (!(curve is DxfLine || curve is DxfSpline))
                {
                    return false;
                }

                // A spline is on the line where its control points are.
                IEnumerable<GeoPoint3> points = curve is DxfSpline spline
                    ? spline.ControlPoints
                    : new[] { curve.StartPoint, curve.EndPoint };

                if (points.Any(p => (p - origin).CrossProduct(dir).Length > tolerance.EqualPoint))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Tests whether all open curves lie in a single 3D plane within <paramref name="tolerance"/> and returns that plane's
        /// origin and unit normal.
        /// </summary>
        private static bool TryOpenPlane(
            List<DxfCurve> open,
            Tolerance tolerance,
            out GeoPoint3 origin,
            out GeoVector3 normal
        )
        {
            origin = GeoPoint3.Origin;
            normal = GeoVector3.ZAxis;

            if (open.Count == 0)
            {
                return true;
            }

            bool foundPlane = false;

            foreach (DxfCurve curve in open)
            {
                switch (curve)
                {
                    case DxfArc arc when arc.Normal.Length > 1E-12:
                        origin = arc.Center;
                        normal = arc.Normal / arc.Normal.Length;
                        foundPlane = true;
                        break;
                    case DxfEllipse ellipse when ellipse.Normal.Length > 1E-12:
                        origin = ellipse.Center;
                        normal = ellipse.Normal / ellipse.Normal.Length;
                        foundPlane = true;
                        break;
                    case DxfPolyline pl when pl.Normal.Length > 1E-12:
                        origin = pl.StartPoint;
                        normal = pl.Normal / pl.Normal.Length;
                        foundPlane = true;
                        break;
                    case DxfPolyline2d p2 when p2.Normal.Length > 1E-12:
                        origin = p2.StartPoint;
                        normal = p2.Normal / p2.Normal.Length;
                        foundPlane = true;
                        break;
                }

                if (foundPlane)
                {
                    break;
                }
            }

            if (!foundPlane)
            {
                var pts = new List<GeoPoint3>(open.Count * 2);

                foreach (DxfCurve curve in open)
                {
                    pts.Add(curve.StartPoint);
                    pts.Add(curve.EndPoint);

                    if (curve is DxfSpline spline)
                    {
                        pts.AddRange(spline.ControlPoints);
                    }
                }

                origin = pts[0];
                GeoVector3 v1 = default;
                double maxDist = 0.0;

                for (int i = 1; i < pts.Count; i++)
                {
                    GeoVector3 d = pts[i] - origin;
                    double len = d.Length;

                    if (len > maxDist)
                    {
                        maxDist = len;
                        v1 = d;
                    }
                }

                if (maxDist <= tolerance.EqualPoint)
                {
                    return true;
                }

                GeoVector3 bestCross = default;
                double maxCross = 0.0;

                for (int i = 1; i < pts.Count; i++)
                {
                    GeoVector3 cross = v1.CrossProduct(pts[i] - origin);
                    double len = cross.Length;

                    if (len > maxCross)
                    {
                        maxCross = len;
                        bestCross = cross;
                    }
                }

                if (maxCross <= tolerance.EqualPoint * Math.Max(maxDist, 1.0))
                {
                    return true;
                }

                normal = bestCross / maxCross;
            }

            GeoPoint3 planeOrigin = origin;
            GeoVector3 planeNormal = normal;
            bool InPlane(GeoPoint3 p) => Math.Abs((p - planeOrigin).DotProduct(planeNormal)) <= tolerance.EqualPoint;
            bool SameNormal(GeoVector3 n) =>
                n.Length > 1E-12 && (n / n.Length).CrossProduct(planeNormal).Length <= tolerance.EqualVector;

            foreach (DxfCurve curve in open)
            {
                switch (curve)
                {
                    case DxfLine line:
                        if (!InPlane(line.StartPoint) || !InPlane(line.EndPoint))
                        {
                            return false;
                        }

                        break;
                    case DxfArc arc:
                        if (
                            !InPlane(arc.Center)
                            || !InPlane(arc.StartPoint)
                            || !InPlane(arc.EndPoint)
                            || !SameNormal(arc.Normal)
                        )
                        {
                            return false;
                        }

                        break;
                    case DxfEllipse ellipse:
                        if (
                            !InPlane(ellipse.Center)
                            || !InPlane(ellipse.StartPoint)
                            || !InPlane(ellipse.EndPoint)
                            || !SameNormal(ellipse.Normal)
                        )
                        {
                            return false;
                        }

                        break;
                    case DxfSpline spline:
                        if (!spline.ControlPoints.All(InPlane))
                        {
                            return false;
                        }

                        break;
                    case DxfPolyline pl:
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                        {
                            if (!InPlane(pl.GetPoint3dAt(i)))
                            {
                                return false;
                            }

                            if (Math.Abs(pl.GetBulgeAt(i)) > tolerance.EqualVector && !SameNormal(pl.Normal))
                            {
                                return false;
                            }
                        }

                        break;
                    case DxfPolyline2d p2:
                        foreach (DxfCurve part in p2.Explode().OfType<DxfCurve>())
                        {
                            if (!InPlane(part.StartPoint) || !InPlane(part.EndPoint))
                            {
                                return false;
                            }

                            if (part is DxfArc partArc && (!InPlane(partArc.Center) || !SameNormal(partArc.Normal)))
                            {
                                return false;
                            }
                        }

                        break;
                }
            }

            return true;
        }

        /// <summary>
        /// Extracts all simple planar face cycles from coplanar open curves via <see cref="CadBoundaryFinder.PlanarFaceLoops"/>
        /// after pruning degree-1 dangling tails, projected onto the curves' common plane.
        /// </summary>
        private static List<List<DxfCurve>> Joined(
            List<DxfCurve> curves,
            GeoPoint3 planeOrigin,
            GeoVector3 planeNormal,
            Tolerance tolerance
        )
        {
            var loops = new List<List<DxfCurve>>();

            if (curves.Count == 0)
            {
                return loops;
            }

            new GeoPlane3(planeOrigin, planeNormal).GetAxes(out GeoVector3 uAxis, out GeoVector3 vAxis);
            var starts = new GeoPoint3[curves.Count];
            var ends = new GeoPoint3[curves.Count];
            var lengths = new double[curves.Count];
            double minLength = double.PositiveInfinity;

            for (int i = 0; i < curves.Count; i++)
            {
                starts[i] = curves[i].StartPoint;
                ends[i] = curves[i].EndPoint;
                double len = curves[i].GetDistanceAtParameter(curves[i].EndParam);
                lengths[i] = len;

                if (len > 1E-12 && len < minLength)
                {
                    minLength = len;
                }
            }

            double commonStep = double.IsInfinity(minLength) ? 1E-3 : Math.Max(minLength * 1E-3, tolerance.EqualPoint);

            double PlaneAngle(GeoVector3 vec) => Math.Atan2(vec.DotProduct(vAxis), vec.DotProduct(uAxis));

            GeoVector3 StepVector(int index, bool reversed)
            {
                DxfCurve curve = curves[index];
                GeoPoint3 anchor = reversed ? curve.EndPoint : curve.StartPoint;
                double len = lengths[index];

                if (len > 1E-12)
                {
                    double d = Math.Min(commonStep, len * 0.25);
                    GeoPoint3 probe = curve.GetPointAtDist(reversed ? len - d : d);
                    return probe - anchor;
                }

                double t0 = curve.StartParam;
                double t1 = curve.EndParam;
                double span = t1 - t0;
                double dt = Math.Sign(span) * Math.Min(Math.Abs(span) * 1E-3, 1E-2);
                return curve.GetPointAtParameter(reversed ? t1 - dt : t0 + dt) - anchor;
            }

            double OutgoingAngle(int index, bool reversed)
            {
                DxfCurve curve = curves[index];
                double t = reversed ? curve.EndParam : curve.StartParam;
                GeoVector3 tangent = reversed ? -curve.GetFirstDerivative(t) : curve.GetFirstDerivative(t);

                if (tangent.Length <= 1E-12)
                {
                    tangent = StepVector(index, reversed);
                }

                return PlaneAngle(tangent);
            }

            double SignedCurvature(int index, bool reversed)
            {
                DxfCurve curve = curves[index];

                if (curve is DxfLine)
                {
                    return 0.0;
                }

                double t = reversed ? curve.EndParam : curve.StartParam;
                GeoVector3 first = curve.GetFirstDerivative(t);
                GeoVector3 second = curve.GetSecondDerivative(t);
                GeoVector3 tangent = reversed ? -first : first;
                double tu = tangent.DotProduct(uAxis);
                double tv = tangent.DotProduct(vAxis);
                double speedSq = tu * tu + tv * tv;

                if (speedSq <= 1E-24)
                {
                    return 0.0;
                }

                double au = second.DotProduct(uAxis);
                double av = second.DotProduct(vAxis);
                double curvature = (tu * av - tv * au) / (speedSq * Math.Sqrt(speedSq));
                return double.IsNaN(curvature) || double.IsInfinity(curvature) ? 0.0 : curvature;
            }

            double StepAngle(int index, bool reversed) => PlaneAngle(StepVector(index, reversed));

            foreach (
                List<(int Index, bool Reversed)> chain in CadBoundaryFinder.PlanarFaceLoops(
                    starts,
                    ends,
                    OutgoingAngle,
                    SignedCurvature,
                    StepAngle,
                    tolerance
                )
            )
            {
                loops.Add(chain.Select(entry => curves[entry.Index]).ToList());
            }

            return loops;
        }

        /// <summary>
        /// Tests whether a candidate closed loop self-intersects (two non-adjacent primitive curves meet, two adjacent curves
        /// meet away from their shared vertex, or two curves overlap). All-collinear degenerate loops return false so they fall
        /// through to the zero-area wire rejection ("Unable to cover wire") as in AutoCAD 2021.
        /// Remove when Lib carries ghfu24's AcisBody check.
        /// </summary>
        private static bool HasSelfIntersection(List<DxfCurve> loop, Tolerance tolerance)
        {
            List<(DxfCurve Curve, GeoPoint3 Start, GeoPoint3 End)> primitives = ChainPrimitives(loop, tolerance);

            if (primitives == null || primitives.Count < 2)
            {
                return false;
            }

            if (AllCollinearLines(primitives.Select(p => p.Curve).ToList(), tolerance))
            {
                return false;
            }

            int n = primitives.Count;
            double tol = tolerance.EqualPoint;
            var boxes = new (double MinX, double MaxX, double MinY, double MaxY, double MinZ, double MaxZ, int Index)[
                n
            ];

            for (int i = 0; i < n; i++)
            {
                DxfCurve c = primitives[i].Curve;
                GeoPoint3 min;
                GeoPoint3 max;

                if (c is DxfLine)
                {
                    GeoPoint3 a = c.StartPoint;
                    GeoPoint3 b = c.EndPoint;
                    min = new GeoPoint3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
                    max = new GeoPoint3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
                }
                else
                {
                    GeoAabb3 ext = c.GeometricExtents;
                    min = ext.Min;
                    max = ext.Max;
                }

                boxes[i] = (min.X - tol, max.X + tol, min.Y - tol, max.Y + tol, min.Z - tol, max.Z + tol, i);
            }

            Array.Sort(boxes, (a, b) =>
            {
                int cmp = a.MinX.CompareTo(b.MinX);
                return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
            });

            for (int a = 0; a < n; a++)
            {
                var ba = boxes[a];

                for (int b = a + 1; b < n; b++)
                {
                    var bb = boxes[b];

                    if (bb.MinX > ba.MaxX)
                    {
                        break;
                    }

                    if (bb.MinY > ba.MaxY || bb.MaxY < ba.MinY || bb.MinZ > ba.MaxZ || bb.MaxZ < ba.MinZ)
                    {
                        continue;
                    }

                    int i = Math.Min(ba.Index, bb.Index);
                    int j = Math.Max(ba.Index, bb.Index);

                    if (PrimitivesSelfIntersect(primitives, n, i, j, tolerance))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static List<(DxfCurve Curve, GeoPoint3 Start, GeoPoint3 End)> ChainPrimitives(
            List<DxfCurve> loop,
            Tolerance tolerance
        )
        {
            var groups = new List<List<DxfCurve>>(loop.Count);

            foreach (DxfCurve curve in loop)
            {
                if (curve is DxfCircle || (curve is DxfEllipse ell && ell.Closed))
                {
                    return null;
                }

                if (curve is DxfPolyline || curve is DxfPolyline2d)
                {
                    List<DxfCurve> segs = curve.Explode().OfType<DxfCurve>().ToList();

                    if (segs.Count > 0)
                    {
                        groups.Add(segs);
                    }
                }
                else
                {
                    groups.Add(new List<DxfCurve> { curve });
                }
            }

            if (groups.Count == 0)
            {
                return null;
            }

            var result = new List<(DxfCurve Curve, GeoPoint3 Start, GeoPoint3 End)>();
            GeoPoint3 GroupStart(List<DxfCurve> g) => g[0].StartPoint;
            GeoPoint3 GroupEnd(List<DxfCurve> g) => g[g.Count - 1].EndPoint;

            bool firstReversed = false;

            if (groups.Count > 1)
            {
                GeoPoint3 s0 = GroupStart(groups[0]);
                GeoPoint3 e0 = GroupEnd(groups[0]);
                GeoPoint3 s1 = GroupStart(groups[1]);
                GeoPoint3 e1 = GroupEnd(groups[1]);
                double dEnd = Math.Min(e0.DistanceTo(s1), e0.DistanceTo(e1));
                double dStart = Math.Min(s0.DistanceTo(s1), s0.DistanceTo(e1));
                firstReversed = dStart + tolerance.EqualPoint < dEnd;
            }

            void AppendGroup(List<DxfCurve> g, bool rev)
            {
                if (!rev)
                {
                    for (int k = 0; k < g.Count; k++)
                    {
                        result.Add((g[k], g[k].StartPoint, g[k].EndPoint));
                    }
                }
                else
                {
                    for (int k = g.Count - 1; k >= 0; k--)
                    {
                        result.Add((g[k], g[k].EndPoint, g[k].StartPoint));
                    }
                }
            }

            AppendGroup(groups[0], firstReversed);
            GeoPoint3 cursor = result[result.Count - 1].End;

            for (int g = 1; g < groups.Count; g++)
            {
                GeoPoint3 gs = GroupStart(groups[g]);
                GeoPoint3 ge = GroupEnd(groups[g]);
                bool rev = ge.DistanceTo(cursor) < gs.DistanceTo(cursor);
                AppendGroup(groups[g], rev);
                cursor = result[result.Count - 1].End;
            }

            return result;
        }

        private static bool PrimitivesSelfIntersect(
            List<(DxfCurve Curve, GeoPoint3 Start, GeoPoint3 End)> primitives,
            int n,
            int i,
            int j,
            Tolerance tolerance
        )
        {
            double tol = tolerance.EqualPoint;
            DxfCurve ci = primitives[i].Curve;
            DxfCurve cj = primitives[j].Curve;
            bool adjacent = (j == i + 1) || (i == 0 && j == n - 1);
            IReadOnlyList<GeoPoint3> hits = ci.IntersectWith(cj, DxfIntersect.OnBothOperands);

            if (!adjacent)
            {
                if (hits.Count > 0)
                {
                    return true;
                }

                return MidpointOnOther(ci, cj, tol) || MidpointOnOther(cj, ci, tol);
            }

            if (n == 2)
            {
                GeoPoint3 v0 = primitives[0].Start;
                GeoPoint3 v1 = primitives[0].End;

                foreach (GeoPoint3 hit in hits)
                {
                    if (hit.DistanceTo(v0) > tol && hit.DistanceTo(v1) > tol)
                    {
                        return true;
                    }
                }

                return MidpointOnOther(ci, cj, tol) || MidpointOnOther(cj, ci, tol);
            }

            GeoPoint3 shared = j == i + 1 ? primitives[i].End : primitives[0].Start;

            foreach (GeoPoint3 hit in hits)
            {
                if (hit.DistanceTo(shared) > tol)
                {
                    return true;
                }
            }

            GeoPoint3 midI = CurveMidpoint(ci);

            if (midI.DistanceTo(shared) > tol && PointOnCurve(midI, cj, tol))
            {
                return true;
            }

            GeoPoint3 midJ = CurveMidpoint(cj);
            return midJ.DistanceTo(shared) > tol && PointOnCurve(midJ, ci, tol);
        }

        private static GeoPoint3 CurveMidpoint(DxfCurve curve) =>
            curve.GetPointAtParameter(0.5 * (curve.StartParam + curve.EndParam));

        private static bool MidpointOnOther(DxfCurve source, DxfCurve target, double tol) =>
            PointOnCurve(CurveMidpoint(source), target, tol);

        private static bool PointOnCurve(GeoPoint3 point, DxfCurve curve, double tol)
        {
            try
            {
                return curve.GetClosestPointTo(point, false).DistanceTo(point) <= tol;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}
