using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// -BOUNDARY, the command-line BOUNDARY with its Advanced options; BOUNDARY itself (CadCommands.Hatch.cs) takes the same
    /// settings, as AutoCAD's dialog and -BOUNDARY share theirs.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// -BOUNDARY: "Specify internal point or [Advanced options]:", each point's area collected until Enter, which makes
        /// them all with one "BOUNDARY created 2 polylines" (Esc makes none; a point in an area already picked says so and
        /// adds nothing); Advanced options asks "Enter an option [Island detection/Object type]:" until Enter. The settings are the
        /// session's, shared with BOUNDARY: island detection on and polylines as AutoCAD starts. The area is found among
        /// everything visible, as AutoCAD's default Boundary set: the objects that have any part in the view, each taken whole,
        /// or all those of the space where no view is shown; a set of objects selected anew is not built.
        /// </summary>
        private static IEnumerable<CadPrompt> BoundaryTyped(CadCommandContext c) => BoundaryPoints(c, true);

        /// <summary>
        /// The points of BOUNDARY and -BOUNDARY: each area found round a point made closed polylines on the current layer, "BOUNDARY
        /// created 2 polylines", the islands left out where island detection is off. An object type of Region makes a region of each
        /// loop instead, "BOUNDARY created 2 regions", the island of a loop a region of its own and not a hole (as AutoCAD's
        /// BOUNDARY gives them); a whole ellipse is a region, and the sentence below refuses a spline. An area with an ellipse or a
        /// spline in it, as one of the loops it is made of or an island, makes no polyline: "Spline or ellipse detected. Cannot
        /// create boundary.", as AutoCAD refuses it; HATCH takes such an area. The command line's -BOUNDARY (<paramref name="typed"/>)
        /// holds the areas until Enter; BOUNDARY with its dialog makes each at its point.
        /// </summary>
        private static IEnumerable<CadPrompt> BoundaryPoints(
            CadCommandContext c,
            bool typed,
            IReadOnlyCollection<string> candidates = null
        )
        {
            var run = new HatchRun { Candidates = candidates?.ToList() };

            // -BOUNDARY keeps what each point found until Enter, as AutoCAD does: the areas picked (so one is not taken twice),
            // the loops of those to be polylines and the curves of those to be regions. Esc makes nothing.
            var picked = new List<IReadOnlyList<CadBoundaryLoop>>();
            var pendingLoops = new List<CadBoundaryLoop>();
            var pendingRegions = new List<KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>>();
            // The shapes the loops were checked by, which their regions are made of: a shape of a wheel of 1,000 teeth takes
            // over a second to make.
            var shaped = new Dictionary<List<DxfCurve>, DxfRegionShape>();

            while (true)
            {
                yield return typed
                    ? CadPrompt.ForPoint(
                        CadTexts.Get("cmd.boundary-typed.specify-internal-point"),
                        null,
                        new[] { "Advanced options" }
                    )
                    : CadPrompt.ForPoint(CadTexts.Get("cmd.boundary-typed.pick-internal-point"));

                if (typed && c.Input.Is("Advanced options"))
                {
                    foreach (CadPrompt prompt in BoundaryAdvanced(c, run))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    break;
                }

                if (typed)
                {
                    if (run.Candidates == null)
                    {
                        c.Write(CadTexts.Get("cmd.boundary-typed.selecting-everything-visible"));
                    }

                    c.Write(CadTexts.Get("cmd.boundary-typed.analyzing-the-selected-data"));
                    c.Write(CadTexts.Get("cmd.boundary-typed.analyzing-internal-islands"));
                }

                IReadOnlyList<CadBoundaryLoop> found;

                using (c.LongWork(CadTexts.Get("cmd.boundary-typed.finding-the-boundary")))
                {
                    found = CadBoundaryFinder.Find(
                        c.Document,
                        c.Space,
                        c.Input.Point,
                        c.Session.Tolerance,
                        c.Session.WorkView?.VisibleBox,
                        run.Candidates,
                        0.0,
                        0.0,
                        includeText: false,
                        climb: ClimbAllowed(c.Session)
                    );
                }

                if (found == null)
                {
                    c.Write(CadTexts.Get("cmd.boundary-typed.valid-hatch-boundary-not-found"));
                    continue;
                }

                if (typed && Specified(picked, found[0], c.Session.Tolerance))
                {
                    c.Write(CadTexts.Get("cmd.boundary-typed.this-area-has-already-been-specified"));
                    continue;
                }

                bool region = IsBoundaryRegion(c);

                List<CadBoundaryLoop> loops =
                    c.Remembered(HatchIslandsKey, 1.0) != 0.0
                        ? found.ToList()
                        : found.Where(l => l.Depth == 0).ToList();

                if (region)
                {
                    var regionCurves = new List<KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>>(loops.Count);
                    bool unsupported = false;

                    foreach (CadBoundaryLoop loop in loops)
                    {
                        List<DxfCurve> curves = BoundaryRegionCurves(c, loop);

                        if (curves == null || curves.Count == 0)
                        {
                            unsupported = true;
                            break;
                        }

                        // Verify the curves form a valid region whose area agrees with the traced boundary loop.
                        try
                        {
                            DxfRegionShape check = TracedShape(curves, null, c.Session.Tolerance);
                            double tol = Math.Max(c.Session.Tolerance.EqualPoint, 1E-9);
                            double areaTol = Math.Max(
                                tol * tol + tol * Math.Sqrt(Math.Max(loop.Area, 1.0)) * 10.0,
                                loop.Area * 1E-4
                            );

                            // Of a loop that is one whole spline nothing is put together that could be wrong, and the finder's area of it is
                            // that of the chords it is drawn with: a wheel of 16 teeth has 1.6 parts in 100 more on its chords.
                            if (
                                !(loop.Curve is GeoSpline3)
                                && loop.Area > 0.0
                                && Math.Abs(check.Area - loop.Area) > areaTol
                            )
                            {
                                unsupported = true;
                                break;
                            }

                            shaped[curves] = check;
                        }
                        catch (ArgumentException)
                        {
                            unsupported = true;
                            break;
                        }

                        regionCurves.Add(new KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>(curves, null));
                    }

                    if (unsupported)
                    {
                        c.Write(CadTexts.Get("cmd.boundary-typed.spline-or-ellipse-detected-cannot-create"));
                        continue;
                    }

                    if (typed)
                    {
                        picked.Add(loops);
                        pendingRegions.AddRange(regionCurves);
                        continue;
                    }

                    int made = MakeRegions(c, regionCurves, shaped: shaped);
                    c.Write(
                        made > 0
                            ? CadTexts.Plural("cmd.boundary-typed.created-regions", made)
                            : CadTexts.Get("cmd.boundary-typed.no-region-was-made")
                    );
                    continue;
                }

                if (
                    loops.Any(l =>
                        l.Curve != null
                        || (l.Edges != null && l.Edges.Count > 0)
                        || l.Sources.Any(h =>
                            c.Document.FindEntity(h) is DxfEllipse || c.Document.FindEntity(h) is DxfSpline
                        )
                    )
                )
                {
                    c.Write(CadTexts.Get("cmd.boundary-typed.spline-or-ellipse-detected-cannot-create"));
                    continue;
                }

                if (typed)
                {
                    picked.Add(loops);
                    pendingLoops.AddRange(loops);
                    continue;
                }

                MakeBoundaryPolylines(c, loops);
            }

            // Enter: the regions and the polylines of every area picked, each kind as one undo step.
            if (pendingRegions.Count > 0)
            {
                int made = MakeRegions(c, pendingRegions, shaped: shaped);
                c.Write(
                    made > 0
                        ? CadTexts.Plural("cmd.boundary-typed.created-regions", made)
                        : CadTexts.Get("cmd.boundary-typed.no-region-was-made")
                );
            }

            if (pendingLoops.Count > 0)
            {
                MakeBoundaryPolylines(c, pendingLoops);
            }
        }

        /// <summary>
        /// The boundary round a point as a tool's code asks it (AutoCAD's <c>Editor.TraceBoundary</c>): the polylines BOUNDARY
        /// would make there, none of them added to the drawing, the islands first, clockwise, and the outline last. Nothing,
        /// with BOUNDARY's words on the command line, where the point is on an object or in no area, and where the area has an
        /// ellipse or a spline in it.
        /// </summary>
        /// <param name="session">The session.</param>
        /// <param name="point">The point, in the world.</param>
        /// <param name="islands">Whether the islands inside are bounded too.</param>
        internal static IReadOnlyList<DxfPolyline> TracedBoundary(
            CadCommandSession session,
            GeoPoint2 point,
            bool islands
        )
        {
            var none = new List<DxfPolyline>();
            GeoPoint3? touched = CadCalcSnap.SnapAt3(session, CadSnapModes.Nearest, point, session.LastPoint);

            if (touched.HasValue && (new GeoPoint2(touched.Value.X, touched.Value.Y) - point).Length <= 1E-6)
            {
                session.Write(CadTexts.Get("cmd.boundary-typed.point-is-directly-on-an-object"));
                return none;
            }

            CadDocument document = session.Document;
            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                document,
                document.CurrentSpace,
                point,
                session.Tolerance,
                session.WorkView?.VisibleBox,
                null,
                0.0,
                0.0,
                includeText: false,
                climb: ClimbAllowed(session)
            );

            if (found == null)
            {
                session.Write(CadTexts.Get("cmd.boundary-typed.point-is-outside-of-boundary"));
                return none;
            }

            List<CadBoundaryLoop> loops = found.Where(l => islands || l.Depth == 0).OrderBy(l => l.Depth == 0).ToList();

            if (
                loops.Any(l =>
                    l.Curve != null
                    || (l.Edges != null && l.Edges.Count > 0)
                    || l.Sources.Any(h => document.FindEntity(h) is DxfEllipse || document.FindEntity(h) is DxfSpline)
                )
            )
            {
                session.Write(CadTexts.Get("cmd.boundary-typed.spline-or-ellipse-detected-cannot-create"));
                return none;
            }

            double elevation = DrawingElevation(session);
            var made = new List<DxfPolyline>(loops.Count);

            foreach (CadBoundaryLoop loop in loops)
            {
                DxfPolyline polyline = CurrentIn(document.Database, LoopPolyline(loop, elevation));

                // An island runs clockwise and the outline counter-clockwise, as AutoCAD 2021 gives them.
                if (IsClockwise(loop) != (loop.Depth > 0))
                {
                    polyline.ReverseCurve();
                }

                made.Add(polyline);
            }

            return made;
        }

        // The sense of a loop by its area, the arcs of its bulges counted.
        private static bool IsClockwise(CadBoundaryLoop loop)
        {
            double twice = 0.0;

            for (int i = 0; i < loop.Vertices.Count; i++)
            {
                GeoPoint2 a = loop.Vertices[i];
                GeoPoint2 b = loop.Vertices[(i + 1) % loop.Vertices.Count];
                double chord = (b - a).Length;
                twice += (a.X * b.Y) - (b.X * a.Y) + (loop.Bulges[i] * chord * chord);
            }

            return twice < 0.0;
        }

        /// <summary>Makes a closed polyline of each loop on the current layer, of the kind PLINETYPE asks, as one undo step, and says how many.</summary>
        private static void MakeBoundaryPolylines(CadCommandContext c, IReadOnlyList<CadBoundaryLoop> loops)
        {
            CadEditResult result = c.Apply(null, s =>
            {
                foreach (CadBoundaryLoop loop in loops)
                {
                    s.Append(c.Space, OfPlineType(c, Current(c, LoopPolyline(loop, DrawingElevation(c)))));
                }
            });

            c.Write(
                result.Succeeded ? CadTexts.Plural("cmd.boundary-typed.created-polylines", loops.Count) : result.Message
            );
        }

        /// <summary>
        /// The closed curves of a traced boundary loop for REGION creation: a whole ellipse, exact traced edges
        /// (lines, arcs, partial elliptic arcs and splines), or the loop's closed polyline. Never rebuilds from raw source
        /// entities (which would ignore cuts on a whole ellipse). Null for loops the finder gives only as the chords of a
        /// spline or of a faceted ellipse.
        /// </summary>
        private static List<DxfCurve> BoundaryRegionCurves(CadCommandContext c, CadBoundaryLoop loop)
        {
            List<DxfCurve> curves = BoundaryRegionCurvesOnFloor(c, loop);

            if (curves != null)
            {
                RaiseToPlane(c, curves);
            }

            return curves;
        }

        /// <summary>
        /// Moves entities found on the floor to the plane of the UCS, <see cref="DrawingElevation(CadCommandContext)"/> up, where a
        /// boundary kept is made at that height as AutoCAD 2021 makes it.
        /// </summary>
        private static void RaiseToPlane<T>(CadCommandContext c, IEnumerable<T> entities)
            where T : DxfEntity
        {
            double z = DrawingElevation(c);

            if (z != 0.0)
            {
                GeoTransform3 lift = GeoTransform3.Translation(new GeoVector3(0.0, 0.0, z));

                foreach (T entity in entities)
                {
                    entity.TransformBy(lift);
                }
            }
        }

        private static List<DxfCurve> BoundaryRegionCurvesOnFloor(CadCommandContext c, CadBoundaryLoop loop)
        {
            if (loop.Curve is GeoEllipse3 geoEllipse)
            {
                return new List<DxfCurve> { CadHatchBoundaries.EllipseOf(geoEllipse) };
            }

            if (loop.Curve is GeoSpline3 geoSpline)
            {
                return new List<DxfCurve> { CadHatchBoundaries.SplineOf(geoSpline, c.Session.Tolerance) };
            }

            if (loop.Curve != null)
            {
                return null;
            }

            if (loop.Edges != null && loop.Edges.Count > 0)
            {
                var curves = new List<DxfCurve>(loop.Edges.Count);

                foreach (object edge in loop.Edges)
                {
                    switch (edge)
                    {
                        case CadEllipticArcEdge ellArc:
                            curves.Add(ellArc.ToDxfEllipse());
                            break;
                        case GeoSpline3 s3:
                            curves.Add(CadHatchBoundaries.SplineOf(s3, c.Session.Tolerance));
                            break;
                        case GeoEllipse3 e3:
                            curves.Add(CadHatchBoundaries.EllipseOf(e3));
                            break;
                        case GeoLine3 line:
                            curves.Add(new DxfLine(line.StartPoint, line.EndPoint));
                            break;
                        case GeoEdge3 ge when !ge.IsArc:
                            curves.Add(new DxfLine(ge.StartPoint, ge.EndPoint));
                            break;
                        case GeoEdge3 ge:
                            curves.Add(CadHatchBoundaries.EdgePolyline(ge));
                            break;
                        case GeoArc3 arc:
                            curves.Add(CadHatchBoundaries.EdgePolyline(new GeoEdge3(arc)));
                            break;
                        default:
                            return null;
                    }
                }

                return curves;
            }

            if (
                loop.Vertices.Count == 0
                || loop.Sources.Any(h =>
                    c.Document.FindEntity(h) is DxfSpline || c.Document.FindEntity(h) is DxfEllipse
                )
            )
            {
                return null;
            }

            return new List<DxfCurve> { LoopPolyline(loop) };
        }

        /// <summary>The session key backing HPBOUND: 1 polyline (default), 0 region.</summary>
        internal const string BoundaryObjectTypeKey = "hpbound";

        private static bool IsBoundaryRegion(CadCommandContext c) => c.Remembered(BoundaryObjectTypeKey, 1.0) == 0.0;

        /// <summary>Advanced options of -BOUNDARY: boundary set, island detection and object type (HPBOUND), until Enter.</summary>
        private static IEnumerable<CadPrompt> BoundaryAdvanced(CadCommandContext c, HatchRun run)
        {
            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "Boundary set", "Island detection", "Object type" }
                );

                if (c.Input.Is("Boundary set"))
                {
                    foreach (CadPrompt prompt in HatchBoundarySet(c, run))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Island detection"))
                {
                    foreach (
                        CadPrompt prompt in YesNoKept(
                            c,
                            CadTexts.Get("cmd.boundary-typed.do-you-want-island-detection"),
                            HatchIslandsKey,
                            1.0
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Object type"))
                {
                    bool region = IsBoundaryRegion(c);
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.boundary-typed.enter-type-of-boundary-object"),
                        new[] { "Region", "Polyline" },
                        region ? "Region" : "Polyline"
                    );

                    if (c.Input.Is("Region") || c.Input.Is("Polyline"))
                    {
                        c.Remember(BoundaryObjectTypeKey, c.Input.Is("Region") ? 0.0 : 1.0);
                    }
                }
                else
                {
                    yield break;
                }
            }
        }
    }
}
