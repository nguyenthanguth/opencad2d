using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A loop HATCH or BOUNDARY found: its corners with the bulges of the edges leaving them, or a curve of its own (an ellipse,
    /// a spline) where an object selected is one; the objects it was made of; how deep it lies among the loops found (nought the
    /// outer loop, 1 an island in it, 2 an island in that).
    /// </summary>
    public sealed class CadBoundaryLoop
    {
        internal CadBoundaryLoop(
            IReadOnlyList<GeoPoint2> vertices,
            IReadOnlyList<double> bulges,
            object curve,
            IReadOnlyList<GeoPoint2> outline,
            IReadOnlyList<string> sources,
            double area
        )
        {
            Vertices = vertices;
            Bulges = bulges;
            Curve = curve;
            Outline = outline;
            Sources = sources;
            Area = area;
        }

        /// <summary>Gets the corners, in the world, the first not repeated at the end; none for a loop of a curve.</summary>
        public IReadOnlyList<GeoPoint2> Vertices { get; }

        /// <summary>Gets the bulge of the edge leaving each corner: nought a line, 1 a half circle counter-clockwise.</summary>
        public IReadOnlyList<double> Bulges { get; }

        /// <summary>Gets the curve of a loop that is one object selected, a <see cref="GeoEllipse3"/> or a <see cref="GeoSpline3"/>; null for a loop of corners.</summary>
        public object Curve { get; }

        /// <summary>Gets the handles of the objects the loop was made of, each once, in the order the loop meets them.</summary>
        public IReadOnlyList<string> Sources { get; }

        /// <summary>Gets the area the loop closes, exactly on its arcs; for a loop of a curve, on the points it is drawn through.</summary>
        public double Area { get; }

        /// <summary>Gets how deep the loop lies: nought the outer loop, 1 an island in it, 2 an island in an island.</summary>
        public int Depth { get; internal set; }

        /// <summary>The flags a hatch gives the loop where its depth alone does not say them (copies of a shape drawn over each other); null for the flags of its depth.</summary>
        internal DxfHatchLoopTypes? Flags { get; set; }

        /// <summary>The point picked that found the loop, which a hatch keeps as a seed point; null for a loop of an object selected.</summary>
        internal GeoPoint2? Seed { get; set; }

        /// <summary>Whether the loop is one closed object selected, which a hatch stores as its edges, as AutoCAD does, and not as a polyline.</summary>
        internal bool Selected { get; set; }

        /// <summary>Exact boundary edges (lines, arcs, ellipses, splines) for a loop that carries analytic curve edges; null for a plain corner/bulge or single-curve loop.</summary>
        internal IReadOnlyList<object> Edges { get; set; }

        /// <summary>Whether the loop is an open polyline selected directly, or an open object of a block reference (<see cref="Edges"/> then), stored as <see cref="DxfHatchLoopTypes.NotClosed"/> with its own edges.</summary>
        internal bool IsOpen { get; set; }

        /// <summary>Whether the loop is the padded bounding box of a TEXT or MTEXT entity.</summary>
        internal bool IsTextbox { get; set; }

        /// <summary>The points the loop is drawn through, for testing what lies inside it.</summary>
        internal IReadOnlyList<GeoPoint2> Outline { get; }

        internal bool Contains(GeoPoint2 point) => CadBoundaryFinder.Inside(Outline, point);
    }

    /// <summary>
    /// Finds the areas HATCH and BOUNDARY fill, as AutoCAD finds them: round a point picked, the smallest area the lines,
    /// arcs, circles, polylines, ellipses and splines of a space close about it, with the islands inside it; or the loops of
    /// closed objects selected. A square 100 by 100 of four LINEs with a square 40 by 40 inside it, picked between the two,
    /// gives the outer square and the inner one as an island; picked inside the inner, the inner alone.
    /// </summary>
    /// <remarks>
    /// The objects are laid out as a planar arrangement, as the library has no public region finder: every crossing and
    /// every end touching another object becomes a corner, pieces on top of each other are kept once, and pieces that end
    /// nowhere are dropped, as AutoCAD passes over a line that closes nothing. The faces are traced turning as far right as
    /// each corner allows; a face round the point is a candidate, the smallest wins. Each other group of connected objects
    /// lying inside it is an island, its outline the loop. Corners are one within the point tolerance. Ellipses and splines
    /// are drawn through 64 points where faces are traced, a spline of more than 16 spans through four a span. Objects of blocks, texts and hatches are not boundaries.
    /// </remarks>
    public static partial class CadBoundaryFinder
    {
        private const int CurvePoints = 64;

        // The points an ellipse selected is drawn through for what lies inside it: a circle 0.025 inside the rim of an
        // ellipse 100 by 60 lies outside 64 chords of it.
        private const int EllipseOutline = 256;

        /// <summary>
        /// Finds the area round a point: its outer loop and every island inside it, each with its depth; null where no closed
        /// area is round the point, as AutoCAD says "Valid hatch boundary not found.".
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space whose objects are looked at.</param>
        /// <param name="point">The point picked, in the world.</param>
        /// <param name="tolerance">The tolerance: points within its point tolerance are one corner.</param>
        /// <param name="within">The part of the drawing looked at, as AutoCAD looks at what is shown; null for all of it.</param>
        /// <param name="candidates">The handles of the objects looked at, as HATCH's Boundary set holds them; null for every object of the space.</param>
        /// <param name="gap">The widest gap between two loose ends that is taken as closed, as HPGAPTOL holds it: two open ends no
        /// further apart than this are joined by a straight edge, which belongs to no object; 0 for none.</param>
        /// <returns>The loops, the outer first and then the islands by depth; or null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the space is null.</exception>
        public static IReadOnlyList<CadBoundaryLoop> Find(
            CadDocument document,
            CadSpace space,
            GeoPoint2 point,
            Tolerance tolerance,
            DisplayBox? within = null,
            IReadOnlyCollection<string> candidates = null,
            double gap = 0.0
        ) => Find(document, space, point, tolerance, within, candidates, gap, 0.0);

        /// <summary>
        /// As <see cref="Find(CadDocument, CadSpace, GeoPoint2, Tolerance, DisplayBox?, IReadOnlyCollection{string}, double)"/>
        /// with the size of a pixel of the view the gap is closed in, as AutoCAD 2021 closes it: a loose end goes on along its
        /// own way and meets a piece or the way of another end where the two reach no further than twice the gap and a pixel,
        /// the one that goes the shorter way no further than the gap and half a pixel; two ends facing each other are joined
        /// where they stand no further apart than that. (A line ending 3 off a bar closes at a gap of 1.4 and not 1.35 in a
        /// view 140 high on a screen 534 pixels high, where a pixel is 0.262.) With <paramref name="climb"/>, the half pixel of
        /// the view (<see cref="CadCommands.ClimbAllowed"/>), a line that climbs and a shape that tilts are taken as AutoCAD
        /// 2021 takes them in that view (<see cref="OnTheFloor"/>); nought, where there is no view, keeps the rule of
        /// <see cref="MaxClimb"/>.
        /// </summary>
        internal static IReadOnlyList<CadBoundaryLoop> Find(
            CadDocument document,
            CadSpace space,
            GeoPoint2 point,
            Tolerance tolerance,
            DisplayBox? within,
            IReadOnlyCollection<string> candidates,
            double gap,
            double pixel,
            bool includeText = true,
            double climb = 0.0
        ) =>
            Scene
                .ForOnePoint(document, space, tolerance, within, candidates, gap, pixel, includeText, climb)
                .Find(point);

        /// <summary>
        /// The search of <see cref="Find(CadDocument, CadSpace, GeoPoint2, Tolerance, DisplayBox?, IReadOnlyCollection{string}, double, double, bool, double)"/>
        /// for a point, in the objects a <see cref="Scene"/> gathered.
        /// </summary>
        private static IReadOnlyList<CadBoundaryLoop> Find(Scene scene, GeoPoint2 point)
        {
            CadDocument document = scene.Document;
            Tolerance tolerance = scene.Tolerance;
            DisplayBox? within = scene.Within;
            double gap = scene.Gap;
            double pixel = scene.Pixel;
            double tol = scene.Tol;
            HashSet<string> hidden = scene.Hidden;
            BlockBoxCache blockBoxCache = scene.BlockBoxCache;
            double climb = scene.Climb;
            List<DxfBlockReference> deferredInserts = scene.DeferredInserts;
            List<Raw> plainRaws = scene.PlainRaws;
            List<CurveSource> curves = scene.Curves;

            // The text found in blocks joins the text of the space in a copy of its own, so that a scene asked again and again
            // starts from the text of the space each time.
            var textEntities =
                scene.TextEntities == null ? null : new List<(DxfEntity Entity, string Source)>(scene.TextEntities);

            // Pass 1: trace plain (non-INSERT, non-analytic-curve) geometry first when plain geometry can enclose point.
            // If that already encloses point in a closed face outer, any INSERT or ellipse/spline whose conservative
            // world box is strictly disjoint from outer's box (expanded by gap reach) cannot cross outer or form an
            // island inside it, so we never explode or tessellate off-area blocks and curves.
            // If plain geometry cannot bracket point on all four cardinal rays, skip Pass 1 completely so we never
            // trace plain geometry twice. If Pass 1 runs and still finds no outer loop, reuse plainRaws with its
            // already-computed pairwise Cuts and only cut newly added INSERT/curve raws against plainRaws and each other.
            double expand = gap > tol ? 2.0 * gap + pixel + tol : tol;
            bool hasDeferred = deferredInserts.Count > 0 || curves.Count > 0;
            List<Cycle> cycles = null;
            Cycle outer = null;
            bool exact = false;

            // A crowded drawing is not traced whole where it need not be: a point on no face has a way out of the drawing
            // and is told so at once, and a face is looked for in the objects round the point.
            if (gap <= tol && !scene.Traced && Crowded(scene))
            {
                if (scene.Way.LeadsOut(point))
                {
                    return null;
                }

                outer = NearFace(scene, point, textEntities, out cycles);
                exact = outer != null;

                if (!exact && scene.FineWay.LeadsOut(point))
                {
                    return null;
                }
            }

            bool runPass1 = !exact && (!hasDeferred || PlainRawsMayEnclose(plainRaws, point, expand));
            bool pass1AlongX = true;
            bool outerFromCurve = false;

            if (runPass1)
            {
                if (scene.Reused)
                {
                    cycles = scene.PlainCycles();
                }
                else
                {
                    var graph = new Graph(tol);
                    pass1AlongX = graph.Build(plainRaws, gap, pixel);
                    cycles = graph.Trace();
                }

                outer = SmallestOuter(cycles, point, tol);
            }

            // If plain geometry did not enclose point, check whether any closed analytic curve (ellipse/spline)
            // alone encloses point with no other plain raw, INSERT or curve overlapping its true analytic extents
            // (expanded by gap reach). When isolated, that curve-only face is already complete and bit-identical
            // to the full trace without tracing off-area lines, INSERTs or curves.
            if (outer == null && curves.Count > 0)
            {
                List<CurveSource> enclosingCurves = null;

                foreach (CurveSource curve in curves)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    if (
                        curve.IsClosed
                        && curve.MinX - tol <= point.X
                        && curve.MaxX + tol >= point.X
                        && curve.MinY - tol <= point.Y
                        && curve.MaxY + tol >= point.Y
                    )
                    {
                        (enclosingCurves ?? (enclosingCurves = new List<CurveSource>())).Add(curve);
                    }
                }

                if (enclosingCurves != null)
                {
                    double minX = double.PositiveInfinity;
                    double minY = double.PositiveInfinity;
                    double maxX = double.NegativeInfinity;
                    double maxY = double.NegativeInfinity;

                    foreach (CurveSource curve in enclosingCurves)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        if (curve.MinX < minX)
                            minX = curve.MinX;
                        if (curve.MinY < minY)
                            minY = curve.MinY;
                        if (curve.MaxX > maxX)
                            maxX = curve.MaxX;
                        if (curve.MaxY > maxY)
                            maxY = curve.MaxY;
                    }

                    var curveSearchBox = new DisplayBox(minX - expand, minY - expand, maxX + expand, maxY + expand);
                    bool isolated = true;

                    foreach (Raw raw in plainRaws)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        if (
                            !(
                                raw.MaxX < curveSearchBox.MinX - tol
                                || raw.MinX > curveSearchBox.MaxX + tol
                                || raw.MaxY < curveSearchBox.MinY - tol
                                || raw.MinY > curveSearchBox.MaxY + tol
                            )
                        )
                        {
                            isolated = false;
                            break;
                        }
                    }

                    if (isolated)
                    {
                        foreach (DxfBlockReference insert in deferredInserts)
                        {
                            CadProgressMeter.Current?.ThrowIfCancelled();
                            if (InsertMayOverlapBox(insert, curveSearchBox, tol, blockBoxCache))
                            {
                                isolated = false;
                                break;
                            }
                        }
                    }

                    if (isolated)
                    {
                        int overlappingCurveCount = 0;

                        foreach (CurveSource curve in curves)
                        {
                            CadProgressMeter.Current?.ThrowIfCancelled();
                            if (
                                !(
                                    curve.MaxX < curveSearchBox.MinX - tol
                                    || curve.MinX > curveSearchBox.MaxX + tol
                                    || curve.MaxY < curveSearchBox.MinY - tol
                                    || curve.MinY > curveSearchBox.MaxY + tol
                                )
                            )
                            {
                                overlappingCurveCount++;
                            }
                        }

                        if (overlappingCurveCount != enclosingCurves.Count)
                        {
                            isolated = false;
                        }
                    }

                    if (isolated)
                    {
                        List<Cycle> curveCycles = scene.CurveCycles(enclosingCurves);
                        Cycle curveOuter = SmallestOuter(curveCycles, point, tol);

                        if (curveOuter != null)
                        {
                            cycles = curveCycles;
                            outer = curveOuter;
                            outerFromCurve = true;
                        }
                    }
                }
            }

            // No face of the plain geometry is round the point, and there are many INSERTs: the ones nearest the point are tried
            // first, so that a point inside a block among 20 000 does not expand them all.
            if (outer == null && !scene.Reused && gap <= tol && deferredInserts.Count >= NearInserts * 4)
            {
                outer = NearOuter(scene, point, textEntities != null, out List<Cycle> near);

                if (outer != null)
                {
                    cycles = near;
                }
            }

            // A point with a straight way out, clear of every edge, is on no area: the whole drawing is not traced to say so.
            if (outer == null && hasDeferred && !scene.Reused && gap <= tol && HasWayOut(scene, point))
            {
                return null;
            }

            if (hasDeferred && !outerFromCurve && !exact)
            {
                if (outer != null)
                {
                    DisplayBox outerBox = OutlineBox(outer.Outline);
                    var searchBox = new DisplayBox(
                        outerBox.MinX - expand,
                        outerBox.MinY - expand,
                        outerBox.MaxX + expand,
                        outerBox.MaxY + expand
                    );
                    var overlappingInserts = new List<DxfBlockReference>();

                    foreach (DxfBlockReference insert in deferredInserts)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        if (InsertMayOverlapBox(insert, searchBox, tol, blockBoxCache))
                        {
                            overlappingInserts.Add(insert);
                        }
                    }

                    var overlappingCurves = new List<CurveSource>();

                    foreach (CurveSource curve in curves)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        if (
                            !(
                                curve.MaxX < searchBox.MinX - tol
                                || curve.MinX > searchBox.MaxX + tol
                                || curve.MaxY < searchBox.MinY - tol
                                || curve.MinY > searchBox.MaxY + tol
                            )
                        )
                        {
                            overlappingCurves.Add(curve);
                        }
                    }

                    if (overlappingInserts.Count > 0 || overlappingCurves.Count > 0)
                    {
                        var localRaws = new List<Raw>();

                        foreach (Raw raw in plainRaws)
                        {
                            CadProgressMeter.Current?.ThrowIfCancelled();
                            if (
                                !(
                                    raw.MaxX < searchBox.MinX - tol
                                    || raw.MinX > searchBox.MaxX + tol
                                    || raw.MaxY < searchBox.MinY - tol
                                    || raw.MinY > searchBox.MaxY + tol
                                )
                            )
                            {
                                localRaws.Add(
                                    new Raw(raw.Start, raw.End, raw.Bulge, raw.Source)
                                    {
                                        FarStart = raw.FarStart,
                                        FarEnd = raw.FarEnd,
                                    }
                                );
                            }
                        }

                        if (overlappingInserts.Count > 0)
                        {
                            AppendInserts(
                                overlappingInserts,
                                hidden,
                                within,
                                tolerance,
                                climb,
                                tol,
                                localRaws,
                                overlappingCurves,
                                textEntities,
                                searchBox,
                                blockBoxCache
                            );
                        }

                        if (overlappingCurves.Count > 0)
                        {
                            EmitCurveRaws(overlappingCurves, localRaws, tolerance, tol);
                        }

                        DropIdleEndless(localRaws, searchBox, tol);

                        var localGraph = new Graph(tol);
                        localGraph.Build(localRaws, gap, pixel);
                        List<Cycle> localCycles = localGraph.Trace();
                        Cycle localOuter = SmallestOuter(localCycles, point, tol);

                        if (localOuter != null)
                        {
                            cycles = localCycles;
                            outer = localOuter;
                        }
                    }
                }
                else if (scene.Reused)
                {
                    // The graph of every object, made once for the point after this one that is on no area as for this.
                    cycles = scene.FullCycles(out List<(DxfEntity Entity, string Source)> inBlocks);
                    textEntities?.AddRange(inBlocks);
                    outer = SmallestOuter(cycles, point, tol);
                }
                else
                {
                    int alreadyCutPrefix = runPass1 ? plainRaws.Count : 0;

                    // The words of the blocks are made once an outer loop is found, and only those near it: a point on no area
                    // makes none (20 000 blocks that each hold a dimension).
                    if (deferredInserts.Count > 0)
                    {
                        AppendInserts(
                            deferredInserts,
                            hidden,
                            within,
                            tolerance,
                            climb,
                            tol,
                            plainRaws,
                            curves,
                            null,
                            null,
                            blockBoxCache,
                            textEntities != null
                        );
                    }

                    if (curves.Count > 0)
                    {
                        EmitCurveRaws(curves, plainRaws, tolerance, tol);
                    }

                    // If nothing new was added after Pass 1 already ran, plainRaws has no outer loop.
                    if (!runPass1 || plainRaws.Count > alreadyCutPrefix)
                    {
                        var fullGraph = new Graph(tol);
                        fullGraph.Build(plainRaws, gap, pixel, alreadyCutPrefix, pass1AlongX);
                        cycles = fullGraph.Trace();
                        outer = SmallestOuter(cycles, point, tol);
                    }

                    if (outer != null && textEntities != null && deferredInserts.Count > 0)
                    {
                        DisplayBox box = OutlineBox(outer.Outline);
                        box = box.Inflate(expand);
                        AppendInserts(
                            deferredInserts.Where(i => InsertMayOverlapBox(i, box, tol, blockBoxCache)).ToList(),
                            hidden,
                            within,
                            tolerance,
                            climb,
                            tol,
                            new List<Raw>(),
                            new List<CurveSource>(),
                            textEntities,
                            box,
                            blockBoxCache
                        );
                    }
                }
            }

            if (outer == null)
            {
                return null;
            }

            // A face edged by a curve that passes one corner twice, as inside a spline that crosses itself, is its outer loop
            // and a hole touching it there, two loops as AutoCAD 2021 makes them.
            var islands = new List<CadBoundaryLoop>();
            var islandIndices = new List<OutlineIndex>();
            List<Cycle> parts = SimpleLoops(outer, tol);
            outer = parts.OrderByDescending(c => c.Area).First();

            foreach (Cycle hole in parts)
            {
                if (hole != outer && hole.Area < -tol * tol)
                {
                    islands.Add(hole.ToLoop(true, tolerance));
                    islandIndices.Add(new OutlineIndex(hole.Outline));
                }
            }

            var loops = new List<CadBoundaryLoop> { outer.ToLoop(false, tolerance) };
            var outerIndex = new OutlineIndex(outer.Outline);
            var pairStack = new List<long>(64);
            var nodeStack = new List<int>(64);

            foreach (Cycle cycle in cycles)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                // The outline of each other group of connected objects that lies inside the outer loop is an island.
                if (cycle.Area < -tol * tol && cycle.Component != outer.Component)
                {
                    foreach (Cycle island in SimpleLoops(cycle, tol))
                    {
                        var candidateIndex = new OutlineIndex(island.Outline);

                        if (
                            island.Area < -tol * tol
                            && ContainsOutline(outerIndex, candidateIndex, tol, pairStack, nodeStack)
                        )
                        {
                            islands.Add(island.ToLoop(true, tolerance));
                            islandIndices.Add(candidateIndex);
                        }
                    }
                }
            }

            if (textEntities != null && textEntities.Count > 0)
            {
                DisplayBox outerBox = OutlineBox(outer.Outline);

                foreach ((DxfEntity textEntity, string source) in textEntities)
                {
                    if (!CoarseTextMayOverlapBox(textEntity, outerBox, tol))
                    {
                        continue;
                    }

                    CadBoundaryLoop textBox = TextBoxLoop(document, textEntity, source, tolerance);

                    if (textBox == null)
                    {
                        continue;
                    }

                    var boxIndex = new OutlineIndex(textBox.Outline);

                    if (ContainsOutline(outerIndex, boxIndex, tol, pairStack, nodeStack))
                    {
                        islands.Add(textBox);
                        islandIndices.Add(boxIndex);
                    }
                }
            }

            AssignDepths(islands, islandIndices, 1, tol, pairStack, nodeStack);

            foreach (CadBoundaryLoop island in islands)
            {
                if (island.IsTextbox)
                {
                    island.Flags =
                        island.Depth == 1
                            ? DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox
                            : DxfHatchLoopTypes.TextIsland | DxfHatchLoopTypes.Textbox;
                }
            }

            loops.AddRange(
                islands
                    .OrderBy(l => l.Depth)
                    .ThenByDescending(l => l.Area)
                    .ThenBy(l => l.Outline[0].X)
                    .ThenBy(l => l.Outline[0].Y)
            );

            foreach (CadBoundaryLoop found in loops)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (!found.IsTextbox)
                {
                    found.Seed = point;
                }
            }

            return loops.AsReadOnly();
        }

        /// <summary>
        /// Makes the loops of closed objects selected, as HATCH's Select objects takes them: a circle, a closed polyline, a whole
        /// ellipse or a closed spline each a loop, and open ones that meet end to end one loop, the depth of each the count of
        /// the others round it; the others passed over and counted. A block reference gives a loop for each of its objects, an
        /// open one a loop of its own, of no area, which is not joined to the others.
        /// The open ones meet by their plan alone, at any heights, as AutoCAD 2021 takes them for a pattern fill, the
        /// default, into any hatch by -HATCHEDIT, and as a hatch follows them.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the objects.</param>
        /// <param name="tolerance">The tolerance a closed polyline is read within.</param>
        /// <param name="passed">How many objects were not closed, or could not be read.</param>
        /// <returns>The loops, the outermost first.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the handles are null.</exception>
        public static IReadOnlyList<CadBoundaryLoop> FromObjects(
            CadDocument document,
            IEnumerable<string> handles,
            Tolerance tolerance,
            out int passed
        ) => LoopsOfObjects(document, handles, tolerance, false, out passed, 0.0, true);

        /// <summary>
        /// The same with the open objects of each block reference joined end to end where <paramref name="chain"/> is true, as
        /// HATCHSETBOUNDARY takes the area they close, and a picked loop that lies outside its area after a change the nearest.
        /// With <paramref name="plan"/>, as Select objects takes them: what tilts or climbs in its plan (<see cref="TryPlan"/>).
        /// With <paramref name="byHeight"/>, as AutoCAD 2021 takes them for a solid or gradient fill: open objects joined by
        /// their heights too (<see cref="JoinHeights"/>); else by their plan alone, a loop of 3D polylines apart
        /// (<see cref="Level"/>).
        /// </summary>
        internal static IReadOnlyList<CadBoundaryLoop> LoopsOfObjects(
            CadDocument document,
            IEnumerable<string> handles,
            Tolerance tolerance,
            bool chain,
            out int passed,
            double climb = 0.0,
            bool plan = false,
            bool byHeight = false
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            var loops = new List<CadBoundaryLoop>();
            var openPieces = new List<OpenPiece>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> hidden = HiddenLayers(document);
            double tol = Math.Max(tolerance.EqualPoint, 1E-9);
            passed = 0;

            foreach (string handle in handles)
            {
                if (handle != null && !seen.Add(handle))
                {
                    continue;
                }

                DxfEntity entity = document.FindEntity(handle);

                if (IsWords(entity))
                {
                    List<CadBoundaryLoop> boxes = TextLoopsOf(document, entity, entity.Handle, tolerance);
                    loops.AddRange(boxes);

                    if (boxes.Count == 0)
                    {
                        passed++;
                    }

                    continue;
                }

                if (entity is DxfBlockReference insert)
                {
                    var children = new List<DxfEntity>();
                    ExpandBlock(insert, hidden, 0, null, children);
                    int beforeCount = loops.Count;
                    var blockOpen = new List<OpenPiece>();

                    foreach (DxfEntity each in children)
                    {
                        DxfEntity child = each;

                        if (IsWords(child))
                        {
                            loops.AddRange(TextLoopsOf(document, child, insert.Handle, tolerance));
                            continue;
                        }

                        // A closed curve tilted by its INSERT is taken in plan; the loose lines of a block stay as they were.
                        if (
                            plan
                            && child is DxfCircle or DxfEllipse or DxfPolyline or DxfPolyline2d
                            && TryPlan(child, tolerance, out DxfEntity laid, out var sides, out bool round)
                        )
                        {
                            if (sides != null && round)
                            {
                                AddPlanParts(sides, child, insert.Handle, tolerance, tol, true, loops, blockOpen);
                                continue;
                            }

                            child = laid ?? child;
                        }

                        if (TryAddRingLoops(child, insert.Handle, tolerance, tol, loops, blockOpen))
                        {
                            continue;
                        }

                        CadBoundaryLoop childLoop = null;

                        try
                        {
                            childLoop = LoopOf(child, tolerance, insert.Handle, climb);
                        }
                        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                        {
                            childLoop = null;
                        }

                        if (childLoop != null)
                        {
                            childLoop.Selected = true;
                            loops.Add(childLoop);
                            continue;
                        }

                        try
                        {
                            OpenPiece childPiece = OpenPieceOf(child, tolerance, insert.Handle, climb);

                            // An open object of a block is a loop of its own, flagged NotClosed, as AutoCAD 2021 writes it:
                            // the loose lines of a block are not chained, and the hatch is filled by all its edges together.
                            if (childPiece != null && chain)
                            {
                                blockOpen.Add(childPiece);
                            }
                            else if (childPiece != null)
                            {
                                loops.Add(OpenLoop(childPiece, tolerance));
                            }
                        }
                        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException) { }
                    }

                    if (blockOpen.Count > 0)
                    {
                        int ignored = 0;
                        if (!byHeight)
                        {
                            Level(blockOpen, tol);
                        }

                        ChainOpenPieces(blockOpen, tolerance, tol, loops, ref ignored);
                    }

                    if (loops.Count == beforeCount)
                    {
                        passed++;
                    }

                    continue;
                }

                int beforeRings = loops.Count;
                int openBefore = openPieces.Count;
                DxfEntity read = entity;

                if (plan && TryPlan(entity, tolerance, out DxfEntity flat, out var parts, out bool closed))
                {
                    if (parts != null)
                    {
                        AddPlanParts(parts, entity, entity.Handle, tolerance, tol, closed, loops, openPieces);
                    }
                    else
                    {
                        read = flat;
                    }

                    if (parts?.Count == 0 || (parts == null && flat == null))
                    {
                        passed++;
                    }

                    if (parts != null || flat == null)
                    {
                        continue;
                    }
                }

                if (TryAddRingLoops(read, entity?.Handle, tolerance, tol, loops, openPieces))
                {
                    if (loops.Count == beforeRings && openPieces.Count == openBefore)
                    {
                        passed++;
                    }

                    continue;
                }

                CadBoundaryLoop loop = null;

                try
                {
                    loop = LoopOf(read, tolerance, entity?.Handle, climb);
                }
                catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                {
                    loop = null;
                }

                if (loop != null)
                {
                    loop.Selected = true;
                    loops.Add(loop);
                    continue;
                }

                OpenPiece piece = null;

                try
                {
                    piece = OpenPieceOf(read, tolerance, entity?.Handle, climb);

                    if (plan)
                    {
                        piece = WithHeights(piece, entity, true);
                    }
                }
                catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                {
                    piece = null;
                }

                if (piece != null)
                {
                    openPieces.Add(piece);
                }
                else
                {
                    passed++;
                }
            }

            if (openPieces.Count > 0)
            {
                if (!byHeight)
                {
                    Level(openPieces, tol);
                }

                ChainOpenPieces(openPieces, tolerance, tol, loops, ref passed);
            }

            AssignDepths(loops, 0, tol);
            FlagExternalIslands(document, loops, tol);

            for (int i = loops.Count - 1; i >= 0; i--)
            {
                CadBoundaryLoop candidate = loops[i];

                if (!candidate.IsTextbox)
                {
                    continue;
                }

                if (candidate.Depth == 0)
                {
                    loops.RemoveAt(i);
                    passed++;
                }
                else
                {
                    candidate.Flags =
                        candidate.Depth == 1
                            ? DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox
                            : DxfHatchLoopTypes.TextIsland | DxfHatchLoopTypes.Textbox;
                }
            }

            return loops
                .OrderBy(l => l.Depth)
                .ThenByDescending(l => l.Area)
                .ThenBy(l => l.Outline[0].X)
                .ThenBy(l => l.Outline[0].Y)
                .ToList()
                .AsReadOnly();
        }

        // AutoCAD 2021 flags some objects selected inside another External as well as Outermost (17), and gives each a hatch of
        // its own where the hatches are separate: an island whose first point lies on the loop round it, or is level with the
        // first point of the circle round it, or of the ellipse round it whose major axis runs to the right (two concentric
        // circles 8 and 3: 17; the inner one 10 above the centre: 16; in an ellipse whose major axis runs to the left or is
        // turned by 34 degrees, 16). Circles, polylines, ellipses and splines selected by themselves are known to be so, a
        // loop that touches the one round it too; a spline that starts on the loop round it is not.
        private static void FlagExternalIslands(CadDocument document, List<CadBoundaryLoop> loops, double tol)
        {
            // The outer loops of one object each, its kind looked up once: a pick of 300 islands tries each against each.
            var rounds = new List<(CadBoundaryLoop Loop, DxfEntity Source, GeoPoint2 Low, GeoPoint2 High)>();

            foreach (CadBoundaryLoop loop in loops)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (loop.Depth == 0 && loop.Sources.Count == 1 && loop.Outline.Count > 0)
                {
                    double minX = double.MaxValue;
                    double minY = double.MaxValue;
                    double maxX = double.MinValue;
                    double maxY = double.MinValue;

                    foreach (GeoPoint2 p in loop.Outline)
                    {
                        minX = Math.Min(minX, p.X);
                        minY = Math.Min(minY, p.Y);
                        maxX = Math.Max(maxX, p.X);
                        maxY = Math.Max(maxY, p.Y);
                    }

                    // A chord of the outline may fall inside a circle's own side by its sag.
                    double margin = tol + 0.01 * Math.Max(maxX - minX, maxY - minY);
                    rounds.Add(
                        (
                            loop,
                            document.FindEntity(loop.Sources[0]),
                            new GeoPoint2(minX - margin, minY - margin),
                            new GeoPoint2(maxX + margin, maxY + margin)
                        )
                    );
                }
            }

            foreach (CadBoundaryLoop island in loops)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (
                    island.Depth > 1
                    || !island.Selected
                    || island.IsTextbox
                    || island.IsOpen
                    || island.Sources.Count != 1
                )
                {
                    continue;
                }

                DxfEntity own = document.FindEntity(island.Sources[0]);

                if (
                    !(own is DxfEllipse || own is DxfSpline)
                    && !((own is DxfCircle || own is DxfPolyline) && island.Vertices.Count >= 2)
                )
                {
                    continue;
                }

                // A circle starts at 0 degrees, the second corner of its loop.
                GeoPoint2 first =
                    own is DxfCircle ? island.Vertices[1]
                    : own is DxfPolyline ? island.Vertices[0]
                    : Start((DxfCurve)own);

                foreach ((CadBoundaryLoop round, DxfEntity source, GeoPoint2 low, GeoPoint2 high) in rounds)
                {
                    bool external;

                    // An outer loop is asked only of a larger one, and no island of a loop its first point is outside the box of.
                    if (
                        round == island
                        || (island.Depth == 0 && round.Area <= island.Area)
                        || first.X < low.X
                        || first.X > high.X
                        || first.Y < low.Y
                        || first.Y > high.Y
                    )
                    {
                        continue;
                    }

                    if (source is DxfCircle && round.Vertices.Count >= 2)
                    {
                        double radius = round.Vertices[0].DistanceTo(round.Vertices[1]) / 2.0;
                        GeoPoint2 centre = round.Vertices[0] + (round.Vertices[1] - round.Vertices[0]) / 2.0;
                        double from = first.DistanceTo(centre);
                        external =
                            Math.Abs(from - radius) <= tol
                                ? !(own is DxfSpline)
                                : from < radius && Math.Abs(first.Y - centre.Y) <= tol;

                        // An outer loop counts where part of it lies inside this one.
                        if (island.Depth == 0)
                        {
                            external = external && island.Outline.Any(p => p.DistanceTo(centre) < radius - tol);
                        }
                    }
                    else
                    {
                        external = OnOutline(round.Outline, first, tol)
                            ? !(own is DxfSpline)
                            : source is DxfEllipse ellipse
                                && ellipse.MajorAxis.X > 0.0
                                && Math.Abs(ellipse.MajorAxis.Y) <= tol
                                && Math.Abs(first.Y - Start(ellipse).Y) <= tol
                                && Inside(round.Outline, first);

                        if (island.Depth == 0)
                        {
                            external =
                                external
                                && island.Outline.Any(p =>
                                    Inside(round.Outline, p) && !OnOutline(round.Outline, p, tol)
                                );
                        }
                    }

                    if (external)
                    {
                        island.Flags = DxfHatchLoopTypes.External | DxfHatchLoopTypes.Outermost;
                        break;
                    }
                }
            }

            GeoPoint2 Start(DxfCurve curve) => new GeoPoint2(curve.StartPoint.X, curve.StartPoint.Y);
        }

        private static bool OnOutline(IReadOnlyList<GeoPoint2> outline, GeoPoint2 point, double tol)
        {
            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            {
                GeoPoint2 a = outline[j];
                GeoVector2 along = outline[i] - a;
                double length2 = along.X * along.X + along.Y * along.Y;
                GeoVector2 to = point - a;
                double t =
                    length2 <= 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, (to.X * along.X + to.Y * along.Y) / length2));

                if ((to - along * t).Length <= tol)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The loops a hatch of an island style keeps: all for Normal, the outer and the islands just inside it for Outer, the outer alone for Ignore.</summary>
        /// <param name="loops">The loops, by depth.</param>
        /// <param name="style">The style.</param>
        /// <returns>The loops kept.</returns>
        public static IReadOnlyList<CadBoundaryLoop> Kept(IEnumerable<CadBoundaryLoop> loops, DxfHatchStyle style)
        {
            int deepest =
                style == DxfHatchStyle.Ignore ? 0
                : style == DxfHatchStyle.Outer ? 1
                : int.MaxValue;
            return (loops ?? Enumerable.Empty<CadBoundaryLoop>()).Where(l => l.Depth <= deepest).ToList().AsReadOnly();
        }

        /// <summary>Whether a point lies inside a closed run of points, by the even-odd rule.</summary>
        internal static bool Inside(IReadOnlyList<GeoPoint2> outline, GeoPoint2 point)
        {
            bool inside = false;

            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            {
                GeoPoint2 a = outline[i];
                GeoPoint2 b = outline[j];

                if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>Assigns nesting depth to each loop: <paramref name="baseDepth"/> plus how many larger loops contain it.</summary>
        private static void AssignDepths(List<CadBoundaryLoop> loops, int baseDepth, double tol)
        {
            int count = loops.Count;

            if (count == 0)
            {
                return;
            }

            if (count == 1)
            {
                loops[0].Depth = baseDepth;
                return;
            }

            var indices = new List<OutlineIndex>(count);

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                indices.Add(new OutlineIndex(loops[i].Outline));
            }

            AssignDepths(loops, indices, baseDepth, tol, new List<long>(64), new List<int>(64));
        }

        private static void AssignDepths(
            List<CadBoundaryLoop> loops,
            List<OutlineIndex> indices,
            int baseDepth,
            double tol,
            List<long> pairStack,
            List<int> nodeStack
        )
        {
            int count = loops.Count;

            if (count == 0)
            {
                return;
            }

            if (count == 1)
            {
                loops[0].Depth = baseDepth;
                return;
            }

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                int depth = baseDepth;
                double area = loops[i].Area;
                OutlineIndex inner = indices[i];

                for (int o = 0; o < count; o++)
                {
                    if (o != i && loops[o].Area > area && ContainsOutline(indices[o], inner, tol, pairStack, nodeStack))
                    {
                        depth++;
                    }
                }

                loops[i].Depth = depth;
            }
        }

        /// <summary>Compact AABB hierarchy over a closed outline's edges for fast containment, crossing and distance queries.</summary>
        private sealed class OutlineIndex
        {
            private readonly struct Node
            {
                public readonly double MinX;
                public readonly double MinY;
                public readonly double MaxX;
                public readonly double MaxY;
                public readonly int Left; // >= 0: left child index; < 0: leaf edge index (~Left)
                public readonly int Right;

                public Node(double minX, double minY, double maxX, double maxY, int left, int right)
                {
                    MinX = minX;
                    MinY = minY;
                    MaxX = maxX;
                    MaxY = maxY;
                    Left = left;
                    Right = right;
                }
            }

            private readonly Node[] _nodes;
            private int _next;

            public IReadOnlyList<GeoPoint2> Points { get; }

            public int Count => Points.Count;

            public OutlineIndex(IReadOnlyList<GeoPoint2> points)
            {
                Points = points;
                int n = points.Count;

                if (n == 0)
                {
                    _nodes = Array.Empty<Node>();
                    return;
                }

                _nodes = new Node[2 * n - 1];
                _next = 0;
                Build(0, n - 1);
            }

            private int Build(int lo, int hi)
            {
                int id = _next++;

                if (lo == hi)
                {
                    GeoPoint2 a = Points[lo];
                    GeoPoint2 b = Points[lo + 1 == Points.Count ? 0 : lo + 1];
                    _nodes[id] = new Node(
                        Math.Min(a.X, b.X),
                        Math.Min(a.Y, b.Y),
                        Math.Max(a.X, b.X),
                        Math.Max(a.Y, b.Y),
                        ~lo,
                        0
                    );
                    return id;
                }

                int mid = lo + ((hi - lo) >> 1);
                int left = Build(lo, mid);
                int right = Build(mid + 1, hi);
                Node ln = _nodes[left];
                Node rn = _nodes[right];
                _nodes[id] = new Node(
                    Math.Min(ln.MinX, rn.MinX),
                    Math.Min(ln.MinY, rn.MinY),
                    Math.Max(ln.MaxX, rn.MaxX),
                    Math.Max(ln.MaxY, rn.MaxY),
                    left,
                    right
                );
                return id;
            }

            public bool BoxContains(OutlineIndex inner, double tol)
            {
                if (_nodes.Length == 0 || inner._nodes.Length == 0)
                {
                    return false;
                }

                Node o = _nodes[0];
                Node i = inner._nodes[0];
                return i.MinX >= o.MinX - tol
                    && i.MaxX <= o.MaxX + tol
                    && i.MinY >= o.MinY - tol
                    && i.MaxY <= o.MaxY + tol;
            }

            public bool Inside(GeoPoint2 point, List<int> stack)
            {
                if (_nodes.Length == 0)
                {
                    return false;
                }

                bool inside = false;
                stack.Clear();
                stack.Add(0);
                int n = Points.Count;

                while (stack.Count > 0)
                {
                    int idx = stack[stack.Count - 1];
                    stack.RemoveAt(stack.Count - 1);
                    Node node = _nodes[idx];

                    if (node.MaxY <= point.Y || node.MinY > point.Y || node.MaxX <= point.X)
                    {
                        continue;
                    }

                    if (node.Left < 0)
                    {
                        int e = ~node.Left;
                        GeoPoint2 a = Points[e];
                        GeoPoint2 b = Points[e + 1 == n ? 0 : e + 1];

                        if (
                            (a.Y > point.Y) != (b.Y > point.Y)
                            && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X
                        )
                        {
                            inside = !inside;
                        }
                    }
                    else
                    {
                        stack.Add(node.Left);
                        stack.Add(node.Right);
                    }
                }

                return inside;
            }

            public bool OnOutline(GeoPoint2 point, double tol, List<int> stack)
            {
                if (_nodes.Length == 0)
                {
                    return false;
                }

                double tolSq = tol * tol;
                stack.Clear();
                stack.Add(0);
                int n = Points.Count;

                while (stack.Count > 0)
                {
                    int idx = stack[stack.Count - 1];
                    stack.RemoveAt(stack.Count - 1);
                    Node node = _nodes[idx];

                    if (
                        point.X < node.MinX - tol
                        || point.X > node.MaxX + tol
                        || point.Y < node.MinY - tol
                        || point.Y > node.MaxY + tol
                    )
                    {
                        continue;
                    }

                    if (node.Left < 0)
                    {
                        int e = ~node.Left;
                        GeoPoint2 a = Points[e];
                        GeoPoint2 b = Points[e + 1 == n ? 0 : e + 1];

                        if (PointToSegmentDistSq(point, a, b) <= tolSq)
                        {
                            return true;
                        }
                    }
                    else
                    {
                        stack.Add(node.Left);
                        stack.Add(node.Right);
                    }
                }

                return false;
            }

            /// <summary>
            /// Dual-BVH edge comparison: returns false immediately if any edge of <paramref name="inner"/> properly crosses
            /// an edge of this outline; otherwise returns true and sets <paramref name="touched"/> if any edge pair comes
            /// within <paramref name="tol"/>.
            /// </summary>
            public bool CompareEdges(OutlineIndex inner, double tol, List<long> pairStack, out bool touched)
            {
                touched = false;

                if (_nodes.Length == 0 || inner._nodes.Length == 0)
                {
                    return true;
                }

                double tolSq = tol * tol;
                Node[] oNodes = _nodes;
                Node[] iNodes = inner._nodes;
                IReadOnlyList<GeoPoint2> oPts = Points;
                IReadOnlyList<GeoPoint2> iPts = inner.Points;
                int oN = oPts.Count;
                int iN = iPts.Count;

                pairStack.Clear();
                pairStack.Add(0L);

                while (pairStack.Count > 0)
                {
                    long packed = pairStack[pairStack.Count - 1];
                    pairStack.RemoveAt(pairStack.Count - 1);
                    int oi = (int)(packed >> 32);
                    int ii = (int)(uint)packed;
                    Node on = oNodes[oi];
                    Node inn = iNodes[ii];

                    if (
                        on.MaxX < inn.MinX - tol
                        || inn.MaxX < on.MinX - tol
                        || on.MaxY < inn.MinY - tol
                        || inn.MaxY < on.MinY - tol
                    )
                    {
                        continue;
                    }

                    bool oLeaf = on.Left < 0;
                    bool iLeaf = inn.Left < 0;

                    if (oLeaf && iLeaf)
                    {
                        int oe = ~on.Left;
                        int ie = ~inn.Left;
                        GeoPoint2 c = oPts[oe];
                        GeoPoint2 d = oPts[oe + 1 == oN ? 0 : oe + 1];
                        GeoPoint2 a = iPts[ie];
                        GeoPoint2 b = iPts[ie + 1 == iN ? 0 : ie + 1];

                        if (SegmentsProperlyCross(a, b, c, d, tol))
                        {
                            return false;
                        }

                        if (!touched && SegmentsTouchWithin(a, b, c, d, tolSq))
                        {
                            touched = true;
                        }

                        continue;
                    }

                    bool splitInner =
                        oLeaf
                        || (
                            !iLeaf
                            && (inn.MaxX - inn.MinX + inn.MaxY - inn.MinY) > (on.MaxX - on.MinX + on.MaxY - on.MinY)
                        );

                    if (splitInner)
                    {
                        long hi = (long)oi << 32;
                        pairStack.Add(hi | (uint)inn.Left);
                        pairStack.Add(hi | (uint)inn.Right);
                    }
                    else
                    {
                        uint lo = (uint)ii;
                        pairStack.Add(((long)on.Left << 32) | lo);
                        pairStack.Add(((long)on.Right << 32) | lo);
                    }
                }

                return true;
            }
        }

        /// <summary>Whether an inner closed outline lies inside an outer one, robust to touching vertices, shared edges and partial overlap.</summary>
        private static bool ContainsOutline(
            OutlineIndex outer,
            OutlineIndex inner,
            double tol,
            List<long> pairStack,
            List<int> nodeStack
        )
        {
            if (inner.Count == 0 || outer.Count < 3 || !outer.BoxContains(inner, tol))
            {
                return false;
            }

            if (!outer.CompareEdges(inner, tol, pairStack, out bool touched))
            {
                return false;
            }

            if (!touched)
            {
                // By the Jordan Curve Theorem, inner neither touches nor crosses outer's boundary,
                // so a single point-in-polygon check decides containment for the entire loop.
                return outer.Inside(inner.Points[0], nodeStack);
            }

            // Edges touch within tol without proper crossing: verify every vertex and edge midpoint
            // strictly away from outer's boundary lies inside outer.
            IReadOnlyList<GeoPoint2> pts = inner.Points;
            int n = pts.Count;
            bool anyStrictlyInside = false;

            for (int i = 0; i < n; i++)
            {
                GeoPoint2 a = pts[i];

                if (!outer.OnOutline(a, tol, nodeStack))
                {
                    if (!outer.Inside(a, nodeStack))
                    {
                        return false;
                    }

                    anyStrictlyInside = true;
                }

                GeoPoint2 b = pts[i + 1 == n ? 0 : i + 1];
                var mid = new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);

                if (!outer.OnOutline(mid, tol, nodeStack))
                {
                    if (!outer.Inside(mid, nodeStack))
                    {
                        return false;
                    }

                    anyStrictlyInside = true;
                }
            }

            if (anyStrictlyInside)
            {
                return true;
            }

            // All vertices and edge midpoints lie on outer's boundary (e.g. inscribed polygon): probe average of vertices.
            double sx = 0.0;
            double sy = 0.0;

            for (int i = 0; i < n; i++)
            {
                sx += pts[i].X;
                sy += pts[i].Y;
            }

            return outer.Inside(new GeoPoint2(sx / n, sy / n), nodeStack);
        }

        private static double PointToSegmentDistSq(GeoPoint2 point, GeoPoint2 a, GeoPoint2 b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;
            double t =
                lenSq == 0.0
                    ? 0.0
                    : Math.Max(0.0, Math.Min(1.0, ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lenSq));
            double px = a.X + dx * t - point.X;
            double py = a.Y + dy * t - point.Y;
            return px * px + py * py;
        }

        private static bool SegmentsTouchWithin(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c, GeoPoint2 d, double tolSq)
        {
            if (
                PointToSegmentDistSq(a, c, d) <= tolSq
                || PointToSegmentDistSq(b, c, d) <= tolSq
                || PointToSegmentDistSq(c, a, b) <= tolSq
                || PointToSegmentDistSq(d, a, b) <= tolSq
            )
            {
                return true;
            }

            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double o1 = abx * (c.Y - a.Y) - aby * (c.X - a.X);
            double o2 = abx * (d.Y - a.Y) - aby * (d.X - a.X);

            if (!((o1 > 0.0 && o2 < 0.0) || (o1 < 0.0 && o2 > 0.0)))
            {
                return false;
            }

            double cdx = d.X - c.X;
            double cdy = d.Y - c.Y;
            double o3 = cdx * (a.Y - c.Y) - cdy * (a.X - c.X);
            double o4 = cdx * (b.Y - c.Y) - cdy * (b.X - c.X);
            return (o3 > 0.0 && o4 < 0.0) || (o3 < 0.0 && o4 > 0.0);
        }

        private static bool SegmentsProperlyCross(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c, GeoPoint2 d, double tol)
        {
            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double lenAB = Math.Sqrt(abx * abx + aby * aby);

            if (lenAB <= tol)
            {
                return false;
            }

            double dc = (abx * (c.Y - a.Y) - aby * (c.X - a.X)) / lenAB;
            double dd = (abx * (d.Y - a.Y) - aby * (d.X - a.X)) / lenAB;

            if (!((dc > tol && dd < -tol) || (dc < -tol && dd > tol)))
            {
                return false;
            }

            double cdx = d.X - c.X;
            double cdy = d.Y - c.Y;
            double lenCD = Math.Sqrt(cdx * cdx + cdy * cdy);

            if (lenCD <= tol)
            {
                return false;
            }

            double da = (cdx * (a.Y - c.Y) - cdy * (a.X - c.X)) / lenCD;
            double db = (cdx * (b.Y - c.Y) - cdy * (b.X - c.X)) / lenCD;
            return (da > tol && db < -tol) || (da < -tol && db > tol);
        }

        /// <summary>The loop of a closed object selected; null for one that is not closed.</summary>
        private static CadBoundaryLoop LoopOf(
            DxfEntity entity,
            Tolerance tolerance,
            string sourceHandle = null,
            double climb = 0.0
        )
        {
            string handle = sourceHandle ?? entity?.Handle;

            switch (OnTheFloor(entity, tolerance, climb))
            {
                case DxfCircle circle:
                    GeoCircle2 c = circle.ToGeoCircle2(tolerance);
                    var start = new GeoPoint2(c.Center.X - c.Radius, c.Center.Y);
                    var end = new GeoPoint2(c.Center.X + c.Radius, c.Center.Y);
                    return Corners(new[] { start, end }, new[] { 1.0, 1.0 }, new[] { handle });
                case DxfPolyline polyline when polyline.Closed:
                    GeoPolygonArc2 loop = polyline.ToGeoPolygonArc2(tolerance);
                    return Corners(loop.Vertices, loop.Bulges, new[] { handle });
                case DxfPolyline polyline when IsClosedPolyline(polyline, tolerance):
                    return ClosedByEndpointsLoop(polyline, handle, tolerance);
                case DxfPolyline2d old when old.Closed:
                    GeoPolygonArc2 chain = old.ToGeoPolygonArc2(tolerance);
                    return Corners(chain.Vertices, chain.Bulges, new[] { handle });
                case DxfPolyline2d old:
                    GeoPolylineArc2 open = old.ToGeoPolylineArc2(tolerance);
                    return ClosedByEndpointsLoop(open.Vertices, open.Bulges, handle, tolerance);
                case DxfEllipse ellipse when ellipse.Closed:
                    GeoEllipse2 flat = ellipse.ToGeoEllipse2(tolerance);
                    var points = new GeoPoint2[EllipseOutline];

                    for (int i = 0; i < EllipseOutline; i++)
                    {
                        points[i] = flat.GetPointAtParameter((double)i / EllipseOutline);
                    }

                    return new CadBoundaryLoop(
                        Array.Empty<GeoPoint2>(),
                        Array.Empty<double>(),
                        ellipse.ToGeoEllipse3(),
                        points,
                        new[] { handle },
                        // The area as on 64 points, as a point picked in the ellipse has it.
                        Math.Abs(Signed(points.Where((_, i) => i % (EllipseOutline / CurvePoints) == 0).ToList(), null))
                    );
                case DxfSpline spline when spline.Closed:
                    GeoSpline2 curve = ReadSpline(spline, tolerance, climb, out GeoSpline3 curve3);
                    var through = new GeoPoint2[ChordsOf(curve.ControlPoints.Count, curve.Degree)];

                    for (int i = 0; i < through.Length; i++)
                    {
                        through[i] = curve.GetPointAtParameter((double)i / through.Length);
                    }

                    return new CadBoundaryLoop(
                        Array.Empty<GeoPoint2>(),
                        Array.Empty<double>(),
                        curve3,
                        through,
                        new[] { handle },
                        Math.Abs(Signed(through, null))
                    );
                default:
                    return null;
            }
        }

        /// <summary>Whether an unclosed polyline's first and last vertices meet within <paramref name="tolerance"/>.</summary>
        internal static bool IsClosedPolyline(DxfPolyline polyline, Tolerance tolerance) =>
            polyline.NumberOfVertices >= 3
            && polyline.GetPoint2dAt(0).DistanceTo(polyline.GetPoint2dAt(polyline.NumberOfVertices - 1))
                <= tolerance.EqualPoint;

        private static CadBoundaryLoop ClosedByEndpointsLoop(DxfPolyline polyline, string handle, Tolerance tolerance)
        {
            // Project through GetPoint3dAt onto XY (accepting elevated and tilted polylines as AutoCAD 2021 does),
            // and negate arc bulges when Normal points along -Z to match WCS X-axis reflection.
            double sign = polyline.Normal.Z < 0.0 ? -1.0 : 1.0;
            int total = polyline.NumberOfVertices;
            var pts = new GeoPoint2[total];
            var rawBulges = new double[total];

            for (int i = 0; i < total; i++)
            {
                GeoPoint3 p = polyline.GetPoint3dAt(i);
                pts[i] = new GeoPoint2(p.X, p.Y);
                rawBulges[i] = sign * polyline.GetBulgeAt(i);
            }

            return ClosedByEndpointsLoop(pts, rawBulges, handle, tolerance);
        }

        private static CadBoundaryLoop ClosedByEndpointsLoop(
            IReadOnlyList<GeoPoint2> pts,
            IReadOnlyList<double> rawBulges,
            string handle,
            Tolerance tolerance
        )
        {
            if (pts.Count < 3 || pts[0].DistanceTo(pts[pts.Count - 1]) > tolerance.EqualPoint)
            {
                return null;
            }

            int count = pts.Count - 1;
            var vertices = new GeoPoint2[count];
            var bulges = new double[count];

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                vertices[i] = pts[i];
                bulges[i] = rawBulges[i];
            }

            return Corners(vertices, bulges, new[] { handle });
        }

        /// <summary>An open curve selected via Select objects that may chain end-to-end into a closed loop (or stand alone as an open polyline).</summary>
        private sealed class OpenPiece
        {
            public OpenPiece(
                string handle,
                GeoPoint2[] points,
                double[] bulges,
                GeoSpline3 spline,
                CadEllipticArcEdge ellipticArc,
                bool isOpenPolyline
            )
            {
                Handle = handle;
                Points = points;
                Bulges = bulges;
                Spline = spline;
                EllipticArc = ellipticArc;
                IsOpenPolyline = isOpenPolyline;
            }

            public string Handle { get; }

            public GeoPoint2[] Points { get; }

            public double[] Bulges { get; }

            public GeoSpline3 Spline { get; }

            public CadEllipticArcEdge EllipticArc { get; }

            public bool IsOpenPolyline { get; }

            // The heights of the ends, nought but for objects selected (WithHeights); and whether a step may be joined over.
            public double StartZ { get; set; }

            public double EndZ { get; set; }

            public bool Chains { get; set; } = true;

            public GeoPoint2 Start => Points[0];

            public GeoPoint2 End => Points[Points.Length - 1];

            public OpenPiece Reversed() =>
                new OpenPiece(
                    Handle,
                    Enumerable.Reverse(Points).ToArray(),
                    Enumerable.Reverse(Bulges).Select(b => -b).ToArray(),
                    Spline?.Reverse(),
                    EllipticArc?.Reversed(),
                    IsOpenPolyline
                )
                {
                    StartZ = EndZ,
                    EndZ = StartZ,
                    Chains = Chains,
                };
        }

        private static OpenPiece OpenPieceOf(
            DxfEntity entity,
            Tolerance tolerance,
            string sourceHandle = null,
            double climb = 0.0
        )
        {
            string handle = sourceHandle ?? entity?.Handle;

            switch (OnTheFloor(entity, tolerance, climb))
            {
                case DxfLine line:
                    GeoLine2 l = line.ToGeoLine2(tolerance);
                    if (l.StartPoint.DistanceTo(l.EndPoint) <= tolerance.EqualPoint)
                    {
                        return null;
                    }

                    return new OpenPiece(handle, new[] { l.StartPoint, l.EndPoint }, new[] { 0.0 }, null, null, false);
                case DxfArc arc:
                    GeoArc2 a = arc.ToGeoArc2(tolerance);
                    if (Math.Abs(a.SweptAngle) > Math.PI)
                    {
                        double midAngle = a.StartAngle + a.SweptAngle / 2.0;
                        var mid = new GeoPoint2(
                            a.Center.X + a.Radius * Math.Cos(midAngle),
                            a.Center.Y + a.Radius * Math.Sin(midAngle)
                        );
                        double halfBulge = Math.Tan(a.SweptAngle / 8.0);
                        return new OpenPiece(
                            handle,
                            new[] { a.StartPoint, mid, a.EndPoint },
                            new[] { halfBulge, halfBulge },
                            null,
                            null,
                            false
                        );
                    }

                    return new OpenPiece(
                        handle,
                        new[] { a.StartPoint, a.EndPoint },
                        new[] { Math.Tan(a.SweptAngle / 4.0) },
                        null,
                        null,
                        false
                    );
                case DxfPolyline pl when !pl.Closed && pl.NumberOfVertices >= 2:
                    double sign = pl.Normal.Z < 0.0 ? -1.0 : 1.0;
                    int n = pl.NumberOfVertices;
                    var pts = new GeoPoint2[n];
                    var bulges = new double[n - 1];

                    for (int i = 0; i < n; i++)
                    {
                        GeoPoint3 p = pl.GetPoint3dAt(i);
                        pts[i] = new GeoPoint2(p.X, p.Y);
                        if (i < n - 1)
                        {
                            bulges[i] = sign * pl.GetBulgeAt(i);
                        }
                    }

                    return new OpenPiece(handle, pts, bulges, null, null, true);
                case DxfPolyline2d old when !old.Closed:
                    GeoPolylineArc2 chain = old.ToGeoPolylineArc2(tolerance);
                    if (chain.Vertices.Count < 2)
                    {
                        return null;
                    }

                    return new OpenPiece(
                        handle,
                        chain.Vertices.ToArray(),
                        chain.Bulges.Take(chain.Vertices.Count - 1).ToArray(),
                        null,
                        null,
                        true
                    );
                case DxfEllipse ellipse when !ellipse.Closed:
                    if (
                        !TryFlatEllipse(
                            ellipse,
                            out GeoEllipse3 flatEll,
                            out double pStart,
                            out double pEnd,
                            out bool ccw
                        )
                    )
                    {
                        return null;
                    }

                    var ellArc = new CadEllipticArcEdge(flatEll, pStart, pEnd, ccw);
                    GeoPoint3 ellStart = ellArc.StartPoint;
                    GeoPoint3 ellEnd = ellArc.EndPoint;
                    return new OpenPiece(
                        handle,
                        new[] { new GeoPoint2(ellStart.X, ellStart.Y), new GeoPoint2(ellEnd.X, ellEnd.Y) },
                        new[] { 0.0 },
                        null,
                        ellArc,
                        false
                    );
                case DxfSpline spline when !spline.Closed:
                    GeoSpline3 openSpline = spline.ToGeoSpline3();
                    GeoSpline3 flatSpline =
                        Math.Abs(openSpline.StartPoint.Z) > tolerance.EqualPoint
                            ? openSpline.Translate(new GeoVector3(0.0, 0.0, -openSpline.StartPoint.Z))
                            : openSpline;

                    if (flatSpline.ControlPoints.Any(p => Math.Abs(p.Z) > tolerance.EqualPoint))
                    {
                        if (climb <= 0.0 && !IsProjected(openSpline.ControlPoints, tolerance.EqualPoint))
                        {
                            return null;
                        }

                        PlanOf(openSpline, out flatSpline);
                    }

                    return new OpenPiece(
                        handle,
                        new[]
                        {
                            new GeoPoint2(flatSpline.StartPoint.X, flatSpline.StartPoint.Y),
                            new GeoPoint2(flatSpline.EndPoint.X, flatSpline.EndPoint.Y),
                        },
                        new[] { 0.0 },
                        flatSpline,
                        null,
                        false
                    );
                default:
                    return null;
            }
        }

        /// <summary>
        /// Clusters curve endpoints within <paramref name="tolerance"/> using a spatial hash grid (falling back to linear scan
        /// when coordinates would overflow 64-bit grid indices). Shared by <see cref="ChainClosedLoops"/> and
        /// <see cref="PlanarFaceLoops"/>.
        /// </summary>
        private static int ClusterEndpoints(
            IReadOnlyList<GeoPoint3> starts,
            IReadOnlyList<GeoPoint3> ends,
            double tolerance,
            out int[] startNode,
            out int[] endNode
        )
        {
            int count = starts.Count;
            double cell = Math.Max(tolerance, 1E-9);
            const double MaxCells = 1E15;

            bool FitsGrid(GeoPoint3 anchor)
            {
                for (int i = 0; i < count; i++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    GeoPoint3 a = starts[i];
                    GeoPoint3 b = ends[i];

                    if (
                        Math.Abs((a.X - anchor.X) / cell) > MaxCells
                        || Math.Abs((a.Y - anchor.Y) / cell) > MaxCells
                        || Math.Abs((a.Z - anchor.Z) / cell) > MaxCells
                        || Math.Abs((b.X - anchor.X) / cell) > MaxCells
                        || Math.Abs((b.Y - anchor.Y) / cell) > MaxCells
                        || Math.Abs((b.Z - anchor.Z) / cell) > MaxCells
                    )
                    {
                        return false;
                    }
                }

                return true;
            }

            // Anchor cells at the world origin for ordinary drawings; shift only when coordinates would overflow long.
            GeoPoint3 origin = GeoPoint3.Origin;
            bool useGrid = FitsGrid(origin);

            if (!useGrid)
            {
                origin = starts[0];
                useGrid = FitsGrid(origin);
            }

            var grid = useGrid ? new Dictionary<(long, long, long), List<int>>(count + 1) : null;
            var points = new List<GeoPoint3>(count + 1);

            int MergeNode(GeoPoint3 p)
            {
                if (!useGrid)
                {
                    for (int n = 0; n < points.Count; n++)
                    {
                        if (points[n].DistanceTo(p) <= tolerance)
                        {
                            return n;
                        }
                    }

                    int added = points.Count;
                    points.Add(p);
                    return added;
                }

                long cx = (long)Math.Floor((p.X - origin.X) / cell);
                long cy = (long)Math.Floor((p.Y - origin.Y) / cell);
                long cz = (long)Math.Floor((p.Z - origin.Z) / cell);

                for (long x = cx - 1; x <= cx + 1; x++)
                {
                    for (long y = cy - 1; y <= cy + 1; y++)
                    {
                        for (long z = cz - 1; z <= cz + 1; z++)
                        {
                            if (grid.TryGetValue((x, y, z), out List<int> near))
                            {
                                for (int k = 0; k < near.Count; k++)
                                {
                                    int n = near[k];

                                    if (points[n].DistanceTo(p) <= tolerance)
                                    {
                                        return n;
                                    }
                                }
                            }
                        }
                    }
                }

                int made = points.Count;
                points.Add(p);

                if (!grid.TryGetValue((cx, cy, cz), out List<int> own))
                {
                    own = new List<int>(2);
                    grid.Add((cx, cy, cz), own);
                }

                own.Add(made);
                return made;
            }

            startNode = new int[count];
            endNode = new int[count];

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                startNode[i] = MergeNode(starts[i]);
                endNode[i] = MergeNode(ends[i]);
            }

            return points.Count;
        }

        /// <summary>
        /// Iteratively prunes degree-1 loose ends and their incident edges in O(V + E). Shared by
        /// <see cref="ChainClosedLoops"/> and <see cref="PlanarFaceLoops"/>.
        /// </summary>
        private static void PruneLooseEnds(
            int count,
            int nodeCount,
            int[] startNode,
            int[] endNode,
            out bool[] active,
            out List<int>[] adj
        )
        {
            var degree = new int[nodeCount];
            active = new bool[count];
            adj = new List<int>[nodeCount];

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                active[i] = true;
                int a = startNode[i];
                int b = endNode[i];
                degree[a]++;
                degree[b]++;
                (adj[a] ?? (adj[a] = new List<int>(2))).Add(i);

                if (b != a)
                {
                    (adj[b] ?? (adj[b] = new List<int>(2))).Add(i);
                }
            }

            var loose = new Queue<int>();

            for (int v = 0; v < nodeCount; v++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (degree[v] == 1)
                {
                    loose.Enqueue(v);
                }
            }

            while (loose.Count > 0)
            {
                int v = loose.Dequeue();
                List<int> incident = adj[v];

                if (incident == null)
                {
                    continue;
                }

                for (int k = 0; k < incident.Count; k++)
                {
                    int p = incident[k];

                    if (!active[p])
                    {
                        continue;
                    }

                    active[p] = false;
                    int a = startNode[p];
                    int b = endNode[p];
                    degree[a]--;
                    degree[b]--;
                    int other = a == v ? b : a;

                    if (degree[other] == 1)
                    {
                        loose.Enqueue(other);
                    }
                }
            }
        }

        /// <summary>
        /// Extracts all simple planar face cycles (each bounded face and any simple outer boundary cycle, deduplicated by
        /// undirected edge set) from coplanar open curves after pruning degree-1 dangling tails, matching AutoCAD 2021's
        /// REGION loop extraction on shared-edge grids and corner-dangling tails.
        /// </summary>
        internal static List<List<(int Index, bool Reversed)>> PlanarFaceLoops(
            IReadOnlyList<GeoPoint3> starts,
            IReadOnlyList<GeoPoint3> ends,
            Func<int, bool, double> outgoingAngle,
            Func<int, bool, double> signedCurvature,
            Func<int, bool, double> stepAngle,
            Tolerance tolerance
        )
        {
            var loops = new List<List<(int Index, bool Reversed)>>();
            int count = starts.Count;

            if (count == 0)
            {
                return loops;
            }

            int nodeCount = ClusterEndpoints(
                starts,
                ends,
                tolerance.EqualPoint,
                out int[] startNode,
                out int[] endNode
            );
            PruneLooseEnds(count, nodeCount, startNode, endNode, out bool[] active, out _);

            // An open curve whose own endpoints meet forms a single-curve loop directly.
            for (int e = 0; e < count; e++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (active[e] && startNode[e] == endNode[e])
                {
                    loops.Add(new List<(int Index, bool Reversed)> { (e, false) });
                    active[e] = false;
                }
            }

            static double WrapSigned(double delta)
            {
                while (delta <= -Math.PI)
                {
                    delta += 2.0 * Math.PI;
                }

                while (delta > Math.PI)
                {
                    delta -= 2.0 * Math.PI;
                }

                return delta;
            }

            static double Sanitize(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0.0 : value;

            double angTol = Math.Max(tolerance.EqualVector, 1E-9);
            double curvTol = Math.Max(tolerance.EqualVector * 1E-4, 1E-9);
            int halfCount = count * 2;
            var outgoing = new List<int>[nodeCount];
            var angles = new double[halfCount];
            var curvatures = new double[halfCount];
            var steps = new double[halfCount];

            for (int e = 0; e < count; e++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (!active[e])
                {
                    continue;
                }

                int fwd = e * 2;
                int rev = fwd + 1;
                angles[fwd] = WrapSigned(Sanitize(outgoingAngle(e, false)));
                curvatures[fwd] = Sanitize(signedCurvature(e, false));
                steps[fwd] = WrapSigned(Sanitize(stepAngle(e, false)));
                angles[rev] = WrapSigned(Sanitize(outgoingAngle(e, true)));
                curvatures[rev] = Sanitize(signedCurvature(e, true));
                steps[rev] = WrapSigned(Sanitize(stepAngle(e, true)));
                (outgoing[startNode[e]] ?? (outgoing[startNode[e]] = new List<int>(4))).Add(fwd);
                (outgoing[endNode[e]] ?? (outgoing[endNode[e]] = new List<int>(4))).Add(rev);
            }

            var rank = new int[halfCount];

            for (int v = 0; v < nodeCount; v++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                List<int> list = outgoing[v];

                if (list == null)
                {
                    continue;
                }

                list.Sort(
                    (a, b) =>
                    {
                        int cmp = angles[a].CompareTo(angles[b]);
                        return cmp != 0 ? cmp : a.CompareTo(b);
                    }
                );

                // Group outgoing half-edges whose tangent angles agree within angTol (including across the +-pi wrap),
                // then order each tangent group by signed curvature first and fall back to each edge's own relative
                // step angle only when curvatures agree within curvTol.
                if (list.Count > 1)
                {
                    var groups = new List<List<int>>();

                    for (int k = 0; k < list.Count; k++)
                    {
                        int h = list[k];

                        if (groups.Count > 0 && angles[h] - angles[groups[groups.Count - 1][0]] <= angTol)
                        {
                            groups[groups.Count - 1].Add(h);
                        }
                        else
                        {
                            groups.Add(new List<int> { h });
                        }
                    }

                    if (
                        groups.Count > 1
                        && Math.Abs(WrapSigned(angles[groups[0][0]] - angles[groups[groups.Count - 1][0]])) <= angTol
                    )
                    {
                        groups[groups.Count - 1].AddRange(groups[0]);
                        groups.RemoveAt(0);
                    }

                    list.Clear();

                    foreach (List<int> group in groups)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        if (group.Count == 1)
                        {
                            list.Add(group[0]);
                            continue;
                        }

                        group.Sort(
                            (a, b) =>
                            {
                                int cmp = curvatures[a].CompareTo(curvatures[b]);
                                return cmp != 0 ? cmp : a.CompareTo(b);
                            }
                        );

                        var subGroups = new List<List<int>>();

                        for (int k = 0; k < group.Count; k++)
                        {
                            int h = group[k];

                            if (subGroups.Count > 0)
                            {
                                double anchor = curvatures[subGroups[subGroups.Count - 1][0]];
                                double scale = Math.Max(1.0, Math.Max(Math.Abs(anchor), Math.Abs(curvatures[h])));

                                if (curvatures[h] - anchor <= curvTol * scale)
                                {
                                    subGroups[subGroups.Count - 1].Add(h);
                                    continue;
                                }
                            }

                            subGroups.Add(new List<int> { h });
                        }

                        foreach (List<int> subGroup in subGroups)
                        {
                            CadProgressMeter.Current?.ThrowIfCancelled();
                            if (subGroup.Count > 1)
                            {
                                subGroup.Sort(
                                    (a, b) =>
                                    {
                                        int cmp = WrapSigned(steps[a] - angles[a])
                                            .CompareTo(WrapSigned(steps[b] - angles[b]));
                                        return cmp != 0 ? cmp : a.CompareTo(b);
                                    }
                                );
                            }

                            list.AddRange(subGroup);
                        }
                    }
                }

                for (int k = 0; k < list.Count; k++)
                {
                    rank[list[k]] = k;
                }
            }

            int FromNode(int h) => (h & 1) == 0 ? startNode[h >> 1] : endNode[h >> 1];
            int ToNode(int h) => (h & 1) == 0 ? endNode[h >> 1] : startNode[h >> 1];

            var visited = new bool[halfCount];
            var seenEdgeSets = new HashSet<string>(StringComparer.Ordinal);
            var candidates = new List<(int MinEdge, string Key, List<(int Index, bool Reversed)> Chain)>();

            for (int start = 0; start < halfCount; start++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (!active[start >> 1] || visited[start])
                {
                    continue;
                }

                var walk = new List<int>();
                int cur = start;

                while (!visited[cur])
                {
                    visited[cur] = true;
                    walk.Add(cur);
                    int v = ToNode(cur);
                    List<int> outList = outgoing[v];

                    if (outList == null || outList.Count == 0)
                    {
                        cur = -1;
                        break;
                    }

                    int twin = cur ^ 1;
                    int nextPos = (rank[twin] - 1 + outList.Count) % outList.Count;
                    cur = outList[nextPos];
                }

                if (cur != start || walk.Count < 2)
                {
                    continue;
                }

                // Keep only simple cycles: every visited vertex and every undirected edge must be unique.
                var usedNodes = new HashSet<int>();
                var usedEdges = new List<int>(walk.Count);
                bool simple = true;

                for (int i = 0; i < walk.Count; i++)
                {
                    int h = walk[i];

                    if (!usedNodes.Add(FromNode(h)))
                    {
                        simple = false;
                        break;
                    }

                    usedEdges.Add(h >> 1);
                }

                if (!simple)
                {
                    continue;
                }

                usedEdges.Sort();

                for (int i = 1; i < usedEdges.Count; i++)
                {
                    if (usedEdges[i] == usedEdges[i - 1])
                    {
                        simple = false;
                        break;
                    }
                }

                if (!simple)
                {
                    continue;
                }

                string key = string.Join(",", usedEdges);

                if (!seenEdgeSets.Add(key))
                {
                    continue;
                }

                var chain = new List<(int Index, bool Reversed)>(walk.Count);

                for (int i = 0; i < walk.Count; i++)
                {
                    int h = walk[i];
                    chain.Add((h >> 1, (h & 1) != 0));
                }

                candidates.Add((usedEdges[0], key, chain));
            }

            candidates.Sort(
                (a, b) =>
                {
                    int cmp = a.MinEdge.CompareTo(b.MinEdge);

                    if (cmp != 0)
                    {
                        return cmp;
                    }

                    cmp = a.Chain.Count.CompareTo(b.Chain.Count);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.Key, b.Key);
                }
            );

            foreach ((_, _, List<(int Index, bool Reversed)> chain) in candidates)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                loops.Add(chain);
            }

            return loops;
        }

        /// <summary>
        /// Shared endpoint-clustering and closed-chain extractor used by <see cref="FromObjects"/> open-curve chaining
        /// (O(n) queue-based loose-end pruning followed by ordered closed-chain walks).
        /// </summary>
        internal static List<List<(int Index, bool Reversed)>> ChainClosedLoops(
            IReadOnlyList<GeoPoint3> starts,
            IReadOnlyList<GeoPoint3> ends,
            double tolerance
        )
        {
            var chains = new List<List<(int Index, bool Reversed)>>();
            int count = starts.Count;

            if (count == 0)
            {
                return chains;
            }

            int nodeCount = ClusterEndpoints(starts, ends, tolerance, out int[] startNode, out int[] endNode);
            PruneLooseEnds(count, nodeCount, startNode, endNode, out bool[] active, out List<int>[] adj);

            var consumed = new bool[count];
            var inChainStamp = new int[count];
            int stamp = 0;

            for (int first = 0; first < count; first++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (!active[first] || consumed[first])
                {
                    continue;
                }

                stamp++;
                var chain = new List<(int Index, bool Reversed)> { (first, false) };
                inChainStamp[first] = stamp;
                int targetNode = startNode[first];
                int curNode = endNode[first];
                bool closed = false;

                while (true)
                {
                    if (chain.Count > 1 && curNode == targetNode)
                    {
                        closed = true;
                        break;
                    }

                    List<int> incident = adj[curNode];
                    int next = -1;
                    bool reverse = false;

                    if (incident != null)
                    {
                        for (int k = 0; k < incident.Count; k++)
                        {
                            int j = incident[k];

                            if (!active[j] || consumed[j] || inChainStamp[j] == stamp)
                            {
                                continue;
                            }

                            if (startNode[j] == curNode)
                            {
                                next = j;
                                reverse = false;
                                break;
                            }

                            if (endNode[j] == curNode)
                            {
                                next = j;
                                reverse = true;
                                break;
                            }
                        }
                    }

                    if (next < 0)
                    {
                        break;
                    }

                    inChainStamp[next] = stamp;
                    chain.Add((next, reverse));
                    curNode = reverse ? startNode[next] : endNode[next];
                }

                if (!closed)
                {
                    continue;
                }

                foreach ((int idx, _) in chain)
                {
                    consumed[idx] = true;
                }

                chains.Add(chain);
            }

            return chains;
        }

        /// <summary>
        /// Chains open curves whose endpoints meet within <paramref name="tol"/> into closed loops via
        /// <see cref="ChainClosedLoops"/>; leftover standalone open polylines become
        /// <see cref="DxfHatchLoopTypes.NotClosed"/> loops (matching AutoCAD 2021 Select objects), and remaining
        /// unclosed curves increment <paramref name="passed"/>.
        /// </summary>
        private static void ChainOpenPieces(
            List<OpenPiece> pieces,
            Tolerance tolerance,
            double tol,
            List<CadBoundaryLoop> loops,
            ref int passed
        )
        {
            int count = pieces.Count;

            if (count == 0)
            {
                return;
            }

            var starts = new GeoPoint3[count];
            var ends = new GeoPoint3[count];

            bool[] met = JoinHeights(pieces, tol, starts, ends) ? MetInPlan(pieces, tol) : null;
            List<List<(int Index, bool Reversed)>> chains = ChainClosedLoops(starts, ends, tol);
            var consumed = new bool[count];

            foreach (List<(int Index, bool Reversed)> chainIndices in chains)
            {
                var ordered = new List<OpenPiece>(chainIndices.Count);

                foreach ((int idx, bool reversed) in chainIndices)
                {
                    ordered.Add(reversed ? pieces[idx].Reversed() : pieces[idx]);
                }

                CadBoundaryLoop made = LoopFromChain(ordered, tolerance);

                if (made != null)
                {
                    foreach ((int idx, _) in chainIndices)
                    {
                        consumed[idx] = true;
                    }

                    made.Selected = true;
                    loops.Add(made);
                }
            }

            // Leftover open polylines become NotClosed loops; other unclosed curves are rejected and counted.
            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (consumed[i])
                {
                    continue;
                }

                OpenPiece piece = pieces[i];

                // One that meets another only across a step in height closes nothing, as AutoCAD 2021 leaves them.
                if (
                    met?[i] != true
                    && piece.IsOpenPolyline
                    && (piece.Points.Length >= 3 || (piece.Points.Length == 2 && IsArcBulge(piece.Bulges[0])))
                )
                {
                    CadBoundaryLoop openLoop = OpenPolylineLoop(piece);

                    if (openLoop != null)
                    {
                        loops.Add(openLoop);
                        continue;
                    }
                }

                passed++;
            }
        }

        /// <summary>
        /// Converts open curve entities into hatch loop edges by reusing <see cref="OpenPieceOf"/>, keeping elliptic arcs
        /// as <see cref="CadEllipticArcEdge"/> (<c>72 = 3</c>) and projecting arcs and lines the same way as closed
        /// Select-objects loops.
        /// </summary>
        internal static List<object> OpenEdgesOf(
            IEnumerable<DxfEntity> entities,
            Tolerance tolerance,
            double elevation = 0.0
        )
        {
            var edges = new List<object>();

            foreach (DxfEntity entity in entities)
            {
                try
                {
                    OpenPiece piece = OpenPieceOf(entity, tolerance);

                    if (piece != null)
                    {
                        AppendPieceEdges(piece, edges, null, elevation, tolerance);
                    }
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { }
            }

            return edges;
        }

        private static void AppendPieceEdges(
            OpenPiece piece,
            List<object> edges,
            List<GeoPoint2> outline,
            double elevation,
            Tolerance tolerance
        )
        {
            var up = new GeoVector3(0.0, 0.0, 1.0);
            double zTol = tolerance.EqualPoint;

            if (piece.EllipticArc != null)
            {
                CadEllipticArcEdge ellArc = piece.EllipticArc;

                if (Math.Abs(elevation) > zTol)
                {
                    GeoEllipse3 ell = ellArc.Ellipse;
                    var shifted = new GeoEllipse3(
                        new GeoPoint3(ell.Center.X, ell.Center.Y, elevation),
                        ell.Normal,
                        ell.MajorAxis,
                        ell.MajorRadius,
                        ell.MinorRadius
                    );
                    ellArc = new CadEllipticArcEdge(shifted, ellArc.ParamFrom, ellArc.ParamTo, ellArc.Ccw);
                }

                edges.Add(ellArc);

                if (outline != null)
                {
                    double p0 = ellArc.Ccw ? ellArc.ParamFrom : ellArc.ParamTo;
                    double p1 = ellArc.Ccw ? ellArc.ParamTo : ellArc.ParamFrom;

                    for (int k = 0; k < EllipseOutline; k++)
                    {
                        double t = p0 + (p1 - p0) * k / EllipseOutline;
                        GeoPoint3 pt = ellArc.PointAtParam(t);
                        outline.Add(new GeoPoint2(pt.X, pt.Y));
                    }
                }
            }
            else if (piece.Spline != null)
            {
                GeoSpline3 sp =
                    Math.Abs(elevation) > zTol
                        ? piece.Spline.Translate(new GeoVector3(0.0, 0.0, elevation))
                        : piece.Spline;
                edges.Add(sp);

                if (outline != null)
                {
                    int chords = ChordsOf(piece.Spline.ControlPoints.Count, piece.Spline.Degree);

                    for (int k = 0; k < chords; k++)
                    {
                        GeoPoint3 pt = piece.Spline.GetPointAtParameter((double)k / chords);
                        outline.Add(new GeoPoint2(pt.X, pt.Y));
                    }
                }
            }
            else
            {
                for (int i = 0; i < piece.Bulges.Length; i++)
                {
                    GeoPoint2 a = piece.Points[i];
                    GeoPoint2 b = piece.Points[i + 1];
                    double bulge = piece.Bulges[i];
                    var from = new GeoPoint3(a.X, a.Y, elevation);
                    var to = new GeoPoint3(b.X, b.Y, elevation);
                    edges.Add(IsArcBulge(bulge) ? new GeoEdge3(from, to, bulge, up) : new GeoEdge3(from, to));

                    if (outline != null)
                    {
                        AddEdgeOutline(a, b, bulge, outline);
                    }
                }
            }
        }

        private static CadBoundaryLoop LoopFromChain(List<OpenPiece> chain, Tolerance tolerance)
        {
            var sources = new List<string>();

            foreach (OpenPiece piece in chain)
            {
                if (!sources.Contains(piece.Handle, StringComparer.OrdinalIgnoreCase))
                {
                    sources.Add(piece.Handle);
                }
            }

            bool hasCurve = chain.Any(p => p.Spline != null || p.EllipticArc != null);

            if (!hasCurve)
            {
                var vertices = new List<GeoPoint2>();
                var bulges = new List<double>();

                foreach (OpenPiece piece in chain)
                {
                    for (int i = 0; i < piece.Bulges.Length; i++)
                    {
                        vertices.Add(piece.Points[i]);
                        bulges.Add(piece.Bulges[i]);
                    }
                }

                if (vertices.Count < 2)
                {
                    return null;
                }

                return Corners(vertices, bulges, sources.AsReadOnly());
            }

            var edges = new List<object>();
            var outline = new List<GeoPoint2>();

            foreach (OpenPiece piece in chain)
            {
                AppendPieceEdges(piece, edges, outline, 0.0, tolerance);
            }

            return new CadBoundaryLoop(
                Array.Empty<GeoPoint2>(),
                Array.Empty<double>(),
                null,
                outline.AsReadOnly(),
                sources.AsReadOnly(),
                Math.Abs(Signed(outline, null))
            )
            {
                Edges = edges.AsReadOnly(),
            };
        }

        /// <summary>The loop of one open object of a selected block reference: its edges as they are, closing no area.</summary>
        private static CadBoundaryLoop OpenLoop(OpenPiece piece, Tolerance tolerance)
        {
            var edges = new List<object>();
            var outline = new List<GeoPoint2>();
            AppendPieceEdges(piece, edges, outline, 0.0, tolerance);

            if (piece.EllipticArc == null && piece.Spline == null)
            {
                outline.Add(piece.Points[piece.Points.Length - 1]);
            }

            // Of no area, so that it holds no loop, however its ends lie.
            return new CadBoundaryLoop(
                Array.Empty<GeoPoint2>(),
                Array.Empty<double>(),
                null,
                outline.AsReadOnly(),
                new[] { piece.Handle },
                0.0
            )
            {
                Edges = edges.AsReadOnly(),
                Selected = true,
                IsOpen = true,
            };
        }

        private static CadBoundaryLoop OpenPolylineLoop(OpenPiece piece)
        {
            var outline = new List<GeoPoint2>();

            for (int i = 0; i < piece.Bulges.Length; i++)
            {
                AddEdgeOutline(piece.Points[i], piece.Points[i + 1], piece.Bulges[i], outline);
            }

            outline.Add(piece.Points[piece.Points.Length - 1]);
            var closedBulges = new double[piece.Points.Length];
            Array.Copy(piece.Bulges, closedBulges, piece.Bulges.Length);

            return new CadBoundaryLoop(
                piece.Points,
                piece.Bulges,
                null,
                outline.AsReadOnly(),
                new[] { piece.Handle },
                Math.Abs(Signed(piece.Points, closedBulges))
            )
            {
                Selected = true,
                IsOpen = true,
            };
        }

        private static void AddEdgeOutline(GeoPoint2 a, GeoPoint2 b, double bulge, List<GeoPoint2> outline)
        {
            outline.Add(a);

            if (
                IsArcBulge(bulge)
                && Arc(a, b, bulge, out GeoPoint2 centre, out double radius, out double from, out double sweep)
            )
            {
                int baseSteps = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 32.0)));
                int factor = 1;

                while (factor < 8 && radius > 1E-6)
                {
                    double halfStep = Math.Abs(sweep) / (2.0 * baseSteps * factor);
                    double sagitta = radius * (1.0 - Math.Cos(halfStep));

                    if (sagitta <= 0.1)
                    {
                        break;
                    }

                    factor *= 2;
                }

                int steps = baseSteps * factor;

                for (int k = 1; k < steps; k++)
                {
                    double angle = from + sweep * k / steps;
                    outline.Add(
                        new GeoPoint2(centre.X + radius * Math.Cos(angle), centre.Y + radius * Math.Sin(angle))
                    );
                }
            }
        }

        /// <summary>Smallest bulge treated as a circular arc; smaller values behave as a straight segment.</summary>
        internal const double MinBulge = 1E-9;

        /// <summary>Whether a bulge is finite and large enough to define a circular arc.</summary>
        internal static bool IsArcBulge(double bulge) =>
            !double.IsNaN(bulge) && !double.IsInfinity(bulge) && Math.Abs(bulge) >= MinBulge;

        /// <summary>A loop of corners and bulges, its outline drawn through its arcs and its area worked out on them.</summary>
        internal static CadBoundaryLoop Corners(
            IReadOnlyList<GeoPoint2> vertices,
            IReadOnlyList<double> bulges,
            IReadOnlyList<string> sources
        )
        {
            var outline = new List<GeoPoint2>();

            for (int i = 0; i < vertices.Count; i++)
            {
                AddEdgeOutline(vertices[i], vertices[(i + 1) % vertices.Count], bulges[i], outline);
            }

            return new CadBoundaryLoop(
                vertices.ToList().AsReadOnly(),
                bulges.ToList().AsReadOnly(),
                null,
                outline.AsReadOnly(),
                sources,
                Math.Abs(Signed(vertices, bulges))
            );
        }

        /// <summary>The area a loop of corners closes, positive counter-clockwise, its arcs' segments added: bulges null for straight edges.</summary>
        internal static double Signed(IReadOnlyList<GeoPoint2> vertices, IReadOnlyList<double> bulges)
        {
            if (vertices.Count == 0)
            {
                return 0.0;
            }

            // Shift by vertices[0] so large world/geodetic coordinates do not cancel in the cross product.
            double ox = vertices[0].X;
            double oy = vertices[0].Y;
            double area = 0.0;

            for (int i = 0; i < vertices.Count; i++)
            {
                GeoPoint2 a = vertices[i];
                GeoPoint2 b = vertices[(i + 1) % vertices.Count];
                area += ((a.X - ox) * (b.Y - oy) - (b.X - ox) * (a.Y - oy)) / 2.0;

                if (
                    bulges != null
                    && IsArcBulge(bulges[i])
                    && Arc(a, b, bulges[i], out _, out double radius, out _, out double sweep)
                )
                {
                    area += radius * radius * (sweep - Math.Sin(sweep)) / 2.0;
                }
            }

            return area;
        }

        /// <summary>The circle of an edge of a bulge: its centre, radius, the angle it starts at and the angle it sweeps, positive counter-clockwise.</summary>
        internal static bool Arc(
            GeoPoint2 a,
            GeoPoint2 b,
            double bulge,
            out GeoPoint2 centre,
            out double radius,
            out double from,
            out double sweep
        )
        {
            sweep = 4.0 * Math.Atan(bulge);
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double chord = Math.Sqrt(dx * dx + dy * dy);
            centre = default;
            radius = 0.0;
            from = 0.0;

            if (chord == 0.0 || !IsArcBulge(bulge))
            {
                return false;
            }

            // The centre lies off the middle of the chord, to its left for a sweep counter-clockwise below half a turn.
            double off = chord / (2.0 * Math.Tan(sweep / 2.0));
            double r = Math.Abs(chord / (2.0 * Math.Sin(sweep / 2.0)));

            if (double.IsNaN(off) || double.IsInfinity(off) || double.IsNaN(r) || double.IsInfinity(r))
            {
                return false;
            }

            centre = new GeoPoint2((a.X + b.X) / 2.0 - dy / chord * off, (a.Y + b.Y) / 2.0 + dx / chord * off);
            radius = r;
            from = Math.Atan2(a.Y - centre.Y, a.X - centre.X);
            return true;
        }

        /// <summary>
        /// Builds the padded 4-line textbox loop for a <see cref="DxfDBText"/> or <see cref="DxfMText"/> (padding 0.25 *
        /// text height on all four sides in the text's local coordinate system, matching AutoCAD 2021 p1-boundaries and
        /// probe2). Reuses <see cref="Lisp.LispActiveX.TryMeasureTextLocalBox"/> (the same font measurement as
        /// AutoLISP <c>(textbox)</c>).
        /// </summary>
        internal static CadBoundaryLoop TextBoxLoop(
            CadDocument document,
            DxfEntity entity,
            string sourceHandle,
            Tolerance tolerance
        )
        {
            if (
                !Lisp.LispActiveX.TryMeasureTextLocalBox(
                    document,
                    entity,
                    out GeoAabb3 localBox,
                    out GeoPoint2 pivot,
                    out double angle,
                    out double height
                )
            )
            {
                return null;
            }

            double pad = 0.25 * height;
            double x0 = localBox.Min.X - pad - pivot.X;
            double y0 = localBox.Min.Y - pad - pivot.Y;
            double x1 = localBox.Max.X + pad - pivot.X;
            double y1 = localBox.Max.Y + pad - pivot.Y;

            if (x1 - x0 <= tolerance.EqualPoint || y1 - y0 <= tolerance.EqualPoint)
            {
                return null;
            }

            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            GeoPoint2 World(double lx, double ly) =>
                new GeoPoint2(pivot.X + lx * cos - ly * sin, pivot.Y + lx * sin + ly * cos);

            var c0 = World(x0, y0);
            var c1 = World(x1, y0);
            var c2 = World(x1, y1);
            var c3 = World(x0, y1);
            var outline = new[] { c0, c1, c2, c3 };
            var p0 = new GeoPoint3(c0.X, c0.Y, 0.0);
            var p1 = new GeoPoint3(c1.X, c1.Y, 0.0);
            var p2 = new GeoPoint3(c2.X, c2.Y, 0.0);
            var p3 = new GeoPoint3(c3.X, c3.Y, 0.0);
            var edges = new object[]
            {
                new GeoEdge3(p0, p1),
                new GeoEdge3(p1, p2),
                new GeoEdge3(p2, p3),
                new GeoEdge3(p3, p0),
            };

            return new CadBoundaryLoop(
                Array.Empty<GeoPoint2>(),
                Array.Empty<double>(),
                null,
                outline,
                new[] { sourceHandle },
                Math.Abs(Signed(outline, null))
            )
            {
                Edges = edges,
                IsTextbox = true,
            };
        }

        /// <summary>The objects a block reference shows, in the world, those of the blocks in it too.</summary>
        internal static List<DxfEntity> ObjectsOf(CadDocument document, DxfBlockReference insert)
        {
            var objects = new List<DxfEntity>();
            ExpandBlock(insert, HiddenLayers(document), 0, null, objects);
            return objects;
        }

        private static HashSet<string> HiddenLayers(CadDocument document) =>
            new HashSet<string>(
                document.Layers.Where(l => !l.IsOn || l.IsFrozen).Select(l => l.Name),
                StringComparer.OrdinalIgnoreCase
            );

        /// <summary>
        /// Expands a <see cref="DxfBlockReference"/> (including <see cref="DxfMInsertBlock"/>) recursively into placed world-space entities using <see cref="CadFlatten.ExpandInsertPieces"/>, skipping invisible/hidden/attribute-definition/hatch children.
        /// Given a <paramref name="cull"/>, an INSERT that is not a MINSERT is exploded without the entities of its block the cull leaves out, each level in its turn, so that they are neither copied nor moved.
        /// </summary>
        private static void ExpandBlock(
            DxfBlockReference insert,
            HashSet<string> hidden,
            int depth,
            CadBlockPath path,
            List<DxfEntity> into,
            PartCull cull = null,
            bool words = true
        )
        {
            // A block that holds an INSERT of itself, as a damaged file can, is expanded once: the INSERT that closes the loop adds nothing.
            DxfBlockTableRecord block = insert.BlockTableRecord;
            CadBlockPath within = null;

            if (depth >= 8 || (block != null && !CadBlockPath.TryEnter(path, block, out within)))
            {
                return;
            }

            IReadOnlyList<DxfEntity> exploded;

            try
            {
                exploded =
                    cull == null || insert is DxfMInsertBlock
                        ? CadFlatten.ExpandInsertPieces(insert)
                        : insert.ExplodeKeeping(cull.Keeps);
            }
            catch (Exception e)
                when (e is NotSupportedException || e is InvalidOperationException || e is ArgumentException)
            {
                return;
            }

            if (exploded == null)
            {
                return;
            }

            foreach (DxfEntity child in exploded)
            {
                if (LeftOut(child, hidden))
                {
                    continue;
                }

                // A dimension of a block is moved by its points alone, its picture left as the block has it: its words are
                // placed as the reference places the block. An array (MINSERT) places each cell apart from BlockTransform, so
                // the words of its dimensions are left out.
                if (child is DxfDimension dimension)
                {
                    if (!words)
                    {
                        continue;
                    }

                    foreach (
                        DxfEntity word in insert is DxfMInsertBlock ? Enumerable.Empty<DxfEntity>() : WordsOf(dimension)
                    )
                    {
                        var placed = (DxfEntity)word.Clone();
                        placed.TransformBy(insert.BlockTransform);
                        into.Add(placed);
                    }

                    continue;
                }

                if (child is DxfBlockReference nested)
                {
                    ExpandBlock(nested, hidden, depth + 1, within, into, cull, words);
                }
                else
                {
                    into.Add(child);
                }
            }
        }

        /// <summary>Whether an entity of a block is left out of the boundaries whatever it bounds: invisible, an attribute definition, a hatch, or on a layer that is off or frozen (the layer 0 is never taken as hidden).</summary>
        private static bool LeftOut(DxfEntity child, HashSet<string> hidden)
        {
            if (!child.Visible || child is DxfAttributeDefinition || child is DxfHatch)
            {
                return true;
            }

            string layer = child.Layer ?? "0";
            return hidden != null
                && !string.Equals(layer, "0", StringComparison.OrdinalIgnoreCase)
                && hidden.Contains(layer);
        }

        /// <summary>Whether a box placed reaches another within a tolerance: the test every object is taken into a search by. A placed box that is not a finite box (a placing that overflowed) reaches everything.</summary>
        private static bool Reaches(DisplayBox placed, DisplayBox box, double tol) =>
            !placed.IsFinite || placed.Inflate(tol).Intersects(box);

        /// <summary>
        /// Whether a placing keeps a plane plane: the images of the x and y axes of equal length and square, to 1E-9, as an INSERT
        /// turned, mirrored and scaled alike in its plane is placed. What a placing so made does to an entity of the block is
        /// what every class of entity holds: a dimension comes out a dimension, and no other shape is made of it.
        /// </summary>
        private static bool SimilarPlacing(double a, double b, double c, double d)
        {
            double xx = a * a + b * b;
            double yy = c * c + d * d;
            double larger = Math.Max(xx, yy);

            return xx > 0.0
                && yy > 0.0
                && !double.IsInfinity(larger)
                && Math.Abs(xx - yy) <= 1E-9 * larger
                && Math.Abs(a * c + b * d) <= 1E-9 * larger;
        }

        /// <summary>
        /// Whether an entity is of a class that no edge of a boundary is made of and that an INSERT placed alike along its axes
        /// holds as the class it is (the library places it by the reader in no case but when it cannot hold the placing): a
        /// leader of two vertices or more, a multileader, a point, a solid, a table, an image or an OLE picture. Every other class is not named here and is not taken to make nothing, a class this
        /// list lacks included, so that the box of a block that holds one is not known.
        /// </summary>
        private static bool MakesNoEdge(DxfEntity entity) =>
            (entity is DxfLeader leader && leader.NumVertices >= 2)
            || (entity is DxfMLeader leader2 && leader2.ContentType != DxfContentType.MTextContent)
            || entity is DxfDBPoint
            || entity is DxfSolid
            || entity is DxfTable
            || (entity is DxfRasterImage && !(entity is DxfWipeout))
            || entity is DxfOle2Frame;

        /// <summary>Whether an INSERT lies in the plane of the drawing, so that its box is the box of its block placed by the entries of its placing that the plane takes.</summary>
        private static bool FlatInsert(DxfBlockReference insert)
        {
            GeoVector3 normal = insert.Normal;
            return Math.Abs(normal.X) <= 1E-12 && Math.Abs(normal.Y) <= 1E-12;
        }

        /// <summary>
        /// Which entities of the blocks of an INSERT a search for the boundaries of one place has to make: the INSERT is
        /// exploded by <see cref="DxfBlockReference.ExplodeKeeping"/>, so that the others are neither copied nor moved. A
        /// block of 20 000 lines whose INSERT lies across a room 10 wide gives the dozen lines that reach it, not the 20 000.
        /// Left out are what the boundaries leave out of any block (<see cref="LeftOut"/>), and the OLE frames, which are no
        /// boundary and whose picture is copied with them. Where a part of the drawing is searched (a search box), an entity
        /// that cannot reach the part looked at or the search box is left out as well: the box it may fill is the box of its
        /// kind (<see cref="EntityLocalBox"/>) placed by the INSERT, so that an arc is its whole circle's box. What is not
        /// known to lie in a box (an ellipse off the plane, anything the placing lifts out of the plane, a text under a
        /// placing that stretches unlike along its axes) is kept, and so is a nested INSERT the placing does not hold as an
        /// INSERT, which the library explodes, its parts answering for their own layers. A line that climbs once placed
        /// (<see cref="Refuses"/>) is left out, as the finder leaves it out, and the rest of the block is made. Where the INSERT is placed alike along its axes
        /// (<see cref="SimilarPlacing"/>), the entities of the classes that make no edge of a boundary (<see cref="MakesNoEdge"/>)
        /// are left out too, and a text whose coarse box (<see cref="CoarseTextBox"/>) placed cannot reach the boxes.
        /// </summary>
        private sealed class PartCull
        {
            private readonly DisplayBox? _within;
            private readonly DisplayBox? _search;
            private readonly double _tol;
            private readonly double _floor;
            private readonly double _climb;
            private readonly HashSet<string> _hidden;
            private readonly BlockBoxCache _cache;

            /// <summary>Makes the cull of a search; <paramref name="search"/> null keeps every entity that is not left out whatever it bounds; <paramref name="floor"/> is the point tolerance the reader is given, within which a height is on the floor, and <paramref name="climb"/> the rise a line is taken within in the view, nought for none.</summary>
            internal PartCull(
                DisplayBox? within,
                DisplayBox? search,
                double tol,
                double floor,
                double climb,
                HashSet<string> hidden,
                BlockBoxCache cache
            )
            {
                _within = within;
                _search = search;
                _tol = tol;
                _floor = floor;
                _climb = climb;
                _hidden = hidden;
                _cache = cache;
            }

            /// <summary>Whether an entity of a block, as the block holds it, is made once <paramref name="placing"/> has placed the block.</summary>
            internal bool Keeps(DxfEntity entity, GeoTransform3 placing)
            {
                if (entity is DxfOle2Frame)
                {
                    return false;
                }

                if (entity is DxfBlockReference nested && !HeldAsInsert(nested, placing))
                {
                    // Not held as an INSERT, the library explodes it one level more, and what comes of it answers for its own
                    // layer and its own visibility, as it always has.
                    return true;
                }

                if (LeftOut(entity, _hidden))
                {
                    return false;
                }

                if (Refuses(entity, placing))
                {
                    // The finder would throw at it, and leave it out alone: it is not made.
                    return false;
                }

                try
                {
                    return MayReach(entity, placing);
                }
                catch (Exception e)
                    when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
                {
                    // An entity that cannot be measured is made, and left to say what it cannot be read as.
                    return true;
                }
            }

            /// <summary>
            /// Whether the finder refuses an entity once placed for certain, because it is not in the plane of the drawing: a line
            /// that climbs (<see cref="CadBoundaryFinder.Climbs(double, double, double, double)"/>) and has an end off the floor.
            /// A height alone is no reason: an entity at any height is projected onto the plane, as AutoCAD takes it, and the
            /// INSERT that holds it is kept. Such a line is left out alone, as AutoCAD 2021 leaves it out. Whatever else the
            /// finder refuses (a shape too small to be read, a polyline of one corner, a circle off the plane) is not told
            /// here: it is made, and left out by the finder when it reads it, alone as well.
            /// </summary>
            private bool Refuses(DxfEntity entity, GeoTransform3 placing) =>
                entity is DxfLine line
                && Math.Abs(placing[2, 0]) <= 0.0
                && Math.Abs(placing[2, 1]) <= 0.0
                && LineRefused(line.StartPoint, line.EndPoint, placing);

            /// <summary>
            /// Whether a line of a block, once placed (the placing taking no x or y into z), is one the finder refuses: it has an
            /// end more than the point tolerance off the floor, as the reader takes a line, and it climbs.
            /// </summary>
            private bool LineRefused(GeoPoint3 start, GeoPoint3 end, GeoTransform3 placing)
            {
                double z0 = placing[2, 2] * start.Z + placing[2, 3];
                double z1 = placing[2, 2] * end.Z + placing[2, 3];

                if (_climb > 0.0)
                {
                    return Math.Abs(z1 - z0) > _climb;
                }

                if (Math.Abs(z0) <= _floor && Math.Abs(z1) <= _floor)
                {
                    return false;
                }

                double dx = end.X - start.X;
                double dy = end.Y - start.Y;
                double dz = end.Z - start.Z;

                return CadBoundaryFinder.Climbs(
                    z1 - z0,
                    placing[0, 0] * dx + placing[0, 1] * dy + placing[0, 2] * dz,
                    placing[1, 0] * dx + placing[1, 1] * dy + placing[1, 2] * dz,
                    _floor
                );
            }

            /// <summary>Whether the placing holds a nested INSERT as an INSERT: placed alike along the axes of the plane and not lifted out of it, and the INSERT flat. Otherwise it may be sheared by the placing, and the library explodes it.</summary>
            private static bool HeldAsInsert(DxfBlockReference nested, GeoTransform3 placing) =>
                SimilarPlacing(placing[0, 0], placing[1, 0], placing[0, 1], placing[1, 1])
                && !Lifts(placing)
                && FlatInsert(nested);

            /// <summary>Whether a placing takes the plane out of itself: z into x or y, or x or y into z.</summary>
            private static bool Lifts(GeoTransform3 placing) =>
                Math.Abs(placing[0, 2]) > 1E-12
                || Math.Abs(placing[1, 2]) > 1E-12
                || Math.Abs(placing[2, 0]) > 1E-12
                || Math.Abs(placing[2, 1]) > 1E-12;

            private bool MayReach(DxfEntity entity, GeoTransform3 placing)
            {
                if (
                    !_search.HasValue
                    || Math.Abs(placing[0, 2]) > 1E-12
                    || Math.Abs(placing[1, 2]) > 1E-12
                    || (entity is DxfEllipse ellipse && !TryFlatEllipse(ellipse, out _, out _, out _, out _))
                    || (entity is DxfBlockReference nested && !FlatInsert(nested))
                )
                {
                    return true;
                }

                double a = placing[0, 0];
                double b = placing[1, 0];
                double c = placing[0, 1];
                double d = placing[1, 1];
                bool similar = SimilarPlacing(a, b, c, d);
                DisplayBox box;
                DxfLine line = entity as DxfLine;
                GeoPoint3 start = default;
                GeoPoint3 end = default;

                if (entity is DxfMText)
                {
                    return true;
                }

                if (line != null)
                {
                    // The line, by far the most of what a block holds, is read once for its box.
                    start = line.StartPoint;
                    end = line.EndPoint;
                    box = LineBox(start, end);
                }
                else if (entity is DxfDBText)
                {
                    // Placed alike, the text is as high as the placing makes it and its coarse box is the square round its place
                    // that the box of the block's text, placed, holds.
                    if (!similar || !CoarseTextBox(entity, out DisplayBox coarse))
                    {
                        return true;
                    }

                    box = coarse;
                }
                else
                {
                    if (similar && MakesNoEdge(entity))
                    {
                        return false;
                    }

                    BlockBoxEntry local = EntityLocalBox(entity, 0, _cache, similar);

                    if (local.State != 1)
                    {
                        return true;
                    }

                    box = local.Box;
                }

                DisplayBox placed = PlacedBox(box, a, b, c, d, placing[0, 3], placing[1, 3]);

                return Reaches(placed, _search.Value, _tol)
                    || (_within.HasValue && Reaches(placed, _within.Value, _tol));
            }

            /// <summary>Whether a normal is that of the plane of the drawing, up or down, exactly: the reader reads a circle, an arc or a polyline as of the plane only where it is.</summary>
            internal static bool FlatNormal(GeoVector3 normal) =>
                Math.Abs(normal.X) <= 0.0 && Math.Abs(normal.Y) <= 0.0;
        }

        private static DisplayBox OutlineBox(IReadOnlyList<GeoPoint2> outline)
        {
            double minX = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity;
            double maxY = double.NegativeInfinity;

            for (int i = 0; i < outline.Count; i++)
            {
                GeoPoint2 p = outline[i];

                if (p.X < minX)
                {
                    minX = p.X;
                }

                if (p.X > maxX)
                {
                    maxX = p.X;
                }

                if (p.Y < minY)
                {
                    minY = p.Y;
                }

                if (p.Y > maxY)
                {
                    maxY = p.Y;
                }
            }

            return new DisplayBox(minX, minY, maxX, maxY);
        }

        internal static bool CoarseTextBox(DxfEntity entity, out DisplayBox coarse)
        {
            if (entity is DxfDBText text)
            {
                DxfDBText.DisplayRead read = text.ReadForDisplay();
                double h = Math.Abs(read.Height);

                string words = CadDefinitionWords.Longest(text, read.TextString);

                if (string.IsNullOrWhiteSpace(words) || !(h > 0.0))
                {
                    coarse = DisplayBox.Empty;
                    return false;
                }

                if (
                    read.HorizontalMode == DxfTextHorizontalMode.TextAlign
                    || read.HorizontalMode == DxfTextHorizontalMode.TextFit
                )
                {
                    double pad = 2.5 * h;
                    GeoPoint3 p0 = text.Position;
                    GeoPoint3 p1 = text.AlignmentPoint;
                    double minX = Math.Min(p0.X, p1.X) - pad;
                    double maxX = Math.Max(p0.X, p1.X) + pad;
                    double minY = Math.Min(p0.Y, p1.Y) - pad;
                    double maxY = Math.Max(p0.Y, p1.Y) + pad;
                    coarse = new DisplayBox(minX, minY, maxX, maxY);
                    return true;
                }

                GeoPoint3 anchor = read.At;
                double wf = read.WidthFactor > 0.0 ? read.WidthFactor : 1.0;
                double reach = Math.Max(2.0, (words.Length * wf * 2.0 + 4.0)) * h;
                coarse = new DisplayBox(anchor.X - reach, anchor.Y - reach, anchor.X + reach, anchor.Y + reach);
                return true;
            }

            if (entity is DxfMText mtext)
            {
                double h = Math.Abs(mtext.TextHeight);

                if (string.IsNullOrWhiteSpace(mtext.Contents) || !(h > 0.0))
                {
                    coarse = DisplayBox.Empty;
                    return false;
                }

                int len = mtext.Contents.Length;
                double refW = mtext.Width > 0.0 ? mtext.Width : len * h * 2.0;
                double refH = mtext.Height > 0.0 ? mtext.Height : (len + 2) * h * 2.5;
                double reach = Math.Sqrt(refW * refW + refH * refH) + 4.0 * h;
                coarse = new DisplayBox(
                    mtext.Location.X - reach,
                    mtext.Location.Y - reach,
                    mtext.Location.X + reach,
                    mtext.Location.Y + reach
                );
                return true;
            }

            coarse = DisplayBox.Empty;
            return false;
        }

        private static bool CoarseTextMayOverlapBox(DxfEntity entity, DisplayBox box, double tol) =>
            CoarseTextBox(entity, out DisplayBox coarse)
            && !(
                coarse.MaxX < box.MinX - tol
                || coarse.MinX > box.MaxX + tol
                || coarse.MaxY < box.MinY - tol
                || coarse.MinY > box.MaxY + tol
            );

        internal readonly struct BlockBoxEntry
        {
            public readonly sbyte State; // 0 = empty, 1 = bounded, 2 = unbounded
            public readonly DisplayBox Box;

            public BlockBoxEntry(sbyte state, DisplayBox box)
            {
                State = state;
                Box = box;
            }
        }

        /// <summary>
        /// The boxes of the blocks a search has worked out, as a block is placed by an INSERT of the drawing; and, kept apart in
        /// <see cref="Similar"/>, as it is placed alike along its axes (<see cref="SimilarPlacing"/>), where what makes no edge
        /// of a boundary is not in its box.
        /// </summary>
        internal sealed class BlockBoxCache : Dictionary<DxfBlockTableRecord, BlockBoxEntry>
        {
            /// <summary>
            /// Whether a RAY or an XLINE of a block has a box here, along its way; without, a block that holds one has no known
            /// box. Only the search for a way out asks with it: which blocks are traced decides the last digits of a boundary.
            /// </summary>
            internal bool Endless { get; set; }

            /// <summary>Gets the boxes of the blocks as an INSERT placed alike along its axes holds them.</summary>
            internal Dictionary<DxfBlockTableRecord, BlockBoxEntry> Similar { get; } =
                new Dictionary<DxfBlockTableRecord, BlockBoxEntry>();
        }

        // Takes out the RAYs and XLINEs where not one of them comes near the search box or any finite edge traced with it:
        // they can cut none of those, so no point of a boundary moves with them gone. Among 20 000 blocks that each hold a RAY,
        // a pick in a room of four lines beside them cut them all with one another, 0.8 s.
        private static void DropIdleEndless(List<Raw> raws, DisplayBox searchBox, double tol)
        {
            double minX = searchBox.MinX,
                minY = searchBox.MinY,
                maxX = searchBox.MaxX,
                maxY = searchBox.MaxY;

            foreach (Raw raw in raws)
            {
                if (!raw.FarStart && !raw.FarEnd)
                {
                    minX = Math.Min(minX, raw.MinX);
                    minY = Math.Min(minY, raw.MinY);
                    maxX = Math.Max(maxX, raw.MaxX);
                    maxY = Math.Max(maxY, raw.MaxY);
                }
            }

            bool Idle(Raw raw) =>
                raw.MaxX < minX - tol || raw.MinX > maxX + tol || raw.MaxY < minY - tol || raw.MinY > maxY + tol;

            // All or none: one that comes near is cut by the others far off, which moves its pieces in the last digits.
            if (raws.TrueForAll(raw => !raw.FarStart && !raw.FarEnd || Idle(raw)))
            {
                raws.RemoveAll(raw => raw.FarStart || raw.FarEnd);
            }
        }

        private static bool InsertMayOverlapBox(
            DxfBlockReference insert,
            DisplayBox box,
            double tol,
            BlockBoxCache cache
        )
        {
            int state = PlacedInsertBox(insert, cache, out DisplayBox placed);
            return state == 2 || (state == 1 && Reaches(placed, box, tol));
        }

        /// <summary>The box an INSERT may bound a hatch with, placed; state 0 where it bounds nothing, 2 where no box is known, 1 with the box otherwise.</summary>
        private static int PlacedInsertBox(DxfBlockReference insert, BlockBoxCache cache, out DisplayBox placed)
        {
            placed = DisplayBox.Empty;

            if (insert is DxfMInsertBlock)
            {
                // MINSERT arrays are uncommon; compute conservative array bounds or fall through to ExpandBlock.
                return 2;
            }

            bool read = insert.TryReadForDisplay(out DxfBlockReference.DisplayRead placing);
            DxfBlockTableRecord block = read ? placing.Block : insert.BlockTableRecord;

            if (block == null)
            {
                return 0;
            }

            double a;
            double b;
            double c;
            double d;
            double tx;
            double ty;

            if (read)
            {
                a = placing.A;
                b = placing.B;
                c = placing.C;
                d = placing.D;
                tx = placing.Tx;
                ty = placing.Ty;
            }
            else
            {
                GeoTransform3 m = insert.BlockTransform;
                a = m[0, 0];
                b = m[1, 0];
                c = m[0, 1];
                d = m[1, 1];
                tx = m[0, 3];
                ty = m[1, 3];
            }

            // Placed alike along its axes, the INSERT holds nothing that makes no edge of a boundary, so that a block of
            // dimensions and lines is the box of its lines.
            BlockBoxEntry local = GetBlockLocalBox(block, 0, cache, SimilarPlacing(a, b, c, d) && FlatInsert(insert));

            if (local.State == 1)
            {
                placed = PlacedBox(local.Box, a, b, c, d, tx, ty);
            }

            return local.State;
        }

        private static BlockBoxEntry GetBlockLocalBox(
            DxfBlockTableRecord block,
            int depth,
            BlockBoxCache cache,
            bool similar = false
        )
        {
            if (depth >= 8)
            {
                return new BlockBoxEntry(2, DisplayBox.Empty);
            }

            Dictionary<DxfBlockTableRecord, BlockBoxEntry> boxes = similar ? cache.Similar : cache;

            if (boxes.TryGetValue(block, out BlockBoxEntry cached))
            {
                return cached;
            }

            // Guard against cyclic block references while computing.
            boxes[block] = new BlockBoxEntry(2, DisplayBox.Empty);
            double minX = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity;
            double maxY = double.NegativeInfinity;
            bool any = false;

            foreach (DxfEntity child in block)
            {
                BlockBoxEntry part = EntityLocalBox(child, depth, cache, similar);

                if (part.State == 2)
                {
                    return part;
                }

                if (part.State == 1)
                {
                    DisplayBox pb = part.Box;

                    if (pb.MinX < minX)
                    {
                        minX = pb.MinX;
                    }

                    if (pb.MaxX > maxX)
                    {
                        maxX = pb.MaxX;
                    }

                    if (pb.MinY < minY)
                    {
                        minY = pb.MinY;
                    }

                    if (pb.MaxY > maxY)
                    {
                        maxY = pb.MaxY;
                    }

                    any = true;
                }
            }

            var entry = any
                ? new BlockBoxEntry(1, new DisplayBox(minX, minY, maxX, maxY))
                : new BlockBoxEntry(0, DisplayBox.Empty);
            boxes[block] = entry;
            return entry;
        }

        /// <summary>
        /// The box, in the coordinates of its block, an entity of the block may bound a hatch with: state 0 where it bounds
        /// nothing (an invisible entity, an attribute definition, a hatch, a text of nothing), 2 where no box is known, 1 with
        /// the box otherwise. A nested INSERT is its block's box placed.
        /// </summary>
        private static BlockBoxEntry EntityLocalBox(
            DxfEntity child,
            int depth,
            BlockBoxCache cache,
            bool similar = false
        )
        {
            if (!child.Visible || child is DxfAttributeDefinition || child is DxfHatch)
            {
                return new BlockBoxEntry(0, DisplayBox.Empty);
            }

            switch (child)
            {
                case DxfLine line:
                    return new BlockBoxEntry(1, LineBox(line.StartPoint, line.EndPoint));
                case DxfRay ray when cache.Endless:
                    return new BlockBoxEntry(1, LineBox(ray.BasePoint, Beyond(ray.BasePoint, ray.UnitDir)));
                case DxfXline xline when cache.Endless:
                    return new BlockBoxEntry(
                        1,
                        LineBox(Beyond(xline.BasePoint, xline.UnitDir.Negate()), Beyond(xline.BasePoint, xline.UnitDir))
                    );
                case DxfWipeout wipeout:
                    // The corners its sides are made of (RingsOf): without a box of its own a block that holds one is near every point.
                    List<GeoPoint3> corners = CadGrips.WipeoutCorners(wipeout, out _);
                    return corners.Count == 0
                        ? new BlockBoxEntry(0, DisplayBox.Empty)
                        : new BlockBoxEntry(
                            1,
                            new DisplayBox(
                                corners.Min(c => c.X),
                                corners.Min(c => c.Y),
                                corners.Max(c => c.X),
                                corners.Max(c => c.Y)
                            )
                        );
                case DxfCircle circle:
                    return new BlockBoxEntry(
                        1,
                        new DisplayBox(
                            circle.Center.X - circle.Radius,
                            circle.Center.Y - circle.Radius,
                            circle.Center.X + circle.Radius,
                            circle.Center.Y + circle.Radius
                        )
                    );
                case DxfArc arc:
                    return new BlockBoxEntry(
                        1,
                        new DisplayBox(
                            arc.Center.X - arc.Radius,
                            arc.Center.Y - arc.Radius,
                            arc.Center.X + arc.Radius,
                            arc.Center.Y + arc.Radius
                        )
                    );
                case DxfPolyline pl:
                    return ChainBox(pl.NumberOfVertices, pl.Closed, pl.GetPoint3dAt, pl.GetBulgeAt);
                case DxfPolyline2d old:
                    // The curve a curve-fit or a spline-fit old polyline is drawn through is not held by its vertices and bulges.
                    if (old.PolyType != DxfPoly2dType.SimplePoly)
                    {
                        return new BlockBoxEntry(2, DisplayBox.Empty);
                    }

                    var oldPoints = new List<GeoPoint3>();
                    var oldBulges = new List<double>();

                    foreach (DxfVertex2d vertex in old)
                    {
                        oldPoints.Add(old.VertexPosition(vertex));
                        oldBulges.Add(vertex.Bulge);
                    }

                    return ChainBox(oldPoints.Count, old.Closed, i => oldPoints[i], i => oldBulges[i]);
                case DxfEllipse ell:
                    double mx = ell.MajorAxis.X;
                    double my = ell.MajorAxis.Y;
                    double ratio = ell.RadiusRatio;
                    double hx = Math.Sqrt(mx * mx + my * my * ratio * ratio);
                    double hy = Math.Sqrt(my * my + mx * mx * ratio * ratio);
                    return new BlockBoxEntry(
                        1,
                        new DisplayBox(ell.Center.X - hx, ell.Center.Y - hy, ell.Center.X + hx, ell.Center.Y + hy)
                    );
                case DxfSpline sp:
                    double sMinX = double.PositiveInfinity;
                    double sMaxX = double.NegativeInfinity;
                    double sMinY = double.PositiveInfinity;
                    double sMaxY = double.NegativeInfinity;

                    for (int i = 0; i < sp.NumControlPoints; i++)
                    {
                        GeoPoint3 cp = sp.GetControlPointAt(i);
                        if (cp.X < sMinX)
                        {
                            sMinX = cp.X;
                        }

                        if (cp.Y < sMinY)
                        {
                            sMinY = cp.Y;
                        }

                        if (cp.X > sMaxX)
                        {
                            sMaxX = cp.X;
                        }

                        if (cp.Y > sMaxY)
                        {
                            sMaxY = cp.Y;
                        }
                    }

                    return sp.NumControlPoints == 0
                        ? new BlockBoxEntry(0, DisplayBox.Empty)
                        : new BlockBoxEntry(1, new DisplayBox(sMinX, sMinY, sMaxX, sMaxY));
                case DxfDBText _:
                case DxfMText _:
                    return CoarseTextBox(child, out DisplayBox tb)
                        ? new BlockBoxEntry(1, tb)
                        : new BlockBoxEntry(0, DisplayBox.Empty);
                case DxfEntity labelled when !(labelled is DxfDBText || labelled is DxfMText) && IsWords(labelled):
                    // Of a dimension and of a multileader only the words bound.
                    var words = DisplayBox.Empty;
                    bool worded = false;

                    foreach (DxfEntity word in WordsIn(labelled))
                    {
                        if (CoarseTextBox(word, out DisplayBox box))
                        {
                            words = worded ? words.Union(box) : box;
                            worded = true;
                        }
                    }

                    return worded ? new BlockBoxEntry(1, words) : new BlockBoxEntry(0, DisplayBox.Empty);
                case DxfBlockReference nested:
                    if (nested is DxfMInsertBlock)
                    {
                        return new BlockBoxEntry(2, DisplayBox.Empty);
                    }

                    bool nRead = nested.TryReadForDisplay(out DxfBlockReference.DisplayRead nPlacing);
                    DxfBlockTableRecord nBlock = nRead ? nPlacing.Block : nested.BlockTableRecord;

                    if (nBlock == null)
                    {
                        return new BlockBoxEntry(0, DisplayBox.Empty);
                    }

                    double na;
                    double nb2;
                    double nc;
                    double nd;
                    double ntx;
                    double nty;

                    if (nRead)
                    {
                        na = nPlacing.A;
                        nb2 = nPlacing.B;
                        nc = nPlacing.C;
                        nd = nPlacing.D;
                        ntx = nPlacing.Tx;
                        nty = nPlacing.Ty;
                    }
                    else
                    {
                        GeoTransform3 m = nested.BlockTransform;
                        na = m[0, 0];
                        nb2 = m[1, 0];
                        nc = m[0, 1];
                        nd = m[1, 1];
                        ntx = m[0, 3];
                        nty = m[1, 3];
                    }

                    // Where the box is the one a similar placing leaves, a nested INSERT that is not placed so (stretched unlike
                    // along its axes, or turned out of the plane) has no box.
                    if (similar && !(SimilarPlacing(na, nb2, nc, nd) && FlatInsert(nested)))
                    {
                        return new BlockBoxEntry(2, DisplayBox.Empty);
                    }

                    BlockBoxEntry nb = GetBlockLocalBox(nBlock, depth + 1, cache, similar);

                    return nb.State == 1 ? new BlockBoxEntry(1, PlacedBox(nb.Box, na, nb2, nc, nd, ntx, nty)) : nb;
                default:
                    // Of the classes no edge is made of (MakesNoEdge), a similar placing keeps what they are: no box,
                    // where the INSERT is placed so. Of any other class, one the library places by the reader (a MLINE) or one this
                    // does not know, none is known.
                    return similar && MakesNoEdge(child)
                        ? new BlockBoxEntry(0, DisplayBox.Empty)
                        : new BlockBoxEntry(2, DisplayBox.Empty);
            }
        }

        // A point of a ray or an xline of a block far past where its edge ends (EndlessReach), however small the block is placed,
        // so that the box of the block holds the whole edge: 1 000 rows of rays along +X stay rows, and a point below them
        // has its way out.
        private static GeoPoint3 Beyond(GeoPoint3 from, GeoVector3 along) => from + along.Multiply(1E30);

        /// <summary>The box of a line: its two ends.</summary>
        private static DisplayBox LineBox(GeoPoint3 start, GeoPoint3 end) =>
            new DisplayBox(
                Math.Min(start.X, end.X),
                Math.Min(start.Y, end.Y),
                Math.Max(start.X, end.X),
                Math.Max(start.Y, end.Y)
            );

        /// <summary>The box of a polyline of <paramref name="count"/> vertices, each segment of a bulge as far as its chord from the segment, state 0 where it has none.</summary>
        private static BlockBoxEntry ChainBox(
            int count,
            bool closed,
            Func<int, GeoPoint3> pointAt,
            Func<int, double> bulgeAt
        )
        {
            double minX = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity;
            double maxY = double.NegativeInfinity;

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                GeoPoint3 p = pointAt(i);
                double bulge = bulgeAt(i);
                double x0 = p.X;
                double y0 = p.Y;
                double x1 = p.X;
                double y1 = p.Y;

                if (IsArcBulge(bulge) && (closed || i + 1 < count))
                {
                    GeoPoint3 next = pointAt((i + 1) % count);
                    double dx = next.X - p.X;
                    double dy = next.Y - p.Y;
                    double pad = Math.Max(1.0, Math.Abs(bulge)) * Math.Sqrt(dx * dx + dy * dy);
                    x0 = Math.Min(p.X, next.X) - pad;
                    y0 = Math.Min(p.Y, next.Y) - pad;
                    x1 = Math.Max(p.X, next.X) + pad;
                    y1 = Math.Max(p.Y, next.Y) + pad;
                }

                if (x0 < minX)
                {
                    minX = x0;
                }

                if (y0 < minY)
                {
                    minY = y0;
                }

                if (x1 > maxX)
                {
                    maxX = x1;
                }

                if (y1 > maxY)
                {
                    maxY = y1;
                }
            }

            return count == 0
                ? new BlockBoxEntry(0, DisplayBox.Empty)
                : new BlockBoxEntry(1, new DisplayBox(minX, minY, maxX, maxY));
        }

        /// <summary>The box round a box turned, stretched and moved by the first two columns and the shift of a placing: x' = a x + c y + tx, y' = b x + d y + ty.</summary>
        private static DisplayBox PlacedBox(
            DisplayBox box,
            double a,
            double b,
            double c,
            double d,
            double tx,
            double ty
        ) =>
            new DisplayBox(
                tx + Math.Min(a * box.MinX, a * box.MaxX) + Math.Min(c * box.MinY, c * box.MaxY),
                ty + Math.Min(b * box.MinX, b * box.MaxX) + Math.Min(d * box.MinY, d * box.MaxY),
                tx + Math.Max(a * box.MinX, a * box.MaxX) + Math.Max(c * box.MinY, c * box.MaxY),
                ty + Math.Max(b * box.MinX, b * box.MaxX) + Math.Max(d * box.MinY, d * box.MaxY)
            );

        private static Cycle SmallestOuter(List<Cycle> cycles, GeoPoint2 point, double tol)
        {
            Cycle outer = null;

            foreach (Cycle cycle in cycles)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (
                    cycle.Area > tol * tol
                    && Inside(cycle.Outline, point)
                    && (outer == null || cycle.Area < outer.Area)
                )
                {
                    outer = cycle;
                }
            }

            return outer;
        }

        // The INSERTs of the first try round a point; each try after it takes sixteen times as many.
        private const int NearInserts = 64;

        /// <summary>
        /// The smallest face round a point traced from the objects near it: the INSERTs and plain edges whose boxes reach a
        /// square round the point, the square wider at each try. A face found wholly inside its square is the face of the whole
        /// drawing, as nothing left out reaches into the square. Null where the tries would take half of the INSERTs or more.
        /// Only for a search that closes no gaps, as a gap may be closed by an end far from the face. (A point in a square of
        /// 10 among 20 000 blocks expands 64 of them.)
        /// </summary>
        private static Cycle NearOuter(Scene scene, GeoPoint2 point, bool words, out List<Cycle> cycles)
        {
            List<DxfBlockReference> inserts = scene.DeferredInserts;
            double tol = scene.Tol;
            var reach = new double[inserts.Count];

            for (int i = 0; i < reach.Length; i++)
            {
                int state = PlacedInsertBox(inserts[i], scene.BlockBoxCache, out DisplayBox box);

                reach[i] =
                    state == 0 ? double.PositiveInfinity
                    : state == 2 || !box.IsFinite ? 0.0
                    : Math.Max(
                        0.0,
                        Math.Max(
                            Math.Max(box.MinX - point.X, point.X - box.MaxX),
                            Math.Max(box.MinY - point.Y, point.Y - box.MaxY)
                        )
                    );
            }

            var sorted = (double[])reach.Clone();
            Array.Sort(sorted);

            for (int count = NearInserts; count < inserts.Count / 2; count *= 16)
            {
                double half = sorted[count - 1] + 2.0 * tol;

                if (double.IsPositiveInfinity(half))
                {
                    break;
                }

                var square = new DisplayBox(point.X - half, point.Y - half, point.X + half, point.Y + half);
                var near = new List<DxfBlockReference>(count);

                for (int i = 0; i < reach.Length; i++)
                {
                    if (reach[i] <= half + tol)
                    {
                        near.Add(inserts[i]);
                    }
                }

                // Blocks of no known box, as one that holds a RAY, are all near every point: the whole drawing is then traced once.
                if (near.Count >= inserts.Count / 2)
                {
                    break;
                }

                var raws = new List<Raw>();

                foreach (Raw raw in scene.PlainRaws)
                {
                    if (
                        !(
                            raw.MaxX < square.MinX - tol
                            || raw.MinX > square.MaxX + tol
                            || raw.MaxY < square.MinY - tol
                            || raw.MinY > square.MaxY + tol
                        )
                    )
                    {
                        raws.Add(
                            new Raw(raw.Start, raw.End, raw.Bulge, raw.Source)
                            {
                                FarStart = raw.FarStart,
                                FarEnd = raw.FarEnd,
                            }
                        );
                    }
                }

                var curves = scene
                    .Curves.Where(c =>
                        !(
                            c.MaxX < square.MinX - tol
                            || c.MinX > square.MaxX + tol
                            || c.MaxY < square.MinY - tol
                            || c.MinY > square.MaxY + tol
                        )
                    )
                    .ToList();

                AppendInserts(
                    near,
                    scene.Hidden,
                    scene.Within,
                    scene.Tolerance,
                    scene.Climb,
                    tol,
                    raws,
                    curves,
                    words ? new List<(DxfEntity Entity, string Source)>() : null,
                    null,
                    scene.BlockBoxCache
                );

                if (curves.Count > 0)
                {
                    EmitCurveRaws(curves, raws, scene.Tolerance, tol);
                }

                var graph = new Graph(tol);
                graph.Build(raws, scene.Gap, scene.Pixel);
                cycles = graph.Trace();
                Cycle outer = SmallestOuter(cycles, point, tol);

                if (outer != null)
                {
                    DisplayBox found = OutlineBox(outer.Outline);

                    if (
                        found.MinX - tol >= square.MinX
                        && found.MaxX + tol <= square.MaxX
                        && found.MinY - tol >= square.MinY
                        && found.MaxY + tol <= square.MaxY
                    )
                    {
                        return outer;
                    }
                }
            }

            cycles = null;
            return null;
        }

        private static void AppendInserts(
            List<DxfBlockReference> inserts,
            HashSet<string> hidden,
            DisplayBox? within,
            Tolerance tolerance,
            double climb,
            double tol,
            List<Raw> raws,
            List<CurveSource> curves,
            List<(DxfEntity Entity, string Source)> textEntities,
            DisplayBox? search,
            BlockBoxCache blockBoxCache,
            bool wordsShow = false
        )
        {
            bool hasWithin = within.HasValue && within.Value.Width > 0.0 && within.Value.Height > 0.0;
            var cull = new PartCull(
                hasWithin ? within : null,
                search,
                tol,
                tolerance.EqualPoint,
                climb,
                hidden,
                blockBoxCache
            );

            foreach (DxfBlockReference insert in inserts)
            {
                int before = raws.Count;
                int curvesBefore = curves.Count;
                int textsBefore = textEntities?.Count ?? 0;

                var children = new List<DxfEntity>();
                ExpandBlock(insert, hidden, 0, null, children, cull, textEntities != null);

                foreach (DxfEntity child in children)
                {
                    if (IsWords(child))
                    {
                        if (textEntities != null)
                        {
                            textEntities.AddRange(WordsIn(child).Select(w => (w, insert.Handle)));
                        }

                        continue;
                    }

                    int childRaws = raws.Count;
                    int childCurves = curves.Count;

                    try
                    {
                        AddEdges(child, insert.Handle, tolerance, climb, raws, curves);
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                    {
                        // An entity the finder refuses (a line that climbs, a shape off the plane) is left out alone, as AutoCAD 2021
                        // leaves it out: the rest of the block still closes what it closes.
                        raws.RemoveRange(childRaws, raws.Count - childRaws);
                        curves.RemoveRange(childCurves, curves.Count - childCurves);
                    }
                }

                if (hasWithin)
                {
                    DisplayBox box = within.Value;
                    bool shown = false;

                    for (int i = before; i < raws.Count && !shown; i++)
                    {
                        Raw raw = raws[i];
                        shown = !(
                            raw.MaxX < box.MinX - tol
                            || raw.MinX > box.MaxX + tol
                            || raw.MaxY < box.MinY - tol
                            || raw.MinY > box.MaxY + tol
                        );
                    }

                    for (int i = curvesBefore; i < curves.Count && !shown; i++)
                    {
                        CurveSource curve = curves[i];
                        shown = !(
                            curve.MaxX < box.MinX - tol
                            || curve.MinX > box.MaxX + tol
                            || curve.MaxY < box.MinY - tol
                            || curve.MinY > box.MaxY + tol
                        );
                    }

                    if (!shown && textEntities != null)
                    {
                        for (int i = textsBefore; i < textEntities.Count && !shown; i++)
                        {
                            shown = CoarseTextMayOverlapBox(textEntities[i].Entity, box, tol);
                        }
                    }

                    // Words left for later still show the block they are of, as if they had been made.
                    if (!shown && wordsShow && (raws.Count > before || curves.Count > curvesBefore))
                    {
                        var made = new List<DxfEntity>();
                        ExpandBlock(insert, hidden, 0, null, made, cull);
                        shown = made.Any(c => IsWords(c) && WordsIn(c).Any(w => CoarseTextMayOverlapBox(w, box, tol)));
                    }

                    if (!shown)
                    {
                        raws.RemoveRange(before, raws.Count - before);
                        curves.RemoveRange(curvesBefore, curves.Count - curvesBefore);

                        if (textEntities != null && textEntities.Count > textsBefore)
                        {
                            textEntities.RemoveRange(textsBefore, textEntities.Count - textsBefore);
                        }
                    }
                }

                // A MINSERT is expanded whole, every cell: only what reaches the box searched is traced, as of the objects of
                // the space. (23 columns by 57 rows of a block that overlap one another, all far from the face, took more
                // than 4 GB.)
                if (search.HasValue && insert is DxfMInsertBlock)
                {
                    DisplayBox box = search.Value;

                    int kept = before;

                    for (int i = before; i < raws.Count; i++)
                    {
                        Raw raw = raws[i];

                        if (Reaches(new DisplayBox(raw.MinX, raw.MinY, raw.MaxX, raw.MaxY), box, tol))
                        {
                            raws[kept++] = raw;
                        }
                    }

                    raws.RemoveRange(kept, raws.Count - kept);
                    kept = curvesBefore;

                    for (int i = curvesBefore; i < curves.Count; i++)
                    {
                        CurveSource curve = curves[i];

                        if (Reaches(new DisplayBox(curve.MinX, curve.MinY, curve.MaxX, curve.MaxY), box, tol))
                        {
                            curves[kept++] = curve;
                        }
                    }

                    curves.RemoveRange(kept, curves.Count - kept);
                }
            }
        }

        /// <summary>The edges of the objects of a space that may close an area: those of visible layers, within the part looked at.</summary>
        private static void Gather(
            CadDocument document,
            CadSpace space,
            DisplayBox? within,
            Tolerance tolerance,
            double climb,
            double tol,
            IReadOnlyCollection<string> candidates,
            HashSet<string> hidden,
            BlockBoxCache blockBoxCache,
            List<Raw> raws,
            List<CurveSource> curves,
            List<(DxfEntity Entity, string Source)> textEntities,
            List<DxfBlockReference> deferredInserts
        )
        {
            HashSet<string> only =
                candidates == null ? null : new HashSet<string>(candidates, StringComparer.OrdinalIgnoreCase);
            bool hasWithin = within.HasValue && within.Value.Width > 0.0 && within.Value.Height > 0.0;

            foreach (DxfEntity entity in space.Block)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (
                    !entity.Visible
                    || hidden.Contains(entity.Layer ?? "0")
                    || (only != null && !only.Contains(entity.Handle))
                )
                {
                    continue;
                }

                if (IsWords(entity))
                {
                    if (textEntities != null)
                    {
                        foreach (DxfEntity word in WordsIn(entity))
                        {
                            CadProgressMeter.Current?.ThrowIfCancelled();
                            if (!hasWithin || CoarseTextMayOverlapBox(word, within.Value, tol))
                            {
                                textEntities.Add((word, entity.Handle));
                            }
                        }
                    }

                    continue;
                }

                if (entity is DxfBlockReference insert)
                {
                    if (!hasWithin || InsertMayOverlapBox(insert, within.Value, tol, blockBoxCache))
                    {
                        deferredInserts.Add(insert);
                    }

                    continue;
                }

                int before = raws.Count;
                int curvesBefore = curves.Count;

                try
                {
                    AddEdges(entity, entity.Handle, tolerance, climb, raws, curves);
                }
                catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                {
                    // A line that climbs, or an object that cannot be read, closes nothing here.
                    raws.RemoveRange(before, raws.Count - before);
                    curves.RemoveRange(curvesBefore, curves.Count - curvesBefore);
                }

                if (hasWithin)
                {
                    DisplayBox box = within.Value;
                    bool shown = false;

                    // An object with any part in the view is taken whole, as AutoCAD takes the objects it shows: a closed
                    // polyline whose far side is off the screen still closes.
                    for (int i = before; i < raws.Count && !shown; i++)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        Raw raw = raws[i];
                        shown = !(
                            raw.MaxX < box.MinX - tol
                            || raw.MinX > box.MaxX + tol
                            || raw.MaxY < box.MinY - tol
                            || raw.MinY > box.MaxY + tol
                        );
                    }

                    for (int i = curvesBefore; i < curves.Count && !shown; i++)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        CurveSource curve = curves[i];
                        shown = !(
                            curve.MaxX < box.MinX - tol
                            || curve.MinX > box.MaxX + tol
                            || curve.MaxY < box.MinY - tol
                            || curve.MinY > box.MaxY + tol
                        );
                    }

                    if (!shown)
                    {
                        raws.RemoveRange(before, raws.Count - before);
                        curves.RemoveRange(curvesBefore, curves.Count - curvesBefore);
                    }
                }
            }
        }

        private static bool TryFlatEllipse(
            DxfEllipse ellipse,
            out GeoEllipse3 flat3,
            out double paramStart,
            out double paramEnd,
            out bool ccw
        )
        {
            flat3 = default;
            paramStart = 0.0;
            paramEnd = 2.0 * Math.PI;
            ccw = true;
            GeoVector3 normal = ellipse.Normal;

            if (Math.Abs(normal.X) > 1E-6 || Math.Abs(normal.Y) > 1E-6 || Math.Abs(normal.Z) <= 1E-6)
            {
                return false;
            }

            GeoVector3 major = new GeoVector3(ellipse.MajorAxis.X, ellipse.MajorAxis.Y, 0.0);
            double majorR = major.Length;
            double ratio = ellipse.RadiusRatio;
            double minorR = majorR * ratio;

            if (!(majorR > 0.0) || !(minorR > 0.0) || minorR > majorR + 1E-9)
            {
                return false;
            }

            flat3 = new GeoEllipse3(
                new GeoPoint3(ellipse.Center.X, ellipse.Center.Y, 0.0),
                GeoVector3.ZAxis,
                major,
                majorR,
                Math.Min(minorR, majorR)
            );

            if (ellipse.Closed)
            {
                paramStart = 0.0;
                paramEnd = 2.0 * Math.PI;
                ccw = true;
                return true;
            }

            if (normal.Z >= 0.0)
            {
                paramStart = ellipse.StartParam;
                paramEnd = ellipse.EndParam;
                ccw = true;
            }
            else
            {
                paramStart = -ellipse.EndParam;
                paramEnd = -ellipse.StartParam;
                ccw = false;
            }

            while (paramEnd <= paramStart)
            {
                paramEnd += 2.0 * Math.PI;
            }

            return true;
        }

        /// <summary>
        /// The most a line may climb, as a part of its run, and still be taken as lying in the plane of the drawing: 1.42E-3.
        /// AutoCAD 2021 takes the right side of a square 1000 across that rises 1.40 and leaves it out at 1.425 (2.0 across 1000
        /// or 0.2 across 100 as well), at any scale of the square (accoreconsole <c>-HATCH</c>, 2026-12-19).
        /// </summary>
        private const double MaxClimb = 1.42E-3;

        /// <summary>
        /// Whether a line that rises by <paramref name="rise"/> over a run of (<paramref name="dx"/>, <paramref name="dy"/>)
        /// climbs: more than <see cref="MaxClimb"/> of its run and more than <paramref name="floor"/>, the point tolerance, in
        /// itself. The one rule for a line at any height: (0, 0, 0) to (0.5, 0, 0.0009) and (0, 0, 5) to (0.5, 0, 5.0009) are both
        /// taken, within the tolerance of rising nothing.
        /// </summary>
        private static bool Climbs(double rise, double dx, double dy, double floor) =>
            Math.Abs(rise) > floor && Math.Abs(rise) > MaxClimb * Math.Sqrt(dx * dx + dy * dy);

        /// <summary>Whether a spline has control points and they all stand at one height off the floor, which it is given in <paramref name="level"/>.</summary>
        private static bool TryLevel(DxfSpline spline, double floor, out double level)
        {
            level = 0.0;
            IReadOnlyList<GeoPoint3> points = spline.ControlPoints;

            // A spline on the floor, which is nearly every one, is read as it is: no more than its first point is looked at.
            if (points.Count == 0 || Math.Abs(points[0].Z) <= floor)
            {
                return false;
            }

            level = points[0].Z;

            for (int i = 1; i < points.Count; i++)
            {
                if (Math.Abs(points[i].Z - level) > floor)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The plan of a spline whose control points stand at different heights: its curve in space with the heights taken off,
        /// as AutoCAD 2021 projects it onto the plane of the drawing (measured with a cubic through (20, -20, 0), (40, 40, 30),
        /// (80, 70, -30) and (70, 130, 0), and with fit points and a closed one: the plan of the curve in space cuts and closes
        /// as the spline of the same control points on the floor does). Its degree, knots, weights and control points in the
        /// plan are kept. A spline of fit points is the cubic AutoCAD fits through them in space, as
        /// <see cref="DxfSpline.ToGeoSpline3"/> gives it.
        /// </summary>
        /// <param name="spline">The spline in space.</param>
        /// <param name="flat">The same projection as a spline in space, on the floor.</param>
        /// <returns>The spline in the plane.</returns>
        /// <exception cref="ArgumentException">Thrown when the plan is a single point: a spline straight up.</exception>
        private static GeoSpline2 PlanOf(GeoSpline3 spline, out GeoSpline3 flat)
        {
            IReadOnlyList<GeoPoint3> points = spline.ControlPoints;
            var onFloor = new GeoPoint3[points.Count];
            var inPlan = new GeoPoint2[points.Count];

            for (int i = 0; i < onFloor.Length; i++)
            {
                onFloor[i] = new GeoPoint3(points[i].X, points[i].Y, 0.0);
                inPlan[i] = new GeoPoint2(points[i].X, points[i].Y);
            }

            IReadOnlyList<double> weights = spline.IsRational ? spline.Weights : null;
            flat = new GeoSpline3(spline.Degree, onFloor, spline.Knots, weights);
            return new GeoSpline2(spline.Degree, inPlan, spline.Knots, weights);
        }

        /// <summary>
        /// The spline in the plane and in space on the floor, as <see cref="DxfSpline.ToGeoSpline2(Tolerance)"/> and
        /// <see cref="DxfSpline.ToGeoSpline3"/> read it where its control points are on the floor, which the reader refuses
        /// otherwise: then its <see cref="PlanOf(GeoSpline3, out GeoSpline3)"/> where <see cref="IsProjected"/> says AutoCAD
        /// takes it, and the refusal where it does not.
        /// </summary>
        private static GeoSpline2 ReadSpline(
            DxfSpline spline,
            Tolerance tolerance,
            double climb,
            out GeoSpline3 inSpace
        )
        {
            try
            {
                GeoSpline2 inPlane = spline.ToGeoSpline2(tolerance);
                inSpace = spline.ToGeoSpline3();
                return inPlane;
            }
            catch (InvalidOperationException)
            {
                GeoSpline3 curve = spline.ToGeoSpline3();

                // With a view, one AutoCAD leaves out was left out by OnTheFloor before it came here.
                if (climb <= 0.0 && !IsProjected(curve.ControlPoints, tolerance.EqualPoint))
                {
                    throw;
                }

                return PlanOf(curve, out inSpace);
            }
        }

        /// <summary>
        /// Whether AutoCAD 2021 projects a spline whose control points are given, as it takes it for a boundary object,
        /// measured in accoreconsole (-HATCH, a pick point, 2026-12-19): one whose control points are not on one plane, and one
        /// along one straight line (a degree-1 spline from (50, -10, 0) to (50, 110, 200) cuts the square at x = 50 where
        /// the same line, which climbs, is left out). One on a plane that is not the floor's (a cubic, a conic of three
        /// control points or a degree-1 spline of three, in the plane of normal (1, 0, 1), or in the vertical plane x = 50) is
        /// left out whole, as a circle in a tilted plane is. Not one whose control points all stand at one height (the floor's
        /// plane): the reader takes that as it is, or refuses it within its tolerance, which stays a refusal.
        /// </summary>
        private static bool IsProjected(IReadOnlyList<GeoPoint3> points, double floor)
        {
            GeoPoint3 first = points[0];
            bool level = true;
            int far = 0;
            double reach = 0.0;

            for (int i = 1; i < points.Count; i++)
            {
                double dx = points[i].X - first.X;
                double dy = points[i].Y - first.Y;
                double dz = points[i].Z - first.Z;
                level &= Math.Abs(dz) <= floor;
                double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);

                if (d > reach)
                {
                    reach = d;
                    far = i;
                }
            }

            if (level)
            {
                return false;
            }

            // The point furthest off the line from the first to the furthest one gives the plane, if there is one.
            TryPlane(points, far, out double nx, out double ny, out double nz, out double off);

            if (off <= floor * reach)
            {
                return true;
            }

            for (int i = 1; i < points.Count; i++)
            {
                double along =
                    (points[i].X - first.X) * nx + (points[i].Y - first.Y) * ny + (points[i].Z - first.Z) * nz;

                if (Math.Abs(along) > floor)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The most the normal of a circle, an arc or a polyline may lean in x or y and AutoCAD 2021 still take it: it
        /// makes a normal given within 1E-12 of the Z axis that axis itself, and leaves one that leans 1E-10 out of a boundary.</summary>
        private const double MaxLean = 1E-10;

        /// <summary>The most a flat ellipse or spline may tilt and be taken: 5E-7 is, 2E-6 is not.</summary>
        private const double MaxTilt = 1E-6;

        /// <summary>
        /// Whether a spline is one AutoCAD 2021 leaves out of a boundary for its tilt: its control points on one plane within
        /// 1E-10, not on one line, and the plane tilted by more than <see cref="MaxTilt"/> from the plane of the drawing.
        /// A closed spline 120 across tilted by 2E-6 is left out; with one control point 1E-9 off its plane it is not on a
        /// plane, and AutoCAD projects it.
        /// </summary>
        private static bool IsTiltedPlane(IReadOnlyList<GeoPoint3> points, double floor)
        {
            if (points.Count == 0)
            {
                return false;
            }

            GeoPoint3 first = points[0];
            bool level = true;
            int far = 0;
            double reach = 0.0;

            for (int i = 1; i < points.Count; i++)
            {
                double dx = points[i].X - first.X;
                double dy = points[i].Y - first.Y;
                double dz = points[i].Z - first.Z;
                level &= Math.Abs(dz) <= MaxLean;
                double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);

                if (d > reach)
                {
                    reach = d;
                    far = i;
                }
            }

            // Every point at one height, as nearly every spline has them.
            if (level || !TryPlane(points, far, out double nx, out double ny, out double nz, out double off))
            {
                return false;
            }

            if (off <= floor * reach || Math.Sqrt(nx * nx + ny * ny) <= MaxTilt * Math.Abs(nz))
            {
                return false;
            }

            for (int i = 1; i < points.Count; i++)
            {
                double along =
                    (points[i].X - first.X) * nx + (points[i].Y - first.Y) * ny + (points[i].Z - first.Z) * nz;

                if (Math.Abs(along) > MaxLean)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The plane of points by the first, the one furthest from it (<paramref name="far"/>) and the one furthest off the
        /// line through the two: its unit normal and how far that one is off, times the length of the line. False where all of
        /// them are on the line.
        /// </summary>
        private static bool TryPlane(
            IReadOnlyList<GeoPoint3> points,
            int far,
            out double nx,
            out double ny,
            out double nz,
            out double off
        )
        {
            GeoPoint3 first = points[0];
            double ax = points[far].X - first.X;
            double ay = points[far].Y - first.Y;
            double az = points[far].Z - first.Z;
            nx = 0.0;
            ny = 0.0;
            nz = 0.0;
            off = 0.0;

            for (int i = 1; i < points.Count; i++)
            {
                double bx = points[i].X - first.X;
                double by = points[i].Y - first.Y;
                double bz = points[i].Z - first.Z;
                double cx = ay * bz - az * by;
                double cy = az * bx - ax * bz;
                double cz = ax * by - ay * bx;
                double length = Math.Sqrt(cx * cx + cy * cy + cz * cz);

                if (length > off)
                {
                    off = length;
                    nx = cx / length;
                    ny = cy / length;
                    nz = cz / length;
                }
            }

            return off > 0.0;
        }

        /// <summary>
        /// The entity as the plane of the drawing sees it. AutoCAD 2021 takes the objects that close an area at any height and
        /// projects them onto the plane (a square of lines at 5, a closed polyline at 5, four horizontal lines each at a height
        /// of its own all close their area, and the hatch comes out at the height of the plane), where the library's reader
        /// refuses a shape whose height is not within the point tolerance of nought. An entity off the floor is read from a copy
        /// of it lowered onto the floor, and one on the floor is given back as it is. A line that climbs more than
        /// <see cref="MaxClimb"/> of its run, a circle, an arc, an ellipse or a polyline whose plane is not the plane of the
        /// drawing are given back as they are for the reader to refuse, as AutoCAD leaves them out; so is a spline on a plane that
        /// is not the floor's. A spline whose control points are on no plane, or on one line, is given back as it is as well,
        /// but AutoCAD projects it, and so does the finder when it reads it (<see cref="IsProjected"/>).
        /// </summary>
        private static DxfEntity OnTheFloor(DxfEntity entity, Tolerance tolerance, double climb)
        {
            double floor = tolerance.EqualPoint;

            // In a view, what climbs or tilts too much is left out here, whatever its height, and the rest is lowered as below.
            if (climb > 0.0)
            {
                if (LeftOutInView(entity, climb, floor))
                {
                    return null;
                }

                entity = Upright(entity);
            }

            switch (entity)
            {
                // An arc of no sweep bounds nothing, where the library takes it for the whole circle.
                case DxfArc unswept when DisplayBuilder.IsUnswept(unswept):
                    return null;
                case DxfLine line:
                    GeoPoint3 start = line.StartPoint;
                    GeoPoint3 end = line.EndPoint;

                    if (
                        (Math.Abs(start.Z) <= floor && Math.Abs(end.Z) <= floor)
                        || (climb <= 0.0 && Climbs(end.Z - start.Z, end.X - start.X, end.Y - start.Y, floor))
                    )
                    {
                        return entity;
                    }

                    var flatLine = (DxfLine)line.Clone();
                    flatLine.StartPoint = new GeoPoint3(start.X, start.Y, 0.0);
                    flatLine.EndPoint = new GeoPoint3(end.X, end.Y, 0.0);
                    return flatLine;
                case DxfCircle circle when PartCull.FlatNormal(circle.Normal) && Math.Abs(circle.Center.Z) > floor:
                    var flatCircle = (DxfCircle)circle.Clone();
                    flatCircle.Center = new GeoPoint3(circle.Center.X, circle.Center.Y, 0.0);
                    return flatCircle;
                case DxfArc arc when PartCull.FlatNormal(arc.Normal) && Math.Abs(arc.Center.Z) > floor:
                    var flatArc = (DxfArc)arc.Clone();
                    flatArc.Center = new GeoPoint3(arc.Center.X, arc.Center.Y, 0.0);
                    return flatArc;
                case DxfEllipse ellipse when PartCull.FlatNormal(ellipse.Normal) && Math.Abs(ellipse.Center.Z) > floor:
                    var flatEllipse = (DxfEllipse)ellipse.Clone();
                    flatEllipse.Center = new GeoPoint3(ellipse.Center.X, ellipse.Center.Y, 0.0);
                    return flatEllipse;
                case DxfSpline spline when TryLevel(spline, floor, out double level):
                    var flatSpline = (DxfSpline)spline.Clone();
                    flatSpline.TransformBy(GeoTransform3.Translation(new GeoVector3(0.0, 0.0, -level)));
                    return flatSpline;
                case DxfPolyline polyline
                    when PartCull.FlatNormal(polyline.Normal) && Math.Abs(polyline.Elevation) > floor:
                    var flatPolyline = (DxfPolyline)polyline.Clone();
                    flatPolyline.Elevation = 0.0;
                    return flatPolyline;
                case DxfPolyline2d old when PartCull.FlatNormal(old.Normal) && Math.Abs(old.Elevation) > floor:
                    var flatOld = (DxfPolyline2d)old.Clone();
                    flatOld.Elevation = 0.0;
                    return flatOld;
                default:
                    return entity;
            }
        }

        /// <summary>
        /// Whether AutoCAD 2021 leaves an entity out of a boundary picked in a view whose half pixel is <paramref name="climb"/>
        /// (accoreconsole, <c>-HATCH</c>, 2026-12-27): a line whose ends stand further apart in height than that, whatever its
        /// length (at a view 200 high on a screen 534 high, 0.187: a side of 100 that rises 0.187 is taken and one that rises
        /// 0.19 is not); a circle, an arc or a polyline whose normal leans more than <see cref="MaxLean"/>; a flat spline tilted
        /// by more than <see cref="MaxTilt"/>. An ellipse is told by <see cref="TryFlatEllipse"/>.
        /// </summary>
        private static bool LeftOutInView(DxfEntity entity, double climb, double floor)
        {
            switch (entity)
            {
                case DxfLine line:
                    return Math.Abs(line.EndPoint.Z - line.StartPoint.Z) > climb;
                case DxfCircle circle:
                    return Leans(circle.Normal);
                case DxfArc arc:
                    return Leans(arc.Normal);
                case DxfPolyline polyline:
                    return Leans(polyline.Normal);
                case DxfPolyline2d old:
                    return Leans(old.Normal);
                case DxfSpline spline:
                    return IsTiltedPlane(
                        spline.ControlPoints.Count > 0 ? spline.ControlPoints : spline.ToGeoSpline3().ControlPoints,
                        floor
                    );
                default:
                    return false;
            }

            bool Leans(GeoVector3 normal) => Math.Abs(normal.X) > MaxLean || Math.Abs(normal.Y) > MaxLean;
        }

        /// <summary>
        /// The entity with its normal made the Z axis where it leans off it by no more than <see cref="MaxLean"/>, as AutoCAD
        /// 2021 takes it; the reader of a circle, an arc or a polyline takes the Z axis alone. A copy where it is changed.
        /// </summary>
        private static DxfEntity Upright(DxfEntity entity)
        {
            GeoVector3 normal;

            switch (entity)
            {
                case DxfCircle circle:
                    normal = circle.Normal;
                    break;
                case DxfArc arc:
                    normal = arc.Normal;
                    break;
                case DxfPolyline polyline:
                    normal = polyline.Normal;
                    break;
                case DxfPolyline2d old:
                    normal = old.Normal;
                    break;
                default:
                    return entity;
            }

            if (PartCull.FlatNormal(normal))
            {
                return entity;
            }

            var upright = (DxfEntity)entity.Clone();
            GeoVector3 axis = normal.Z < 0.0 ? GeoVector3.ZAxis.Negate() : GeoVector3.ZAxis;

            switch (upright)
            {
                case DxfCircle circle:
                    circle.Normal = axis;
                    break;
                case DxfArc arc:
                    arc.Normal = axis;
                    break;
                case DxfPolyline polyline:
                    polyline.Normal = axis;
                    break;
                default:
                    ((DxfPolyline2d)upright).Normal = axis;
                    break;
            }

            return upright;
        }

        /// <summary>Half the length an XLINE or a RAY is taken as, in millimetres: far past where any drawing goes.</summary>
        private const double EndlessReach = 1E9;

        /// <summary>
        /// The rings of edges a REGION, a WIPEOUT or a 3DPOLY is made of, as curves of no drawing: a region gives one for each
        /// of its loops. None for a region that does not lie level and for a 3DPOLY that is fitted or climbs, as AutoCAD 2021
        /// bounds no hatch by them; null for any other object.
        /// </summary>
        private static List<(bool Closed, IReadOnlyList<DxfCurve> Curves)> RingsOf(
            DxfEntity entity,
            Tolerance tolerance,
            double climb = 0.0
        )
        {
            if (!(entity is DxfUnknownEntity || entity is DxfWipeout || entity is DxfPolyline3d))
            {
                return null;
            }

            var rings = new List<(bool Closed, IReadOnlyList<DxfCurve> Curves)>();
            var corners = new List<GeoPoint3>();
            bool closed = true;

            switch (entity)
            {
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    if (
                        region.GetRegionShape() is DxfRegionShape shape
                        && Math.Abs(shape.Normal.X) <= tolerance.EqualVector
                        && Math.Abs(shape.Normal.Y) <= tolerance.EqualVector
                    )
                    {
                        foreach (DxfRegionLoop loop in shape.Loops)
                        {
                            rings.Add((true, loop.Curves));
                        }
                    }

                    return rings;
                case DxfWipeout wipeout:
                    corners = CadGrips.WipeoutCorners(wipeout, out _);
                    break;
                case DxfPolyline3d polyline:
                    if (polyline.PolyType != DxfPoly3dType.SimplePoly)
                    {
                        return rings;
                    }

                    closed = polyline.Closed;

                    foreach (DxfPolylineVertex3d vertex in polyline)
                    {
                        corners.Add(vertex.Position);
                    }

                    break;
                default:
                    return null;
            }

            // In a view a 3DPOLY is as many lines, each of which climbs or not on its own, as AutoCAD 2021 takes them: a flat
            // square with a tail that climbs still bounds its area.
            bool apart = climb > 0.0 && entity is DxfPolyline3d;

            if (corners.Count < 2 || (!apart && corners.Any(p => Math.Abs(p.Z - corners[0].Z) > tolerance.EqualPoint)))
            {
                return rings;
            }

            var sides = new List<DxfCurve>(corners.Count);
            int count = closed ? corners.Count : corners.Count - 1;

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                GeoPoint3 from = corners[i];
                GeoPoint3 to = corners[(i + 1) % corners.Count];

                if (Math.Abs(to.X - from.X) > tolerance.EqualPoint || Math.Abs(to.Y - from.Y) > tolerance.EqualPoint)
                {
                    sides.Add(new DxfLine(from, to));
                }
            }

            rings.Add((closed, sides));
            return rings;
        }

        /// <summary>
        /// The loops of a REGION, a WIPEOUT or a 3DPOLY selected, one for each ring; the sides of an open 3DPOLY join the open
        /// objects selected. False for any other object.
        /// </summary>
        private static bool TryAddRingLoops(
            DxfEntity entity,
            string handle,
            Tolerance tolerance,
            double tol,
            List<CadBoundaryLoop> loops,
            List<OpenPiece> open
        )
        {
            List<(bool Closed, IReadOnlyList<DxfCurve> Curves)> rings = RingsOf(entity, tolerance);

            if (rings == null)
            {
                return false;
            }

            foreach ((bool closed, IReadOnlyList<DxfCurve> curves) in rings)
            {
                CadBoundaryLoop whole = curves.Count == 1 ? LoopOf(curves[0], tolerance, handle) : null;

                if (whole != null)
                {
                    whole.Selected = true;
                    loops.Add(whole);
                    continue;
                }

                // A 3D polyline's sides keep their heights, and are joined over no step.
                var pieces = curves
                    .Select(c => WithHeights(OpenPieceOf(c, tolerance, handle), c, false))
                    .Where(p => p != null)
                    .ToList();

                if (closed)
                {
                    int ignored = 0;
                    ChainOpenPieces(pieces, tolerance, tol, loops, ref ignored);
                }
                else
                {
                    open.AddRange(pieces);
                }
            }

            return true;
        }

        // The plan of a polyline in a tilted plane: its lines and elliptic arcs joined to a loop of their own where it is
        // closed, and with the open objects selected where it is not.
        private static void AddPlanParts(
            List<(DxfEntity Flat, DxfEntity Source)> parts,
            DxfEntity entity,
            string handle,
            Tolerance tolerance,
            double tol,
            bool closed,
            List<CadBoundaryLoop> loops,
            List<OpenPiece> open
        )
        {
            var pieces = new List<OpenPiece>(parts.Count);

            foreach ((DxfEntity part, DxfEntity source) in parts)
            {
                OpenPiece piece = WithHeights(
                    OpenPieceOf(part, tolerance, handle),
                    source,
                    entity is not DxfPolyline3d
                );

                if (piece != null)
                {
                    pieces.Add(piece);
                }
            }

            if (closed)
            {
                int ignored = 0;
                ChainOpenPieces(pieces, tolerance, tol, loops, ref ignored);
            }
            else
            {
                open.AddRange(pieces);
            }
        }

        /// <summary>
        /// The words a dimension is drawn with, the text of its block in the world, which AutoCAD 2021 keeps a hatch clear of
        /// as of any other text.
        /// </summary>
        private static IEnumerable<DxfEntity> WordsOf(DxfDimension dimension)
        {
            DxfBlockTableRecord picture = dimension.DimBlock;

            if (picture == null)
            {
                yield break;
            }

            GeoPoint3 at = dimension.DimBlockPosition;
            bool placed =
                Math.Abs(at.X) > Tolerance.Default.EqualPoint || Math.Abs(at.Y) > Tolerance.Default.EqualPoint;

            foreach (DxfEntity entity in picture)
            {
                if (entity.Visible && (entity is DxfMText || entity is DxfDBText))
                {
                    if (!placed)
                    {
                        yield return entity;
                        continue;
                    }

                    var moved = (DxfEntity)entity.Clone();
                    moved.TransformBy(GeoTransform3.Translation(new GeoVector3(at.X, at.Y, 0.0)));
                    yield return moved;
                }
            }
        }

        /// <summary>The words an object read as words (<see cref="IsWords"/>) holds: itself for a text.</summary>
        private static IEnumerable<DxfEntity> WordsIn(DxfEntity entity) =>
            entity is DxfDimension dimension ? WordsOf(dimension)
            : entity is DxfMLeader leader ? new DxfEntity[] { leader.MText }
            : new[] { entity };

        /// <summary>The boxes of a text, or of the words of a dimension or a multileader, with the handle of the object selected.</summary>
        internal static List<CadBoundaryLoop> TextLoopsOf(
            CadDocument document,
            DxfEntity entity,
            string sourceHandle,
            Tolerance tolerance
        )
        {
            var boxes = new List<CadBoundaryLoop>();
            foreach (DxfEntity word in WordsIn(entity))
            {
                CadBoundaryLoop box = TextBoxLoop(document, word, sourceHandle, tolerance);

                if (box != null)
                {
                    box.Selected = true;
                    boxes.Add(box);
                }
            }

            return boxes;
        }

        /// <summary>
        /// Whether an entity is read as words: a text, or a dimension or a multileader of text, of which only the words bound.
        /// </summary>
        internal static bool IsWords(DxfEntity entity) =>
            entity is DxfDBText
            || entity is DxfMText
            || entity is DxfDimension
            || (entity is DxfMLeader leader && leader.ContentType == DxfContentType.MTextContent);

        /// <summary>An XLINE or a RAY as an edge long enough to cross whatever it bounds; one that climbs bounds nothing.</summary>
        private static void AddEndless(
            GeoPoint3 through,
            GeoVector3 along,
            double from,
            string handle,
            Tolerance tolerance,
            List<Raw> raws
        )
        {
            if (Math.Abs(along.Z) <= tolerance.EqualVector)
            {
                var start = new GeoPoint2(through.X + from * along.X, through.Y + from * along.Y);
                var end = new GeoPoint2(through.X + EndlessReach * along.X, through.Y + EndlessReach * along.Y);
                raws.Add(new Raw(start, end, 0.0, handle) { FarStart = from < 0.0, FarEnd = true });
            }
        }

        private static void AddEdges(
            DxfEntity entity,
            string handle,
            Tolerance tolerance,
            double climb,
            List<Raw> raws,
            List<CurveSource> curves
        )
        {
            switch (OnTheFloor(entity, tolerance, climb))
            {
                case DxfLine line:
                    GeoLine2 l = line.ToGeoLine2(tolerance);
                    raws.Add(new Raw(l.StartPoint, l.EndPoint, 0.0, handle));
                    break;
                case DxfArc arc:
                    GeoArc2 a = arc.ToGeoArc2(tolerance);
                    AddArc(a.StartPoint, a.EndPoint, a.Center, a.Radius, a.StartAngle, a.SweptAngle, handle, raws);
                    break;
                case DxfCircle circle:
                    GeoCircle2 c = circle.ToGeoCircle2(tolerance);
                    var left = new GeoPoint2(c.Center.X - c.Radius, c.Center.Y);
                    var right = new GeoPoint2(c.Center.X + c.Radius, c.Center.Y);
                    raws.Add(new Raw(left, right, 1.0, handle));
                    raws.Add(new Raw(right, left, 1.0, handle));
                    break;
                case DxfPolyline polyline:
                    AddChain(
                        polyline.Closed
                            ? (IEnumerable<GeoEdge2>)polyline.ToGeoPolygonArc2(tolerance).GetEdges()
                            : polyline.ToGeoPolylineArc2(tolerance).GetEdges(),
                        handle,
                        raws
                    );
                    break;
                case DxfPolyline2d old:
                    AddChain(
                        old.Closed
                            ? (IEnumerable<GeoEdge2>)old.ToGeoPolygonArc2(tolerance).GetEdges()
                            : old.ToGeoPolylineArc2(tolerance).GetEdges(),
                        handle,
                        raws
                    );
                    break;
                case DxfEllipse ellipse:
                    if (!TryFlatEllipse(ellipse, out GeoEllipse3 flat3, out double pStart, out double pEnd, out _))
                    {
                        throw new InvalidOperationException(
                            CadTexts.Get("cmd.boundary-finder.ellipse-does-not-lie-in-the")
                        );
                    }

                    var flat2 = new GeoEllipse2(
                        new GeoPoint2(flat3.Center.X, flat3.Center.Y),
                        new GeoVector2(flat3.MajorAxis.X, flat3.MajorAxis.Y),
                        flat3.MajorRadius,
                        flat3.MinorRadius
                    );
                    curves.Add(CurveSource.ForEllipse(handle, flat3, flat2, pStart, pEnd, ellipse.Closed));
                    break;
                case DxfSpline spline:
                    GeoSpline2 s = ReadSpline(spline, tolerance, climb, out GeoSpline3 s3);
                    if (Math.Abs(s3.StartPoint.Z) > tolerance.EqualPoint)
                    {
                        s3 = s3.Translate(new GeoVector3(0.0, 0.0, -s3.StartPoint.Z));
                    }

                    bool splineClosed = spline.Closed || s3.StartPoint.IsEqualTo(s3.EndPoint, tolerance);
                    curves.Add(CurveSource.ForSpline(handle, s, s3, splineClosed));
                    break;
                case DxfXline xline:
                    AddEndless(xline.BasePoint, xline.UnitDir, -EndlessReach, handle, tolerance, raws);
                    break;
                case DxfRay ray:
                    AddEndless(ray.BasePoint, ray.UnitDir, 0.0, handle, tolerance, raws);
                    break;
                case DxfEntity other when RingsOf(other, tolerance, climb) is var rings && rings != null:
                    foreach (DxfCurve side in rings.SelectMany(r => r.Curves))
                    {
                        AddEdges(side, handle, tolerance, climb, raws, curves);
                    }

                    break;
            }
        }

        // From this many curves their crossings are found on every core at once: each curve's are its own.
        private const int ParallelCurves = 64;

        /// <summary>
        /// Emits chord <see cref="Raw"/> segments for each analytic curve, using <see cref="PieceBoxes"/> to intersect
        /// each curve only with plain edges and other curves whose bounding boxes meet its box (avoiding O(curves * (raws + curves))).
        /// </summary>
        private static void EmitCurveRaws(List<CurveSource> curves, List<Raw> raws, Tolerance tolerance, double tol)
        {
            int plainCount = raws.Count;
            PieceBoxes plainBoxes = curves.Count > 8 ? BuildRawBoxes(raws, plainCount, tol) : null;
            PieceBoxes curveBoxes = curves.Count > 8 ? BuildCurveBoxes(curves, tol) : null;
            var cuts = new List<double>[curves.Count];

            // By the block, so that Esc is asked for between two on the thread that may ask the host.
            for (int start = 0; start < curves.Count; start += ParallelCurves)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                int end = Math.Min(start + ParallelCurves, curves.Count);

                if (curves.Count < ParallelCurves)
                {
                    for (int i = start; i < end; i++)
                    {
                        cuts[i] = CutsOf(i);
                    }

                    continue;
                }

                try
                {
                    Parallel.For(start, end, i => cuts[i] = CutsOf(i));
                }
                catch (AggregateException e)
                {
                    ExceptionDispatchInfo.Capture(e.InnerExceptions[0]).Throw();
                }
            }

            for (int ci = 0; ci < curves.Count; ci++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                CurveSource curve = curves[ci];
                List<double> parameters = cuts[ci];
                int chords = ChordsOf(curve);

                if (parameters.Count == chords + 1)
                {
                    GeoPoint2 prev = curve.PointAt(0.0);

                    for (int k = 1; k <= chords; k++)
                    {
                        double u = (double)k / chords;
                        GeoPoint2 next = curve.PointAt(u);
                        raws.Add(new Raw(prev, next, 0.0, curve.Handle, curve, (double)(k - 1) / chords, u));
                        prev = next;
                    }

                    continue;
                }

                parameters.Sort();
                DropNearSamples(curve, parameters, chords, tol);
                PartPlaces(parameters, chords);
                double prevU = 0.0;
                GeoPoint2 prevPt = curve.PointAt(0.0);

                for (int k = 1; k < parameters.Count; k++)
                {
                    double u = parameters[k];

                    if (u > 1.0)
                    {
                        u = 1.0;
                    }

                    if (u - prevU <= 1E-9)
                    {
                        continue;
                    }

                    GeoPoint2 nextPt = curve.PointAt(u);
                    raws.Add(new Raw(prevPt, nextPt, 0.0, curve.Handle, curve, prevU, u));
                    prevU = u;
                    prevPt = nextPt;
                }

                if (1.0 - prevU > 1E-9)
                {
                    raws.Add(new Raw(prevPt, curve.PointAt(1.0), 0.0, curve.Handle, curve, prevU, 1.0));
                }
            }

            // Where one curve is cut: its chords' ends, and where it crosses the edges, the curves and itself.
            List<double> CutsOf(int ci)
            {
                CurveSource curve = curves[ci];
                double qMinX = curve.MinX - tol;
                double qMaxX = curve.MaxX + tol;
                double qMinY = curve.MinY - tol;
                double qMaxY = curve.MaxY + tol;

                int chords = ChordsOf(curve);
                var nearPlain = new List<int>(16);

                if (plainBoxes != null)
                {
                    plainBoxes.Near(qMinX, qMaxX, qMinY, qMaxY, nearPlain);
                }
                else
                {
                    for (int i = 0; i < plainCount; i++)
                    {
                        Raw r = raws[i];

                        if (r.MaxX >= qMinX && r.MinX <= qMaxX && r.MaxY >= qMinY && r.MinY <= qMaxY)
                        {
                            nearPlain.Add(i);
                        }
                    }
                }

                var nearCurves = new List<int>(8);

                if (curveBoxes != null)
                {
                    curveBoxes.Near(qMinX, qMaxX, qMinY, qMaxY, nearCurves);
                }
                else if (curves.Count > 1)
                {
                    for (int cj = 0; cj < curves.Count; cj++)
                    {
                        if (cj == ci)
                        {
                            continue;
                        }

                        CurveSource other = curves[cj];

                        if (other.MaxX >= qMinX && other.MinX <= qMaxX && other.MaxY >= qMinY && other.MinY <= qMaxY)
                        {
                            nearCurves.Add(cj);
                        }
                    }
                }

                bool hasOtherCurve = nearCurves.Count > 1 || (nearCurves.Count == 1 && nearCurves[0] != ci);

                var parameters = new List<double>(CurvePoints + 16);

                for (int k = 0; k <= chords; k++)
                {
                    parameters.Add((double)k / chords);
                }

                for (int i = 0; i < nearPlain.Count; i++)
                {
                    curve.AddIntersections(raws[nearPlain[i]].Edge, tolerance, parameters);
                }

                for (int i = 0; hasOtherCurve && i < nearCurves.Count; i++)
                {
                    int cj = nearCurves[i];

                    if (cj != ci)
                    {
                        curve.AddIntersections(curves[cj], tolerance, parameters);
                    }
                }

                if (curve.Spline2 != null)
                {
                    AddSelfCrossings(curve.Spline2, tol, parameters);
                }

                return parameters;
            }
        }

        /// <summary>
        /// Whether a strip from the point to far off along +X, -X, +Y or -Y meets the box of no edge, curve or INSERT, so that
        /// no face is round the point: the boundary of one would cross every way out. (A point in the aisle between two rows of
        /// 20 000 blocks has one, and is told so in a sixth of the time.) The INSERTs whose boxes are in a strip are expanded
        /// and their edges looked at, as the box of a block of dimensions reaches far past what it draws, where they are few
        /// beside all of them. Only for a search that closes no gaps.
        /// </summary>
        private static bool HasWayOut(Scene scene, GeoPoint2 point)
        {
            const double Far = 1E300;
            double tol = scene.Tol;

            // Corners within the tolerance of one another become one, so an edge may move that far.
            double half = 4.0 * tol;
            // The blocks' boxes with those of their rays and xlines, so that rows of rays do not stand in every strip.
            var boxes = new BlockBoxCache { Endless = true };
            var strips = new[]
            {
                new DisplayBox(point.X - half, point.Y - half, Far, point.Y + half),
                new DisplayBox(-Far, point.Y - half, point.X + half, point.Y + half),
                new DisplayBox(point.X - half, point.Y - half, point.X + half, Far),
                new DisplayBox(point.X - half, -Far, point.X + half, point.Y + half),
            };

            foreach (DisplayBox strip in strips)
            {
                if (
                    scene.PlainRaws.Exists(r => Meets(r.MinX, r.MinY, r.MaxX, r.MaxY, strip))
                    || scene.Curves.Exists(c => Meets(c.MinX, c.MinY, c.MaxX, c.MaxY, strip))
                )
                {
                    continue;
                }

                List<DxfBlockReference> inWay = scene
                    .DeferredInserts.Where(i => InsertMayOverlapBox(i, strip, tol, boxes))
                    .ToList();

                if (inWay.Count > Math.Max(NearInserts, scene.DeferredInserts.Count / 16))
                {
                    continue;
                }

                var raws = new List<Raw>();
                var curves = new List<CurveSource>();
                AppendInserts(
                    inWay,
                    scene.Hidden,
                    scene.Within,
                    scene.Tolerance,
                    scene.Climb,
                    tol,
                    raws,
                    curves,
                    null,
                    strip,
                    scene.BlockBoxCache,
                    scene.TextEntities != null
                );

                if (
                    !raws.Exists(r => Meets(r.MinX, r.MinY, r.MaxX, r.MaxY, strip))
                    && !curves.Exists(c => Meets(c.MinX, c.MinY, c.MaxX, c.MaxY, strip))
                )
                {
                    return true;
                }
            }

            return false;

            bool Meets(double minX, double minY, double maxX, double maxY, DisplayBox strip) =>
                maxX >= strip.MinX && minX <= strip.MaxX && maxY >= strip.MinY && minY <= strip.MaxY;
        }

        /// <summary>
        /// Necessary O(n) check for whether <paramref name="raws"/> (even after gap bridging up to <paramref name="expand"/>)
        /// can possibly enclose <paramref name="point"/>: every closed loop around <paramref name="point"/> must cross all
        /// four cardinal rays (-X, +X, -Y, +Y) from <paramref name="point"/>.
        /// </summary>
        private static bool PlainRawsMayEnclose(List<Raw> raws, GeoPoint2 point, double expand)
        {
            if (raws.Count < 2)
            {
                return false;
            }

            double px = point.X;
            double py = point.Y;
            bool left = false;
            bool right = false;
            bool bottom = false;
            bool top = false;

            for (int i = 0; i < raws.Count; i++)
            {
                Raw r = raws[i];

                if (r.MinY - expand <= py && r.MaxY + expand >= py)
                {
                    if (r.MinX - expand <= px)
                    {
                        left = true;
                    }

                    if (r.MaxX + expand >= px)
                    {
                        right = true;
                    }
                }

                if (r.MinX - expand <= px && r.MaxX + expand >= px)
                {
                    if (r.MinY - expand <= py)
                    {
                        bottom = true;
                    }

                    if (r.MaxY + expand >= py)
                    {
                        top = true;
                    }
                }

                if (left && right && bottom && top)
                {
                    return true;
                }
            }

            return false;
        }

        private static PieceBoxes BuildRawBoxes(List<Raw> raws, int count, double tol)
        {
            if (count == 0)
            {
                return null;
            }

            var minX = new double[count];
            var maxX = new double[count];
            var minY = new double[count];
            var maxY = new double[count];

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                Raw r = raws[i];
                minX[i] = r.MinX;
                maxX[i] = r.MaxX;
                minY[i] = r.MinY;
                maxY[i] = r.MaxY;
            }

            return BuildBoxes(minX, maxX, minY, maxY, tol);
        }

        private static PieceBoxes BuildCurveBoxes(List<CurveSource> curves, double tol)
        {
            int count = curves.Count;
            var minX = new double[count];
            var maxX = new double[count];
            var minY = new double[count];
            var maxY = new double[count];

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                CurveSource c = curves[i];
                minX[i] = c.MinX;
                maxX[i] = c.MaxX;
                minY[i] = c.MinY;
                maxY[i] = c.MaxY;
            }

            return BuildBoxes(minX, maxX, minY, maxY, tol);
        }

        private static PieceBoxes BuildBoxes(double[] minX, double[] maxX, double[] minY, double[] maxY, double tol)
        {
            int count = minX.Length;
            double allMinX = double.PositiveInfinity;
            double allMaxX = double.NegativeInfinity;
            double allMinY = double.PositiveInfinity;
            double allMaxY = double.NegativeInfinity;

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                if (minX[i] < allMinX)
                    allMinX = minX[i];
                if (maxX[i] > allMaxX)
                    allMaxX = maxX[i];
                if (minY[i] < allMinY)
                    allMinY = minY[i];
                if (maxY[i] > allMaxY)
                    allMaxY = maxY[i];
            }

            double spanX = allMaxX - allMinX;
            double spanY = allMaxY - allMinY;
            bool alongX = spanX >= spanY;
            double span = alongX ? spanX : spanY;
            double longer = Math.Max(8.0 * tol, span / Math.Max(4.0, Math.Sqrt(count)));
            return new PieceBoxes(minX, maxX, minY, maxY, alongX, longer);
        }

        private static void AddArc(
            GeoPoint2 start,
            GeoPoint2 end,
            GeoPoint2 centre,
            double radius,
            double from,
            double sweep,
            string handle,
            List<Raw> raws
        )
        {
            // An arc of more than half a turn is cut in two, so that each piece's tangent and bulge stay plain.
            if (Math.Abs(sweep) > Math.PI)
            {
                double half = from + sweep / 2.0;
                var middle = new GeoPoint2(centre.X + radius * Math.Cos(half), centre.Y + radius * Math.Sin(half));
                raws.Add(new Raw(start, middle, Math.Tan(sweep / 8.0), handle));
                raws.Add(new Raw(middle, end, Math.Tan(sweep / 8.0), handle));
                return;
            }

            raws.Add(new Raw(start, end, Math.Tan(sweep / 4.0), handle));
        }

        private static void AddChain(IEnumerable<GeoEdge2> edges, string handle, List<Raw> raws)
        {
            foreach (GeoEdge2 edge in edges)
            {
                if (edge.IsArc)
                {
                    GeoArc2 arc = edge.ToArc();
                    AddArc(
                        edge.StartPoint,
                        edge.EndPoint,
                        arc.Center,
                        arc.Radius,
                        arc.StartAngle,
                        arc.SweptAngle,
                        handle,
                        raws
                    );
                }
                else
                {
                    raws.Add(new Raw(edge.StartPoint, edge.EndPoint, 0.0, handle));
                }
            }
        }

        /// <summary>The exact analytic curve (ellipse/elliptic arc or NURBS spline) carried by chord segments during planar tracing.</summary>
        internal sealed class CurveSource
        {
            private CurveSource(
                string handle,
                GeoEllipse3? ellipse3,
                GeoEllipse2? ellipse2,
                double paramStart,
                double paramEnd,
                GeoSpline2 spline2,
                GeoSpline3 spline3,
                bool isClosed,
                double minX,
                double maxX,
                double minY,
                double maxY
            )
            {
                Handle = handle;
                Ellipse3 = ellipse3;
                Ellipse2 = ellipse2;
                ParamStart = paramStart;
                ParamEnd = paramEnd;
                Spline2 = spline2;
                Spline3 = spline3;
                IsClosed = isClosed;
                MinX = minX;
                MaxX = maxX;
                MinY = minY;
                MaxY = maxY;
            }

            public string Handle { get; }

            public GeoEllipse3? Ellipse3 { get; }

            public GeoEllipse2? Ellipse2 { get; }

            public double ParamStart { get; }

            public double ParamEnd { get; }

            public GeoSpline2 Spline2 { get; }

            public GeoSpline3 Spline3 { get; }

            public bool IsClosed { get; }

            public double MinX { get; }

            public double MaxX { get; }

            public double MinY { get; }

            public double MaxY { get; }

            public static CurveSource ForEllipse(
                string handle,
                GeoEllipse3 flat3,
                GeoEllipse2 flat2,
                double paramStart,
                double paramEnd,
                bool isClosed
            )
            {
                double mx = flat3.MajorAxis.X * flat3.MajorRadius;
                double my = flat3.MajorAxis.Y * flat3.MajorRadius;
                double kx = -flat3.MajorAxis.Y * flat3.MinorRadius;
                double ky = flat3.MajorAxis.X * flat3.MinorRadius;
                double hx = Math.Sqrt(mx * mx + kx * kx);
                double hy = Math.Sqrt(my * my + ky * ky);
                return new CurveSource(
                    handle,
                    flat3,
                    flat2,
                    paramStart,
                    paramEnd,
                    null,
                    null,
                    isClosed,
                    flat3.Center.X - hx,
                    flat3.Center.X + hx,
                    flat3.Center.Y - hy,
                    flat3.Center.Y + hy
                );
            }

            public static CurveSource ForSpline(string handle, GeoSpline2 spline2, GeoSpline3 spline3, bool isClosed)
            {
                GeoRectangle2 box = spline2.GetAabb();
                return new CurveSource(
                    handle,
                    null,
                    null,
                    0.0,
                    1.0,
                    spline2,
                    spline3,
                    isClosed,
                    box.LowerLeft.X,
                    box.UpperRight.X,
                    box.LowerLeft.Y,
                    box.UpperRight.Y
                );
            }

            public GeoPoint2 PointAt(double u)
            {
                if (Ellipse2 is GeoEllipse2 e2)
                {
                    double t = ParamStart + u * (ParamEnd - ParamStart);
                    double norm = (t / (2.0 * Math.PI)) % 1.0;

                    if (norm < 0.0)
                    {
                        norm += 1.0;
                    }

                    return e2.GetPointAtParameter(norm);
                }

                return Spline2.GetPointAtParameter(u);
            }

            public void AddIntersections(GeoEdge2 edge, Tolerance tolerance, List<double> into)
            {
                try
                {
                    IReadOnlyList<GeoPoint2> hits = Ellipse2 is GeoEllipse2 e2
                        ? e2.GetIntersections(edge, tolerance)
                        : Spline2.GetIntersections(edge, tolerance);

                    if (hits != null)
                    {
                        foreach (GeoPoint2 pt in hits)
                        {
                            AddHitParameter(pt, tolerance, into);
                        }
                    }
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { }
            }

            public void AddIntersections(CurveSource other, Tolerance tolerance, List<double> into)
            {
                try
                {
                    IReadOnlyList<GeoPoint2> hits;

                    if (Ellipse2 is GeoEllipse2 e2)
                    {
                        hits = other.Ellipse2 is GeoEllipse2 oe2
                            ? e2.GetIntersections(oe2, tolerance)
                            : other.Spline2.GetIntersections(e2, tolerance);
                    }
                    else
                    {
                        hits = other.Ellipse2 is GeoEllipse2 oe2
                            ? Spline2.GetIntersections(oe2, tolerance)
                            : Spline2.GetIntersections(other.Spline2, tolerance);
                    }

                    if (hits != null)
                    {
                        foreach (GeoPoint2 pt in hits)
                        {
                            AddHitParameter(pt, tolerance, into);
                        }
                    }
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { }
            }

            private void AddHitParameter(GeoPoint2 pt, Tolerance tolerance, List<double> into)
            {
                if (Ellipse2 is GeoEllipse2 e2)
                {
                    double t = e2.GetParameterAtPoint(pt) * (2.0 * Math.PI);

                    if (IsClosed)
                    {
                        double u = t / (2.0 * Math.PI);

                        if (u > 1E-9 && u < 1.0 - 1E-9)
                        {
                            into.Add(u);
                        }

                        return;
                    }

                    double shift = Math.Ceiling((ParamStart - 1E-7 - t) / (2.0 * Math.PI));
                    t += shift * 2.0 * Math.PI;

                    if (t >= ParamStart - 1E-7 && t <= ParamEnd + 1E-7)
                    {
                        double u = (t - ParamStart) / (ParamEnd - ParamStart);

                        if (u > 1E-9 && u < 1.0 - 1E-9)
                        {
                            into.Add(u);
                        }
                    }

                    return;
                }

                double su = Spline2.GetParameterAtPoint(pt, tolerance);

                if (!double.IsNaN(su) && su > 1E-9 && su < 1.0 - 1E-9)
                {
                    into.Add(su);
                }
            }
        }

        /// <summary>An edge of an object: a line, or an arc of a bulge of half a turn at most; and where it is cut.</summary>
        internal sealed class Raw
        {
            public Raw(
                GeoPoint2 start,
                GeoPoint2 end,
                double bulge,
                string source,
                CurveSource curve = null,
                double param0 = 0.0,
                double param1 = 0.0
            )
            {
                Start = start;
                End = end;
                Bulge = bulge;
                Source = source;
                Curve = curve;
                Param0 = param0;
                Param1 = param1;
                GeoPoint2 centre = default;
                double radius = 0.0;
                double from = 0.0;
                double sweep = 0.0;
                IsArc = IsArcBulge(bulge) && Arc(start, end, bulge, out centre, out radius, out from, out sweep);
                Centre = centre;
                Radius = radius;
                From = from;
                Sweep = sweep;

                // The box of the arc's chord, widened by how far it bows: enough to find its neighbours.
                double bow = IsArc ? Math.Abs(bulge) * start.DistanceTo(end) / 2.0 : 0.0;
                MinX = Math.Min(start.X, end.X) - bow;
                MaxX = Math.Max(start.X, end.X) + bow;
                MinY = Math.Min(start.Y, end.Y) - bow;
                MaxY = Math.Max(start.Y, end.Y) + bow;
            }

            public GeoPoint2 Start { get; }

            public GeoPoint2 End { get; }

            public double Bulge { get; }

            public string Source { get; }

            public CurveSource Curve { get; }

            public double Param0 { get; }

            public double Param1 { get; }

            /// <summary>Whether the start stands for no end: an XLINE runs on past it.</summary>
            public bool FarStart { get; set; }

            /// <summary>Whether the end stands for no end: an XLINE or a RAY runs on past it.</summary>
            public bool FarEnd { get; set; }

            /// <summary>Whether a chord of a curve crosses another edge between their corners, where the curve may not.</summary>
            public bool Crossed { get; set; }

            public bool IsArc { get; }

            public GeoPoint2 Centre { get; }

            public double Radius { get; }

            public double From { get; }

            public double Sweep { get; }

            public double MinX { get; }

            public double MaxX { get; }

            public double MinY { get; }

            public double MaxY { get; }

            public List<KeyValuePair<double, GeoPoint2>> Cuts { get; } = new List<KeyValuePair<double, GeoPoint2>>();

            public GeoEdge2 Edge => new GeoEdge2(Start, End, Bulge);

            /// <summary>The point at a parameter from nought at the start to 1 at the end.</summary>
            public GeoPoint2 At(double t)
            {
                if (!IsArc)
                {
                    return new GeoPoint2(Start.X + (End.X - Start.X) * t, Start.Y + (End.Y - Start.Y) * t);
                }

                double angle = From + Sweep * t;
                return new GeoPoint2(Centre.X + Radius * Math.Cos(angle), Centre.Y + Radius * Math.Sin(angle));
            }

            /// <summary>The parameter of the point of the edge nearest a point, and how far that is.</summary>
            public double Nearest(GeoPoint2 point, out double distance)
            {
                double t;

                if (!IsArc)
                {
                    double dx = End.X - Start.X;
                    double dy = End.Y - Start.Y;
                    double length = dx * dx + dy * dy;
                    t =
                        length == 0.0
                            ? 0.0
                            : Math.Max(
                                0.0,
                                Math.Min(1.0, ((point.X - Start.X) * dx + (point.Y - Start.Y) * dy) / length)
                            );
                }
                else
                {
                    double angle = Math.Atan2(point.Y - Centre.Y, point.X - Centre.X);
                    double turn = Sweep > 0.0 ? angle - From : From - angle;
                    turn = turn % (2.0 * Math.PI);
                    turn = turn < 0.0 ? turn + 2.0 * Math.PI : turn;
                    double sweep = Math.Abs(Sweep);

                    // Past the end, the nearer end of the two.
                    t = turn <= sweep ? turn / sweep : (turn - sweep < 2.0 * Math.PI - turn ? 1.0 : 0.0);
                }

                distance = At(t).DistanceTo(point);
                return t;
            }
        }

        /// <summary>A face traced: its pieces in order, its signed area, the group of connected objects it belongs to.</summary>
        internal sealed partial class Cycle
        {
            public List<GeoPoint2> Vertices { get; } = new List<GeoPoint2>();

            public List<double> Bulges { get; } = new List<double>();

            public List<string> Sources { get; } = new List<string>();

            public List<(Piece Piece, bool Forward)> Steps { get; } = new List<(Piece, bool)>();

            public double Area { get; set; }

            public int Component { get; set; }

            public IReadOnlyList<GeoPoint2> Outline { get; set; }

            /// <summary>The loop of the face; an island's outline turned to run counter-clockwise.</summary>
            public CadBoundaryLoop ToLoop(bool reverse, Tolerance tolerance)
            {
                var sources = new List<string>();

                foreach (string source in Sources)
                {
                    // The edge that closes a gap belongs to no object.
                    if (source.Length > 0 && !sources.Contains(source, StringComparer.OrdinalIgnoreCase))
                    {
                        sources.Add(source);
                    }
                }

                if (Steps.Exists(s => s.Piece.Curve != null))
                {
                    CadBoundaryLoop analytic = TryAnalyticLoop(reverse, sources, tolerance);

                    if (analytic != null)
                    {
                        return analytic;
                    }
                }

                List<GeoPoint2> vertices = Vertices;
                List<double> bulges = Bulges;

                if (reverse)
                {
                    int n = vertices.Count;
                    vertices = Enumerable.Range(0, n).Select(i => Vertices[(n - i) % n]).ToList();
                    bulges = Enumerable.Range(0, n).Select(i => -Bulges[(2 * n - i - 1) % n]).ToList();
                }

                return Corners(vertices, bulges, sources.AsReadOnly());
            }

            private CadBoundaryLoop TryAnalyticLoop(bool reverse, List<string> sources, Tolerance tolerance)
            {
                int count = Steps.Count;

                if (count == 0)
                {
                    return null;
                }

                var ordered = new List<(Piece Piece, bool Forward)>(count);

                if (reverse)
                {
                    for (int i = count - 1; i >= 0; i--)
                    {
                        ordered.Add((Steps[i].Piece, !Steps[i].Forward));
                    }
                }
                else
                {
                    ordered.AddRange(Steps);
                }

                // Merge consecutive steps belonging to the same analytic curve (including across the 0/1 seam of closed curves).
                var runs = new List<CycleRun>();

                foreach ((Piece piece, bool forward) in ordered)
                {
                    if (piece.Curve == null)
                    {
                        GeoPoint2 from = forward ? piece.P0 : piece.P1;
                        GeoPoint2 to = forward ? piece.P1 : piece.P0;
                        double bulge = forward ? piece.Bulge : -piece.Bulge;
                        runs.Add(CycleRun.Plain(from, to, bulge));
                        continue;
                    }

                    double u0 = forward ? piece.Param0 : piece.Param1;
                    double u1 = forward ? piece.Param1 : piece.Param0;

                    if (runs.Count > 0)
                    {
                        CycleRun prev = runs[runs.Count - 1];

                        if (ReferenceEquals(prev.Curve, piece.Curve) && prev.Forward == forward)
                        {
                            double prevEndMod = prev.U1 - Math.Floor(prev.U1);

                            if (Math.Abs(prev.U1 - u0) <= 1E-5)
                            {
                                prev.U1 = u1;
                                continue;
                            }

                            if (piece.Curve.IsClosed)
                            {
                                if (forward && Math.Abs(prev.U1 - 1.0) <= 1E-5 && Math.Abs(u0) <= 1E-5)
                                {
                                    prev.U1 = 1.0 + u1;
                                    continue;
                                }

                                if (forward && prev.U1 > 1.0 && Math.Abs(prevEndMod - u0) <= 1E-5)
                                {
                                    prev.U1 = Math.Floor(prev.U1) + u1;
                                    continue;
                                }

                                if (!forward && Math.Abs(prev.U1) <= 1E-5 && Math.Abs(u0 - 1.0) <= 1E-5)
                                {
                                    prev.U1 = u1 - 1.0;
                                    continue;
                                }

                                if (!forward && prev.U1 < 0.0 && Math.Abs(prev.U1 + 1.0 - u0) <= 1E-5)
                                {
                                    prev.U1 = u1 - 1.0;
                                    continue;
                                }
                            }
                        }
                    }

                    runs.Add(CycleRun.Curved(piece.Curve, forward, u0, u1));
                }

                // Wrap-merge across the cycle seam if first and last runs continue monotonically on the same curve.
                if (
                    runs.Count > 1
                    && runs[0].Curve != null
                    && ReferenceEquals(runs[0].Curve, runs[runs.Count - 1].Curve)
                )
                {
                    CycleRun first = runs[0];
                    CycleRun last = runs[runs.Count - 1];

                    if (first.Forward == last.Forward)
                    {
                        if (Math.Abs(last.U1 - first.U0) <= 1E-5)
                        {
                            first.U0 = last.U0;
                            runs.RemoveAt(runs.Count - 1);
                        }
                        else if (first.Curve.IsClosed)
                        {
                            if (first.Forward && Math.Abs(last.U1 - 1.0) <= 1E-5 && Math.Abs(first.U0) <= 1E-5)
                            {
                                first.U0 = last.U0 - 1.0;
                                runs.RemoveAt(runs.Count - 1);
                            }
                            else if (!first.Forward && Math.Abs(last.U1) <= 1E-5 && Math.Abs(first.U0 - 1.0) <= 1E-5)
                            {
                                first.U0 = last.U0 + 1.0;
                                runs.RemoveAt(runs.Count - 1);
                            }
                        }
                    }
                }

                MeetSplines(runs);

                // Single closed analytic curve covering its full [0, 1] domain (whole ellipse or closed spline).
                CurveSource singleCurve = runs[0].Curve;

                if (
                    singleCurve != null
                    && singleCurve.IsClosed
                    && runs.All(r => ReferenceEquals(r.Curve, singleCurve))
                    && Math.Abs(runs.Sum(r => Math.Abs(r.U1 - r.U0)) - 1.0) <= 1E-4
                )
                {
                    IReadOnlyList<GeoPoint2> outline = reverse ? Outline.Reverse().ToList().AsReadOnly() : Outline;

                    if (singleCurve.Ellipse3 is GeoEllipse3 wholeEllipse)
                    {
                        return new CadBoundaryLoop(
                            Array.Empty<GeoPoint2>(),
                            Array.Empty<double>(),
                            wholeEllipse,
                            outline,
                            sources.AsReadOnly(),
                            wholeEllipse.Area
                        );
                    }

                    GeoSpline3 fullSpline = singleCurve.Spline3;

                    if (fullSpline != null && fullSpline.StartPoint.IsEqualTo(fullSpline.EndPoint, tolerance))
                    {
                        GeoSpline3 oriented = runs[0].Forward ? fullSpline : fullSpline.Reverse();
                        return new CadBoundaryLoop(
                            Array.Empty<GeoPoint2>(),
                            Array.Empty<double>(),
                            oriented,
                            outline,
                            sources.AsReadOnly(),
                            Math.Abs(Signed(outline, null))
                        );
                    }
                }

                // Composite loop: emit exact GeoEdge3 for lines/arcs, CadEllipticArcEdge (72=3) for partial ellipses,
                // and exact GeoSpline3 (sub-splines via Split) for splines.
                var up = new GeoVector3(0.0, 0.0, 1.0);
                var edges = new List<object>(runs.Count);

                try
                {
                    foreach (CycleRun run in runs)
                    {
                        if (run.Curve == null)
                        {
                            var from = new GeoPoint3(run.From.X, run.From.Y, 0.0);
                            var to = new GeoPoint3(run.To.X, run.To.Y, 0.0);
                            edges.Add(
                                IsArcBulge(run.Bulge) ? new GeoEdge3(from, to, run.Bulge, up) : new GeoEdge3(from, to)
                            );
                            continue;
                        }

                        if (run.Curve.Ellipse3 is GeoEllipse3 ell3)
                        {
                            double uLo = Math.Min(run.U0, run.U1);
                            double uHi = Math.Max(run.U0, run.U1);

                            if (uHi - uLo <= 1E-7)
                            {
                                continue;
                            }

                            double span = run.Curve.ParamEnd - run.Curve.ParamStart;
                            double pFrom = run.Curve.ParamStart + uLo * span;
                            double pTo = run.Curve.ParamStart + uHi * span;
                            edges.Add(new CadEllipticArcEdge(ell3, pFrom, pTo, run.Forward));
                            continue;
                        }

                        GeoSpline3 full = run.Curve.Spline3;

                        if (full == null)
                        {
                            return null;
                        }

                        AddSubSplines(full, run.U0, run.U1, run.Forward, edges);
                    }

                    if (edges.Count == 0)
                    {
                        return null;
                    }

                    // Verify consecutive analytic edge endpoints meet within the session tolerance (no fixed snap).
                    double gapLimit = Math.Max(tolerance.EqualPoint, 1E-6);

                    for (int i = 0; i < edges.Count; i++)
                    {
                        if (
                            !TryEdgeEndpoints(edges[i], out _, out GeoPoint3 curEnd)
                            || !TryEdgeEndpoints(edges[(i + 1) % edges.Count], out GeoPoint3 nextStart, out _)
                            || curEnd.DistanceTo(nextStart) > gapLimit
                        )
                        {
                            return null;
                        }
                    }

                    // Verify DxfHatch accepts the reconstructed edge loop cleanly before committing to it.
                    var probe = new DxfHatch();
                    probe.AppendLoop(CadHatchBoundaries.BuildEdgeLoop(DxfHatchLoopTypes.External, edges));
                    double area = probe.Area;
                    IReadOnlyList<GeoPoint2> outline = reverse ? Outline.Reverse().ToList().AsReadOnly() : Outline;

                    return new CadBoundaryLoop(
                        Array.Empty<GeoPoint2>(),
                        Array.Empty<double>(),
                        null,
                        outline,
                        sources.AsReadOnly(),
                        area > 0.0 ? area : Math.Abs(Signed(outline, null))
                    )
                    {
                        Edges = edges.AsReadOnly(),
                    };
                }
                catch (Exception e)
                    when (e is ArgumentException || e is InvalidOperationException || e is ArgumentOutOfRangeException)
                {
                    return null;
                }
            }

            private static void AddSubSplines(GeoSpline3 full, double u0, double u1, bool forward, List<object> edges)
            {
                double lo = Math.Min(u0, u1);
                double hi = Math.Max(u0, u1);

                if (hi - lo <= 1E-7)
                {
                    return;
                }

                // A closed spline run that crosses the 0/1 seam splits cleanly into two sub-splines in [0, 1].
                if (lo < -1E-7)
                {
                    GeoSpline3 tail = SubSpline(full, Math.Max(0.0, lo + 1.0), 1.0);
                    GeoSpline3 head = SubSpline(full, 0.0, Math.Min(1.0, hi));

                    if (forward)
                    {
                        edges.Add(tail);
                        edges.Add(head);
                    }
                    else
                    {
                        edges.Add(head.Reverse());
                        edges.Add(tail.Reverse());
                    }

                    return;
                }

                if (hi > 1.0 + 1E-7)
                {
                    GeoSpline3 tail = SubSpline(full, Math.Max(0.0, lo), 1.0);
                    GeoSpline3 head = SubSpline(full, 0.0, Math.Min(1.0, hi - 1.0));

                    if (forward)
                    {
                        edges.Add(tail);
                        edges.Add(head);
                    }
                    else
                    {
                        edges.Add(head.Reverse());
                        edges.Add(tail.Reverse());
                    }

                    return;
                }

                GeoSpline3 part = SubSpline(full, Math.Max(0.0, lo), Math.Min(1.0, hi));
                edges.Add(forward ? part : part.Reverse());
            }

            private static bool TryEdgeEndpoints(object edge, out GeoPoint3 start, out GeoPoint3 end)
            {
                switch (edge)
                {
                    case CadEllipticArcEdge ellArc:
                        start = ellArc.StartPoint;
                        end = ellArc.EndPoint;
                        return true;
                    case GeoSpline3 spline:
                        start = spline.StartPoint;
                        end = spline.EndPoint;
                        return true;
                    case GeoEdge3 ge:
                        start = ge.StartPoint;
                        end = ge.EndPoint;
                        return true;
                    case GeoLine3 line:
                        start = line.StartPoint;
                        end = line.EndPoint;
                        return true;
                    case GeoArc3 arc:
                        start = arc.StartPoint;
                        end = arc.EndPoint;
                        return true;
                    default:
                        start = default;
                        end = default;
                        return false;
                }
            }

            private static GeoSpline3 SubSpline(GeoSpline3 full, double lo, double hi)
            {
                if (lo <= 1E-7 && hi >= 1.0 - 1E-7)
                {
                    return full;
                }

                GeoSpline3 trimmed = full;

                if (hi < 1.0 - 1E-7)
                {
                    trimmed = trimmed.Split(hi)[0];
                }

                if (lo > 1E-7)
                {
                    double scaled = hi < 1.0 - 1E-7 ? lo / hi : lo;
                    trimmed = trimmed.Split(scaled)[1];
                }

                return trimmed;
            }

            private sealed class CycleRun
            {
                public CurveSource Curve { get; private set; }

                public bool Forward { get; private set; }

                public double U0 { get; set; }

                public double U1 { get; set; }

                public GeoPoint2 From { get; private set; }

                public GeoPoint2 To { get; private set; }

                public double Bulge { get; private set; }

                public static CycleRun Plain(GeoPoint2 from, GeoPoint2 to, double bulge) =>
                    new CycleRun
                    {
                        From = from,
                        To = to,
                        Bulge = bulge,
                    };

                public static CycleRun Curved(CurveSource curve, bool forward, double u0, double u1) =>
                    new CycleRun
                    {
                        Curve = curve,
                        Forward = forward,
                        U0 = u0,
                        U1 = u1,
                    };
            }
        }

        /// <summary>The arrangement: corners merged within the tolerance, pieces between them, and the faces they close.</summary>
        private sealed partial class Graph
        {
            private readonly double _tol;
            private readonly List<GeoPoint2> _nodes = new List<GeoPoint2>();
            private readonly Dictionary<(long, long), List<int>> _cells = new Dictionary<(long, long), List<int>>();
            private readonly List<Piece> _pieces = new List<Piece>();
            private double _originX;
            private double _originY;
            private bool _hasOrigin;

            public Graph(double tol)
            {
                _tol = tol;
            }

            public bool Build(
                List<Raw> raws,
                double gap,
                double pixel,
                int alreadyCutPrefix = 0,
                bool? prefixAlongX = null
            )
            {
                bool alongX = SweepsAlongX(raws);

                if (alreadyCutPrefix > 0 && alreadyCutPrefix < raws.Count)
                {
                    if (prefixAlongX.HasValue && prefixAlongX.Value == alongX)
                    {
                        CutIncremental(raws, alreadyCutPrefix, alongX);
                    }
                    else
                    {
                        for (int i = 0; i < alreadyCutPrefix; i++)
                        {
                            CadProgressMeter.Current?.ThrowIfCancelled();
                            raws[i].Cuts.Clear();
                        }

                        Cut(raws, alongX);
                    }
                }
                else if (alreadyCutPrefix == 0)
                {
                    Cut(raws, alongX);
                }

                PartChords(raws, alongX);

                // The first piece between two corners, and the others of the pair where more than one lies between them.
                var seen = new Dictionary<(int, int), Piece>();
                var seenMore = new Dictionary<(int, int), List<Piece>>();
                // Where an XLINE or a RAY is cut off, which HPGAPTOL takes for no loose end.
                var endless = new HashSet<int>();

                foreach (Raw raw in raws)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    List<KeyValuePair<double, GeoPoint2>> cuts;

                    // An edge nothing cuts, nearly every edge of a long chain, is its start and its end.
                    if (raw.Cuts.Count == 0)
                    {
                        cuts = new List<KeyValuePair<double, GeoPoint2>>(2)
                        {
                            new KeyValuePair<double, GeoPoint2>(0.0, raw.Start),
                            new KeyValuePair<double, GeoPoint2>(1.0, raw.End),
                        };
                    }
                    else
                    {
                        cuts = new List<KeyValuePair<double, GeoPoint2>>(raw.Cuts)
                        {
                            new KeyValuePair<double, GeoPoint2>(0.0, raw.Start),
                            new KeyValuePair<double, GeoPoint2>(1.0, raw.End),
                        };
                        cuts.Sort(
                            (x, y) =>
                                x.Key.CompareTo(y.Key) != 0 ? x.Key.CompareTo(y.Key)
                                : x.Value.X.CompareTo(y.Value.X) != 0 ? x.Value.X.CompareTo(y.Value.X)
                                : x.Value.Y.CompareTo(y.Value.Y)
                        );
                    }

                    int last = Node(cuts[0].Value);
                    double lastT = 0.0;

                    if (raw.FarStart)
                    {
                        endless.Add(last);
                    }

                    for (int i = 1; i < cuts.Count; i++)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        int next = Node(cuts[i].Value);

                        if (next == last)
                        {
                            continue;
                        }

                        double bulge = raw.IsArc ? Math.Tan(raw.Sweep * (cuts[i].Key - lastT) / 4.0) : 0.0;
                        double p0 = raw.Curve != null ? raw.Param0 + (raw.Param1 - raw.Param0) * lastT : 0.0;
                        double p1 = raw.Curve != null ? raw.Param0 + (raw.Param1 - raw.Param0) * cuts[i].Key : 0.0;
                        var piece = new Piece(
                            last,
                            next,
                            _nodes[last],
                            _nodes[next],
                            bulge,
                            raw.Source,
                            raw.Curve,
                            p0,
                            p1
                        );
                        var key = (Math.Min(last, next), Math.Max(last, next));

                        // A piece lying on one kept already, as two lines drawn over each other, is kept once.
                        if (!seen.TryGetValue(key, out Piece kept))
                        {
                            seen.Add(key, piece);
                            _pieces.Add(piece);
                        }
                        else if (
                            kept.Middle.DistanceTo(piece.Middle) > _tol
                            && !(
                                seenMore.TryGetValue(key, out List<Piece> others)
                                && others.Exists(p => p.Middle.DistanceTo(piece.Middle) <= _tol)
                            )
                        )
                        {
                            if (others == null)
                            {
                                seenMore.Add(key, others = new List<Piece>());
                            }

                            others.Add(piece);
                            _pieces.Add(piece);
                        }

                        last = next;
                        lastT = cuts[i].Key;
                    }

                    if (raw.FarEnd)
                    {
                        endless.Add(last);
                    }
                }

                if (gap > _tol)
                {
                    Bridge(gap, pixel, endless);
                }

                Prune();
                return alongX;
            }

            /// <summary>
            /// Joins the loose ends no further apart than the gap, as AutoCAD closes them, by straight pieces of no object: the end
            /// of a line is taken on along its own direction, and it closes where that reaches another piece (the middle of a
            /// line, so that a line standing 2 off the middle of another is joined to it at the foot of its own direction), or
            /// where it meets the way another loose end goes on (two lines whose ends are 3 apart across a corner meet at the
            /// corner), or the other loose end itself; and two loose ends that are not so met are joined directly. The nearest
            /// bridge is made first and each end serves once. The ends are swept along the axis they spread over more, the fewer
            /// pairs.
            /// </summary>
            private void Bridge(double gap, double pixel, HashSet<int> endless)
            {
                // How far a way on may go to meet a piece, or the other way on: twice the gap and a pixel; the shorter of two ways
                // that meet, and two ends facing each other, a gap and half a pixel.
                double reachMax = 2.0 * gap + pixel;
                double joinMax = gap + pixel / 2.0;
                var degree = new int[_nodes.Count];

                foreach (Piece piece in _pieces)
                {
                    degree[piece.A]++;
                    degree[piece.B]++;
                }

                var ends = new List<int>();

                for (int n = 0; n < degree.Length; n++)
                {
                    if (degree[n] == 1 && !endless.Contains(n))
                    {
                        ends.Add(n);
                    }
                }

                bool alongX =
                    ends.Count == 0
                    || ends.Max(n => _nodes[n].X) - ends.Min(n => _nodes[n].X)
                        >= ends.Max(n => _nodes[n].Y) - ends.Min(n => _nodes[n].Y);
                Func<int, double> along = alongX ? (Func<int, double>)(n => _nodes[n].X) : n => _nodes[n].Y;
                ends.Sort((a, b) => along(a) != along(b) ? along(a).CompareTo(along(b)) : a.CompareTo(b));

                // Every way an end could be closed: Kind 0 the straight piece to another end, 1 a line gone on to another piece, 2
                // two lines gone on to where they meet. Cost is how far the end goes (the longer of the two for kind 2).
                var bridges = new List<(long Cost, int Kind, int A, int B, GeoPoint2 Point)>();

                var straightPairs = new HashSet<(int, int)>();

                foreach (Piece piece in _pieces)
                {
                    if (!IsArcBulge(piece.Bulge))
                    {
                        straightPairs.Add((Math.Min(piece.A, piece.B), Math.Max(piece.A, piece.B)));
                    }
                }

                for (int i = 0; i < ends.Count; i++)
                {
                    for (int j = i + 1; j < ends.Count && along(ends[j]) - along(ends[i]) <= joinMax; j++)
                    {
                        int lo = Math.Min(ends[i], ends[j]);
                        int hi = Math.Max(ends[i], ends[j]);

                        if (straightPairs.Contains((lo, hi)))
                        {
                            continue;
                        }

                        double distance = _nodes[ends[i]].DistanceTo(_nodes[ends[j]]);

                        if (distance <= joinMax)
                        {
                            bridges.Add((Round(distance), 0, lo, hi, default));
                        }
                    }
                }

                Dictionary<int, GeoEdge2> rays = Rays(new HashSet<int>(ends), reachMax);
                var tolerance = new Tolerance(_tol, 1E-9);

                // The pieces a way on may reach, their boxes made once.
                Piece[] pieces = _pieces.ToArray();
                var boxes = new PieceBoxes(pieces, alongX, Math.Max(8.0 * reachMax, 8.0 * _tol));
                var found = new List<int>();

                foreach (int end in ends)
                {
                    if (!rays.TryGetValue(end, out GeoEdge2 ray))
                    {
                        continue;
                    }

                    PieceBoxes.BoxOf(
                        ray.StartPoint,
                        ray.EndPoint,
                        ray.Bulge,
                        out double rayMinX,
                        out double rayMaxX,
                        out double rayMinY,
                        out double rayMaxY
                    );
                    boxes.Near(rayMinX - _tol, rayMaxX + _tol, rayMinY - _tol, rayMaxY + _tol, found);

                    foreach (int p in found)
                    {
                        Piece body = pieces[p];

                        if (body.A == end || body.B == end)
                        {
                            continue;
                        }

                        foreach (
                            GeoPoint2 hit in new GeoEdge2(body.P0, body.P1, body.Bulge).GetIntersections(ray, tolerance)
                        )
                        {
                            double reach = _nodes[end].DistanceTo(hit);

                            if (reach > _tol && reach <= reachMax && !FacesAnEnd(rays, body, hit, ray))
                            {
                                bridges.Add((Round(reach), 1, end, body.A, hit));
                            }
                        }
                    }
                }

                // Two ways on can meet only where their ends are no further apart than twice the gap: the ends are sorted, so the
                // pairs are those within a window.
                for (int i = 0; i < ends.Count; i++)
                {
                    if (!rays.TryGetValue(ends[i], out GeoEdge2 ray))
                    {
                        continue;
                    }

                    for (int j = i + 1; j < ends.Count && along(ends[j]) - along(ends[i]) <= 2.0 * reachMax + _tol; j++)
                    {
                        if (
                            !rays.TryGetValue(ends[j], out GeoEdge2 onward)
                            || _nodes[ends[i]].DistanceTo(_nodes[ends[j]]) > 2.0 * reachMax + _tol
                        )
                        {
                            continue;
                        }

                        int first = Math.Min(ends[i], ends[j]);
                        int second = Math.Max(ends[i], ends[j]);

                        foreach (GeoPoint2 hit in ray.GetIntersections(onward, tolerance))
                        {
                            double near = _nodes[ends[i]].DistanceTo(hit);
                            double far = _nodes[ends[j]].DistanceTo(hit);

                            if (near > _tol && far > _tol && Math.Min(near, far) <= joinMax)
                            {
                                bridges.Add((Round(Math.Max(near, far)), 2, first, second, hit));
                            }
                        }
                    }
                }

                bridges.Sort(
                    (x, y) =>
                        x.Cost != y.Cost ? x.Cost.CompareTo(y.Cost)
                        : x.Kind != y.Kind ? x.Kind.CompareTo(y.Kind)
                        : x.A != y.A ? x.A.CompareTo(y.A)
                        : x.B != y.B ? x.B.CompareTo(y.B)
                        : x.Point.X != y.Point.X ? x.Point.X.CompareTo(y.Point.X)
                        : x.Point.Y.CompareTo(y.Point.Y)
                );
                var joined = new HashSet<int>();
                var meets = new HashSet<int>(ends);

                foreach ((long Cost, int Kind, int A, int B, GeoPoint2 Point) bridge in bridges)
                {
                    if (joined.Contains(bridge.A))
                    {
                        continue;
                    }

                    if (bridge.Kind == 0)
                    {
                        if (joined.Contains(bridge.B))
                        {
                            continue;
                        }

                        joined.Add(bridge.A);
                        joined.Add(bridge.B);
                        _pieces.Add(
                            new Piece(bridge.A, bridge.B, _nodes[bridge.A], _nodes[bridge.B], 0.0, string.Empty)
                        );
                    }
                    else if (bridge.Kind == 1)
                    {
                        int meet = Meeting(bridge.Point, boxes, pieces.Length, found);

                        if (meet < 0 || meet == bridge.A || joined.Contains(meet))
                        {
                            continue;
                        }

                        joined.Add(bridge.A);
                        if (meets.Contains(meet))
                        {
                            joined.Add(meet);
                        }
                        _pieces.Add(
                            new Piece(
                                bridge.A,
                                meet,
                                _nodes[bridge.A],
                                _nodes[meet],
                                BulgeTo(rays[bridge.A], _nodes[meet]),
                                string.Empty
                            )
                        );
                    }
                    else
                    {
                        if (joined.Contains(bridge.B))
                        {
                            continue;
                        }

                        int corner = Node(bridge.Point);
                        joined.Add(bridge.A);
                        joined.Add(bridge.B);
                        _pieces.Add(
                            new Piece(
                                bridge.A,
                                corner,
                                _nodes[bridge.A],
                                _nodes[corner],
                                BulgeTo(rays[bridge.A], _nodes[corner]),
                                string.Empty
                            )
                        );
                        _pieces.Add(
                            new Piece(
                                bridge.B,
                                corner,
                                _nodes[bridge.B],
                                _nodes[corner],
                                BulgeTo(rays[bridge.B], _nodes[corner]),
                                string.Empty
                            )
                        );
                    }
                }
            }

            /// <summary>The bulge of the piece that runs from the start of a way on to a point on it: nought for a straight way, else the arc of its circle that far.</summary>
            private static double BulgeTo(GeoEdge2 way, GeoPoint2 point)
            {
                if (
                    way.Bulge == 0.0
                    || !Arc(
                        way.StartPoint,
                        way.EndPoint,
                        way.Bulge,
                        out GeoPoint2 centre,
                        out _,
                        out double from,
                        out double sweep
                    )
                )
                {
                    return 0.0;
                }

                double turn = (sweep > 0.0 ? 1.0 : -1.0) * (Math.Atan2(point.Y - centre.Y, point.X - centre.X) - from);
                turn %= 2.0 * Math.PI;
                turn = turn < 0.0 ? turn + 2.0 * Math.PI : turn;
                return Math.Tan((sweep > 0.0 ? 1.0 : -1.0) * Math.Min(turn, Math.Abs(sweep)) / 4.0);
            }

            /// <summary>
            /// Whether a straight way on meets, at the loose end of a piece, the straight way on of that end head on, on the same
            /// line: the two ends face each other, and AutoCAD joins them as two ends (no further apart than the gap and half a
            /// pixel: two collinear lines 4 apart close at a gap of 3.9 and not 3), not by the longer reach a way on has to a piece.
            /// </summary>
            private bool FacesAnEnd(Dictionary<int, GeoEdge2> rays, Piece body, GeoPoint2 hit, GeoEdge2 ray)
            {
                foreach (int node in new[] { body.A, body.B })
                {
                    if (
                        ray.Bulge != 0.0
                        || !rays.TryGetValue(node, out GeoEdge2 other)
                        || other.Bulge != 0.0
                        || _nodes[node].DistanceTo(hit) > _tol
                    )
                    {
                        continue;
                    }

                    double ax = ray.EndPoint.X - ray.StartPoint.X;
                    double ay = ray.EndPoint.Y - ray.StartPoint.Y;
                    double bx = other.EndPoint.X - other.StartPoint.X;
                    double by = other.EndPoint.Y - other.StartPoint.Y;
                    double lengths = Math.Sqrt(ax * ax + ay * ay) * Math.Sqrt(bx * bx + by * by);

                    if (lengths > 0.0 && Math.Abs(ax * by - ay * bx) <= 1E-6 * lengths && ax * bx + ay * by < 0.0)
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>A cost to a ten-millionth, clamped to avoid long overflow, so that two equal bridges tie cleanly.</summary>
            private static long Round(double cost)
            {
                double scaled = Math.Round(cost * 1E7);

                if (double.IsNaN(scaled) || scaled <= -4E18)
                {
                    return -4000000000000000000L;
                }

                if (scaled >= 4E18)
                {
                    return 4000000000000000000L;
                }

                return (long)scaled;
            }

            /// <summary>
            /// The way each loose end of a piece goes on: a segment as long as the reach given (twice the gap and a pixel) from the end
            /// along the piece's own direction; for an arc, the arc of its own circle as long (a half turn at most) on past the end, as
            /// AutoCAD 2021 closes an arc whose end stands off a line (the circle of radius 50 about (50, 50) ending at
            /// (96.9846, 67.1010) meets a line at y 64 at (98, 64), where the tangent would have met it at (98.113, 64)).
            /// </summary>
            private Dictionary<int, GeoEdge2> Rays(HashSet<int> ends, double gap)
            {
                var rays = new Dictionary<int, GeoEdge2>();

                foreach (Piece piece in _pieces)
                {
                    if (IsArcBulge(piece.Bulge))
                    {
                        if (
                            !Arc(
                                piece.P0,
                                piece.P1,
                                piece.Bulge,
                                out GeoPoint2 centre,
                                out double radius,
                                out _,
                                out double sweep
                            )
                        )
                        {
                            continue;
                        }

                        foreach (int end in new[] { piece.A, piece.B })
                        {
                            if (ends.Contains(end))
                            {
                                // Past the end of the piece it goes on the way it turns, past its start the way back.
                                GeoPoint2 start = _nodes[end];
                                double turn =
                                    Math.Min(gap / radius, Math.PI)
                                    * (sweep > 0.0 ? 1.0 : -1.0)
                                    * (end == piece.B ? 1.0 : -1.0);
                                double angle = Math.Atan2(start.Y - centre.Y, start.X - centre.X) + turn;
                                var onward = new GeoPoint2(
                                    centre.X + radius * Math.Cos(angle),
                                    centre.Y + radius * Math.Sin(angle)
                                );
                                rays[end] = new GeoEdge2(start, onward, Math.Tan(turn / 4.0));
                            }
                        }

                        continue;
                    }

                    foreach (int end in new[] { piece.A, piece.B })
                    {
                        if (!ends.Contains(end))
                        {
                            continue;
                        }

                        GeoPoint2 tail = end == piece.A ? piece.P1 : piece.P0;
                        GeoPoint2 tip = _nodes[end];
                        double length = tail.DistanceTo(tip);

                        if (length <= _tol)
                        {
                            continue;
                        }

                        GeoPoint2 far = new GeoPoint2(
                            tip.X + (tip.X - tail.X) / length * gap,
                            tip.Y + (tip.Y - tail.Y) / length * gap
                        );
                        rays[end] = new GeoEdge2(tip, far, 0.0);
                    }
                }

                return rays;
            }

            /// <summary>
            /// The corner at a point on a piece: the piece's own end where the point is within the tolerance of it, else the piece
            /// cut in two there and the new corner; -1 where no piece lies on the point. The first piece in the list that lies on
            /// it is the one. Only the pieces whose boxes reach the point are tried: those the boxes were made of (the first
            /// <paramref name="made"/> of the list, each still within its box when it was cut in two since) and those added
            /// after.
            /// </summary>
            private int Meeting(GeoPoint2 point, PieceBoxes boxes, int made, List<int> near)
            {
                double reach = _tol + 1E-9;
                boxes.Near(point.X - reach, point.X + reach, point.Y - reach, point.Y + reach, near);

                for (int p = made; p < _pieces.Count; p++)
                {
                    PieceBoxes.BoxOf(_pieces[p], out double lowX, out double highX, out double lowY, out double highY);

                    if (
                        highX >= point.X - reach
                        && lowX <= point.X + reach
                        && highY >= point.Y - reach
                        && lowY <= point.Y + reach
                    )
                    {
                        near.Add(p);
                    }
                }

                near.Sort();

                foreach (int p in near)
                {
                    Piece piece = _pieces[p];
                    var raw = new Raw(piece.P0, piece.P1, piece.Bulge, piece.Source);
                    double t = raw.Nearest(point, out double distance);

                    if (distance > _tol)
                    {
                        continue;
                    }

                    if (point.DistanceTo(piece.P0) <= _tol)
                    {
                        return piece.A;
                    }

                    if (point.DistanceTo(piece.P1) <= _tol)
                    {
                        return piece.B;
                    }

                    int corner = Node(point);
                    double sweep = raw.IsArc ? raw.Sweep : 0.0;
                    double midParam = piece.Curve != null ? piece.Param0 + (piece.Param1 - piece.Param0) * t : 0.0;
                    var first = new Piece(
                        piece.A,
                        corner,
                        piece.P0,
                        _nodes[corner],
                        Math.Tan(sweep * t / 4.0),
                        piece.Source,
                        piece.Curve,
                        piece.Param0,
                        midParam
                    );
                    var second = new Piece(
                        corner,
                        piece.B,
                        _nodes[corner],
                        piece.P1,
                        Math.Tan(sweep * (1.0 - t) / 4.0),
                        piece.Source,
                        piece.Curve,
                        midParam,
                        piece.Param1
                    );
                    _pieces[p] = first;
                    _pieces.Add(second);
                    return corner;
                }

                return -1;
            }

            public List<Cycle> Trace()
            {
                // Each piece runs both ways; at each corner the ways out are ordered by the direction they leave in.
                var outgoing = new List<int>[_nodes.Count];

                for (int i = 0; i < _nodes.Count; i++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    outgoing[i] = new List<int>();
                }

                var keys = new double[_pieces.Count * 2][];

                for (int p = 0; p < _pieces.Count; p++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    if (_pieces[p].Removed)
                    {
                        continue;
                    }

                    for (int side = 0; side < 2; side++)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        int half = 2 * p + side;
                        outgoing[From(half)].Add(half);
                        keys[half] = Leaving(half);
                    }
                }

                foreach (List<int> ways in outgoing)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    ways.Sort(
                        (x, y) =>
                            keys[x][0] != keys[y][0] ? keys[x][0].CompareTo(keys[y][0])
                            : keys[x][1] != keys[y][1] ? keys[x][1].CompareTo(keys[y][1])
                            : x.CompareTo(y)
                    );
                }

                int[] component = Components();
                var used = new bool[_pieces.Count * 2];
                var cycles = new List<Cycle>();

                for (int start = 0; start < used.Length; start++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    if (used[start] || _pieces[start / 2].Removed)
                    {
                        continue;
                    }

                    var cycle = new Cycle { Component = component[From(start)] };
                    int half = start;
                    int guard = used.Length + 1;

                    while (!used[half] && guard-- > 0)
                    {
                        used[half] = true;
                        Piece piece = _pieces[half / 2];
                        cycle.Vertices.Add(_nodes[From(half)]);
                        cycle.Bulges.Add(half % 2 == 0 ? piece.Bulge : -piece.Bulge);
                        cycle.Sources.Add(piece.Source);
                        cycle.Steps.Add((piece, half % 2 == 0));

                        // The next way out is the one just before the way back, turning clockwise round the corner.
                        List<int> ways = outgoing[To(half)];
                        int back = ways.IndexOf(half ^ 1);
                        half = ways[(back - 1 + ways.Count) % ways.Count];
                    }

                    if (half != start)
                    {
                        continue;
                    }

                    cycle.Area = Signed(cycle.Vertices, cycle.Bulges);
                    cycle.Outline = Corners(cycle.Vertices, cycle.Bulges, Array.Empty<string>()).Outline;
                    cycles.Add(cycle);
                }

                return cycles;
            }

            private int From(int half) => half % 2 == 0 ? _pieces[half / 2].A : _pieces[half / 2].B;

            private int To(int half) => half % 2 == 0 ? _pieces[half / 2].B : _pieces[half / 2].A;

            /// <summary>The direction a way leaves its corner in, to a billionth of a radian, then how it bends: a way bending left after a straight one.</summary>
            private double[] Leaving(int half)
            {
                Piece piece = _pieces[half / 2];
                bool forward = half % 2 == 0;
                GeoPoint2 a = forward ? piece.P0 : piece.P1;
                GeoPoint2 b = forward ? piece.P1 : piece.P0;
                double bulge = forward ? piece.Bulge : -piece.Bulge;
                double angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
                double bend = 0.0;

                if (IsArcBulge(bulge) && Arc(a, b, bulge, out _, out double radius, out _, out double sweep))
                {
                    // The tangent leaves the chord by half the sweep, to the right of it for an arc turning left.
                    angle -= sweep / 2.0;
                    bend = Math.Sign(sweep) / radius;
                }

                angle = Math.Atan2(Math.Sin(angle), Math.Cos(angle));
                double piKey = Math.Round(Math.PI * 1E9);
                double key = Math.Round(angle * 1E9);

                if (key <= -piKey)
                {
                    key = piKey;
                }

                return new[] { key, bend };
            }

            /// <summary>
            /// Cuts only the newly appended suffix <c>raws[alreadyCutPrefix..]</c> against each other and against the
            /// already-cut prefix <c>raws[0..alreadyCutPrefix-1]</c> (via <see cref="PieceBoxes"/>), ordering every pair
            /// identically to a full sweep along <paramref name="alongX"/> so intersections are bit-identical.
            /// </summary>
            private void CutIncremental(List<Raw> raws, int alreadyCutPrefix, bool alongX)
            {
                int newCount = raws.Count - alreadyCutPrefix;
                var tolerance = new Tolerance(_tol, 1E-9);

                if (newCount > 1)
                {
                    var suffix = new List<Raw>(newCount);

                    for (int i = alreadyCutPrefix; i < raws.Count; i++)
                    {
                        suffix.Add(raws[i]);
                    }

                    Cut(suffix, alongX);
                }

                PieceBoxes prefixBoxes = BuildRawBoxes(raws, alreadyCutPrefix, _tol);

                if (prefixBoxes == null)
                {
                    return;
                }

                var near = new List<int>(16);

                for (int i = alreadyCutPrefix; i < raws.Count; i++)
                {
                    Raw b = raws[i];
                    double lowB = alongX ? b.MinX : b.MinY;
                    near.Clear();
                    prefixBoxes.Near(b.MinX - _tol, b.MaxX + _tol, b.MinY - _tol, b.MaxY + _tol, near);

                    for (int k = 0; k < near.Count; k++)
                    {
                        Raw a = raws[near[k]];
                        double lowA = alongX ? a.MinX : a.MinY;

                        // Prefix index < suffix index, so tie on low puts prefix first, matching OrderBy(low).ThenBy(index).
                        if (lowA <= lowB)
                        {
                            CutPair(a, b, tolerance);
                        }
                        else
                        {
                            CutPair(b, a, tolerance);
                        }
                    }
                }
            }

            private void CutPair(Raw a, Raw b, Tolerance tolerance)
            {
                if (
                    a.MaxX < b.MinX - _tol
                    || b.MaxX < a.MinX - _tol
                    || a.MaxY < b.MinY - _tol
                    || b.MaxY < a.MinY - _tol
                )
                {
                    return;
                }

                // The boxes of RAYs and XLINEs all overlap: two straight edges one wholly to one side of the other meet nowhere.
                if (!a.IsArc && !b.IsArc && (Beside(a, b) || Beside(b, a)))
                {
                    return;
                }

                foreach (GeoPoint2 point in a.Edge.GetIntersections(b.Edge, tolerance))
                {
                    AddCut(a, point);
                    AddCut(b, point);
                }

                if ((a.Curve != null || b.Curve != null) && CrossBetweenCorners(a, b, tolerance))
                {
                    a.Crossed |= a.Curve != null;
                    b.Crossed |= b.Curve != null;
                }

                // An end lying on the other edge cuts it there: a T, or two lines over each other.
                AddCut(a, b.Start);
                AddCut(a, b.End);
                AddCut(b, a.Start);
                AddCut(b, a.End);
            }

            /// <summary>
            /// Whether both ends of a straight edge lie further than the tolerance to the same side of the line of another, so
            /// that no point of the one comes within the tolerance of the other. The margin grows with the distance, as the
            /// rounding does: an end 1E9 away on a RAY is taken as beside only past 0.001.
            /// </summary>
            private bool Beside(Raw line, Raw other)
            {
                double dx = line.End.X - line.Start.X;
                double dy = line.End.Y - line.Start.Y;
                double length = Math.Sqrt(dx * dx + dy * dy);

                if (!(length > _tol))
                {
                    return false;
                }

                int first = Side(other.Start);
                return first != 0 && Side(other.End) == first;

                int Side(GeoPoint2 point)
                {
                    double x = point.X - line.Start.X;
                    double y = point.Y - line.Start.Y;
                    double distance = (dx * y - dy * x) / length;
                    double margin = _tol + 1E-12 * (Math.Abs(x) + Math.Abs(y));
                    return distance > margin ? 1
                        : distance < -margin ? -1
                        : 0;
                }
            }

            /// <summary>Cuts every pair of edges where they cross or one ends on the other, the pairs found by a sweep along the axis that gives the fewer.</summary>
            private void Cut(List<Raw> raws, bool alongX)
            {
                Func<Raw, double> low = alongX ? (Func<Raw, double>)(r => r.MinX) : r => r.MinY;
                Func<Raw, double> high = alongX ? (Func<Raw, double>)(r => r.MaxX) : r => r.MaxY;
                int[] order = Enumerable.Range(0, raws.Count).OrderBy(i => low(raws[i])).ThenBy(i => i).ToArray();
                var tolerance = new Tolerance(_tol, 1E-9);

                // The boxes of many RAYs and XLINEs all overlap, so those are not swept over one another (Endless).
                if (raws.Count(IsEndless) >= ManyEndless)
                {
                    CutEndless(raws, order, low, high, tolerance);
                    return;
                }

                for (int i = 0; i < order.Length; i++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    Raw a = raws[order[i]];

                    for (int j = i + 1; j < order.Length && low(raws[order[j]]) <= high(a) + _tol; j++)
                    {
                        CutPair(a, raws[order[j]], tolerance);
                    }
                }
            }

            // The least RAYs and XLINEs that are cut apart from the other edges.
            private const int ManyEndless = 64;

            // The angle within which two endless edges are taken as of one direction, and the distance apart past which two of one
            // direction cannot meet: over 2E9, as long as two edges of 1E9 run, an angle of 1E-9 moves them 2 apart.
            private const double SameDirection = 1E-9;
            private const double ApartEndless = 4.0;

            private static bool IsEndless(Raw raw) => raw.FarStart || raw.FarEnd;

            /// <summary>
            /// As <see cref="Cut"/> with many endless edges: those of one direction meet only where they lie within
            /// <see cref="ApartEndless"/> of one another across it, so they are found by their place across it and not by their
            /// boxes, which all overlap. The pairs cut are those a sweep over all would cut, each the same way round. (RAYs in
            /// 20 000 blocks placed alike are cut against their collinear ones alone.)
            /// </summary>
            private void CutEndless(
                List<Raw> raws,
                int[] order,
                Func<Raw, double> low,
                Func<Raw, double> high,
                Tolerance tolerance
            )
            {
                var rank = new int[raws.Count];

                for (int i = 0; i < order.Length; i++)
                {
                    rank[order[i]] = i;
                }

                // The other edges among themselves, swept as before.
                int[] others = order.Where(i => !IsEndless(raws[i])).ToArray();

                for (int i = 0; i < others.Length; i++)
                {
                    Raw a = raws[others[i]];

                    for (int j = i + 1; j < others.Length && low(raws[others[j]]) <= high(a) + _tol; j++)
                    {
                        CutPair(a, raws[others[j]], tolerance);
                    }
                }

                var directions = new Dictionary<long, List<int>>();
                var keys = new List<long>();

                for (int i = 0; i < order.Length; i++)
                {
                    Raw raw = raws[order[i]];

                    if (IsEndless(raw))
                    {
                        double angle = Math.Atan2(raw.End.Y - raw.Start.Y, raw.End.X - raw.Start.X);
                        long key = (long)Math.Round((angle < 0.0 ? angle + Math.PI : angle) / SameDirection);

                        if (!directions.TryGetValue(key, out List<int> list))
                        {
                            directions.Add(key, list = new List<int>());
                            keys.Add(key);
                        }

                        list.Add(order[i]);
                    }
                }

                var groups = new List<(double X, double Y, double[] Across, int[] Index)>(keys.Count);

                foreach (long key in keys)
                {
                    double x = -Math.Sin(key * SameDirection);
                    double y = Math.Cos(key * SameDirection);
                    int[] index = directions[key].ToArray();
                    double[] across = index.Select(i => x * raws[i].Start.X + y * raws[i].Start.Y).ToArray();
                    Array.Sort(across, index);
                    groups.Add((x, y, across, index));
                }

                void Pair(int i, int j)
                {
                    if (rank[i] < rank[j])
                    {
                        CutPair(raws[i], raws[j], tolerance);
                    }
                    else
                    {
                        CutPair(raws[j], raws[i], tolerance);
                    }
                }

                for (int g = 0; g < groups.Count; g++)
                {
                    (double x, double y, double[] across, int[] index) = groups[g];

                    // Of one direction, those close across it.
                    for (int i = 0; i < index.Length; i++)
                    {
                        for (int j = i + 1; j < index.Length && across[j] - across[i] <= ApartEndless + _tol; j++)
                        {
                            Pair(index[i], index[j]);
                        }
                    }

                    // Of another direction, every one, as they cross.
                    for (int h = g + 1; h < groups.Count; h++)
                    {
                        foreach (int i in index)
                        {
                            foreach (int j in groups[h].Index)
                            {
                                Pair(i, j);
                            }
                        }
                    }

                    // The other edges, those that come close across it (an arc by its box).
                    foreach (int k in others)
                    {
                        Raw other = raws[k];
                        double from =
                            Math.Min(x * other.MinX, x * other.MaxX) + Math.Min(y * other.MinY, y * other.MaxY);
                        double to = Math.Max(x * other.MinX, x * other.MaxX) + Math.Max(y * other.MinY, y * other.MaxY);
                        int at = Array.BinarySearch(across, from - ApartEndless - _tol);
                        at = at < 0 ? ~at : at;

                        while (at > 0 && across[at - 1] >= from - ApartEndless - _tol)
                        {
                            at--;
                        }

                        for (; at < across.Length && across[at] <= to + ApartEndless + _tol; at++)
                        {
                            Pair(index[at], k);
                        }
                    }
                }
            }

            private void AddCut(Raw raw, GeoPoint2 point)
            {
                double t = raw.Nearest(point, out double distance);

                if (distance <= _tol && t > 0.0 && t < 1.0)
                {
                    raw.Cuts.Add(new KeyValuePair<double, GeoPoint2>(t, point));
                }
            }

            /// <summary>
            /// Whether the sweep along X meets no more pairs than the one along Y. The pairs are counted over every edge, RAYs and
            /// XLINEs too: the axis says which edge of a pair is cut against the other, and with it the last digits of a corner.
            /// </summary>
            private bool SweepsAlongX(List<Raw> raws) =>
                new Sweep(raws, true).Pairs(_tol) <= new Sweep(raws, false).Pairs(_tol);

            /// <summary>The low and high sides of the boxes of the edges along one axis, for counting the pairs of a sweep.</summary>
            private sealed class Sweep
            {
                private readonly double[] _lows;
                private readonly double[] _highs;

                public Sweep(List<Raw> raws, bool alongX)
                {
                    _lows = raws.Select(r => alongX ? r.MinX : r.MinY).ToArray();
                    _highs = raws.Select(r => alongX ? r.MaxX : r.MaxY).ToArray();
                    Array.Sort(_lows, _highs);
                }

                /// <summary>
                /// How many pairs the sweep meets, each edge with those whose low side comes after its own and no further than its
                /// high side. Found by search and not by walking them, as the boxes of 20 000 RAYs make 200 million pairs.
                /// </summary>
                public long Pairs(double tol)
                {
                    long pairs = 0;

                    for (int i = 0; i < _lows.Length; i++)
                    {
                        double most = _highs[i] + tol;
                        int from = i + 1;
                        int to = _lows.Length;

                        while (from < to)
                        {
                            int middle = from + (to - from) / 2;

                            if (_lows[middle] <= most)
                            {
                                from = middle + 1;
                            }
                            else
                            {
                                to = middle;
                            }
                        }

                        pairs += from - i - 1;
                    }

                    return pairs;
                }
            }

            /// <summary>The corner of a point: one within the tolerance of it, else a new one.</summary>
            private int Node(GeoPoint2 point)
            {
                if (!_hasOrigin)
                {
                    _originX = point.X;
                    _originY = point.Y;
                    _hasOrigin = true;
                }

                double size = 4.0 * _tol;
                long cx = CellCoord(point.X - _originX, size);
                long cy = CellCoord(point.Y - _originY, size);
                int found = -1;
                double best = double.MaxValue;

                for (long x = cx - 1; x <= cx + 1; x++)
                {
                    for (long y = cy - 1; y <= cy + 1; y++)
                    {
                        if (!_cells.TryGetValue((x, y), out List<int> nodes))
                        {
                            continue;
                        }

                        foreach (int node in nodes)
                        {
                            double distance = _nodes[node].DistanceTo(point);

                            if (distance <= _tol && (distance < best || (distance == best && node < found)))
                            {
                                found = node;
                                best = distance;
                            }
                        }
                    }
                }

                if (found >= 0)
                {
                    return found;
                }

                _nodes.Add(point);

                if (!_cells.TryGetValue((cx, cy), out List<int> cell))
                {
                    _cells.Add((cx, cy), cell = new List<int>());
                }

                cell.Add(_nodes.Count - 1);
                return _nodes.Count - 1;
            }

            private static long CellCoord(double delta, double size)
            {
                double q = Math.Floor(delta / size);

                if (double.IsNaN(q) || q <= -4E18)
                {
                    return -4000000000000000000L;
                }

                if (q >= 4E18)
                {
                    return 4000000000000000000L;
                }

                return (long)q;
            }

            /// <summary>
            /// Drops, again and again, the pieces with an end no other piece meets: they close nothing. A work queue of the
            /// corners with one piece left, so that a chain of N pieces hanging from a wall goes in N steps and not N passes
            /// over every piece.
            /// </summary>
            private void Prune()
            {
                var degree = new int[_nodes.Count];
                var at = new List<int>[_nodes.Count];

                for (int i = 0; i < _pieces.Count; i++)
                {
                    Piece piece = _pieces[i];
                    degree[piece.A]++;
                    degree[piece.B]++;
                    (at[piece.A] ?? (at[piece.A] = new List<int>())).Add(i);

                    if (piece.B != piece.A)
                    {
                        (at[piece.B] ?? (at[piece.B] = new List<int>())).Add(i);
                    }
                }

                var loose = new Queue<int>();

                for (int n = 0; n < degree.Length; n++)
                {
                    if (degree[n] == 1)
                    {
                        loose.Enqueue(n);
                    }
                }

                while (loose.Count > 0)
                {
                    int node = loose.Dequeue();

                    foreach (int index in at[node])
                    {
                        Piece piece = _pieces[index];

                        if (piece.Removed)
                        {
                            continue;
                        }

                        piece.Removed = true;
                        degree[piece.A]--;
                        degree[piece.B]--;
                        int other = piece.A == node ? piece.B : piece.A;

                        if (degree[other] == 1)
                        {
                            loose.Enqueue(other);
                        }
                    }
                }
            }

            /// <summary>The group of connected corners each corner belongs to, numbered by its least corner.</summary>
            private int[] Components()
            {
                var parent = Enumerable.Range(0, _nodes.Count).ToArray();

                int Root(int n)
                {
                    while (parent[n] != n)
                    {
                        parent[n] = parent[parent[n]];
                        n = parent[n];
                    }

                    return n;
                }

                foreach (Piece piece in _pieces.Where(p => !p.Removed))
                {
                    int a = Root(piece.A);
                    int b = Root(piece.B);

                    if (a != b)
                    {
                        parent[Math.Max(a, b)] = Math.Min(a, b);
                    }
                }

                return Enumerable.Range(0, _nodes.Count).Select(Root).ToArray();
            }
        }

        /// <summary>
        /// The boxes of a list of pieces, made once, so that those near a given box are found without a pass over all of them:
        /// the short pieces are sorted along an axis and only a window of them is looked at; the few long ones (a side of a box)
        /// are looked at every time.
        /// </summary>
        private sealed class PieceBoxes
        {
            private readonly bool _alongX;
            private readonly double[] _minX;
            private readonly double[] _maxX;
            private readonly double[] _minY;
            private readonly double[] _maxY;
            private readonly int[] _shorts;
            private readonly double[] _shortLows;
            private readonly int[] _longs;
            private readonly double _widest;

            /// <param name="pieces">The pieces; a piece cut in two later stays inside the box it had.</param>
            /// <param name="alongX">Whether the short pieces are sorted along x, else along y.</param>
            /// <param name="longer">The extent along the axis past which a piece is long.</param>
            public PieceBoxes(Piece[] pieces, bool alongX, double longer)
            {
                _alongX = alongX;
                _minX = new double[pieces.Length];
                _maxX = new double[pieces.Length];
                _minY = new double[pieces.Length];
                _maxY = new double[pieces.Length];

                for (int p = 0; p < pieces.Length; p++)
                {
                    BoxOf(pieces[p], out _minX[p], out _maxX[p], out _minY[p], out _maxY[p]);
                }

                BuildIndex(alongX, longer, out _shorts, out _shortLows, out _longs, out _widest);
            }

            /// <summary>Builds a box index over precomputed axis-aligned boxes (reused by <see cref="EmitCurveRaws"/>).</summary>
            public PieceBoxes(double[] minX, double[] maxX, double[] minY, double[] maxY, bool alongX, double longer)
            {
                _alongX = alongX;
                _minX = minX;
                _maxX = maxX;
                _minY = minY;
                _maxY = maxY;
                BuildIndex(alongX, longer, out _shorts, out _shortLows, out _longs, out _widest);
            }

            private void BuildIndex(
                bool alongX,
                double longer,
                out int[] sortedShorts,
                out double[] sortedShortLows,
                out int[] sortedLongs,
                out double widest
            )
            {
                widest = 0.0;
                var shorts = new List<int>(_minX.Length);
                var longs = new List<int>();

                for (int p = 0; p < _minX.Length; p++)
                {
                    double extent = alongX ? _maxX[p] - _minX[p] : _maxY[p] - _minY[p];

                    if (extent > longer)
                    {
                        longs.Add(p);
                    }
                    else
                    {
                        shorts.Add(p);
                        if (extent > widest)
                        {
                            widest = extent;
                        }
                    }
                }

                double[] lows = alongX ? _minX : _minY;
                shorts.Sort((a, b) => lows[a] != lows[b] ? lows[a].CompareTo(lows[b]) : a.CompareTo(b));
                sortedShorts = shorts.ToArray();
                sortedShortLows = shorts.Select(p => lows[p]).ToArray();
                sortedLongs = longs.ToArray();
            }

            /// <summary>The box of a piece, widened by how far an arc bows: enough to find what lies on it.</summary>
            public static void BoxOf(Piece piece, out double minX, out double maxX, out double minY, out double maxY) =>
                BoxOf(piece.P0, piece.P1, piece.Bulge, out minX, out maxX, out minY, out maxY);

            /// <summary>The box of an edge from one point to another of a bulge, widened by how far it bows.</summary>
            public static void BoxOf(
                GeoPoint2 a,
                GeoPoint2 b,
                double bulge,
                out double minX,
                out double maxX,
                out double minY,
                out double maxY
            )
            {
                double bow = bulge == 0.0 ? 0.0 : Math.Abs(bulge) * a.DistanceTo(b) / 2.0;
                minX = Math.Min(a.X, b.X) - bow;
                maxX = Math.Max(a.X, b.X) + bow;
                minY = Math.Min(a.Y, b.Y) - bow;
                maxY = Math.Max(a.Y, b.Y) + bow;
            }

            /// <summary>Puts into a list, in no order, the pieces whose boxes meet a box (touching counts).</summary>
            public void Near(double minX, double maxX, double minY, double maxY, List<int> into)
            {
                into.Clear();
                double low = _alongX ? minX : minY;
                double high = _alongX ? maxX : maxY;

                // The first short piece that can reach as far back as the box starts, then on while they start before it ends.
                int at = Array.BinarySearch(_shortLows, low - _widest);
                at = at < 0 ? ~at : at;

                while (at > 0 && _shortLows[at - 1] >= low - _widest)
                {
                    at--;
                }

                for (; at < _shorts.Length && _shortLows[at] <= high; at++)
                {
                    int p = _shorts[at];

                    if (_maxX[p] >= minX && _minX[p] <= maxX && _maxY[p] >= minY && _minY[p] <= maxY)
                    {
                        into.Add(p);
                    }
                }

                foreach (int p in _longs)
                {
                    if (_maxX[p] >= minX && _minX[p] <= maxX && _maxY[p] >= minY && _minY[p] <= maxY)
                    {
                        into.Add(p);
                    }
                }
            }
        }

        /// <summary>A piece between two corners: a line or an arc of a bulge, the object it is of.</summary>
        internal sealed class Piece
        {
            public Piece(
                int a,
                int b,
                GeoPoint2 p0,
                GeoPoint2 p1,
                double bulge,
                string source,
                CurveSource curve = null,
                double param0 = 0.0,
                double param1 = 0.0
            )
            {
                A = a;
                B = b;
                P0 = p0;
                P1 = p1;
                Bulge = bulge;
                Source = source;
                Curve = curve;
                Param0 = param0;
                Param1 = param1;
                Middle =
                    IsArcBulge(bulge)
                    && Arc(p0, p1, bulge, out GeoPoint2 centre, out double radius, out double from, out double sweep)
                        ? new GeoPoint2(
                            centre.X + radius * Math.Cos(from + sweep / 2.0),
                            centre.Y + radius * Math.Sin(from + sweep / 2.0)
                        )
                        : new GeoPoint2((p0.X + p1.X) / 2.0, (p0.Y + p1.Y) / 2.0);
            }

            public int A { get; }

            public int B { get; }

            public GeoPoint2 P0 { get; }

            public GeoPoint2 P1 { get; }

            public double Bulge { get; }

            public string Source { get; }

            public CurveSource Curve { get; }

            public double Param0 { get; }

            public double Param1 { get; }

            public GeoPoint2 Middle { get; }

            public bool Removed { get; set; }
        }
    }
}
