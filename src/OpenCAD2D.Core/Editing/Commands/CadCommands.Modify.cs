using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The modify commands that cut and run on curves, as AutoCAD 2021's: TRIM, EXTEND, BREAK, BREAKATPOINT, JOIN and LENGTHEN.
    /// Each works on lines, arcs, circles, ellipses, polylines (LWPOLYLINE), splines, rays and xlines as far as the library's
    /// curves (<see cref="DxfCurve"/>) split, extend and join them, and each run is one undo step; inside TRIM, EXTEND and
    /// LENGTHEN, Undo takes back the last pick. Projections are not read: objects meet where they meet in the plan.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string ModeKey = "trimextend.mode";
        private const string EdgeKey = "trimextend.edge";
        private const string ProjectionKey = "trimextend.projection";

        private static IEnumerable<CadPrompt> Trim(CadCommandContext c) => TrimOrExtend(c, false);

        private static IEnumerable<CadPrompt> ExtendCommand(CadCommandContext c) => TrimOrExtend(c, true);

        /// <summary>
        /// TRIM and EXTEND, one body as AutoCAD's: Quick mode takes every object as a cutting or boundary edge, Standard asks for
        /// them first; an object picked is trimmed at the edges nearest the pick on either side, or extended at its end nearer
        /// the pick to the first edge it meets, and a pick with Shift held does the other.
        /// </summary>
        private static IEnumerable<CadPrompt> TrimOrExtend(CadCommandContext c, bool extend)
        {
            string[] projections = { "None", "UCS", "View" };
            bool startQuick = c.Remembered(ModeKey, 1.0) != 0.0;
            c.Write(
                CadTexts.Format(
                    "cmd.modify.current-settings-projection-edge-mode",
                    projections[(int)c.Remembered(ProjectionKey, 1.0)],
                    !startQuick && c.Remembered(EdgeKey, 0.0) != 0.0 ? "Extend" : "None",
                    startQuick ? "Quick" : "Standard"
                )
            );
            c.OpenUndoStep();
            var edges = new Ref<IReadOnlyList<string>>();
            var undo = new List<CadGroupMark>();
            var meetCache = new EdgeMeetCache { Document = c.Document };

            if (!startQuick)
            {
                foreach (CadPrompt prompt in SelectEdges(c, extend, edges, true))
                {
                    yield return prompt;
                }
            }

            while (true)
            {
                bool quick = c.Remembered(ModeKey, 1.0) != 0.0;
                var keywords = new List<string> { extend ? "Boundary edges" : "cuTting edges" };

                if (!quick)
                {
                    keywords.Add("Fence");
                }

                keywords.AddRange(new[] { "Crossing", "mOde", "Project" });

                if (!quick)
                {
                    keywords.Add("Edge");
                }

                if (!extend)
                {
                    keywords.Add("eRase");
                }

                if (undo.Count > 0)
                {
                    keywords.Add("Undo");
                }

                CadPrompt asked = CadPrompt
                    .ForEntity(
                        extend
                            ? CadTexts.Get("cmd.modify.select-object-to-extend-or-shift")
                            : CadTexts.Get("cmd.modify.select-object-to-trim-or-shift"),
                        keywords
                    )
                    .Expecting(
                        extend
                            ? "Fence/Boundary edges/Crossing/mOde/Project" // not translated: keywords
                            : "Fence/cuTting edges/Crossing/mOde/Project/Edge" // not translated: keywords
                    )
                    .WrappingBeforeKeywords();

                // Quick mode: a click on nothing starts a fence and a path dragged on nothing is one, as AutoCAD 2021's.
                if (quick)
                {
                    asked = asked.Hiding("Fence").StartingFenceOnMiss();
                }

                // The object under the cursor previews the piece a trim takes out, faded, or the object an extension runs on,
                // and with Shift held what the other command does to it. A path dragged on nothing previews what its fence
                // takes, as the fence does.
                IReadOnlyList<string> cutting = edges.Value;
                Func<List<KeyValuePair<string, GeoPoint2>>, IEnumerable<DxfEntity>> cutBy = picks =>
                    CutPieces(c, picks, extend, cutting, meetCache);
                Func<CadInput, IEnumerable<DxfEntity>> cut = input =>
                {
                    if (input.Path != null)
                    {
                        var crossed = new List<KeyValuePair<string, GeoPoint2>>();
                        FenceCrossings(c, ThinnedPath(input.Path, c.Session.PickAperture / 4.0), extend, crossed);
                        return cutBy(crossed);
                    }

                    var preview = new List<DxfEntity>();

                    if (input.Kind != CadInputKind.Selection)
                    {
                        return null;
                    }

                    // The xlines and rays are found once for the drawing as it stands, not by a scan of the space at each move.
                    meetCache.Infinite = cutting == null ? meetCache.InfiniteFor(c) : null;

                    try
                    {
                        return CutOne(
                            c,
                            input.Handles[0],
                            input.Point,
                            extend != input.Shift,
                            cutting,
                            preview,
                            meetCache
                        )
                            ? preview
                            : null;
                    }
                    finally
                    {
                        meetCache.Infinite = null;
                    }
                };

                yield return asked.Previewing(CadPreview.Cutting(c, cut, extend));

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    CadGroupMark mark = c.Document.MarkGroup();

                    bool cutOne = Cut(
                        c,
                        c.Input.Handles[0],
                        c.Input.Point,
                        extend != c.Input.Shift,
                        edges.Value,
                        meetCache
                    );

                    if (cutOne)
                    {
                        meetCache.Invalidate(c.Input.Handles[0]);
                    }

                    // In Standard mode a pick that cut nothing ("Does not intersect with the cutting edge.") is a step too: AutoCAD
                    // offers Undo after it. In Quick mode one the edit gate refused is not.
                    if (cutOne || !quick)
                    {
                        undo.Add(mark);
                    }
                }
                else if (c.Input.Is("Undo"))
                {
                    TakeBackModify(c, undo);
                    meetCache.Clear();
                }
                else if (c.Input.Is("Fence") || c.Input.Is("Crossing") || c.Input.IsPoint)
                {
                    var picks = new List<KeyValuePair<string, GeoPoint2>>();

                    if (c.Input.IsPoint)
                    {
                        // A point on nothing: the first point of a fence asked on, or a path dragged, which is the whole fence.
                        GeoPoint2 first = c.Input.Point;
                        IReadOnlyList<GeoPoint2> dragged = c.Input.Path;

                        if (dragged != null)
                        {
                            FenceCrossings(c, ThinnedPath(dragged, c.Session.PickAperture / 4.0), extend, picks);
                        }
                        else
                        {
                            foreach (CadPrompt prompt in Fence(c, picks, extend, cutBy, first))
                            {
                                yield return prompt;
                            }
                        }
                    }
                    else
                    {
                        foreach (
                            CadPrompt prompt in c.Input.Is("Fence")
                                ? Fence(c, picks, extend, cutBy)
                                : Crossing(c, picks, extend, cutBy)
                        )
                        {
                            yield return prompt;
                        }
                    }

                    CadGroupMark mark = c.Document.MarkGroup();
                    bool any = false;
                    var locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var cannotTrim = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // The ends the picks of this fence or box have run on: an EXTEND runs each on once (AutoCAD 2021).
                    var runOn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    var places = new CadDrawPlaces(c.Space, CadDrawPlaces.Inherits(c.Session));

                    foreach (KeyValuePair<string, GeoPoint2> pick in picks)
                    {
                        PickFate fate = FateOf(c, pick, extend, out string handle);

                        if (fate == PickFate.Gone)
                        {
                            continue;
                        }

                        if (fate == PickFate.Locked)
                        {
                            locked.Add(handle);
                            continue;
                        }

                        if (fate == PickFate.CannotTrim)
                        {
                            if (cannotTrim.Add(handle))
                            {
                                c.Write(CadTexts.Get("cmd.modify.cannot-trim-this-object"));
                            }

                            continue;
                        }

                        c.Places = places;

                        try
                        {
                            if (Cut(c, handle, pick.Value, extend, edges.Value, meetCache, runOn))
                            {
                                meetCache.Invalidate(handle);
                                any = true;
                            }
                        }
                        finally
                        {
                            c.Places = null;
                        }
                    }

                    if (any)
                    {
                        c.Session.Apply(c.Command.Name, null, places.Finish, quietIfEmpty: true);
                    }

                    if (locked.Count > 0)
                    {
                        c.Write(CadCommandContext.LockedLine(locked.Count));
                    }

                    if (any)
                    {
                        undo.Add(mark);
                    }
                }
                else if (c.Input.Is("mOde"))
                {
                    yield return CadPrompt.ForKeyword(
                        extend
                            ? CadTexts.Get("cmd.modify.enter-an-extend-mode-option")
                            : CadTexts.Get("cmd.modify.enter-a-trim-mode-option"),
                        new[] { "Quick", "Standard" },
                        quick ? "Quick" : "Standard"
                    );

                    if (c.Input.Is("Standard"))
                    {
                        c.Remember(ModeKey, 0.0);
                    }
                    else if (c.Input.Is("Quick"))
                    {
                        c.Remember(ModeKey, 1.0);
                        edges.Value = null;
                    }
                }
                else if (c.Input.Is("cuTting edges") || c.Input.Is("Boundary edges"))
                {
                    foreach (CadPrompt prompt in SelectEdges(c, extend, edges))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Project"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.modify.enter-a-projection-option"),
                        new[] { "None", "Ucs", "View" },
                        new[] { "None", "Ucs", "View" }[(int)c.Remembered(ProjectionKey, 1.0)]
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        c.Remember(
                            ProjectionKey,
                            c.Input.Is("None") ? 0.0
                                : c.Input.Is("Ucs") ? 1.0
                                : 2.0
                        );
                    }
                }
                else if (c.Input.Is("Edge"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.modify.enter-an-implied-edge-extension-mode"),
                        new[] { "Extend", "No extend" },
                        c.Remembered(EdgeKey, 0.0) != 0.0 ? "Extend" : "No extend"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        c.Remember(EdgeKey, c.Input.Is("Extend") ? 1.0 : 0.0);
                    }
                }
                else if (c.Input.Is("eRase"))
                {
                    yield return CadPrompt
                        .ForSelection(CadTexts.Prompt("cmd.modify.select-objects-to-erase-or", null, "<exit>"))
                        .WhenFound(c.ReportLocked)
                        .LeavingOutLocked();
                    var erased = new List<string>();

                    foreach (string handle in c.Unlocked(c.Input.Handles))
                    {
                        if (CanChange(c, handle, "erased"))
                        {
                            erased.Add(handle);
                        }
                    }

                    if (erased.Count > 0)
                    {
                        CadGroupMark mark = c.Document.MarkGroup();

                        if (EraseAll(c, erased))
                        {
                            meetCache.Clear();
                            undo.Add(mark);
                        }
                    }
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// Asks the cutting or boundary edges, as Standard mode and the edges option do; Enter takes every object. The first ask
        /// of a command started in Standard mode also offers mOde, "Select objects or [mOde] &lt;select all&gt;:", which asks the
        /// mode and goes on in it: Quick takes every object as an edge, Standard asks the edges again.
        /// </summary>
        private static IEnumerable<CadPrompt> SelectEdges(
            CadCommandContext c,
            bool extend,
            Ref<IReadOnlyList<string>> edges,
            bool offersMode = false
        )
        {
            c.Write(
                extend
                    ? CadTexts.Get("cmd.modify.select-boundary-edges")
                    : CadTexts.Get("cmd.modify.select-cutting-edges")
            );

            // Objects selected before the command are the edges, as AutoCAD takes them in Standard mode: "Select cutting edges ...3 found".
            IReadOnlyList<string> before = c.TakePreSelection();

            if (before.Count > 0)
            {
                edges.Value = before;
                yield break;
            }

            while (true)
            {
                yield return offersMode
                    ? CadPrompt
                        .ForSelection(CadTexts.Get("cmd.modify.select-objects-or"), new[] { "mOde" }, "select all")
                        .WithoutOr()
                        .ThenAsking(CadTexts.Get("cmd.common.select-objects"))
                    : CadPrompt
                        .ForSelection(CadTexts.Prompt("cmd.modify.select-objects-or-2", null, "<select all>"))
                        .ThenAsking(CadTexts.Get("cmd.common.select-objects"));

                if (offersMode && c.Input.Is("mOde"))
                {
                    yield return CadPrompt.ForKeyword(
                        extend
                            ? CadTexts.Get("cmd.modify.enter-an-extend-mode-option")
                            : CadTexts.Get("cmd.modify.enter-a-trim-mode-option"),
                        new[] { "Quick", "Standard" },
                        "Standard"
                    );

                    if (c.Input.Is("Quick"))
                    {
                        c.Remember(ModeKey, 1.0);
                        edges.Value = null;
                        yield break;
                    }

                    continue;
                }

                edges.Value =
                    c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0 ? c.Input.Handles : null;
                yield break;
            }
        }

        /// <summary>Takes back the last step inside TRIM, EXTEND, LENGTHEN, FILLET or CHAMFER and writes AutoCAD's "Command has been completely undone." once none remain.</summary>
        private static void TakeBackModify(CadCommandContext c, List<CadGroupMark> marks)
        {
            if (marks.Count > 0)
            {
                c.Document.BackTo(marks[marks.Count - 1]);
                marks.RemoveAt(marks.Count - 1);
            }

            if (marks.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.common.completely-undone"));
            }
        }

        /// <summary>
        /// Asks the points of a fence and gives each crossing of it with an object, along the fence; a first point already
        /// given (a click on nothing in Quick mode) is not asked for again; each next point previews what the fence to it cuts.
        /// </summary>
        private static IEnumerable<CadPrompt> Fence(
            CadCommandContext c,
            List<KeyValuePair<string, GeoPoint2>> picks,
            bool extend,
            Func<List<KeyValuePair<string, GeoPoint2>>, IEnumerable<DxfEntity>> cutBy,
            GeoPoint2? given = null
        )
        {
            var points = new List<GeoPoint2>();

            if (given.HasValue)
            {
                points.Add(given.Value);
            }

            while (true)
            {
                if (points.Count == 0)
                {
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.modify.specify-first-fence-point-or-pick"))
                        .Refusing(CadTexts.Get("error.modify.invalid-response"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    points.Add(c.Input.Point);
                    continue;
                }

                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.modify.specify-next-fence-point"),
                        points[points.Count - 1],
                        new[] { "Undo" }
                    )
                    .Banding(CadSelectionBandKind.Fence, points)
                    .Refusing(CadTexts.Get("error.modify.invalid-response"))
                    .Previewing(FencePreview(c, extend, input =>
                        {
                            var picked = new List<KeyValuePair<string, GeoPoint2>>();
                            FenceCrossings(c, new List<GeoPoint2>(points) { input.Point }, extend, picked);
                            return cutBy(picked);
                        }));

                if (c.Input.IsPoint)
                {
                    points.Add(c.Input.Point);
                }
                else if (c.Input.Is("Undo"))
                {
                    points.RemoveAt(points.Count - 1);
                }
                else
                {
                    break;
                }
            }

            FenceCrossings(c, points, extend, picks);
        }

        /// <summary>
        /// The path a drag drew with the points that change it by no more than <paramref name="tolerance"/> left out (the
        /// Douglas-Peucker rule: a point stays where it lies farther than that from the line between the points kept on
        /// each side of it), so that a path sampled every 2 pixels is a handful of segments and not hundreds, and the
        /// crossings are as before to within a pixel. The first and the last point always stay; a tolerance of nought leaves
        /// the path as it is.
        /// </summary>
        private static IReadOnlyList<GeoPoint2> ThinnedPath(IReadOnlyList<GeoPoint2> path, double tolerance)
        {
            if (!(tolerance > 0.0) || path.Count < 3)
            {
                return path;
            }

            var keep = new bool[path.Count];
            keep[0] = true;
            keep[path.Count - 1] = true;
            var spans = new Stack<KeyValuePair<int, int>>();
            spans.Push(new KeyValuePair<int, int>(0, path.Count - 1));

            while (spans.Count > 0)
            {
                KeyValuePair<int, int> span = spans.Pop();
                GeoPoint2 from = path[span.Key];
                GeoVector2 along = path[span.Value] - from;
                double length2 = along.X * along.X + along.Y * along.Y;
                double farthest = 0.0;
                int at = -1;

                for (int i = span.Key + 1; i < span.Value; i++)
                {
                    GeoVector2 offset = path[i] - from;
                    double t =
                        length2 > 0.0
                            ? Math.Max(0.0, Math.Min(1.0, (offset.X * along.X + offset.Y * along.Y) / length2))
                            : 0.0;
                    double dx = offset.X - along.X * t;
                    double dy = offset.Y - along.Y * t;
                    double distance = Math.Sqrt(dx * dx + dy * dy);

                    if (distance > farthest)
                    {
                        farthest = distance;
                        at = i;
                    }
                }

                if (at >= 0 && farthest > tolerance)
                {
                    keep[at] = true;
                    spans.Push(new KeyValuePair<int, int>(span.Key, at));
                    spans.Push(new KeyValuePair<int, int>(at, span.Value));
                }
            }

            var thinned = new List<GeoPoint2>();

            for (int i = 0; i < keep.Length; i++)
            {
                if (keep[i])
                {
                    thinned.Add(path[i]);
                }
            }

            return thinned;
        }

        /// <summary>
        /// Gives each crossing of the fence along <paramref name="points"/> with an object, in the order along the fence. A
        /// vertex of the fence that lies on an object is the end of one segment and the start of the next and meets it twice
        /// at one place: the second is left out, so that EXTEND does not run the object a second time.
        /// </summary>
        private static void FenceCrossings(
            CadCommandContext c,
            IReadOnlyList<GeoPoint2> points,
            bool extend,
            List<KeyValuePair<string, GeoPoint2>> picks
        )
        {
            double eps = Slack(c);
            var found = new List<Tuple<double, string, GeoPoint2>>();
            double along = 0.0;

            // The xlines and rays reach any box: found once for the fence, not again for each of its segments.
            IReadOnlyList<string> infinite = InfiniteHandles(c);

            for (int i = 0; i + 1 < points.Count; i++)
            {
                GeoPoint2 a = points[i];
                GeoPoint2 b = points[i + 1];

                if ((b - a).Length <= eps)
                {
                    continue;
                }

                foreach (
                    DxfEntity entity in Near(
                        c,
                        new DisplayBox(
                            Math.Min(a.X, b.X),
                            Math.Min(a.Y, b.Y),
                            Math.Max(a.X, b.X),
                            Math.Max(a.Y, b.Y)
                        ).Inflate(eps),
                        null,
                        null,
                        false,
                        infinite
                    )
                )
                {
                    if (CanCutDimension(entity, extend))
                    {
                        foreach (DxfCurve part in DimensionEdges((DxfDimension)entity))
                        {
                            foreach (GeoPoint3 point in MeetPlanSegment(part, a, b))
                            {
                                var flat = new GeoPoint2(point.X, point.Y);
                                found.Add(Tuple.Create(along + (flat - a).Length, entity.Handle, flat));
                            }
                        }

                        continue;
                    }

                    foreach (GeoPoint3 point in MeetPlanSegment(entity, a, b))
                    {
                        var flat = new GeoPoint2(point.X, point.Y);
                        found.Add(Tuple.Create(along + (flat - a).Length, entity.Handle, flat));
                    }
                }

                along += (b - a).Length;
            }

            if (along > 0.0)
            {
                foreach (string handle in c.Document.GetPickIndex(c.Space).Fence(points))
                {
                    DxfEntity entity = c.Document.FindEntity(handle);

                    if (entity != null && CadLayerEditor.IsLocked(c.Database, entity.Layer))
                    {
                        found.Add(Tuple.Create(0.0, handle, points[0]));
                    }
                }
            }

            found.Sort(
                (x, y) => x.Item1 != y.Item1 ? x.Item1.CompareTo(y.Item1) : string.CompareOrdinal(x.Item2, y.Item2)
            );
            var last = new Dictionary<string, GeoPoint2>(StringComparer.OrdinalIgnoreCase);

            foreach (Tuple<double, string, GeoPoint2> crossing in found)
            {
                if (last.TryGetValue(crossing.Item2, out GeoPoint2 before) && (crossing.Item3 - before).Length <= eps)
                {
                    continue;
                }

                last[crossing.Item2] = crossing.Item3;
                picks.Add(new KeyValuePair<string, GeoPoint2>(crossing.Item2, crossing.Item3));
            }
        }

        /// <summary>
        /// Asks the corners of a crossing box and gives what its sides cross, picked where they cross it; the second corner
        /// previews what those picks cut.
        /// </summary>
        private static IEnumerable<CadPrompt> Crossing(
            CadCommandContext c,
            List<KeyValuePair<string, GeoPoint2>> picks,
            bool extend,
            Func<List<KeyValuePair<string, GeoPoint2>>, IEnumerable<DxfEntity>> cutBy
        )
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 first = c.Input.Point;
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first)
                .Banding(CadSelectionBandKind.Crossing, new[] { first })
                .Previewing(FencePreview(c, extend, input =>
                    {
                        var picked = new List<KeyValuePair<string, GeoPoint2>>();
                        CrossingPicks(c, first, input.Point, extend, picked);
                        return cutBy(picked);
                    }));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            CrossingPicks(c, first, c.Input.Point, extend, picks);
        }

        /// <summary>
        /// The preview of what a fence or a crossing box cuts: the pieces a trim takes out, faded, or the objects an extension
        /// runs on; left out with COMMANDPREVIEW 0 as the preview of the object under the cursor is.
        /// </summary>
        private static CadPreview FencePreview(
            CadCommandContext c,
            bool extend,
            Func<CadInput, IEnumerable<DxfEntity>> make
        ) => extend ? CadPreview.Making(c, make).OfResult() : CadPreview.Fading(c, make);

        /// <summary>
        /// What the picks of a fence or a crossing box cut, each as it stands on the drawing now and changing nothing: the
        /// piece it takes out, or a copy of the object it runs on, the same objects the commit skips (on a locked layer, a
        /// dimension a trim cannot cut) left out. The commit cuts the picks in turn, so that an object an earlier pick
        /// extended can be a boundary for a later one; the preview does not follow that, and shows what each crossing does to the
        /// drawing as it stands. A pick the code cannot cut previews nothing, the others still do.
        /// </summary>
        private static List<DxfEntity> CutPieces(
            CadCommandContext c,
            IEnumerable<KeyValuePair<string, GeoPoint2>> picks,
            bool extend,
            IReadOnlyList<string> edges,
            EdgeMeetCache meetCache
        )
        {
            var pieces = new List<DxfEntity>();
            var runOn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var takenFrom = new List<string>();
            double eps = Slack(c);

            // The xlines and rays are found once for all the picks, not again for each cut; the drawing does not change here.
            meetCache.Infinite = edges == null ? meetCache.InfiniteFor(c) : null;

            try
            {
                foreach (KeyValuePair<string, GeoPoint2> pick in picks)
                {
                    if (FateOf(c, pick, extend, out string handle) != PickFate.Cut)
                    {
                        continue;
                    }

                    int before = pieces.Count;

                    try
                    {
                        CutOne(c, handle, pick.Value, extend, edges, pieces, meetCache, runOn);
                    }
                    catch (Exception exception)
                        when (exception is InvalidCastException
                            || exception is NotSupportedException
                            || exception is InvalidOperationException
                        )
                    {
                        // An object the cut cannot be made of previews nothing; the commit says so in words.
                    }

                    // Two picks of one span, as two sides of a box are, show it once: the commit cuts it once.
                    for (int i = pieces.Count - 1; i >= before; i--)
                    {
                        if (IsShown(pieces, takenFrom, handle, pieces[i], eps))
                        {
                            pieces.RemoveAt(i);
                        }
                    }

                    while (takenFrom.Count < pieces.Count)
                    {
                        takenFrom.Add(handle);
                    }
                }
            }
            finally
            {
                meetCache.Infinite = null;
            }

            return pieces;
        }

        /// <summary>Whether a piece taken from an object is among those already shown of it, its ends at the same places.</summary>
        private static bool IsShown(
            List<DxfEntity> pieces,
            List<string> takenFrom,
            string handle,
            DxfEntity piece,
            double eps
        )
        {
            for (int i = 0; i < takenFrom.Count; i++)
            {
                if (
                    takenFrom[i] == handle
                    && pieces[i] is DxfCurve shown
                    && piece is DxfCurve curve
                    && shown.GetType() == curve.GetType()
                    && shown.StartPoint.DistanceTo(curve.StartPoint) <= eps
                    && shown.EndPoint.DistanceTo(curve.EndPoint) <= eps
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>What a pick of a fence or a crossing box comes to: the object cut, none left at the place, one on a locked layer, or an object a trim cannot cut.</summary>
        private enum PickFate
        {
            Cut,
            Gone,
            Locked,
            CannotTrim,
        }

        /// <summary>
        /// What becomes of a pick of a fence or a crossing box, and the handle of the object it falls on now (what took the
        /// place of the one found, after an earlier cut): the one rule the commit and the preview of it share.
        /// </summary>
        private static PickFate FateOf(
            CadCommandContext c,
            KeyValuePair<string, GeoPoint2> pick,
            bool extend,
            out string handle
        )
        {
            handle = Repick(c, pick.Key, pick.Value);

            if (handle == null)
            {
                return PickFate.Gone;
            }

            DxfEntity target = c.Document.FindEntity(handle);

            if (target != null && CadLayerEditor.IsLocked(c.Database, target.Layer))
            {
                return PickFate.Locked;
            }

            // AutoCAD 2021's TRIM says once of an object it cannot cut, however often the box or the fence crosses it; its
            // EXTEND says so at each crossing.
            bool refused =
                !extend
                && target != null
                && (
                    IsPlanLinearDimension(target)
                    || !(target is DxfCurve || CadMlineEdit.IsMline(target) || CanCutDimension(target, false))
                );
            return refused ? PickFate.CannotTrim : PickFate.Cut;
        }

        /// <summary>
        /// Gives the picks of a crossing box from <paramref name="first"/> to <paramref name="second"/>: as AutoCAD 2021, the
        /// box is a closed fence run clockwise from the first corner, each place a side crosses an object a pick of it
        /// there, and an object wholly inside the box is not taken.
        /// </summary>
        private static void CrossingPicks(
            CadCommandContext c,
            GeoPoint2 first,
            GeoPoint2 second,
            bool extend,
            List<KeyValuePair<string, GeoPoint2>> picks
        )
        {
            // Round the box clockwise from the first corner, the order AutoCAD takes its sides in.
            var upright = new GeoPoint2(first.X, second.Y);
            var level = new GeoPoint2(second.X, first.Y);
            bool up = (second.X > first.X) == (second.Y > first.Y);
            var loop = new[] { first, up ? upright : level, second, up ? level : upright, first };
            var crossed = new List<KeyValuePair<string, GeoPoint2>>();
            FenceCrossings(c, loop, extend, crossed);
            picks.AddRange(crossed);
            var box = new DisplayBox(
                Math.Min(first.X, second.X),
                Math.Min(first.Y, second.Y),
                Math.Max(first.X, second.X),
                Math.Max(first.Y, second.Y)
            );
            var taken = new HashSet<string>(crossed.Select(p => p.Key), StringComparer.OrdinalIgnoreCase);

            // A dimension the box touches away from its lines (its text, an arrowhead) is taken all the same.
            foreach (
                string handle in c
                    .Document.GetPickIndex(c.Space)
                    .Crossing(box)
                    .Where(h => !taken.Contains(h) && CanCutDimension(c.Document.FindEntity(h), extend))
                    .OrderBy(h => h, StringComparer.Ordinal)
            )
            {
                picks.Add(new KeyValuePair<string, GeoPoint2>(handle, first));
            }
        }

        /// <summary>Whether an entity is a REGION, a 3DSOLID, a BODY or a surface.</summary>
        private static bool IsBody(DxfEntity entity) =>
            entity is DxfUnknownEntity body && DxfUnknownEntity.IsAcisBody(body.DxfName);

        /// <summary>The points where an entity meets a horizontal XY fence/crossing segment, matching constant elevation Z so elevated curves are not missed.</summary>
        private static IReadOnlyList<GeoPoint3> MeetPlanSegment(DxfEntity entity, GeoPoint2 a, GeoPoint2 b)
        {
            double z = 0.0;
            bool sloped = false;

            // A plan segment meets nothing of a body, whose box costs a reading of its faces after every edit.
            if (IsBody(entity))
            {
                return Array.Empty<GeoPoint3>();
            }

            try
            {
                GeoAabb3 extents = entity.GeometricExtents;

                if (!extents.IsEmpty)
                {
                    if (Math.Abs(extents.Max.Z - extents.Min.Z) <= Tolerance.Default.EqualPoint)
                    {
                        z = 0.5 * (extents.Min.Z + extents.Max.Z);
                    }
                    else
                    {
                        sloped = true;
                    }
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException || exception is NotSupportedException)
            {
                return Array.Empty<GeoPoint3>();
            }

            if (sloped && entity is DxfLine slopedLine)
            {
                var flatLine = new DxfLine(P3(P2(slopedLine.StartPoint)), P3(P2(slopedLine.EndPoint)));
                return Meet(flatLine, new DxfLine(P3(a), P3(b)), false);
            }

            // A climbing 3D polyline or a tilted curve is met as it is seen from above, as the pick of it is.
            if (sloped && entity is DxfCurve)
            {
                return Meet(entity, new DxfLine(P3(a), P3(b)), false, GeoVector3.ZAxis);
            }

            return Meet(entity, new DxfLine(new GeoPoint3(a.X, a.Y, z), new GeoPoint3(b.X, b.Y, z)), false);
        }

        /// <summary>Whether a curve still passes within <paramref name="limit"/> of <paramref name="at"/> in the XY plan.</summary>
        private static bool IsNearCurvePlan(DxfCurve curve, GeoPoint2 at, double limit)
        {
            if (curve is DxfPolyline lw && lw.NumberOfVertices == 0)
            {
                return false;
            }

            try
            {
                GeoPoint3 closest = NearestToPick(curve, P3(at));
                return (new GeoPoint2(closest.X, closest.Y) - at).Length <= limit;
            }
            catch (Exception exception)
                when (exception is InvalidOperationException || exception is NotSupportedException)
            {
                return false;
            }
        }

        /// <summary>The object a fence or crossing found at a point, or what took its place there after an earlier cut; null where none is.</summary>
        private static string Repick(CadCommandContext c, string handle, GeoPoint2 at)
        {
            double limit = 10.0 * Slack(c);
            DxfEntity existing = c.Document.FindEntity(handle);

            if (existing != null)
            {
                if (!(existing is DxfCurve existingCurve) || IsNearCurvePlan(existingCurve, at, limit))
                {
                    return handle;
                }
            }

            foreach (
                string other in c
                    .Document.GetPickIndex(c.Space)
                    .Pick(at.X, at.Y, Math.Max(c.Session.PickAperture, Slack(c)))
            )
            {
                if (c.Document.FindEntity(other) is DxfCurve curve && IsNearCurvePlan(curve, at, limit))
                {
                    return other;
                }
            }

            return null;
        }

        /// <summary>Trims or extends one object picked at a point; false, with the reason written, where nothing was changed.</summary>
        private static bool Cut(
            CadCommandContext c,
            string handle,
            GeoPoint2 at,
            bool extend,
            IReadOnlyList<string> edges,
            EdgeMeetCache meetCache = null,
            ISet<string> runOn = null
        ) =>
            Splits(c, extend ? "extended" : "trimmed", () =>
                CutOne(c, handle, at, extend, edges, null, meetCache, runOn)
            );

        /// <summary>
        /// Trims or extends one object picked at a point. Given a list to preview into, it adds to it what the preview
        /// shows instead, and changes nothing: the piece a trim takes out (the whole object where Quick erases it), or a copy of
        /// the object run on. Given the ends already run on, a second pick toward one of them changes nothing.
        /// </summary>
        private static bool CutOne(
            CadCommandContext c,
            string handle,
            GeoPoint2 at,
            bool extend,
            IReadOnlyList<string> edges,
            List<DxfEntity> preview = null,
            EdgeMeetCache meetCache = null,
            ISet<string> runOn = null
        )
        {
            if (!CanChange(c, handle, extend ? "extended" : "trimmed"))
            {
                return false;
            }

            DxfEntity entity = c.Document.FindEntity(handle);

            if (CadMlineEdit.IsMline(entity))
            {
                return CutMline(c, handle, at, extend, edges, preview);
            }

            if (CanCutDimension(entity, extend))
            {
                return extend
                    ? ExtendDimension(c, handle, at, edges, preview)
                    : TrimLinearDimension(c, handle, at, edges, preview);
            }

            var curve = (DxfCurve)entity;
            bool quick = c.Remembered(ModeKey, 1.0) != 0.0 && edges == null;
            bool extendEdges = !quick && c.Remembered(EdgeKey, 0.0) != 0.0;

            if (extend)
            {
                if (runOn != null && runOn.Contains(EndKey(handle, curve, at)))
                {
                    return false;
                }

                if (!TryExtension(c, curve, at, edges, extendEdges, out bool atStart, out GeoPoint3 to, meetCache))
                {
                    return false;
                }

                runOn?.Add(EndKey(handle, curve, at));

                if (preview != null)
                {
                    var run = (DxfCurve)curve.Clone();
                    ExtendCurve(run, atStart, to);
                    preview.Add(run);
                    return true;
                }

                return c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Extend") }, s =>
                    ExtendCurve((DxfCurve)s.Document.FindEntity(handle), atStart, to)
                ).Succeeded;
            }

            DisplayBox box = BoxOf(c, curve);
            List<GeoPoint3> meetings = new List<GeoPoint3>();
            GeoVector3? along = ProjectionOf(c);
            double? curveZ = along.HasValue ? ConstantZOf(curve, meetCache) : null;

            foreach (
                DxfEntity edge in Near(
                    c,
                    box,
                    handle,
                    edges,
                    extendEdges || IsTilted(along),
                    meetCache?.Infinite,
                    asEdges: true
                )
            )
            {
                meetings.AddRange(Meet(curve, edge, extendEdges, along, meetCache, curveZ, allRun: curve is DxfLine));
            }

            List<DxfCurve> kept = TrimmedAtSelf(c, curve, P3(at), meetings, edges, meetCache, out DxfCurve gone);

            if (kept == null)
            {
                kept = TrimmedPieces(c, curve, P3(at), meetings, out gone);
            }

            if (kept == null)
            {
                if (quick)
                {
                    if (preview != null)
                    {
                        preview.Add((DxfEntity)curve.Clone());
                        return true;
                    }

                    // AutoCAD 2021's Quick mode erases an object that no other object cuts.
                    return EraseAll(c, new[] { handle });
                }

                c.Write(CadTexts.Get("cmd.modify.does-not-intersect-with-the-cutting"));
                return false;
            }

            if (preview != null)
            {
                preview.Add(gone);
                return true;
            }

            return Replace(c, handle, kept, "Trim");
        }

        /// <summary>
        /// The pieces left of a curve once the piece about a point between the cuts nearest it on either side is taken out; on
        /// a closed curve the piece between the two cuts round it. Null where no cut lies on either side. The piece taken out
        /// is given apart.
        /// </summary>
        private static List<DxfCurve> TrimmedPieces(
            CadCommandContext c,
            DxfCurve curve,
            GeoPoint3 pick,
            IEnumerable<GeoPoint3> cuts,
            out DxfCurve gone
        )
        {
            gone = null;

            double eps = Slack(c);
            GeoPoint3 near = NearestToPick(curve, pick);
            double at = DistanceOf(curve, near) ?? double.NaN;
            Span(curve, out double start, out double length);
            var distances = new List<double>();

            foreach (GeoPoint3 cut in cuts)
            {
                double? d = DistanceOf(curve, cut);

                if (d.HasValue)
                {
                    distances.Add(curve.Closed && d.Value >= length - eps ? 0.0 : d.Value);
                }
            }

            distances.Sort();

            if (double.IsNaN(at) || distances.Count == 0)
            {
                return null;
            }

            if (curve.Closed)
            {
                // The cuts round the pick, one before it and one after it going round; two at least, apart.
                double before = distances.Where(d => d < at - eps).DefaultIfEmpty(distances[distances.Count - 1]).Max();
                double after = distances.Where(d => d > at + eps).DefaultIfEmpty(distances[0]).Min();

                if (Math.Abs(after - before) <= eps || Math.Abs(Math.Abs(after - before) - length) <= eps)
                {
                    return null;
                }

                IReadOnlyList<DxfCurve> pieces = curve.GetSplitCurves(
                    new[] { curve.GetParameterAtDistance(before), curve.GetParameterAtDistance(after) }
                );

                if (pieces.Count != 2)
                {
                    return null;
                }

                // The piece the pick lies on goes; the nearer one, the first where both are as near.
                int taken =
                    pieces[1].GetClosestPointTo(near, false).DistanceTo(near)
                    < pieces[0].GetClosestPointTo(near, false).DistanceTo(near)
                        ? 1
                        : 0;
                gone = pieces[taken];
                return new List<DxfCurve> { pieces[1 - taken] };
            }

            double? low = null;
            double? high = null;

            foreach (double d in distances)
            {
                if (d < at - eps && d > start + eps)
                {
                    low = d;
                }

                if (d > at + eps && d < length - eps && high == null)
                {
                    high = d;
                }
            }

            if (low == null && high == null)
            {
                return null;
            }

            var parameters = new List<double>();

            foreach (double? d in new[] { low, high })
            {
                if (d.HasValue)
                {
                    parameters.Add(curve.GetParameterAtDistance(d.Value));
                }
            }

            List<DxfCurve> kept = curve.GetSplitCurves(parameters).ToList();

            if (kept.Count != parameters.Count + 1)
            {
                return null;
            }

            gone = kept[low.HasValue ? 1 : 0];
            kept.RemoveAt(low.HasValue ? 1 : 0);
            return kept;
        }

        /// <summary>
        /// The pieces left of a polyline once the piece about a point is taken out, as AutoCAD 2021 trims it: the polyline is
        /// its own cutting edge (in Quick mode, or in Standard mode where it was picked among the edges), so its vertices bound
        /// the piece as the edges that cut it do. The piece that goes lies on the side picked, from the cut nearest the pick on
        /// either side (a crossing or touch of the polyline with itself, or a point an edge meets it at) or from the end of the
        /// side where none lies. For (0, 0), (100, 100), (100, 0), (0, 100), which cross at (50, 50), a pick at (70, 70) takes
        /// the stretch from (50, 50) to the vertex (100, 100) and leaves two polylines; a pick at (100, 50), on a side nothing
        /// cuts, takes that whole side. The same for a rectangle (0, 0) to (100, 60) cut by a line at X 50: a pick at (100, 40)
        /// takes the right side between its corners, and one at (80, 0) the stretch from the line to the corner (100, 0). A side
        /// meets the sides next to it only where they cross it away from their shared vertex (an arc and the straight side
        /// after it). The picked side is tested against the others in one pass, so a hover over a polyline of thousands of sides
        /// stays quick (the boxes of its sides are kept in <paramref name="cache"/>). A vertex in the middle of a straight run is no
        /// corner (and a vertex given twice there does not end the run): for (0, 0), (50, 0), (100, 0) and a line at X 75, a pick
        /// at (60, 0) takes the stretch from (0, 0) to the line, unless another side of the polyline passes through the vertex,
        /// which cuts there. The run is found in one walk and tested against the other sides in one pass. A heavy polyline that
        /// is not fitted is trimmed the same way; a closed one is left in the pieces its first vertex divides, unless the piece
        /// taken out runs over that vertex. Null where the polyline has fewer than two sides, is fitted or is not its own edge,
        /// so the ordinary trim goes on. The piece taken out is given apart.
        /// </summary>
        private static List<DxfCurve> TrimmedAtSelf(
            CadCommandContext c,
            DxfCurve curve,
            GeoPoint3 pick,
            IEnumerable<GeoPoint3> foreignCuts,
            IReadOnlyList<string> edges,
            EdgeMeetCache cache,
            out DxfCurve gone
        )
        {
            gone = null;
            DxfPolyline polyline = curve as DxfPolyline ?? LightweightOf(curve as DxfPolyline2d);

            if (
                polyline == null
                || (
                    edges != null && !edges.Any(h => string.Equals(h, curve.Handle, StringComparison.OrdinalIgnoreCase))
                )
            )
            {
                return null;
            }

            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;

            if (segments < 2)
            {
                return null;
            }

            double eps = Slack(c);
            SideBoxes sides =
                cache != null && !string.IsNullOrEmpty(curve.Handle)
                    ? cache.SidesOf(curve.Handle, polyline, eps)
                    : new SideBoxes(polyline, eps);
            int side = SegmentAt(polyline, P2(pick), segments);
            DxfCurve piece = sides.Side(side);

            if (piece == null)
            {
                return null;
            }

            List<GeoPoint3> foreign = foreignCuts.ToList();

            double SideLength(int index) =>
                polyline.GetPoint3dAt(index).DistanceTo(polyline.GetPoint3dAt((index + 1) % count));

            // The side after (or before) a side that has a length, past sides of no length; -1 where there is none.
            int Neighbour(int index, int step)
            {
                int found = index;

                for (int tried = 0; tried < segments; tried++)
                {
                    found += step;

                    if (found < 0 || found >= segments)
                    {
                        if (!polyline.Closed)
                        {
                            return -1;
                        }

                        found = (found + segments) % segments;
                    }

                    if (found == index)
                    {
                        return -1;
                    }

                    if (SideLength(found) > eps)
                    {
                        return found;
                    }
                }

                return -1;
            }

            // Whether the side after another goes on straight along it, as a vertex given in the middle of a straight run does.
            bool Continues(int before, int after)
            {
                if (polyline.GetBulgeAt(before) != 0.0 || polyline.GetBulgeAt(after) != 0.0)
                {
                    return false;
                }

                GeoPoint3 join = polyline.GetPoint3dAt(after);
                GeoVector3 first = join - polyline.GetPoint3dAt(before);
                GeoVector3 second = polyline.GetPoint3dAt((after + 1) % count) - join;
                double shorter = Math.Min(first.Length, second.Length);

                return shorter > eps
                    && first.DotProduct(second) > 0.0
                    && first.CrossProduct(second).Length <= eps * shorter;
            }

            // The side picked and the straight sides that go on from it in line, in the order of the polyline: a vertex in the
            // middle of a straight run is no corner, and a side of no length does not end the run.
            var inRun = new HashSet<int> { side };
            var behind = new List<int>();
            var ahead = new List<int>();

            if (polyline.GetBulgeAt(side) == 0.0)
            {
                for (int last = side; inRun.Count < segments; )
                {
                    int next = Neighbour(last, 1);

                    if (next < 0 || inRun.Contains(next) || !Continues(last, next))
                    {
                        break;
                    }

                    ahead.Add(next);
                    inRun.Add(next);
                    last = next;
                }

                for (int first = side; inRun.Count < segments; )
                {
                    int previous = Neighbour(first, -1);

                    if (previous < 0 || inRun.Contains(previous) || !Continues(previous, first))
                    {
                        break;
                    }

                    behind.Add(previous);
                    inRun.Add(previous);
                    first = previous;
                }
            }

            behind.Reverse();
            var members = new List<int>(behind);
            members.Add(side);
            members.AddRange(ahead);

            DxfCurve run = piece;

            if (members.Count > 1)
            {
                run = new DxfLine(
                    polyline.GetPoint3dAt(members[0]),
                    polyline.GetPoint3dAt((members[members.Count - 1] + 1) % count)
                );
            }

            // The cuts on the side picked or on the run, as distances along it: its crossings with the polyline (one pass over the
            // boxes of the other sides; the sides next to it meet it at their shared vertex, which is no cut, and a side that
            // passes through a vertex in the middle of the run cuts it there) and where the other edges meet it.
            List<double> CutsOn()
            {
                var found = new List<GeoPoint3>();

                if (members.Count == 1)
                {
                    for (int other = 0; other < segments; other++)
                    {
                        if (other == side || !sides.Overlap(side, other) || !sides.MayMeet(side, other))
                        {
                            continue;
                        }

                        DxfCurve across = sides.Side(other);

                        if (across == null)
                        {
                            continue;
                        }

                        bool next = sides.Adjacent(side, other);
                        GeoPoint3 shared = next
                            ? polyline.GetPoint3dAt(other == (side + 1) % segments ? other : side)
                            : default;

                        foreach (GeoPoint3 point in Meet(run, across, false))
                        {
                            if (!next || point.DistanceTo(shared) > eps)
                            {
                                found.Add(point);
                            }
                        }
                    }
                }
                else
                {
                    GeoPoint3 begin = run.StartPoint;
                    GeoPoint3 finish = run.EndPoint;
                    int before = Neighbour(members[0], -1);
                    int after = Neighbour(members[members.Count - 1], 1);

                    for (int other = 0; other < segments; other++)
                    {
                        if (inRun.Contains(other) || !sides.Touches(other, begin, finish))
                        {
                            continue;
                        }

                        DxfCurve across = sides.Side(other);

                        if (across == null)
                        {
                            continue;
                        }

                        foreach (GeoPoint3 point in Meet(run, across, false))
                        {
                            if (
                                !(other == before && point.DistanceTo(begin) <= eps)
                                && !(other == after && point.DistanceTo(finish) <= eps)
                            )
                            {
                                found.Add(point);
                            }
                        }
                    }
                }

                var distances = new List<double>();

                foreach (GeoPoint3 point in found.Concat(foreign))
                {
                    if (
                        run.GetClosestPointTo(point, false).DistanceTo(point) <= eps
                        && DistanceOf(run, point) is double d
                    )
                    {
                        distances.Add(d);
                    }
                }

                return distances;
            }

            Span(run, out _, out double length);
            double at = DistanceOf(run, run.GetClosestPointTo(pick, false)) ?? double.NaN;

            if (double.IsNaN(at))
            {
                return null;
            }

            List<double> cuts = CutsOn();
            double from = cuts.Where(d => d < at - eps && d > eps).DefaultIfEmpty(0.0).Max();
            double to = cuts.Where(d => d > at + eps && d < length - eps).DefaultIfEmpty(length).Min();
            bool fromStart = from <= eps;
            bool toEnd = to >= length - eps;

            // The parameter of the polyline a distance along the run is at; the whole number of a vertex where it is within the point
            // tolerance of one, so that a cut on a vertex does not come out a hair past it and leave the vertex twice.
            double ParameterAt(double distance)
            {
                double begun = 0.0;

                for (int i = 0; i < members.Count; i++)
                {
                    double along = SideLength(members[i]);

                    if (Math.Abs(distance - begun) <= eps)
                    {
                        return members[i];
                    }

                    if (Math.Abs(distance - (begun + along)) <= eps)
                    {
                        return members[i] + 1;
                    }

                    if (distance <= begun + along || i == members.Count - 1)
                    {
                        return polyline.GetParameterAtDistance(
                            polyline.GetDistanceAtParameter(members[i]) + (distance - begun)
                        );
                    }

                    begun += along;
                }

                return members[0];
            }

            double lowParameter = fromStart ? members[0] : ParameterAt(from);
            double highParameter = toEnd ? members[members.Count - 1] + 1 : ParameterAt(to);

            if (polyline.Closed)
            {
                if (!(curve is DxfPolyline) && lowParameter <= highParameter)
                {
                    // AutoCAD leaves a closed heavy polyline in the pieces its first vertex divides, where the piece that goes does
                    // not run over that vertex.
                    var cutList = new List<double> { 0.0 };

                    if (lowParameter > eps)
                    {
                        cutList.Add(lowParameter);
                    }

                    if (highParameter < count - eps)
                    {
                        cutList.Add(highParameter);
                    }

                    List<DxfCurve> divided = curve.GetSplitCurves(cutList).ToList();

                    if (divided.Count != cutList.Count)
                    {
                        return null;
                    }

                    int taken = lowParameter > eps ? 1 : 0;
                    gone = divided[taken];
                    divided.RemoveAt(taken);
                    return divided;
                }

                IReadOnlyList<DxfCurve> halves = curve.GetSplitCurves(
                    new[] { lowParameter, highParameter >= count ? 0.0 : highParameter }
                );

                if (halves.Count != 2)
                {
                    return null;
                }

                double span = highParameter - lowParameter;
                GeoPoint3 middle = polyline.GetPointAtParameter(
                    (lowParameter + (span < 0.0 ? span + count : span) / 2.0) % count
                );
                int gonePiece =
                    halves[1].GetClosestPointTo(middle, false).DistanceTo(middle)
                    < halves[0].GetClosestPointTo(middle, false).DistanceTo(middle)
                        ? 1
                        : 0;
                gone = halves[gonePiece];

                // A closed polyline whose last vertex is its first (a zero-length side closes it) opens with that vertex twice: AutoCAD
                // leaves it once. A vertex given twice anywhere else stays twice.
                GeoPoint3 wrap = polyline.GetPoint3dAt(0);

                if (
                    polyline.GetPoint3dAt(count - 1).DistanceTo(wrap) <= eps
                    && halves[1 - gonePiece] is DxfPolyline left
                )
                {
                    for (int v = 1; v < left.NumberOfVertices; v++)
                    {
                        if (
                            left.GetPoint3dAt(v - 1).DistanceTo(left.GetPoint3dAt(v)) <= eps
                            && left.GetPoint3dAt(v).DistanceTo(wrap) <= eps
                        )
                        {
                            left.RemoveVertexAt(v - 1);
                            break;
                        }
                    }
                }

                return new List<DxfCurve> { halves[1 - gonePiece] };
            }

            bool atStart = fromStart && members[0] == 0;
            bool atEnd = toEnd && members[members.Count - 1] == segments - 1;
            var parameters = new List<double>();

            if (!atStart)
            {
                parameters.Add(lowParameter);
            }

            if (!atEnd)
            {
                parameters.Add(highParameter);
            }

            if (parameters.Count == 0)
            {
                return null;
            }

            List<DxfCurve> kept = curve.GetSplitCurves(parameters).ToList();

            if (kept.Count != parameters.Count + 1)
            {
                return null;
            }

            gone = kept[atStart ? 0 : 1];
            kept.RemoveAt(atStart ? 0 : 1);
            return kept;
        }

        /// <summary>
        /// A heavy polyline that is not fitted as a lightweight one in no file, with the same vertices, bulges and plane, for
        /// finding its sides; null for any other.
        /// </summary>
        internal static DxfPolyline LightweightOf(DxfPolyline2d heavy)
        {
            if (heavy == null || heavy.PolyType != DxfPoly2dType.SimplePoly)
            {
                return null;
            }

            var light = new DxfPolyline
            {
                Closed = heavy.Closed,
                Normal = heavy.Normal,
                Elevation = heavy.Elevation,
            };
            int index = 0;

            foreach (DxfVertex2d vertex in heavy)
            {
                light.AddVertexAt(index++, new GeoPoint2(vertex.Position.X, vertex.Position.Y), vertex.Bulge, 0.0, 0.0);
            }

            return light;
        }

        /// <summary>
        /// The sides of a light polyline as boxes (and, when asked for, as lines and arcs of their own), for finding where the
        /// polyline meets itself without testing every side against every other.
        /// </summary>
        private sealed class SideBoxes
        {
            private readonly DxfPolyline _polyline;
            private readonly int _count;
            private readonly double[] _minX;
            private readonly double[] _minY;
            private readonly double[] _maxX;
            private readonly double[] _maxY;
            private readonly DxfCurve[] _sides;
            private readonly bool[] _built;
            private readonly GeoPoint3[] _begin;
            private readonly GeoPoint3[] _finish;
            private readonly double[] _bulge;
            private readonly double _eps;
            private readonly double _cos;
            private readonly double _sin;

            /// <summary>The boxes of the sides of a polyline, each wider by the room the point tolerance and the side's bulge allow.</summary>
            internal SideBoxes(DxfPolyline polyline, double eps)
            {
                _polyline = polyline;
                int vertices = polyline.NumberOfVertices;
                _count = polyline.Closed ? vertices : vertices - 1;
                _minX = new double[_count];
                _minY = new double[_count];
                _maxX = new double[_count];
                _maxY = new double[_count];
                _sides = new DxfCurve[_count];
                _built = new bool[_count];
                _begin = new GeoPoint3[_count];
                _finish = new GeoPoint3[_count];
                _bulge = new double[_count];
                _eps = eps;

                for (int i = 0; i < _count; i++)
                {
                    _begin[i] = polyline.GetPoint3dAt(i);
                    _finish[i] = polyline.GetPoint3dAt((i + 1) % vertices);
                    _bulge[i] = polyline.GetBulgeAt(i);
                }

                // The boxes are taken in a frame turned to the way most sides run (a bundle of long diagonal sides is then thin, as a
                // level one is), the sides' directions counted both ways round as one.
                double sumX = 0.0;
                double sumY = 0.0;

                for (int i = 0; i < _count; i++)
                {
                    double dx = _finish[i].X - _begin[i].X;
                    double dy = _finish[i].Y - _begin[i].Y;
                    double length = Math.Sqrt(dx * dx + dy * dy);

                    if (length > eps)
                    {
                        double sign = dx < 0.0 || (dx == 0.0 && dy < 0.0) ? -1.0 : 1.0;
                        sumX += sign * dx / length;
                        sumY += sign * dy / length;
                    }
                }

                double sum = Math.Sqrt(sumX * sumX + sumY * sumY);
                _cos = sum > 0.5 * _count ? sumX / sum : 1.0;
                _sin = sum > 0.5 * _count ? sumY / sum : 0.0;

                for (int i = 0; i < _count; i++)
                {
                    double room = Math.Abs(_bulge[i]) * _begin[i].DistanceTo(_finish[i]) / 2.0 + eps;
                    double ax = Along(_begin[i]);
                    double bx = Along(_finish[i]);
                    double ay = Across(_begin[i]);
                    double by = Across(_finish[i]);
                    _minX[i] = Math.Min(ax, bx) - room;
                    _minY[i] = Math.Min(ay, by) - room;
                    _maxX[i] = Math.Max(ax, bx) + room;
                    _maxY[i] = Math.Max(ay, by) + room;
                }
            }

            private double Along(GeoPoint3 point) => point.X * _cos + point.Y * _sin;

            private double Across(GeoPoint3 point) => point.Y * _cos - point.X * _sin;

            /// <summary>The side as a line or an arc of its own, made on first asking; null for a side of no length.</summary>
            internal DxfCurve Side(int index)
            {
                if (!_built[index])
                {
                    _sides[index] = SideRun(_polyline, index, 1, index + 1, out _) as DxfCurve;
                    _built[index] = true;
                }

                return _sides[index];
            }

            /// <summary>
            /// Whether two sides whose boxes meet can meet: two straight sides only where they cross or come within the point
            /// tolerance of each other, an arc side with any other that its box meets.
            /// </summary>
            internal bool MayMeet(int one, int other)
            {
                if (_bulge[one] != 0.0 || _bulge[other] != 0.0)
                {
                    return true;
                }

                GeoPoint3 a = _begin[one];
                GeoPoint3 b = _finish[one];
                GeoPoint3 c = _begin[other];
                GeoPoint3 d = _finish[other];
                double o1 = Turn(a, b, c);
                double o2 = Turn(a, b, d);
                double o3 = Turn(c, d, a);
                double o4 = Turn(c, d, b);

                if (o1 * o2 < 0.0 && o3 * o4 < 0.0)
                {
                    return true;
                }

                return Math.Min(Math.Min(Away(c, a, b), Away(d, a, b)), Math.Min(Away(a, c, d), Away(b, c, d))) <= _eps;
            }

            private static double Turn(GeoPoint3 a, GeoPoint3 b, GeoPoint3 c) =>
                (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

            /// <summary>How far a point lies from a straight side, in the plan.</summary>
            private static double Away(GeoPoint3 point, GeoPoint3 a, GeoPoint3 b)
            {
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double square = dx * dx + dy * dy;
                double t =
                    square <= 0.0
                        ? 0.0
                        : Math.Max(0.0, Math.Min(1.0, ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / square));
                double ex = a.X + t * dx - point.X;
                double ey = a.Y + t * dy - point.Y;
                return Math.Sqrt(ex * ex + ey * ey);
            }

            /// <summary>Whether the boxes of two sides meet.</summary>
            internal bool Overlap(int one, int other) =>
                _minX[one] <= _maxX[other]
                && _minX[other] <= _maxX[one]
                && _minY[one] <= _maxY[other]
                && _minY[other] <= _maxY[one];

            /// <summary>Whether the box of a side meets the box of the straight stretch between two points, both in the frame the boxes are taken in.</summary>
            internal bool Touches(int other, GeoPoint3 begin, GeoPoint3 finish)
            {
                double a = Along(begin);
                double b = Along(finish);
                double c = Across(begin);
                double d = Across(finish);
                return _minX[other] <= Math.Max(a, b)
                    && _maxX[other] >= Math.Min(a, b)
                    && _minY[other] <= Math.Max(c, d)
                    && _maxY[other] >= Math.Min(c, d);
            }

            /// <summary>Whether two sides are next to each other, the last and the first too where the polyline is closed.</summary>
            internal bool Adjacent(int one, int other) =>
                Math.Abs(one - other) == 1 || (_polyline.Closed && Math.Abs(one - other) == _count - 1);
        }

        /// <summary>Whether a pick of an EXTEND runs on the start of a curve: the end of the half it falls in.</summary>
        private static bool IsAtStart(DxfCurve curve, GeoPoint2 at)
        {
            if (curve is DxfRay)
            {
                return true;
            }

            Span(curve, out _, out double length);
            return (DistanceOf(curve, NearestToPick(curve, P3(at))) ?? length) < length / 2.0;
        }

        /// <summary>The name of the end of an object that a pick of an EXTEND runs on.</summary>
        private static string EndKey(string handle, DxfCurve curve, GeoPoint2 at) =>
            handle + (IsAtStart(curve, at) ? ":start" : ":end");

        /// <summary>
        /// Finds where the end of a curve nearer a point runs on to: the first edge its line, circle or ellipse meets past the
        /// end. False, with the reason written, where it meets none or is not a curve that is extended.
        /// </summary>
        private static bool TryExtension(
            CadCommandContext c,
            DxfCurve curve,
            GeoPoint2 at,
            IReadOnlyList<string> edges,
            bool extendEdges,
            out bool atStart,
            out GeoPoint3 to,
            EdgeMeetCache meetCache = null
        )
        {
            atStart = false;
            to = default;
            double eps = Slack(c);

            if (curve.Closed && (curve is DxfPolyline2d || curve is DxfPolyline3d))
            {
                c.Write(CadTexts.Get("cmd.modify.cannot-extend-a-closed-polyline"));
                return false;
            }

            if (
                curve.Closed
                || !(
                    curve is DxfLine
                    || curve is DxfArc
                    || curve is DxfPolyline
                    || curve is DxfPolyline2d
                    || curve is DxfPolyline3d
                    || curve is DxfEllipse
                    || curve is DxfRay
                    || curve is DxfSpline
                )
            )
            {
                c.Write(CadTexts.Get("cmd.modify.cannot-extend-this-object"));
                return false;
            }

            atStart = IsAtStart(curve, at);
            GeoPoint3 end = atStart ? curve.StartPoint : curve.EndPoint;
            bool found;

            if (curve is DxfSpline openSpline)
            {
                found = TrySplineExtension(c, openSpline, atStart, end, edges, extendEdges, eps, out to, meetCache);
            }
            else
            {
                DxfCurve run = RunOn(c, curve, atStart, out GeoVector3 way, out double sweep);

                if (run == null)
                {
                    c.Write(CadTexts.Get("cmd.modify.object-does-not-intersect-an-edge"));
                    return false;
                }

                DisplayBox box = BoxOf(c, run);
                double best = double.PositiveInfinity;
                found = false;
                GeoVector3? along = ProjectionOf(c);
                double? runZ = along.HasValue ? ConstantZOf(run, null) : null;
                bool all = extendEdges || IsTilted(along);

                int bestOrder = int.MaxValue;
                List<DxfEntity> near = Near(
                    c,
                    box,
                    curve.Handle,
                    edges,
                    all,
                    meetCache?.Infinite,
                    true,
                    false,
                    meetCache
                );

                // A straight run passes the blocks it does not cross by, and meets the others from the nearest on.
                bool straight = run is DxfRay && !all;

                foreach (
                    (DxfEntity edge, int order, double enters) in AlongRay(c, near, end, way, !straight, eps, meetCache)
                )
                {
                    if (enters > best)
                    {
                        break;
                    }

                    foreach (GeoPoint3 point in Meet(run, edge, extendEdges, along, meetCache, runZ, lengthening: true))
                    {
                        double travel = Travel(curve, run, end, way, sweep, atStart, point);

                        if (travel > eps && (travel < best || (!(travel > best) && order < bestOrder)))
                        {
                            best = travel;
                            bestOrder = order;
                            to = point;
                            found = true;
                        }
                    }
                }
            }

            if (!found)
            {
                // AutoCAD 2021 (accoreconsole, Standard and Quick, EDGEMODE 0 and 1): LINE, ARC, LWPOLYLINE,
                // 2D POLYLINE (simple, curve-fit and spline-fit) and 3D POLYLINE write "Path does not intersect
                // with the bounding edge."; an elliptical arc, a ray, an open spline (and a zero-length end
                // segment above) write "Object does not intersect an edge.".
                c.Write(
                    curve is DxfEllipse || curve is DxfRay || curve is DxfSpline
                        ? CadTexts.Get("cmd.modify.object-does-not-intersect-an-edge")
                        : CadTexts.Get("cmd.modify.path-does-not-intersect-with-the")
                );
                return false;
            }

            // Tried on a copy first, so that an extension the curve refuses is said and leaves the command's step whole.
            try
            {
                ExtendCurve((DxfCurve)curve.Clone(), atStart, to);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Get("cmd.modify.cannot-extend-this-object"));
                return false;
            }

            return true;
        }

        /// <summary>
        /// Finds the nearest boundary intersection along an open spline's AutoCAD 2021 extension path (curvature-decay
        /// cubic transition and/or straight tangent ray from <see cref="DxfSpline.TryExtensionPath"/>).
        /// </summary>
        private static bool TrySplineExtension(
            CadCommandContext c,
            DxfSpline spline,
            bool atStart,
            GeoPoint3 end,
            IReadOnlyList<string> edges,
            bool extendEdges,
            double eps,
            out GeoPoint3 to,
            EdgeMeetCache meetCache = null
        )
        {
            to = default;
            DisplayBox all = c.Document.GetDisplay(c.Space).Bounds.Add(end.X, end.Y);
            double diag = Math.Sqrt(all.Width * all.Width + all.Height * all.Height);
            double reach = Math.Max(extendEdges ? 1E5 : 1000.0, 10.0 * diag);

            if (
                !spline.TryExtensionPath(
                    atStart,
                    reach,
                    out DxfSpline curved,
                    out _,
                    out double transitionT,
                    out DxfRay straight,
                    out double straightSpeed
                )
            )
            {
                return false;
            }

            double bestT = double.PositiveInfinity;
            bool found = false;
            GeoVector3? along = ProjectionOf(c);

            if (curved != null)
            {
                DisplayBox box = BoxOf(c, curved);
                double? curvedZ = along.HasValue ? ConstantZOf(curved, null) : null;

                foreach (
                    DxfEntity edge in Near(
                        c,
                        box,
                        spline.Handle,
                        edges,
                        extendEdges || IsTilted(along),
                        null,
                        true,
                        false
                    )
                )
                {
                    foreach (
                        GeoPoint3 point in Meet(curved, edge, extendEdges, along, meetCache, curvedZ, lengthening: true)
                    )
                    {
                        double t;

                        try
                        {
                            t = curved.GetParameterAtPoint(point);
                        }
                        catch (ArgumentException)
                        {
                            continue;
                        }

                        if (t > 0.0 && curved.GetDistanceAtParameter(t) > eps && t < bestT)
                        {
                            bestT = t;
                            to = point;
                            found = true;
                        }
                    }
                }
            }

            if (straight != null && straightSpeed > 0.0)
            {
                DisplayBox box = BoxOf(c, straight);
                double? straightZ = along.HasValue ? ConstantZOf(straight, null) : null;

                // A spline picked among the edges is met by its own extension too, as AutoCAD 2021 runs one on to where it has
                // passed already.
                bool own = edges != null && edges.Contains(spline.Handle, StringComparer.OrdinalIgnoreCase);

                foreach (
                    DxfEntity edge in Near(
                        c,
                        box,
                        own ? null : spline.Handle,
                        edges,
                        extendEdges || IsTilted(along),
                        asEdges: true,
                        runOn: false
                    )
                )
                {
                    foreach (
                        GeoPoint3 point in Meet(
                            straight,
                            edge,
                            extendEdges,
                            along,
                            meetCache,
                            straightZ,
                            lengthening: true
                        )
                    )
                    {
                        double ahead = straight.BasePoint.GetVectorTo(point).DotProduct(straight.UnitDir);

                        if (transitionT <= 0.0)
                        {
                            if (!(ahead > eps))
                            {
                                continue;
                            }

                            double t = ahead / straightSpeed;

                            if (t < bestT)
                            {
                                bestT = t;
                                to = point;
                                found = true;
                            }
                        }
                        else if (ahead >= -eps)
                        {
                            double t = transitionT + Math.Max(0.0, ahead) / straightSpeed;

                            if (t < bestT)
                            {
                                bestT = t;
                                to = point;
                                found = true;
                            }
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// Extends a curve at one end to a point on its run-on shape. An open fitted old-style 2D polyline is extended as
        /// AutoCAD 2021 extends it (checked in accoreconsole): a curve-fit polyline moves its end vertex along its end arc or
        /// line segment and updates that segment's bulge, keeping its fit; a spline-fit 2D or 3D polyline adds the point to
        /// its control frame along the end frame segment and refits by the drawing's SPLINETYPE and SPLINESEGS.
        /// </summary>
        private static void ExtendCurve(DxfCurve curve, bool atStart, GeoPoint3 to)
        {
            if (curve is DxfPolyline3d three && three.PolyType != DxfPoly3dType.SimplePoly)
            {
                List<GeoPoint3> frame3d = Pedit3dFrame(three);

                if (frame3d.Count < 2)
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.modify.polyline-has-fewer-than-two-control"));
                }

                if (atStart)
                {
                    frame3d.Insert(0, to);
                }
                else
                {
                    frame3d.Add(to);
                }

                Pedit3dWrite(three, frame3d, false, DxfPoly3dType.SimplePoly);
                three.SplineFit();
                return;
            }

            if (!(curve is DxfPolyline2d heavy) || heavy.PolyType == DxfPoly2dType.SimplePoly)
            {
                curve.Extend(atStart, to);
                return;
            }

            if (heavy.PolyType == DxfPoly2dType.FitCurvePoly)
            {
                List<DxfVertex2d> drawn = heavy
                    .Where(v => v.VertexType != DxfVertex2dType.SplineControlVertex)
                    .ToList();
                int index = FindEndSegment(drawn, atStart);

                if (index < 0)
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.modify.polyline-has-no-end-segment-to"));
                }

                DxfVertex2d startVertex = drawn[index];
                DxfVertex2d endVertex = drawn[index + 1];
                var segment = new DxfPolyline { Normal = heavy.Normal, Elevation = heavy.Elevation };
                segment.AddVertexAt(
                    0,
                    new GeoPoint2(startVertex.Position.X, startVertex.Position.Y),
                    startVertex.Bulge,
                    0.0,
                    0.0
                );
                segment.AddVertexAt(1, new GeoPoint2(endVertex.Position.X, endVertex.Position.Y), 0.0, 0.0, 0.0);
                segment.Extend(atStart, to);

                GeoPoint2 moved = segment.GetPoint2dAt(atStart ? 0 : 1);
                GeoPoint3 movedPosition = new GeoPoint3(moved.X, moved.Y, heavy.Elevation);

                if (atStart)
                {
                    for (int i = 0; i <= index; i++)
                    {
                        drawn[i].Position = movedPosition;
                    }
                }
                else
                {
                    for (int i = index + 1; i < drawn.Count; i++)
                    {
                        drawn[i].Position = movedPosition;
                    }
                }

                startVertex.Bulge = segment.GetBulgeAt(0);
                return;
            }

            List<PeditPoint> frame = PeditFrame(heavy);

            if (frame.Count < 2)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.modify.polyline-has-fewer-than-two-control"));
            }

            GeoPoint3 local = heavy.Ecs.Inverse().Transform(to);
            double width = atStart ? frame[0].Start : frame[frame.Count - 1].End;
            var added = new PeditPoint
            {
                At = new GeoPoint2(local.X, local.Y),
                Start = width,
                End = width,
            };

            if (atStart)
            {
                frame.Insert(0, added);
            }
            else
            {
                frame.Add(added);
            }

            PeditWrite(heavy, frame, false, DxfPoly2dType.SimplePoly);
            heavy.SplineFit();
        }

        private static int FindEndSegment(List<DxfVertex2d> drawn, bool atStart)
        {
            double eps = Tolerance.Default.EqualPoint;

            if (atStart)
            {
                for (int i = 0; i < drawn.Count - 1; i++)
                {
                    if (drawn[i].Position.DistanceTo(drawn[i + 1].Position) > eps)
                    {
                        return i;
                    }
                }
            }
            else
            {
                for (int i = drawn.Count - 2; i >= 0; i--)
                {
                    if (drawn[i].Position.DistanceTo(drawn[i + 1].Position) > eps)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        /// <summary>
        /// The shape an end of a curve runs on along, in no file: a ray from a straight end, the circle of an arc or of a
        /// polyline's arc end, the whole ellipse of an elliptical arc; with the way the end leaves and the angle the end's arc
        /// sweeps already; null where the end's segment has no length (a vertex given twice, as AutoCAD's FILLET leaves one, or a
        /// polyline of one point), which has no way to leave by.
        /// </summary>
        private static DxfCurve RunOn(
            CadCommandContext c,
            DxfCurve curve,
            bool atStart,
            out GeoVector3 way,
            out double sweep
        )
        {
            // A spline-fit 3D polyline runs on along its end control-frame segment, as AutoCAD 2021 extends it.
            if (curve is DxfPolyline3d spline3d && spline3d.PolyType != DxfPoly3dType.SimplePoly)
            {
                List<GeoPoint3> frame = Pedit3dFrame(spline3d);
                sweep = 0.0;

                if (frame.Count < 2)
                {
                    way = default;
                    return null;
                }

                GeoPoint3 endPoint = frame[atStart ? 0 : frame.Count - 1];
                GeoPoint3 innerPoint = frame[atStart ? 1 : frame.Count - 2];
                GeoVector3 direction = innerPoint.GetVectorTo(endPoint);

                if (!(direction.Length > Slack(c)))
                {
                    way = default;
                    return null;
                }

                way = direction.Normalize();
                return new DxfRay { BasePoint = endPoint, UnitDir = way };
            }

            // A spline-fit old-style 2D polyline runs on along its end control-frame segment, as AutoCAD 2021 extends it.
            if (
                curve is DxfPolyline2d spline
                && (spline.PolyType == DxfPoly2dType.QuadSplinePoly || spline.PolyType == DxfPoly2dType.CubicSplinePoly)
            )
            {
                List<PeditPoint> frame = PeditFrame(spline);
                sweep = 0.0;

                if (frame.Count < 2)
                {
                    way = default;
                    return null;
                }

                GeoPoint2 endAt = frame[atStart ? 0 : frame.Count - 1].At;
                GeoPoint2 innerAt = frame[atStart ? 1 : frame.Count - 2].At;
                GeoPoint3 endPoint = spline.Ecs.Transform(new GeoPoint3(endAt.X, endAt.Y, spline.Elevation));
                GeoPoint3 innerPoint = spline.Ecs.Transform(new GeoPoint3(innerAt.X, innerAt.Y, spline.Elevation));
                GeoVector3 direction = innerPoint.GetVectorTo(endPoint);

                if (!(direction.Length > Slack(c)))
                {
                    way = default;
                    return null;
                }

                way = direction.Normalize();
                return new DxfRay { BasePoint = endPoint, UnitDir = way };
            }

            GeoVector3 tangent = atStart
                ? curve.GetFirstDerivative(curve.StartParam).Negate()
                : curve.GetFirstDerivative(curve.EndParam);
            sweep = 0.0;

            if (!(tangent.Length > Slack(c)))
            {
                way = default;
                return null;
            }

            way = tangent.Normalize();
            GeoPoint3 end = atStart ? curve.StartPoint : curve.EndPoint;

            switch (curve)
            {
                case DxfArc arc:
                    sweep = arc.TotalAngle;
                    return new DxfCircle(arc.Center, arc.Normal, arc.Radius);
                case DxfEllipse ellipse:
                    sweep = ellipse.EndParam - ellipse.StartParam;
                    return new DxfEllipse(
                        ellipse.Center,
                        ellipse.Normal,
                        ellipse.MajorAxis,
                        ellipse.RadiusRatio,
                        0.0,
                        2.0 * Math.PI
                    );
                case DxfPolyline polyline:
                    int segment = atStart ? 0 : polyline.NumberOfVertices - 2;

                    if (polyline.GetSegmentType(segment) == DxfSegmentType.Arc)
                    {
                        GeoArc3 arc = polyline.GetArcSegmentAt(segment);
                        sweep = Math.Abs(arc.SweptAngle);
                        return new DxfCircle(arc.Center, arc.Normal, arc.Radius);
                    }

                    break;
                case DxfPolyline2d heavy:
                    GeoPolylineArc3 chain;

                    try
                    {
                        chain = heavy.ToGeoPolylineArc3();
                    }
                    catch (InvalidOperationException)
                    {
                        return null;
                    }

                    GeoEdge3 edge = chain.GetEdgeAt(atStart ? 0 : chain.EdgeCount - 1);

                    if (edge.IsArc)
                    {
                        GeoArc3 heavyArc = edge.ToArc();
                        sweep = Math.Abs(heavyArc.SweptAngle);
                        return new DxfCircle(heavyArc.Center, heavyArc.Normal, heavyArc.Radius);
                    }

                    break;
            }

            return new DxfRay { BasePoint = end, UnitDir = way };
        }

        /// <summary>
        /// How far a point lies past an end along the shape it runs on: the distance along a ray, the arc's length round a
        /// circle, the parameter round an ellipse; infinity where it lies back over the curve itself.
        /// </summary>
        private static double Travel(
            DxfCurve curve,
            DxfCurve run,
            GeoPoint3 end,
            GeoVector3 way,
            double sweep,
            bool atStart,
            GeoPoint3 point
        )
        {
            const double Turn = 2.0 * Math.PI;

            switch (run)
            {
                case DxfRay _:
                    return end.GetVectorTo(point).DotProduct(way);
                case DxfCircle circle:
                    GeoVector3 normal = circle.Normal;
                    GeoVector3 from = circle.Center.GetVectorTo(end);
                    GeoVector3 to = circle.Center.GetVectorTo(point);
                    double sense = normal.DotProduct(from.CrossProduct(way)) >= 0.0 ? 1.0 : -1.0;
                    double angle = Math.Atan2(sense * normal.DotProduct(from.CrossProduct(to)), from.DotProduct(to));
                    angle = angle < 0.0 ? angle + Turn : angle;
                    return angle < Turn - sweep ? angle * circle.Radius : double.PositiveInfinity;
                case DxfEllipse whole:
                    var ellipse = (DxfEllipse)curve;
                    double q;

                    try
                    {
                        q = whole.GetParameterAtPoint(point);
                    }
                    catch (ArgumentException)
                    {
                        return double.PositiveInfinity;
                    }

                    double past = atStart ? ellipse.StartParam - q : q - ellipse.EndParam;
                    past -= Turn * Math.Floor(past / Turn);
                    return past < Turn - sweep ? past * ellipse.MajorRadius : double.PositiveInfinity;
                default:
                    return double.PositiveInfinity;
            }
        }

        // What AutoCAD 2021 lists after "Expects a point or" to text at BREAK's "Select object:".
        private const string BreakExpects = "Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon";

        /// <summary>
        /// BREAK: the part of an object between two points taken out, the first point where it was picked unless First point
        /// gives another, @ for the second the same point, which breaks it in two there; round a circle counter-clockwise from
        /// the first point to the second. An object given by its name alone has no pick point, and the first point is asked
        /// for, as AutoCAD 2021 does: (command "BREAK" e '(3 0) '(6 0)) takes out 3 to 6.
        /// </summary>
        private static IEnumerable<CadPrompt> Break(CadCommandContext c)
        {
            yield return CadPrompt
                .ForEntity(CadTexts.Get("cmd.common.select-object"))
                .Expecting(BreakExpects)
                .MissingWith(CadTexts.Get("cmd.modify.no-object-found"));

            // AutoCAD 2021 says so of a multiline and asks again.
            while (
                c.Input.Kind == CadInputKind.Selection
                && CadMlineEdit.IsMline(c.Document.FindEntity(c.Input.Handles[0]))
            )
            {
                c.Write(CadTexts.Get("cmd.modify.object-cant-be-broken"));
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.common.select-object"))
                    .Expecting(BreakExpects)
                    .MissingWith(CadTexts.Get("cmd.modify.no-object-found"));
            }

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            string handle = c.Input.Handles[0];
            GeoPoint2 first = c.Input.Point;
            bool picked = c.Input.IsPickedAt;

            if (!CanChange(c, handle, "broken"))
            {
                yield break;
            }

            if (picked)
            {
                c.Session.SetLastPoint(P3(first, DrawingElevation(c)));
            }

            // The part the second point at the cursor would take out, faded as TRIM's. AutoCAD previews the outcome
            // here too: its help for COMMANDPREVIEW names BREAK with TRIM, EXTEND and LENGTHEN.
            CadPreview Gap(GeoPoint2 from) => CadPreview.Fading(c, input =>
                {
                    var gone = new List<DxfEntity>();
                    return BreakAt(c, handle, from, input.Point, gone) ? gone : null;
                });

            if (picked)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.modify.specify-second-break-point"), null, new[] { "First point" })
                    .Previewing(Gap(first));
            }

            if (!picked || c.Input.Is("First point"))
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.modify.specify-first-break-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                first = c.Input.Point;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.modify.specify-second-break-point"), first)
                    .Previewing(Gap(first));
            }

            if (c.Input.IsPoint)
            {
                Splits(c, "broken", () => BreakAt(c, handle, first, c.Input.Point));
            }
        }

        /// <summary>BREAKATPOINT: an object broken in two at a point, as BREAK with @ for its second point.</summary>
        private static IEnumerable<CadPrompt> BreakAtPoint(CadCommandContext c)
        {
            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object"));

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            string handle = c.Input.Handles[0];

            if (!CanChange(c, handle, "broken"))
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.modify.specify-break-point"));

            if (c.Input.IsPoint)
            {
                GeoPoint2 at = c.Input.Point;
                Splits(c, "broken", () => BreakAt(c, handle, at, at));
            }
        }

        // Where a point of the plan breaks a curve: where it is nearest as seen from above, whatever the height the point was
        // typed with, as AutoCAD 2021's BREAK takes it: a line from (0, 0, 0) to (100, 0, 100) broken at "80,0,0" is cut at
        // (80, 0, 80), not at (40, 0, 40), which is nearer in space.
        private static GeoPoint3 BreakPoint(DxfCurve curve, GeoPoint3 at)
        {
            if (curve is DxfSpline spline && !TryConstantZ(spline, out _))
            {
                DxfSpline flat = Flattened((DxfSpline)spline.Clone());
                return spline.GetPointAtParameter(flat.GetParameterAtPoint(flat.GetClosestPointTo(Down(at), false)));
            }

            return curve is DxfHelix || curve is DxfLine || curve is DxfPolyline3d
                ? NearestToPick(curve, at)
                : curve.GetClosestPointTo(at, false);
        }

        /// <summary>
        /// Breaks an object between two points, or in two at one. Given a list to preview into, it adds the pieces the break
        /// takes out to it instead, and changes nothing; false where it takes none out, as a break at one point takes none.
        /// </summary>
        private static bool BreakAt(
            CadCommandContext c,
            string handle,
            GeoPoint2 first,
            GeoPoint2 second,
            List<DxfEntity> gone = null
        )
        {
            var curve = (DxfCurve)c.Document.FindEntity(handle);
            double eps = Slack(c);
            Span(curve, out double start, out double length);
            double? d1 = DistanceOf(curve, BreakPoint(curve, P3(first)));
            double? d2 = DistanceOf(curve, BreakPoint(curve, P3(second)));

            if (d1 == null || d2 == null)
            {
                return false;
            }

            IReadOnlyList<DxfCurve> pieces = null;
            var kept = new List<DxfCurve>();

            if (curve.Closed)
            {
                double a = d1.Value >= length - eps ? 0.0 : d1.Value;
                double b = d2.Value >= length - eps ? 0.0 : d2.Value;

                if (Math.Abs(a - b) <= eps)
                {
                    // AutoCAD 2021 splits a closed LWPOLYLINE or 2D POLYLINE at the break point and its start vertex
                    // into two open polylines (leaving it unchanged silently when broken at vertex 0).
                    if (curve is DxfPolyline || curve is DxfPolyline2d)
                    {
                        if (a <= eps)
                        {
                            return false;
                        }

                        kept.AddRange(
                            curve.GetSplitCurves(new[] { curve.StartParam, curve.GetParameterAtDistance(a) })
                        );
                    }
                    else
                    {
                        if (gone == null)
                        {
                            c.Write(
                                curve is DxfCircle || curve is DxfEllipse
                                    ? CadTexts.Get("cmd.modify.arc-cannot-be-full-360-degrees")
                                : curve is DxfSpline ? CadTexts.Get("cmd.modify.cannot-break-a-closed-periodic-curve")
                                : CadTexts.Get("cmd.modify.a-closed-object-is-not-broken")
                            );
                        }

                        return false;
                    }
                }
                else
                {
                    // A circle or an ellipse loses the arc counter-clockwise from the first point to the second. Any other
                    // closed object (a polyline, a spline) loses the stretch between the two points taken in the order of
                    // its own parameter, the one that does not run through its start vertex, whichever point was picked
                    // first (AutoCAD 2021: a rectangle 1000 by 500 from 0,0, BREAK 800,0 then 200,0 leaves the three other
                    // sides and the stretch 200..800 goes).
                    if (a > b && !(curve is DxfCircle || curve is DxfEllipse))
                    {
                        (a, b) = (b, a);
                    }

                    // A POLYLINE drawn as one is cut at its start vertex too, as AutoCAD 2021 leaves it in two pieces where a
                    // LWPOLYLINE stays one: the square of side 100 broken from (40, 0) to (60, 0) leaves the run from (0, 0) to
                    // (40, 0) and the run from (60, 0) round to (0, 0).
                    bool heavy = curve is DxfPolyline2d;
                    double pa = curve.GetParameterAtDistance(a);
                    double pb = curve.GetParameterAtDistance(b);
                    pieces = curve.GetSplitCurves(
                        !heavy ? new[] { pa, pb }
                        : a > eps ? new[] { curve.StartParam, pa, pb }
                        : new[] { curve.StartParam, pb }
                    );

                    // The piece that runs from the first point to the second goes.
                    GeoPoint3 from = curve.GetPointAtDist(a);
                    kept.AddRange(pieces.Where(p => !p.StartPoint.IsEqualTo(from, c.Session.Tolerance)));

                    // Of a heavy one the start of the curve is also the start of the piece taken out where the cut is there.
                    if (kept.Count == 0 || kept.Count > (heavy && a > eps ? 2 : 1))
                    {
                        return false;
                    }
                }
            }
            else
            {
                double low = Math.Min(d1.Value, d2.Value);
                double high = Math.Max(d1.Value, d2.Value);
                bool lowInside = low > start + eps && low < length - eps;
                bool highInside = high > start + eps && high < length - eps;

                if (high - low <= eps)
                {
                    if (!lowInside)
                    {
                        return false;
                    }

                    kept.AddRange(curve.GetSplitCurves(new[] { curve.GetParameterAtDistance(low) }));
                }
                else
                {
                    var parameters = new List<double>();

                    if (lowInside)
                    {
                        parameters.Add(curve.GetParameterAtDistance(low));
                    }

                    if (highInside)
                    {
                        parameters.Add(curve.GetParameterAtDistance(high));
                    }

                    pieces = parameters.Count == 0 ? Array.Empty<DxfCurve>() : curve.GetSplitCurves(parameters);

                    if (lowInside)
                    {
                        kept.Add(pieces[0]);
                    }

                    if (highInside)
                    {
                        kept.Add(pieces[pieces.Count - 1]);
                    }
                }
            }

            if (gone != null)
            {
                if (pieces == null)
                {
                    return false;
                }

                // No cut inside the object takes all of it out.
                gone.AddRange(
                    pieces.Count == 0 ? new[] { (DxfCurve)curve.Clone() } : pieces.Where(p => !kept.Contains(p))
                );
                return gone.Count > 0;
            }

            return Replace(c, handle, kept, "Break");
        }

        /// <summary>
        /// JOIN: a source object picked alone takes the objects joined to it by its own rules (a line collinear lines, an arc arcs
        /// of its circle, a polyline lines, arcs and polylines end to end); objects picked at once are joined as AutoCAD joins
        /// them: collinear lines into a line, arcs of one circle into an arc, and what meets end to end into a polyline, or into
        /// a spline where a spline or an elliptical arc is among them. A POLYLINE (the old-style one PLINETYPE 0 makes) is taken
        /// as a LWPOLYLINE is: joined into a source object it is a LWPOLYLINE again at PLINETYPE 1 and 2 and stays a POLYLINE at
        /// 0, as AutoCAD 2021 leaves it; joined with objects picked at once, and the polyline made of lines and arcs, it is a
        /// LWPOLYLINE at every PLINETYPE, as AutoCAD 2021's console made them.
        /// </summary>
        private static IEnumerable<CadPrompt> Join(CadCommandContext c)
        {
            // AutoCAD 2021 asks a routine's (command "_.JOIN" ...) for the source alone, "Select source object:", for every
            // kind: (command "_.JOIN" line helix "") joins nothing, a line source taking lines only.
            if (c.Session.RunsForLisp)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.modify.select-source-object"));
            }
            else
            {
                foreach (
                    CadPrompt prompt in c.SelectFirst(
                        CadPrompt
                            .ForSelection(CadTexts.Get("cmd.modify.select-source-object-or-multiple-objects"))
                            .WhenFound(c.ReportLocked)
                            .LeavingOutLocked()
                            .ThenAsking(CadTexts.Get("cmd.modify.select-objects-to-join"))
                    )
                )
                {
                    yield return prompt;
                }
            }

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            var picked = new List<string>(
                c.Input.PickOrder.Count == c.Input.Handles.Count && c.Input.PickOrder.Count > 0
                    ? c.Input.PickOrder
                    : c.Input.Handles
            );
            string source = null;
            DxfEntity sourceEntity = null;

            if (picked.Count == 1)
            {
                source = picked[0];
                sourceEntity = c.Document.FindEntity(source);

                // AutoCAD 2021 refuses a line of no length as the source, saying why, and asks again.
                while (!Joinable(sourceEntity) || sourceEntity is DxfLine && !CanTakeOthers((DxfCurve)sourceEntity))
                {
                    if (sourceEntity is DxfLine speck && !CanTakeOthers(speck))
                    {
                        c.Write(CadTexts.Get("cmd.modify.source-line-has-zero-length"));
                    }

                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.modify.line-open-polyline-arc-elliptical-arc"));

                    if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                    {
                        yield break;
                    }

                    source = c.Input.Handles[0];
                    sourceEntity = c.Document.FindEntity(source);
                }

                if (!CanChange(c, source, "joined"))
                {
                    yield break;
                }

                if (sourceEntity is DxfArc)
                {
                    yield return CadPrompt
                        .ForSelection(CadTexts.Get("cmd.modify.select-arcs-to-join-to-source"), new[] { "cLose" })
                        .Filtering(e => e is DxfArc);

                    if (c.Input.Is("cLose"))
                    {
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, source) }, s =>
                        {
                            var arc = (DxfArc)s.Document.FindEntity(source);
                            CadSpace space = s.Document.FindSpace(source);
                            var circle = new DxfCircle(arc.Center, arc.Normal, arc.Radius);
                            circle.SetPropertiesFrom(arc);
                            arc.Erase();
                            s.Append(space, circle);
                        });
                        c.Write(CadTexts.Get("cmd.modify.arc-converted-to-a-circle"));
                        yield break;
                    }
                }
                else if (sourceEntity is DxfEllipse)
                {
                    yield return CadPrompt
                        .ForSelection(CadTexts.Get("cmd.modify.select-elliptical-arcs-to-join-to"), new[] { "cLose" })
                        .Filtering(e => e is DxfEllipse);

                    if (c.Input.Is("cLose"))
                    {
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, source, "Close") }, s =>
                        {
                            var ellipse = (DxfEllipse)s.Document.FindEntity(source);
                            ellipse.EndParam = ellipse.StartParam + 2.0 * Math.PI;
                        });
                        c.Write(CadTexts.Get("cmd.modify.ellipse-successfully-closed"));
                        yield break;
                    }
                }
                else if (sourceEntity is DxfLine)
                {
                    yield return CadPrompt.ForSelection(CadTexts.Get("cmd.modify.select-lines-to-join-to-source"));
                }
                else if (sourceEntity is DxfSpline || sourceEntity is DxfHelix)
                {
                    yield return CadPrompt.ForSelection(CadTexts.Get("cmd.modify.select-any-open-curves-to-join"));
                }
                else
                {
                    yield return CadPrompt.ForSelection(CadTexts.Get("cmd.modify.select-objects-to-join-to-source"));
                }

                // AutoCAD 2021 exits quietly when Enter ends the single-source prompt with nothing selected.
                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                picked.Clear();
                picked.Add(source);

                foreach (string handle in c.Input.Handles)
                {
                    if (!picked.Contains(handle, StringComparer.OrdinalIgnoreCase))
                    {
                        picked.Add(handle);
                    }
                }
            }

            int discarded = 0;
            var usable = new List<string>();
            Type sourceOnlyKind =
                sourceEntity is DxfLine || sourceEntity is DxfArc || sourceEntity is DxfEllipse
                    ? sourceEntity.GetType()
                    : null;

            // Objects picked at once that no curve could take in: among them JOIN fills no gap (see OnOneCurve).
            bool foreign = false;

            foreach (string handle in picked)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                foreign |= !Joinable(entity);
                bool matchesKind = sourceOnlyKind == null || (entity != null && entity.GetType() == sourceOnlyKind);

                if (CanChange(c, handle, "joined") && Joinable(entity) && matchesKind)
                {
                    usable.Add(handle);
                }
                else
                {
                    discarded++;
                }
            }

            if (
                usable.Count < 2
                || (source != null && !string.Equals(usable[0], source, StringComparison.OrdinalIgnoreCase))
            )
            {
                if (source != null)
                {
                    c.Write(SingleSourceJoinSummary(sourceEntity, 0, discarded));
                }
                else
                {
                    discarded += usable.Count;
                    c.Write(CadTexts.Format("cmd.modify.0-objects-joined", DiscardedObjectsLine(discarded)));
                }

                yield break;
            }

            bool oneCurve =
                source == null
                && !foreign
                && OnOneCurve(usable.Select(h => (DxfCurve)c.Document.FindEntity(h)).ToList());

            // Arcs of one circle that come round to the start of the first one prompt to convert to a CIRCLE, as AutoCAD
            // 2021 asks before modifying the drawing. Of objects picked at once it asks only where all are arcs of one
            // circle: two half circles picked with a line elsewhere become a closed polyline with no question.
            var fullCircleArcs = new List<List<string>>();

            if (source != null || oneCurve)
            {
                using (c.LongWork(CadTexts.Get("cmd.modify.joining-objects")))
                {
                    fullCircleArcs = FindFullCircleArcGroups(c, usable, source);
                }
            }
            var circleGroups = new List<List<string>>();
            var handledArcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool declinedAnyCircle = false;

            foreach (List<string> group in fullCircleArcs)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.modify.combined-arc-segments-form-a-circle"),
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Is("Yes"))
                {
                    circleGroups.Add(group);
                    handledArcs.UnionWith(group);
                }
                else if (c.Input.Is("No"))
                {
                    declinedAnyCircle = true;
                    handledArcs.UnionWith(group);
                }
                else
                {
                    yield break;
                }
            }

            // Esc stops it from here on: nothing is written before the one edit, which takes itself back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.modify.joining-objects"));
            var remainingUsable = usable.Where(h => !handledArcs.Contains(h)).ToList();
            string remainingSource =
                source != null
                && remainingUsable.Count > 0
                && string.Equals(remainingUsable[0], source, StringComparison.OrdinalIgnoreCase)
                    ? source
                    : null;

            List<CadEditRecord> planned =
                remainingUsable.Count >= 2 && (source == null || remainingSource != null)
                    ? PlanJoinEdits(c, remainingUsable, remainingSource, oneCurve)
                    : new List<CadEditRecord>();

            foreach (List<string> group in circleGroups)
            {
                foreach (string h in group)
                {
                    planned.Add(new CadEditRecord(CadEditRecordKind.Erased, h));
                }
            }

            if (planned.Count == 0)
            {
                if (source != null)
                {
                    int targetDiscard =
                        discarded + Math.Max(0, remainingUsable.Count - (remainingSource != null ? 1 : 0));

                    if (declinedAnyCircle && targetDiscard == 0)
                    {
                        yield break;
                    }

                    c.Write(SingleSourceJoinSummary(sourceEntity, 0, targetDiscard));
                    yield break;
                }

                discarded += remainingUsable.Count;

                if (declinedAnyCircle && discarded == 0)
                {
                    yield break;
                }

                c.Write(CadTexts.Format("cmd.modify.0-objects-joined", DiscardedObjectsLine(discarded)));
                yield break;
            }

            var said = new List<string>();
            var joinedAll = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CadEditResult result = c.Apply(planned, s =>
            {
                CadSpace space = s.Document.FindSpace(usable[0]);
                var alive = new CadJoinPool(
                    remainingUsable,
                    remainingUsable.Select(h => (DxfCurve)s.Document.FindEntity(h)).ToList()
                );

                foreach (List<string> group in circleGroups)
                {
                    var arcs = group
                        .Select(h => s.Document.FindEntity(h) as DxfArc)
                        .Where(a => a != null && !a.IsErased)
                        .ToList();

                    if (arcs.Count < 2)
                    {
                        continue;
                    }

                    DxfArc seed = arcs[0];
                    var circle = new DxfCircle(seed.Center, seed.Normal, seed.Radius);
                    circle.SetPropertiesFrom(seed);
                    s.Append(space, circle);

                    foreach (DxfArc arc in arcs)
                    {
                        Gone(s, arc, joinedAll);
                    }

                    said.Add(CadTexts.Plural("cmd.modify.arcs-joined-and-converted-to-circle", arcs.Count));
                }

                if (alive.Left < 2)
                {
                    return;
                }

                // The ties of light polylines a POLYLINE takes, made on the result where it ends a LWPOLYLINE.
                var handed = new List<KeyValuePair<string, List<CadDimAssociation.BrokenTie>>>();

                if (source != null)
                {
                    if (remainingSource != null && alive[0] is DxfHelix)
                    {
                        JoinHelix(c, s, space, alive, joinedAll);
                    }
                    else if (remainingSource != null)
                    {
                        JoinInto(s, space, 0, alive, sourceOnlyKind, said, joinedAll, handed);
                        PolylinesLightweight(c, s, space, joinedAll, false);
                        TieHanded(s, handed);
                    }

                    return;
                }

                // Gaps are filled only where all picked are of one line, circle or ellipse, as AutoCAD 2021's JOIN fills them.
                foreach (
                    Type kind in oneCurve ? new[] { typeof(DxfLine), typeof(DxfArc), typeof(DxfEllipse) } : new Type[0]
                )
                {
                    foreach (int seed in alive.Where(e => e.GetType() == kind))
                    {
                        if (alive.Has(seed))
                        {
                            JoinInto(s, space, seed, alive, kind, said, joinedAll, handed);
                        }
                    }
                }

                // What is left joins end to end: into a spline where a spline or an elliptical arc is among it, else a polyline.
                foreach (
                    int at in alive
                        .Where(e => e is DxfSpline || e is DxfEllipse || e is DxfHelix)
                        .Concat(alive.Where(e => e is DxfPolyline || e is DxfPolyline2d))
                        .Concat(alive.Where(e => e is DxfLine || e is DxfArc))
                        .ToList()
                )
                {
                    meter.ThrowIfCancelled();

                    if (!alive.Has(at))
                    {
                        continue;
                    }

                    DxfCurve seed = alive[at];
                    bool spline = seed is DxfEllipse || seed is DxfHelix;

                    if (seed is DxfSpline || seed is DxfPolyline || seed is DxfPolyline2d)
                    {
                        int told = said.Count;
                        JoinInto(s, space, at, alive, null, said, joinedAll, handed);

                        // A POLYLINE picked at once is converted: AutoCAD 2021 says "2 objects converted to 1 polyline".
                        if (seed is DxfPolyline2d && said.Count > told)
                        {
                            string last = said[said.Count - 1];
                            // The line starts with the count, in the engine's English.
                            said[said.Count - 1] = CadTexts.Plural(
                                "cmd.modify.objects-converted-to-1-polyline",
                                int.Parse(last.Substring(0, last.IndexOf(' ')), CultureInfo.InvariantCulture)
                            );
                        }
                    }
                    else if (CanTakeOthers(seed))
                    {
                        DxfCurve made =
                            seed is DxfHelix wound ? wound.Spline
                            : spline ? seed.Spline
                            : PolylineOf(seed);

                        if (made == null)
                        {
                            continue;
                        }

                        made.SetPropertiesFrom(seed);
                        List<int> near = alive.Candidates(at, null);
                        var others = near.Select(i => (DxfEntity)alive[i]).ToList();
                        IReadOnlyList<int> taken = made.JoinEntities(others);

                        if (taken.Count == 0)
                        {
                            continue;
                        }

                        s.Append(space, made);
                        alive.Take(at);
                        Gone(s, seed, joinedAll);

                        foreach (int i in taken)
                        {
                            alive.Take(near[i]);
                            Gone(s, (DxfCurve)others[i], joinedAll);
                        }

                        // AutoCAD 2021 says a helix and what meets it are joined, an elliptical arc converted.
                        int met = taken.Count + 1;
                        said.Add(
                            seed is DxfHelix
                                ? spline
                                    ? CadTexts.Plural("cmd.modify.objects-joined-into-1-spline", met)
                                    : CadTexts.Plural("cmd.modify.objects-joined-into-1-polyline", met)
                                : spline
                                    ? CadTexts.Plural("cmd.modify.objects-converted-to-1-spline", met)
                                    : CadTexts.Plural("cmd.modify.objects-converted-to-1-polyline", met)
                        );
                    }
                }

                PolylinesLightweight(c, s, space, joinedAll, true);
                TieHanded(s, handed);
            });

            if (!result.Succeeded)
            {
                meter.Token.ThrowIfCancellationRequested();
                yield break;
            }

            if (source != null && circleGroups.Count == 0)
            {
                int joinedTargets = Math.Max(0, joinedAll.Count - 1);
                int notJoinedTargets = remainingUsable.Count(h =>
                    !string.Equals(h, source, StringComparison.OrdinalIgnoreCase) && !joinedAll.Contains(h)
                );
                c.Write(SingleSourceJoinSummary(sourceEntity, joinedTargets, discarded + notJoinedTargets));
                yield break;
            }

            discarded += remainingUsable.Count(h => !joinedAll.Contains(h));

            if (said.Count == 0)
            {
                if (!declinedAnyCircle || discarded > 0)
                {
                    c.Write(CadTexts.Format("cmd.modify.0-objects-joined", DiscardedObjectsLine(discarded)));
                }
            }
            else
            {
                if (discarded > 0)
                {
                    said[said.Count - 1] = CadTexts.Join(said[said.Count - 1], ", ", DiscardedObjectsLine(discarded));
                }

                foreach (string line in said)
                {
                    c.Write(line);
                }
            }
        }

        private static string SingleSourceJoinSummary(DxfEntity sourceEntity, int joined, int discarded)
        {
            if (sourceEntity is DxfPolyline || sourceEntity is DxfPolyline2d)
            {
                return CadTexts.Plural("cmd.modify.segments-added-to-polyline", joined);
            }

            string summary =
                sourceEntity is DxfLine ? CadTexts.Plural("cmd.modify.lines-joined-to-source", joined)
                : sourceEntity is DxfArc ? CadTexts.Plural("cmd.modify.arcs-joined-to-source", joined)
                : sourceEntity is DxfEllipse ? CadTexts.Plural("cmd.modify.elliptical-arcs-joined-to-source", joined)
                : CadTexts.Plural("cmd.modify.objects-joined-to-source", joined);
            return discarded > 0 ? CadTexts.Join(summary, ", ", DiscardedObjectsLine(discarded)) : summary;
        }

        private static string DiscardedObjectsLine(int discarded) =>
            CadTexts.Plural("cmd.modify.objects-discarded-from-the-operation", discarded);

        /// <summary>
        /// Finds groups of two or more coplanar, concentric, equal-radius arcs in <paramref name="usable"/> that AutoCAD
        /// 2021 takes for a full circle (<see cref="ArcsComeRound"/>).
        /// </summary>
        private static List<List<string>> FindFullCircleArcGroups(
            CadCommandContext c,
            List<string> usable,
            string source
        )
        {
            var groups = new List<List<string>>();
            Tolerance tol = c.Session.Tolerance;
            var arcs = new List<KeyValuePair<string, DxfArc>>();

            foreach (string handle in usable)
            {
                if (c.Document.FindEntity(handle) is DxfArc arc && arc.Radius > tol.EqualPoint)
                {
                    arcs.Add(new KeyValuePair<string, DxfArc>(handle, arc));
                }
            }

            if (arcs.Count < 2)
            {
                return groups;
            }

            if (source != null && !string.Equals(arcs[0].Key, source, StringComparison.OrdinalIgnoreCase))
            {
                return groups;
            }

            var grouped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int limit = source != null ? 1 : arcs.Count;
            var centers = new CadPointCells(Math.Max(1E-3, 100.0 * tol.EqualPoint));
            var near = new List<int>();

            for (int i = 0; i < arcs.Count; i++)
            {
                centers.Add(arcs[i].Value.Center, i);
            }

            for (int i = 0; i < limit; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                string seedHandle = arcs[i].Key;

                if (!grouped.Add(seedHandle))
                {
                    continue;
                }

                DxfArc seed = arcs[i].Value;
                var cluster = new List<KeyValuePair<string, DxfArc>> { arcs[i] };

                near.Clear();
                centers.Near(seed.Center, near);
                near.Sort();

                foreach (int j in near)
                {
                    if (j <= i || grouped.Contains(arcs[j].Key))
                    {
                        continue;
                    }

                    DxfArc other = arcs[j].Value;

                    if (
                        Math.Abs(other.Radius - seed.Radius) <= tol.EqualPoint
                        && other.Center.IsEqualTo(seed.Center, tol)
                        && other.Normal.IsParallelTo(seed.Normal, tol)
                    )
                    {
                        cluster.Add(arcs[j]);
                        grouped.Add(arcs[j].Key);
                    }
                }

                if (cluster.Count >= 2 && ArcsComeRound(seed, cluster, tol))
                {
                    groups.Add(cluster.Select(p => p.Key).ToList());
                }
            }

            return groups;
        }

        // Whether arcs of one circle come round: AutoCAD 2021 runs counter-clockwise from the start of the first arc to the
        // farthest end of the others, and where an arc reaches that start again it is a circle. An arc from 1 to 2 rad with one
        // from 0 to 1 picked after it is a circle, the same two the other way round the arc from 0 to 2. An end within the
        // point tolerance of the start reaches it, as the library's JOIN takes it for the whole circle: AutoCAD asked at a
        // gap of 3E-7 rad and made an arc at 1E-6.
        private static bool ArcsComeRound(DxfArc seed, List<KeyValuePair<string, DxfArc>> cluster, Tolerance tol)
        {
            const double fullTurn = 2.0 * Math.PI;
            double reach = Math.Max(tol.EqualPoint / seed.Radius, 1E-9);
            GeoVector3 normal = seed.Normal.Normalize();
            GeoVector3 u = seed.Center.GetVectorTo(seed.StartPoint);
            u = u.Subtract(normal.Multiply(u.DotProduct(normal)));

            if (u.Length <= tol.EqualPoint)
            {
                return false;
            }

            u = u.Normalize();
            GeoVector3 v = normal.CrossProduct(u);

            for (int i = 1; i < cluster.Count; i++)
            {
                DxfArc arc = cluster[i].Value;
                double sweep = arc.TotalAngle;

                if (!(sweep > reach))
                {
                    continue;
                }

                bool sameSense = arc.Normal.DotProduct(normal) >= 0.0;
                GeoPoint3 fromPoint = sameSense ? arc.StartPoint : arc.EndPoint;
                GeoVector3 radial = seed.Center.GetVectorTo(fromPoint);
                double start = Math.Atan2(radial.DotProduct(v), radial.DotProduct(u));

                if (start < 0.0)
                {
                    start += fullTurn;
                }

                // One that starts where the first does, but for the rounding, starts there.
                if (start > fullTurn - reach)
                {
                    start = 0.0;
                }

                if (start + sweep >= fullTurn - reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Makes each POLYLINE joined into a LWPOLYLINE again in its own place at PLINETYPE 1 and 2, as AutoCAD 2021 leaves it;
        /// at 0 it stays a POLYLINE where a source object took the others in, and becomes one all the same where objects picked
        /// at once were joined (AutoCAD 2021's console: a POLYLINE and a line, two POLYLINEs, a POLYLINE, an arc and a line,
        /// and two lines each gave a LWPOLYLINE at 0). In a drawing of R12 it stays a POLYLINE.
        /// </summary>
        /// <param name="c">The context.</param>
        /// <param name="s">The edit.</param>
        /// <param name="space">The space the objects are in.</param>
        /// <param name="joined">The handles of what was joined.</param>
        /// <param name="atOnce">Whether the objects were picked at once, not joined into a source object.</param>
        private static void PolylinesLightweight(
            CadCommandContext c,
            CadEditScope s,
            CadSpace space,
            HashSet<string> joined,
            bool atOnce
        )
        {
            if (
                (!atOnce && c.Remembered("plinetype", 2.0) == 0.0)
                || string.CompareOrdinal(c.Database.Version, "AC1014") < 0
            )
            {
                return;
            }

            foreach (string handle in joined.OrderBy(h => h, StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (
                    s.Document.FindEntity(handle) is DxfPolyline2d heavy
                    && !heavy.IsErased
                    && heavy.PolyType == DxfPoly2dType.SimplePoly
                )
                {
                    s.Record(new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Lightweight"));
                    new DxfPolyline().ConvertFrom(heavy, true);
                    s.Record(
                        new CadEditRecord(CadEditRecordKind.Added, handle) { Space = space.Name, ReplacesObject = true }
                    );
                }
            }
        }

        // Makes the ties handed on by what was taken, on the polyline that took it, where that has become a LWPOLYLINE. AutoCAD
        // 2021 unties all of a POLYLINE that stays one (PLINETYPE 0) and takes a light one in JOIN.
        private static void TieHanded(
            CadEditScope s,
            List<KeyValuePair<string, List<CadDimAssociation.BrokenTie>>> handed
        )
        {
            foreach (KeyValuePair<string, List<CadDimAssociation.BrokenTie>> one in handed)
            {
                if (s.Document.FindEntity(one.Key) is DxfPolyline seed && !seed.IsErased)
                {
                    CadDimAssociation.TieTaken(s.Document, seed, one.Value);
                }
            }
        }

        /// <summary>Joins into a seed what of the others it takes (of one kind where given), erasing them, and says how many.</summary>
        private static void JoinInto(
            CadEditScope s,
            CadSpace space,
            int at,
            CadJoinPool alive,
            Type kind,
            List<string> said,
            HashSet<string> joinedAll,
            List<KeyValuePair<string, List<CadDimAssociation.BrokenTie>>> handed
        )
        {
            CadProgressMeter.Current?.ThrowIfCancelled();

            DxfCurve seed = alive[at];

            if (!(CanTakeOthers(seed) || seed is DxfArc) || !alive.Others(at, kind))
            {
                return;
            }

            List<int> near = alive.Candidates(at, kind);
            var others = near.Select(i => (DxfEntity)alive[i]).ToList();

            // A POLYLINE drawn as one is given new vertices: the ties that name the old ones are made again on them.
            List<CadDimAssociation.BrokenTie> ties = seed is DxfPolyline2d heavy
                ? CadDimAssociation.CaptureHeavyTies(space.Block, heavy)
                : null;
            IReadOnlyList<int> taken = JoinCurves(seed, others);

            if (taken.Count == 0)
            {
                return;
            }

            if (ties != null)
            {
                CadDimAssociation.TieHeavyJoined(s.Document, (DxfPolyline2d)seed, ties, taken.Select(i => others[i]));
            }

            // AutoCAD 2021 keeps what was tied to a light polyline a POLYLINE takes, and no other tie of what JOIN takes.
            if (seed is DxfPolyline2d)
            {
                List<CadDimAssociation.BrokenTie> light = CadDimAssociation.CaptureTakenTies(
                    space.Block,
                    taken.Select(i => others[i]).OfType<DxfPolyline>()
                );

                if (light.Count > 0)
                {
                    handed.Add(new KeyValuePair<string, List<CadDimAssociation.BrokenTie>>(seed.Handle, light));
                }
            }

            joinedAll.Add(seed.Handle);
            alive.Take(at);
            s.Record(new CadEditRecord(CadEditRecordKind.Reshaped, seed.Handle, "Join"));
            bool same = true;

            foreach (int i in taken)
            {
                same &= others[i].GetType() == seed.GetType();
                alive.Take(near[i]);
                Gone(s, (DxfCurve)others[i], joinedAll);
            }

            int count = taken.Count + 1;
            said.Add(same ? JoinedAlike(seed, count) : JoinedObjects(seed, count));

            // The seed stays to join again end to end, as a line joined to a collinear one may still meet an arc.
            if (!(seed is DxfSpline))
            {
                alive.Return(at);
            }
        }

        private static List<CadEditRecord> PlanJoinEdits(
            CadCommandContext c,
            List<string> usable,
            string source,
            bool oneCurve
        )
        {
            var records = new List<CadEditRecord>();
            var handles = new List<string>();
            var copies = new List<DxfCurve>();

            foreach (string h in usable)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();

                if (c.Document.FindEntity(h) is DxfCurve curve)
                {
                    handles.Add(h);
                    copies.Add((DxfCurve)curve.Clone());
                }
            }

            if (copies.Count < 2)
            {
                return records;
            }

            var clones = new CadJoinPool(handles, copies);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddRecord(CadEditRecordKind kind, string handle, string detail)
            {
                if (seen.Add(handle))
                {
                    records.Add(new CadEditRecord(kind, handle, detail));
                }
            }

            void DryJoin(int seed, Type kind)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();

                if (!(CanTakeOthers(clones[seed]) || clones[seed] is DxfArc) || !clones.Others(seed, kind))
                {
                    return;
                }

                List<int> others = clones.Candidates(seed, kind);
                IReadOnlyList<int> taken = JoinCurves(clones[seed], others.Select(o => (DxfEntity)clones[o]).ToList());

                if (taken.Count == 0)
                {
                    return;
                }

                AddRecord(CadEditRecordKind.Reshaped, handles[seed], "Join");
                clones.Take(seed);

                foreach (int i in taken)
                {
                    AddRecord(CadEditRecordKind.Erased, handles[others[i]], null);
                    clones.Take(others[i]);
                }

                if (!(clones[seed] is DxfSpline))
                {
                    clones.Return(seed);
                }
            }

            if (source != null)
            {
                Type onlyKind =
                    clones[0] is DxfLine || clones[0] is DxfArc || clones[0] is DxfEllipse ? clones[0].GetType() : null;
                if (clones[0] is DxfHelix coil)
                {
                    // The helix goes and a new spline takes its place, where something meets it.
                    var others = copies.Skip(1).Cast<DxfEntity>().ToList();
                    IReadOnlyList<int> met = coil.Spline.JoinEntities(others);

                    if (met.Count > 0)
                    {
                        AddRecord(CadEditRecordKind.Erased, handles[0], null);

                        foreach (int i in met)
                        {
                            AddRecord(CadEditRecordKind.Erased, handles[i + 1], null);
                        }
                    }

                    return records;
                }

                DryJoin(0, onlyKind);
                return records;
            }

            foreach (
                Type kind in oneCurve ? new[] { typeof(DxfLine), typeof(DxfArc), typeof(DxfEllipse) } : new Type[0]
            )
            {
                foreach (int seed in clones.Where(e => e.GetType() == kind))
                {
                    if (clones.Has(seed))
                    {
                        DryJoin(seed, kind);
                    }
                }
            }

            foreach (
                int at in clones
                    .Where(e => e is DxfSpline || e is DxfEllipse || e is DxfHelix)
                    .Concat(clones.Where(e => e is DxfPolyline || e is DxfPolyline2d))
                    .Concat(clones.Where(e => e is DxfLine || e is DxfArc))
                    .ToList()
            )
            {
                CadProgressMeter.Current?.ThrowIfCancelled();

                if (!clones.Has(at))
                {
                    continue;
                }

                DxfCurve seed = clones[at];
                bool spline = seed is DxfEllipse || seed is DxfHelix;

                if (seed is DxfSpline || seed is DxfPolyline || seed is DxfPolyline2d)
                {
                    DryJoin(at, null);
                }
                else if (CanTakeOthers(seed))
                {
                    DxfCurve made =
                        seed is DxfHelix wound ? wound.Spline
                        : spline ? seed.Spline
                        : PolylineOf(seed);

                    if (made == null)
                    {
                        continue;
                    }

                    List<int> others = clones.Candidates(at, null);
                    IReadOnlyList<int> taken = made.JoinEntities(others.Select(o => (DxfEntity)clones[o]).ToList());

                    if (taken.Count == 0)
                    {
                        continue;
                    }

                    AddRecord(CadEditRecordKind.Erased, handles[at], null);
                    clones.Take(at);

                    foreach (int i in taken)
                    {
                        AddRecord(CadEditRecordKind.Erased, handles[others[i]], null);
                        clones.Take(others[i]);
                    }
                }
            }

            return records;
        }

        // A helix picked first, and what meets it end to end: a new SPLINE in its place in the draw order, the helix and the
        // others erased, as AutoCAD 2021 joins one; nothing where nothing meets it.
        private static void JoinHelix(
            CadCommandContext c,
            CadEditScope s,
            CadSpace space,
            CadJoinPool alive,
            HashSet<string> joinedAll
        )
        {
            var helix = (DxfHelix)alive[0];
            var others = alive.Where(e => e != helix).Select(i => (DxfEntity)alive[i]).ToList();
            DxfSpline made = helix.Spline;
            IReadOnlyList<int> taken = made.JoinEntities(others);

            if (taken.Count == 0)
            {
                return;
            }

            s.Append(space, made);
            CadDrawPlaces places = c.Places ?? new CadDrawPlaces(space, CadDrawPlaces.Inherits(c.Session), once: true);
            places.Above(helix, new DxfCurve[] { made });

            if (c.Places == null)
            {
                places.Finish(s);
            }

            Gone(s, helix, joinedAll);

            foreach (int i in taken)
            {
                Gone(s, (DxfCurve)others[i], joinedAll);
            }
        }

        private static void Gone(CadEditScope s, DxfCurve entity, HashSet<string> joinedAll)
        {
            joinedAll.Add(entity.Handle);
            s.Record(new CadEditRecord(CadEditRecordKind.Erased, entity.Handle));
            Lisp.LispDrawing.NoteErased(s.Document, s.Document.WorkingSpace.Block, new[] { (DxfEntity)entity });
            entity.Erase();
        }

        /// <summary>
        /// Whether all of some curves are lines of one line, arcs of one circle or elliptical arcs of one ellipse, the only
        /// case in which AutoCAD 2021's JOIN of objects picked at once fills the gaps between them: two lines from (0, 0) to
        /// (10, 0) and from (20, 0) to (30, 0) make one line, and with any other object picked beside them, another line,
        /// circle or text, they stay two, only what meets end to end being joined. A line of no length on the line is of it,
        /// and an arc of no radius is of the circle of others of no radius about its centre.
        /// </summary>
        private static bool OnOneCurve(IReadOnlyList<DxfCurve> curves)
        {
            if (curves.Count == 0 || curves.Any(c => c.GetType() != curves[0].GetType()))
            {
                return false;
            }

            double near = Tolerance.Default.EqualPoint;

            switch (curves[0])
            {
                case DxfLine _:
                {
                    // The longest says the direction best.
                    var longest = (DxfLine)curves[0];
                    GeoVector3 along = longest.StartPoint.GetVectorTo(longest.EndPoint);

                    foreach (DxfCurve curve in curves)
                    {
                        var line = (DxfLine)curve;
                        GeoVector3 run = line.StartPoint.GetVectorTo(line.EndPoint);

                        if (run.Length > along.Length)
                        {
                            longest = line;
                            along = run;
                        }
                    }

                    if (!(along.Length > near))
                    {
                        return false;
                    }

                    GeoVector3 unit = along.Divide(along.Length);
                    GeoPoint3 origin = longest.StartPoint;

                    bool Off(GeoPoint3 point)
                    {
                        GeoVector3 d = origin.GetVectorTo(point);
                        return d.Subtract(unit.Multiply(d.DotProduct(unit))).Length > near;
                    }

                    return curves.All(c => !Off(((DxfLine)c).StartPoint) && !Off(((DxfLine)c).EndPoint));
                }
                case DxfArc first:
                    return curves
                        .Cast<DxfArc>()
                        .All(arc =>
                            arc.Center.IsEqualTo(first.Center, Tolerance.Default)
                            && Math.Abs(arc.Radius - first.Radius) <= near
                            && SameAxis(arc.Normal, first.Normal)
                        );
                case DxfEllipse first:
                    return curves
                        .Cast<DxfEllipse>()
                        .All(e =>
                            e.Center.IsEqualTo(first.Center, Tolerance.Default)
                            && Math.Abs(e.MajorAxis.Length - first.MajorAxis.Length) <= near
                            && Math.Abs(e.MinorAxis.Length - first.MinorAxis.Length) <= near
                            && SameAxis(e.Normal, first.Normal)
                            && SameAxis(e.MajorAxis, first.MajorAxis)
                        );
                default:
                    return false;
            }
        }

        private static bool SameAxis(GeoVector3 a, GeoVector3 b) =>
            a.CrossProduct(b).Length <= Tolerance.Default.EqualVector * a.Length * b.Length;

        /// <summary>
        /// What of the others a curve takes in, as <see cref="DxfEntity.JoinEntities"/>; an arc of no radius, which the
        /// library refuses, takes the others of no radius about its centre, as AutoCAD 2021's JOIN does: the arc from 0 to 1
        /// and the one from 2 to 3 make the arc from 0 to 3.
        /// </summary>
        private static IReadOnlyList<int> JoinCurves(DxfCurve seed, IReadOnlyList<DxfEntity> others)
        {
            if (!(seed is DxfArc speck) || CanTakeOthers(speck))
            {
                return seed.JoinEntities(others);
            }

            // The same arcs of radius 1, which the library joins by their angles.
            var at = new List<int>();
            var round = new List<DxfEntity>();

            for (int i = 0; i < others.Count; i++)
            {
                if (others[i] is DxfArc arc && !CanTakeOthers(arc))
                {
                    at.Add(i);
                    round.Add(new DxfArc(arc.Center, arc.Normal, 1.0, arc.StartAngle, arc.EndAngle));
                }
            }

            var unit = new DxfArc(speck.Center, speck.Normal, 1.0, speck.StartAngle, speck.EndAngle);
            List<int> taken = unit.JoinEntities(round).Select(i => at[i]).ToList();

            if (taken.Count > 0)
            {
                speck.StartAngle = unit.StartAngle;
                speck.EndAngle = unit.EndAngle;
            }

            return taken;
        }

        /// <summary>
        /// Whether a curve has a length for the library to join others along: not a line of no length, which has no direction
        /// for them to run along, nor an arc or an elliptical arc of no radius, which has no curve. A line of no length is no
        /// source; another may still take it, as a line one lying on it. An arc of no radius takes others of no radius (see
        /// JoinCurves).
        /// </summary>
        private static bool CanTakeOthers(DxfCurve curve)
        {
            double none = Tolerance.Default.EqualPoint;

            switch (curve)
            {
                case DxfLine line:
                    return line.StartPoint.DistanceTo(line.EndPoint) > none;
                case DxfArc arc:
                    return arc.Radius > none;
                case DxfEllipse ellipse:
                    double major = ellipse.MajorAxis.Length;
                    return major > none && major * ellipse.RadiusRatio > none;
                default:
                    return true;
            }
        }

        // What JOIN says of objects of one kind, as the seed is; several elliptical arcs make one arc.
        private static string JoinedAlike(DxfCurve seed, int count)
        {
            switch (seed)
            {
                case DxfLine _:
                    return CadTexts.Plural("cmd.modify.lines-joined-into-1", count);
                case DxfArc _:
                    return CadTexts.Plural("cmd.modify.arcs-joined-into-1", count);
                case DxfEllipse _:
                    return CadTexts.Plural("cmd.modify.elliptical-arcs-joined-into-1", count);
                case DxfSpline _:
                    return CadTexts.Plural("cmd.modify.splines-joined-into-1", count);
                default:
                    return CadTexts.Plural("cmd.modify.polylines-joined-into-1", count);
            }
        }

        // The same of objects of several kinds, said by what the seed is.
        private static string JoinedObjects(DxfCurve seed, int count)
        {
            switch (seed)
            {
                case DxfLine _:
                    return CadTexts.Plural("cmd.modify.objects-joined-into-1-line", count);
                case DxfArc _:
                case DxfEllipse _:
                    return CadTexts.Plural("cmd.modify.objects-joined-into-1-arc", count);
                case DxfSpline _:
                    return CadTexts.Plural("cmd.modify.objects-joined-into-1-spline", count);
                default:
                    return CadTexts.Plural("cmd.modify.objects-joined-into-1-polyline", count);
            }
        }

        /// <summary>Whether JOIN takes an object: an open line, arc, elliptical arc, polyline (a POLYLINE not fitted too) or spline.</summary>
        private static bool Joinable(DxfEntity entity) =>
            (
                entity is DxfLine
                || entity is DxfArc
                || entity is DxfEllipse
                || entity is DxfPolyline
                || (entity is DxfPolyline2d heavy && heavy.PolyType == DxfPoly2dType.SimplePoly)
                || entity is DxfSpline
                || (entity is DxfHelix helix && helix.Turns > 0.0)
            ) && !((DxfCurve)entity).Closed;

        /// <summary>
        /// A polyline of one segment that is a line or an arc lying flat (its normal along Z, either way), in no file, at the
        /// line's or the arc's height; null for one that does not lie flat.
        /// </summary>
        private static DxfPolyline PolylineOf(DxfCurve curve)
        {
            GeoPoint3 start = curve.StartPoint;
            GeoPoint3 end = curve.EndPoint;
            double bulge = 0.0;

            if (curve is DxfArc arc)
            {
                if (Math.Abs(Math.Abs(arc.Normal.Z) - 1.0) > 1E-12)
                {
                    return null;
                }

                bulge = Math.Tan(arc.TotalAngle / 4.0) * (arc.Normal.Z > 0.0 ? 1.0 : -1.0);
            }

            if (Math.Abs(start.Z - end.Z) > Tolerance.Default.EqualPoint)
            {
                return null;
            }

            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(start.X, start.Y), bulge, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(end.X, end.Y), 0.0, 0.0, 0.0);

            if (start.Z != 0.0)
            {
                polyline.Elevation = start.Z;
            }

            return polyline;
        }

        /// <summary>
        /// LENGTHEN: an object picked to measure says its length; DElta, Percent and Total set how an end changes, by a length
        /// or for an arc an angle, and DYnamic moves the end to a point; each object picked after is changed at its end nearer
        /// the pick, Undo taking the last back.
        /// </summary>
        private static IEnumerable<CadPrompt> Lengthen(CadCommandContext c)
        {
            string[] modes = { "DElta", "Percent", "Total", "DYnamic" };
            c.OpenUndoStep();

            while (true)
            {
                yield return CadPrompt
                    .ForEntity(
                        CadTexts.Get("cmd.modify.select-an-object-to-measure"),
                        modes,
                        modes[(int)c.Remembered("lengthen.mode", 2.0)]
                    )
                    .Expecting("Last/Fence/DElta/Percent/Total");

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    if (
                        c.Document.FindEntity(c.Input.Handles[0]) is DxfCurve measured
                        && !(measured is DxfRay)
                        && !(measured is DxfXline)
                    )
                    {
                        Span(measured, out _, out double length);
                        c.Write(
                            measured is DxfArc arc
                                ? CadTexts.Format(
                                    "cmd.modify.current-length-included-angle",
                                    Length(c, length),
                                    Number(arc.TotalAngle * 180.0 / Math.PI)
                                )
                                : CadTexts.Format("cmd.modify.current-length", Length(c, length))
                        );
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                int mode = Array.IndexOf(modes, c.Input.Text);
                c.Remember("lengthen.mode", mode);
                bool angle = false;

                if (mode == 0)
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.modify.enter-delta-length"),
                        null,
                        new[] { "Angle" },
                        Length(c, c.Remembered("lengthen.delta", 0.0))
                    );

                    if (c.Input.Is("Angle"))
                    {
                        yield return CadPrompt
                            .ForAngle(
                                CadTexts.Get("cmd.modify.enter-delta-angle"),
                                null,
                                null,
                                CadUnits.SignedAngle(
                                    c.Remembered("lengthen.deltaAngle", 0.0),
                                    c.Database.Aunits,
                                    c.Database.Auprec
                                )
                            )
                            .Turning();
                        angle = true;

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            c.Remember("lengthen.deltaAngle", c.Input.Number);
                        }
                    }
                    else if (c.Input.Kind == CadInputKind.Number)
                    {
                        c.Remember("lengthen.delta", c.Input.Number);
                    }
                }
                else if (mode == 1)
                {
                    // A value of nought or below is said and asked again, as AutoCAD asks it.
                    while (true)
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.modify.enter-percentage-length"),
                                null,
                                null,
                                // A percentage: decimals to LUPREC places whatever LUNITS is.
                                CadUnits.Length(c.Remembered("lengthen.percent", 100.0), 2, c.Database.Luprec)
                            )
                            .Refusing(CadTexts.Get("cmd.common.requires-numeric-value"));

                        if (NotPositive(c))
                        {
                            continue;
                        }

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            c.Remember("lengthen.percent", c.Input.Number);
                        }

                        break;
                    }
                }
                else if (mode == 2)
                {
                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.modify.specify-total-length"),
                            null,
                            new[] { "Angle" },
                            Length(c, c.Remembered("lengthen.total", 1.0))
                        );

                        if (c.Input.Is("Angle"))
                        {
                            angle = true;

                            while (true)
                            {
                                yield return CadPrompt
                                    .ForAngle(
                                        CadTexts.Get("cmd.modify.specify-total-angle"),
                                        null,
                                        null,
                                        CadUnits.Angle(
                                            c.Remembered("lengthen.totalAngle", 1.0),
                                            c.Database.Aunits == 4 ? 1 : c.Database.Aunits,
                                            c.Database.Auprec
                                        )
                                    )
                                    .Turning();

                                if (c.Input.Kind == CadInputKind.Number)
                                {
                                    // Tolerance.EqualAngleRad defaults to 1 degree, too wide for valid small angles like 0.5 degrees.
                                    if (!(c.Input.Number > 1E-12 && c.Input.Number < 2.0 * Math.PI - 1E-12))
                                    {
                                        c.Write(CadTexts.Get("cmd.modify.value-must-be-greater-than-0"));
                                        continue;
                                    }

                                    c.Remember("lengthen.totalAngle", c.Input.Number);
                                }

                                break;
                            }
                        }
                        else if (NotPositive(c))
                        {
                            continue;
                        }
                        else if (c.Input.Kind == CadInputKind.Number)
                        {
                            c.Remember("lengthen.total", c.Input.Number);
                        }

                        break;
                    }
                }

                var undo = new List<CadGroupMark>();

                while (true)
                {
                    CadPrompt change = CadPrompt
                        .ForEntity(CadTexts.Get("cmd.modify.select-an-object-to-change"), new[] { "Undo" })
                        .Expecting("Fence/Undo]:");

                    // DElta, Percent and Total preview the object as the pick will leave it, hovered; DYnamic asks its point next.
                    if (mode != 3)
                    {
                        change = change.Previewing(
                            CadPreview
                                .Making(c, input =>
                                {
                                    var preview = new List<DxfEntity>();
                                    DxfCurve hovered =
                                        input.Kind == CadInputKind.Selection
                                            ? LengthenableCurve(c, input.Handles[0])
                                            : null;
                                    return hovered != null && Lengthened(c, hovered, input.Point, mode, angle, preview)
                                        ? preview
                                        : null;
                                })
                                .OfResult()
                        );
                    }

                    yield return change;

                    if (c.Input.Is("Undo"))
                    {
                        TakeBackModify(c, undo);
                        continue;
                    }

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    string handle = c.Input.Handles[0];
                    GeoPoint2 at = c.Input.Point;
                    DxfCurve curve = LengthenableCurve(c, handle);

                    if (curve == null)
                    {
                        continue;
                    }

                    // AutoCAD 2021 runs DYnamic on a line, an arc and an elliptical arc only: an open polyline of any kind and a
                    // spline are refused with these words and the next object is asked.
                    if (mode == 3 && !(curve is DxfLine || curve is DxfArc || curve is DxfEllipse))
                    {
                        c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object-by-dynamic"));
                        continue;
                    }

                    bool atStart = NearStart(curve, at);
                    CadGroupMark mark = c.Document.MarkGroup();
                    bool done;

                    if (mode == 3)
                    {
                        GeoPoint3 end = atStart ? curve.StartPoint : curve.EndPoint;
                        DxfCurve dragged = curve;
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.modify.specify-new-end-point"), new GeoPoint2(end.X, end.Y))
                            .Previewing(CadPreview.Making(c, input =>
                                {
                                    var preview = new List<DxfEntity>();
                                    return MoveEnd(c, dragged, atStart, P3(input.Point), preview) ? preview : null;
                                }));

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        GeoPoint3 moved = P3(c.Input.Point);
                        done = Splits(c, "lengthened", () =>
                            MoveEnd(c, (DxfCurve)c.Document.FindEntity(handle), atStart, moved)
                        );
                    }
                    else
                    {
                        done = Lengthened(c, curve, at, mode, angle);
                    }

                    if (done)
                    {
                        undo.Add(mark);
                    }
                }
            }
        }

        /// <summary>
        /// The curve LENGTHEN may change at a handle, or null with AutoCAD 2021's words written: a multiline or an object that is
        /// no curve, one on a locked layer, a closed curve and a curve of a kind it does not lengthen are refused.
        /// </summary>
        private static DxfCurve LengthenableCurve(CadCommandContext c, string handle)
        {
            // AutoCAD 2021's own words for a multiline and for an object that is no curve, a text.
            DxfEntity picked = c.Document.FindEntity(handle);

            if (picked != null && (CadMlineEdit.IsMline(picked) || picked is DxfHelix || !(picked is DxfCurve)))
            {
                c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object"));
                return null;
            }

            if (!CanChange(c, handle, "lengthened"))
            {
                return null;
            }

            var curve = (DxfCurve)picked;

            if (
                curve.Closed
                || !(
                    curve is DxfLine
                    || curve is DxfArc
                    || curve is DxfPolyline
                    || curve is DxfPolyline2d
                    || curve is DxfPolyline3d
                    || curve is DxfEllipse
                    || curve is DxfSpline
                )
            )
            {
                c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object"));
                return null;
            }

            return curve;
        }

        /// <summary>Whether a point picked on a curve is nearer its start than its end by length along it: the end LENGTHEN changes.</summary>
        private static bool NearStart(DxfCurve curve, GeoPoint2 at)
        {
            Span(curve, out _, out double length);
            return (DistanceOf(curve, curve.GetClosestPointTo(P3(at), false)) ?? length) < length / 2.0;
        }

        /// <summary>
        /// Makes a curve the length LENGTHEN's DElta (0), Percent (1) or Total (2) gives, at the end nearer the point it is
        /// picked at, the angle of an arc where <paramref name="angle"/> is set; false, with the reason written, where it
        /// cannot. Given a list to preview into, it adds the curve as it would be to it instead, and changes nothing.
        /// </summary>
        private static bool Lengthened(
            CadCommandContext c,
            DxfCurve curve,
            GeoPoint2 at,
            int mode,
            bool angle,
            List<DxfEntity> preview = null
        )
        {
            Span(curve, out _, out double length);
            bool atStart = NearStart(curve, at);
            double target;

            if (angle)
            {
                if (!(curve is DxfArc arc))
                {
                    c.Write(CadTexts.Get("cmd.modify.the-angle-changes-arcs-only"));
                    return false;
                }

                target =
                    arc.Radius
                    * (
                        mode == 0
                            ? arc.TotalAngle + c.Remembered("lengthen.deltaAngle", 0.0)
                            : c.Remembered("lengthen.totalAngle", 1.0)
                    );
            }
            else
            {
                target =
                    mode == 0 ? length + c.Remembered("lengthen.delta", 0.0)
                    : mode == 1 ? length * c.Remembered("lengthen.percent", 100.0) / 100.0
                    : c.Remembered("lengthen.total", 1.0);
            }

            return Splits(c, "lengthened", () => ToLength(c, curve, atStart, target, preview));
        }

        /// <summary>
        /// Makes a curve a length by its end at one side, run on or cut back; false, with the reason written, where it is not.
        /// Given a list to preview into, it adds the curve as it would be to it instead, and changes nothing.
        /// </summary>
        private static bool ToLength(
            CadCommandContext c,
            DxfCurve curve,
            bool atStart,
            double target,
            List<DxfEntity> preview = null
        )
        {
            double eps = Slack(c);
            Span(curve, out _, out double length);
            string handle = curve.Handle;

            if (!(target > eps))
            {
                c.Write(CadTexts.Get("cmd.modify.the-object-would-be-shortened-to"));
                return false;
            }

            if (target < length - eps)
            {
                IReadOnlyList<DxfCurve> pieces = curve.GetSplitCurves(
                    new[] { curve.GetParameterAtDistance(atStart ? length - target : target) }
                );

                if (pieces.Count == 2 && preview != null)
                {
                    preview.Add(pieces[atStart ? 1 : 0]);
                    return true;
                }

                return pieces.Count == 2
                    && Replace(c, handle, new List<DxfCurve> { pieces[atStart ? 1 : 0] }, "Lengthen");
            }

            if (target <= length + eps)
            {
                return false;
            }

            double more = target - length;
            double parameter;

            switch (curve)
            {
                case DxfLine _:
                    parameter = atStart ? -more : target;
                    break;
                case DxfArc arc:
                    parameter = atStart ? arc.StartParam - more / arc.Radius : arc.EndParam + more / arc.Radius;
                    break;
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfPolyline3d _:
                    int segments = (int)Math.Round(curve.EndParam);

                    if (segments < 1)
                    {
                        c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object-its-end"));
                        return false;
                    }

                    int segment = atStart ? 0 : segments - 1;
                    double run = curve.GetDistanceAtParameter(segment + 1) - curve.GetDistanceAtParameter(segment);

                    if (!(run > eps))
                    {
                        c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object-its-end"));
                        return false;
                    }

                    parameter = atStart ? -more / run : curve.EndParam + more / run;
                    break;
                case DxfEllipse ellipse:
                    parameter = EllipseReach(ellipse, atStart, more);
                    break;
                default:
                    c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object"));
                    return false;
            }

            var tried = (DxfCurve)curve.Clone();

            try
            {
                tried.Extend(parameter);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.modify.cannot-lengthen-this-object-2", exception.Message));
                return false;
            }

            if (preview != null)
            {
                preview.Add(tried);
                return true;
            }

            return c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Lengthen") }, s =>
                ((DxfCurve)s.Document.FindEntity(handle)).Extend(parameter)
            ).Succeeded;
        }

        /// <summary>
        /// The parameter an elliptical arc reaches run on a length past an end round its ellipse, found by halving: the arc's
        /// length grows with its parameter, and short of the whole turn it cannot reach.
        /// </summary>
        private static double EllipseReach(DxfEllipse ellipse, bool atStart, double more)
        {
            var whole = new DxfEllipse(
                ellipse.Center,
                ellipse.Normal,
                ellipse.MajorAxis,
                ellipse.RadiusRatio,
                0.0,
                2.0 * Math.PI
            );
            double turn = 2.0 * Math.PI;
            double total = whole.GetDistanceAtParameter(turn);
            double from = atStart ? ellipse.StartParam : ellipse.EndParam;
            double low = 0.0;
            double high = turn - (ellipse.EndParam - ellipse.StartParam);

            // The distance round the ellipse from the end over a step of parameter, the step taken the way the end runs.
            Func<double, double> along = step =>
            {
                double a = atStart ? from - step : from;
                a -= turn * Math.Floor(a / turn);
                double b = a + step;
                return b <= turn
                    ? whole.GetDistanceAtParameter(b) - whole.GetDistanceAtParameter(a)
                    : total - whole.GetDistanceAtParameter(a) + whole.GetDistanceAtParameter(b - turn);
            };

            for (int i = 0; i < 100 && high - low > 1E-15; i++)
            {
                double middle = 0.5 * (low + high);

                if (along(middle) < more)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            double reach = 0.5 * (low + high);
            return atStart ? from - reach : from + reach;
        }

        /// <summary>
        /// LENGTHEN DYnamic: the end moved to the point of its line, circle or ellipse nearest a point, run on or cut back. Given
        /// a list to preview into, it adds the curve as it would be to it instead, and changes nothing, as the end previews
        /// following the cursor.
        /// </summary>
        private static bool MoveEnd(
            CadCommandContext c,
            DxfCurve curve,
            bool atStart,
            GeoPoint3 point,
            List<DxfEntity> preview = null
        )
        {
            double eps = Slack(c);
            DxfCurve run = RunOn(c, curve, atStart, out _, out _);

            if (run == null)
            {
                c.Write(CadTexts.Get("cmd.modify.cannot-lengthen-this-object-its-end"));
                return false;
            }

            GeoPoint3 target = run is DxfRay ray
                ? new DxfLine(ray.BasePoint, ray.BasePoint.Add(ray.UnitDir)).GetClosestPointTo(point, true)
                : run.GetClosestPointTo(point, false);

            if (curve.GetClosestPointTo(target, false).DistanceTo(target) <= eps)
            {
                Span(curve, out _, out double length);
                double at = DistanceOf(curve, target) ?? length;
                return ToLength(c, curve, atStart, atStart ? length - at : at, preview);
            }

            string handle = curve.Handle;

            var moved = (DxfCurve)curve.Clone();

            try
            {
                moved.Extend(atStart, target);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.modify.cannot-lengthen-this-object-2", exception.Message));
                return false;
            }

            if (preview != null)
            {
                preview.Add(moved);
                return true;
            }

            return c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Lengthen") }, s =>
                ((DxfCurve)s.Document.FindEntity(handle)).Extend(atStart, target)
            ).Succeeded;
        }

        /// <summary>
        /// Puts the pieces kept of a curve in its place, one undo record: a line, an arc, a ray, a polyline, an elliptical arc or
        /// a spline keeps its handle with the first piece where that is of its kind, as AutoCAD keeps the object, a circle cut
        /// to an arc keeps it with the arc (AutoCAD 2021 leaves ARC:181 where CIRCLE:181 was), and the other pieces are new; any
        /// other curve, a heavy 2D or a 3D polyline among them, is erased and the pieces added, as AutoCAD makes new ones.
        /// </summary>
        private static bool Replace(CadCommandContext c, string handle, List<DxfCurve> kept, string how)
        {
            DxfEntity entity = c.Document.FindEntity(handle);
            CadSpace space = c.Document.FindSpace(handle);
            bool inPlace =
                kept.Count > 0
                && (
                    (
                        kept[0].GetType() == entity.GetType()
                        && (
                            entity is DxfLine
                            || entity is DxfArc
                            || entity is DxfRay
                            || entity is DxfPolyline
                            || entity is DxfEllipse
                            || entity is DxfSpline
                            || entity is DxfHelix
                        )
                    ) || (entity is DxfCircle && kept[0] is DxfArc)
                );
            var planned = new[]
            {
                new CadEditRecord(
                    inPlace ? CadEditRecordKind.Reshaped : CadEditRecordKind.Erased,
                    handle,
                    inPlace ? how : null
                ),
            };

            bool broken = string.Equals(how, "Break", StringComparison.Ordinal);
            bool trimmed = string.Equals(how, "Trim", StringComparison.Ordinal);

            return c.Apply(planned, s =>
            {
                DxfEntity target = s.Document.FindEntity(handle);
                // The ties that move where BREAK or TRIM splits an object, or cuts a lightweight polyline.
                bool transfer = inPlace && (broken || trimmed) && (target is DxfPolyline || kept.Count > 1);
                Dictionary<string, Dictionary<int, GeoPoint3>> breakEnds = transfer
                    ? CadDimAssociation.CaptureBreakEnds(s.Document, target)
                    : null;
                DxfEntity keptFirst = target;

                // A 3D polyline is made anew in pieces: the ties to it are read now and made on the pieces at the end.
                List<CadDimAssociation.BrokenTie> ties =
                    how == "Break" && target is DxfPolyline3d path
                        ? CadDimAssociation.CaptureBreakTies(space.Block, path)
                        : null;
                List<CadDimAssociation.BrokenTie> heavyTies =
                    (how == "Break" || how == "Trim") && target is DxfPolyline2d heavy
                        ? CadDimAssociation.CaptureHeavyTies(space.Block, heavy)
                        : null;

                CadDrawPlaces places = c.Places
                    ?? new CadDrawPlaces(space, CadDrawPlaces.Inherits(c.Session), once: true);

                // Pieces that take the object's place, where it goes and they are all new.
                if (!inPlace)
                {
                    for (int i = 0; i < kept.Count; i++)
                    {
                        s.Append(space, kept[i]);
                    }

                    places.Above(target, kept);

                    // One cut writes its places now, the object still there; it is erased below.
                    if (c.Places == null)
                    {
                        places.Finish(s);
                    }
                }

                if (inPlace && !(target is DxfLine || target is DxfArc || target is DxfRay))
                {
                    // A polyline, an elliptical arc, a spline or a helix: the first piece takes the object's place whole, in one
                    // writing of the drawing, as AutoCAD's HandOverTo does, so that the handle, the extension dictionary and
                    // the extended data stay and nothing the piece holds (a spline's fit data, a polyline's widths) is lost.
                    target.HandOverTo(kept[0], true, true);
                    keptFirst = kept[0];
                }
                else if (inPlace)
                {
                    switch (target)
                    {
                        case DxfLine line:
                            line.StartPoint = kept[0].StartPoint;
                            line.EndPoint = kept[0].EndPoint;
                            break;
                        case DxfArc arc:
                            arc.StartAngle = ((DxfArc)kept[0]).StartAngle;
                            arc.EndAngle = ((DxfArc)kept[0]).EndAngle;
                            break;
                        case DxfRay ray:
                            ray.BasePoint = ((DxfRay)kept[0]).BasePoint;
                            break;
                    }
                }
                else
                {
                    target.Erase();
                }

                List<DxfCurve> addedPieces = breakEnds != null ? new List<DxfCurve>(kept.Count - 1) : null;

                for (int i = 1; inPlace && i < kept.Count; i++)
                {
                    s.Append(space, kept[i]);
                    addedPieces?.Add(kept[i]);
                }

                if (inPlace)
                {
                    // A polyline, an elliptical arc or a spline handed over is the first piece's object from here on.
                    places.Above(keptFirst, kept.Skip(1));
                }

                // A fence writes the places of all its cuts together.
                if (c.Places == null)
                {
                    places.Finish(s);
                }

                if (breakEnds != null)
                {
                    CadDimAssociation.TransferBreakEnds(s.Document, keptFirst, addedPieces, breakEnds);
                }

                if (heavyTies != null && heavyTies.Count > 0)
                {
                    CadDimAssociation.TieHeavyPieces(s.Document, kept.OfType<DxfPolyline2d>().ToList(), heavyTies);
                }

                if (ties != null && ties.Count > 0)
                {
                    CadDimAssociation.TieBreakPieces(s.Document, kept.OfType<DxfPolyline3d>().ToList(), ties);
                }
            }).Succeeded;
        }

        /// <summary>
        /// Whether an object may be cut, run on or joined: a curve, on no locked layer, of no owner; false with the reason
        /// written, as AutoCAD writes it, or as the owner gate words one of a model drawing.
        /// </summary>
        private static bool CanChange(CadCommandContext c, string handle, string done)
        {
            DxfEntity entity = c.Document.FindEntity(handle);

            if (entity == null)
            {
                return false;
            }

            if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                c.Write(
                    done == "extended" || done == "trimmed"
                        ? CadCommandContext.LockedLine(1)
                        : CadTexts.Get("cmd.modify.object-is-on-a-locked-layer")
                );
                return false;
            }

            Func<string, bool> held = c.Document.RefEditLockTest();

            if (held != null && held(handle))
            {
                return false;
            }

            if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
            {
                string kind =
                    entity is DxfDimension
                        ? CadTexts.Get("cmd.common.kind-dimension")
                        : CadOwnerEditGate.Describe(entity);
                c.Write(BelongsToModel(done, kind));
                return false;
            }

            if (
                entity is DxfPolyline emptyPoly
                && emptyPoly.NumberOfVertices == 0
                && (done == "trimmed" || done == "extended" || done == "broken" || done == "lengthened")
            )
            {
                c.Write(
                    done == "extended" ? CadTexts.Get("cmd.modify.cannot-extend-this-object")
                    : done == "trimmed" ? CadTexts.Get("cmd.modify.cannot-trim-this-object")
                    : CannotBe(done, CadOwnerEditGate.Describe(entity))
                );
                return false;
            }

            // A helix is split but not run on by the library, and one of no turns, which a file may hold, has nothing to
            // split; as a cutting edge or a boundary a helix serves as any curve.
            if (
                entity is DxfHelix coil
                && (done == "extended" || ((done == "trimmed" || done == "broken") && coil.Turns <= 0.0))
            )
            {
                c.Write(
                    done == "extended" ? CadTexts.Get("cmd.modify.cannot-extend-this-object")
                    : done == "trimmed" ? CadTexts.Get("cmd.modify.cannot-trim-this-object")
                    : CadTexts.Get("cmd.modify.this-helix-cannot-be-broken")
                );
                return false;
            }

            // A multiline is trimmed and extended (CadCommands.MlineTrim); a linear or aligned dimension is extended
            // and trimmed along its origin chord, and an ordinate dimension is extended along its feature-to-leader chord.
            if (
                !(entity is DxfCurve)
                && done != "erased"
                && !(CadMlineEdit.IsMline(entity) && (done == "trimmed" || done == "extended"))
                && !((done == "extended" || done == "trimmed") && CanCutDimension(entity, done == "extended"))
            )
            {
                c.Write(
                    done == "extended" ? CadTexts.Get("cmd.modify.cannot-extend-this-object")
                    : done == "trimmed" ? CadTexts.Get("cmd.modify.cannot-trim-this-object")
                    : CannotBe(done, CadOwnerEditGate.Describe(entity))
                );
                return false;
            }

            return true;
        }

        /// <summary>Whether an entity is a plan linear/rotated or aligned dimension (including mirrored -Z).</summary>
        private static bool IsPlanLinearDimension(DxfEntity entity) =>
            (entity is DxfRotatedDimension || entity is DxfAlignedDimension)
            && entity is DxfDimension dimension
            && (dimension.HasFlatNormal || IsFlippedFlatNormal(dimension.Normal));

        /// <summary>Whether an entity is a plan linear/rotated, aligned, or ordinate dimension that EXTEND can extend.</summary>
        private static bool IsExtendableDimension(DxfEntity entity) =>
            IsPlanLinearDimension(entity)
            || (
                entity is DxfOrdinateDimension ordinate
                && ordinate.Normal.IsEqualTo(GeoVector3.ZAxis, Tolerance.Default)
            );

        /// <summary>Whether an entity is a dimension supported by EXTEND (linear, aligned, ordinate) or TRIM (linear, aligned).</summary>
        private static bool CanCutDimension(DxfEntity entity, bool extend) =>
            extend ? IsExtendableDimension(entity) : IsPlanLinearDimension(entity);

        /// <summary>
        /// Extends a linear, rotated, aligned or ordinate dimension as AutoCAD 2021 does (measured in accoreconsole):
        /// treats the segment between groups 13 and 14 (<c>XLine1Point</c>–<c>XLine2Point</c> or
        /// <c>DefiningPoint</c>–<c>LeaderEndPoint</c>) as the extended line, moves whichever end the pick projects
        /// closer to along that line to the nearest boundary ahead, and redraws and re-measures in one undo step.
        /// </summary>
        private static bool ExtendDimension(
            CadCommandContext c,
            string handle,
            GeoPoint2 at,
            IReadOnlyList<string> edges,
            List<DxfEntity> preview
        )
        {
            var dimension = (DxfDimension)c.Document.FindEntity(handle);
            DimensionChord(dimension, out GeoPoint3 p1, out GeoPoint3 p2);
            GeoVector3 span = p1.GetVectorTo(p2);
            double eps = Slack(c);

            if (!(span.Length > eps))
            {
                c.Write(CadTexts.Get("cmd.modify.path-does-not-intersect-with-the"));
                return false;
            }

            var pick = new GeoPoint3(at.X, at.Y, p1.Z);
            bool atStart = p1.GetVectorTo(pick).DotProduct(span) < 0.5 * span.DotProduct(span);
            GeoPoint3 end = atStart ? p1 : p2;
            GeoPoint3 other = atStart ? p2 : p1;
            GeoVector3 way = (atStart ? span.Negate() : span).Normalize();
            bool quick = c.Remembered(ModeKey, 1.0) != 0.0 && edges == null;
            bool extendEdges = !quick && c.Remembered(EdgeKey, 0.0) != 0.0;
            edges = WithoutBlocks(c, edges);

            if (!NearestRayHit(c, end, way, handle, edges, extendEdges, eps, out GeoPoint3 to))
            {
                bool edgeBehind = NearestRayHit(c, other, way.Negate(), handle, edges, extendEdges, eps, out _);
                c.Write(
                    edgeBehind
                        ? CadTexts.Get("cmd.modify.no-edge-in-that-direction")
                        : CadTexts.Get("cmd.modify.path-does-not-intersect-with-the")
                );
                return false;
            }

            if (preview != null)
            {
                return PreviewExtendedDimension(dimension, atStart, to, preview);
            }

            return ApplyDimensionOriginMove(c, handle, atStart, to, extend: true);
        }

        // The edges a dimension is trimmed or extended to: AutoCAD 2021 takes nothing a block reference holds, neither its
        // lines nor its words, though a line of a block cuts a multiline and breaks a dimension (DIMBREAK).
        private static IReadOnlyList<string> WithoutBlocks(CadCommandContext c, IReadOnlyList<string> edges) =>
            edges?.Where(h => !(c.Document.FindEntity(h) is DxfBlockReference)).ToList();

        /// <summary>
        /// Trims a linear, rotated or aligned dimension as AutoCAD 2021 does (measured in accoreconsole): intersects
        /// explicit cutting edges with the origin chord (groups 13–14), moves the picked side's origin to the cut via
        /// <see cref="ApplyDimensionOriginMove"/>, refuses splits between two cutting edges with
        /// <c>"Dimensions may not be split"</c>, writes <c>"Does not intersect with the cutting edge."</c> when no
        /// explicit cutting edge is chosen in Standard mode or when explicit cutting edges miss, and erases in Quick
        /// mode when no explicit cutting edges were chosen.
        /// </summary>
        private static bool TrimLinearDimension(
            CadCommandContext c,
            string handle,
            GeoPoint2 at,
            IReadOnlyList<string> edges,
            List<DxfEntity> preview
        )
        {
            var dimension = (DxfDimension)c.Document.FindEntity(handle);
            LinearDimensionGeometry(dimension, out GeoPoint3 p1, out GeoPoint3 p2, out GeoPoint2 onLine, out _);
            bool extendEdges = c.Remembered(EdgeKey, 0.0) != 0.0;
            bool quick = c.Remembered(ModeKey, 1.0) != 0.0 && edges == null;
            double eps = Slack(c);
            double length = p1.DistanceTo(p2);
            DxfLine chord = length > eps ? new DxfLine(p1, p2) : null;
            var distances = new List<double>();

            if (chord != null && edges != null)
            {
                DisplayBox box = BoxOf(c, chord);
                GeoAabb3 extents = dimension.GeometricExtents;

                if (!extents.IsEmpty)
                {
                    box = box.Add(extents.Min.X, extents.Min.Y).Add(extents.Max.X, extents.Max.Y).Inflate(eps);
                }

                foreach (DxfEntity edge in Near(c, box, handle, WithoutBlocks(c, edges), extendEdges, asEdges: true))
                {
                    foreach (GeoPoint3 point in Meet(chord, edge, extendEdges, allRun: true))
                    {
                        double? d = DistanceOf(chord, point);

                        if (d.HasValue && d.Value > eps && d.Value < length - eps)
                        {
                            distances.Add(d.Value);
                        }
                    }
                }
            }

            distances.Sort();
            var pick = new GeoPoint3(at.X, at.Y, p1.Z);
            double? pickDist = chord == null ? null : DistanceOf(chord, chord.GetClosestPointTo(pick, false));
            double? low = null;
            double? high = null;

            if (pickDist.HasValue)
            {
                foreach (double d in distances)
                {
                    if (d < pickDist.Value - eps)
                    {
                        low = d;
                    }

                    if (d > pickDist.Value + eps && high == null)
                    {
                        high = d;
                    }
                }
            }

            if (low == null && high == null)
            {
                if (quick)
                {
                    if (preview != null)
                    {
                        if (dimension.DimBlock != null)
                        {
                            GeoTransform3 placing = dimension.PicturePlacing(dimension.DimBlock);

                            foreach (DxfEntity part in dimension.DimBlock)
                            {
                                if (!part.IsErased)
                                {
                                    var copy = (DxfEntity)part.Clone();
                                    copy.TransformBy(placing);
                                    preview.Add(copy);
                                }
                            }
                        }

                        return true;
                    }

                    return EraseAll(c, new[] { handle });
                }

                c.Write(CadTexts.Get("cmd.modify.does-not-intersect-with-the-cutting"));
                return false;
            }

            if (low != null && high != null)
            {
                c.Write(CadTexts.Get("cmd.modify.dimensions-may-not-be-split"));
                return false;
            }

            bool atStart = high.HasValue;
            GeoPoint3 hit = chord.GetPointAtDist(atStart ? high.Value : low.Value);
            LinearDimensionExtended(
                dimension,
                atStart,
                hit,
                out GeoPoint2 n1,
                out GeoPoint2 n2,
                out _,
                out double angle
            );
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));

            bool measures =
                dimension is DxfAlignedDimension
                    ? (n2 - n1).Length > eps
                    : Math.Abs((n2 - n1).X * along.X + (n2 - n1).Y * along.Y) > eps;

            if (!measures)
            {
                c.Write(CadTexts.Get("cmd.modify.does-not-intersect-with-the-cutting"));
                return false;
            }

            if (preview != null)
            {
                double oblique = ObliqueOf(dimension);
                GeoPoint2 removedOrigin = P2(atStart ? p1 : p2);
                GeoPoint2 removedFoot = Foot(removedOrigin, onLine, along, oblique);
                GeoPoint2 cutFoot = Foot(P2(hit), onLine, along, oblique);
                preview.Add(new DxfLine(P3(removedOrigin), P3(removedFoot)));
                preview.Add(new DxfLine(P3(cutFoot), P3(removedFoot)));
                return true;
            }

            return ApplyDimensionOriginMove(c, handle, atStart, hit, extend: false);
        }

        /// <summary>
        /// Moves one origin (or ordinate leader endpoint) of a dimension to an edge intersection in a single undo step,
        /// unties only that moved origin's associativity reference (writing AutoCAD 2021's exact wording), and redraws
        /// and re-measures the dimension. Shared by EXTEND (linear, aligned, ordinate) and TRIM (linear, aligned).
        /// </summary>
        private static bool ApplyDimensionOriginMove(
            CadCommandContext c,
            string handle,
            bool atStart,
            GeoPoint3 to,
            bool extend
        )
        {
            string notice = null;
            bool succeeded = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, extend ? "Extend" : "Trim") },
                s =>
                {
                    var changed = (DxfDimension)s.Document.FindEntity(handle);

                    if (changed is DxfOrdinateDimension ordinate)
                    {
                        if (atStart)
                        {
                            ordinate.DefiningPoint = new GeoPoint3(to.X, to.Y, ordinate.DefiningPoint.Z);
                            notice = UntieMovedOrigin(changed, 1);
                        }
                        else
                        {
                            var next = new GeoPoint3(to.X, to.Y, ordinate.LeaderEndPoint.Z);
                            GeoVector3 shift = next - ordinate.LeaderEndPoint;
                            ordinate.LeaderEndPoint = next;

                            if (!ordinate.UsingDefaultTextPosition)
                            {
                                ordinate.TextPosition = ordinate.TextPosition + shift;
                            }
                        }
                    }
                    else
                    {
                        MoveLinearDimensionOrigin(changed, atStart, to);
                        notice = UntieMovedOrigin(changed, atStart ? 0 : 1);
                    }

                    if (!Redraw(changed, s.Database))
                    {
                        double measured = changed.RecordedMeasurement;

                        if (!double.IsNaN(measured) && !double.IsInfinity(measured))
                        {
                            changed.WriteMeasurement(measured);
                        }
                    }
                }
            ).Succeeded;

            if (succeeded && notice != null)
            {
                c.Write(notice);
            }

            return succeeded;
        }

        private static bool PreviewExtendedDimension(
            DxfDimension dimension,
            bool atStart,
            GeoPoint3 to,
            List<DxfEntity> preview
        )
        {
            DxfDimStyleTableRecord style = dimension.GetDimstyleData();

            if (dimension is DxfOrdinateDimension ordinate)
            {
                GeoPoint2 feature = P2(atStart ? to : ordinate.DefiningPoint);
                GeoPoint2 leaderEnd = P2(atStart ? ordinate.LeaderEndPoint : to);
                GeoPoint2 origin = P2(ordinate.Origin);
                double turn = -ordinate.HorizontalRotation;
                var axis = ordinate.UsingXAxis
                    ? new GeoVector2(Math.Cos(turn), Math.Sin(turn))
                    : new GeoVector2(-Math.Sin(turn), Math.Cos(turn));
                double measured = Math.Abs((feature - origin).X * axis.X + (feature - origin).Y * axis.Y);
                preview.AddRange(
                    Ordinate(
                        style,
                        style.Dimscale,
                        style.Dimtxt,
                        origin,
                        feature,
                        leaderEnd,
                        ordinate.UsingXAxis,
                        turn,
                        Formatted(ordinate, measured, string.Empty),
                        !ordinate.UsingDefaultTextPosition && style.Dimtmove == 2
                    )
                );
                return true;
            }

            LinearDimensionExtended(
                dimension,
                atStart,
                to,
                out GeoPoint2 n1,
                out GeoPoint2 n2,
                out GeoPoint2 line,
                out double angle
            );
            List<DxfEntity> picture = LinearPicture(dimension, style, style.Dimtxt, n1, n2, line, angle);

            if (picture == null)
            {
                return false;
            }

            preview.AddRange(picture);
            return true;
        }

        private static bool NearestRayHit(
            CadCommandContext c,
            GeoPoint3 origin,
            GeoVector3 way,
            string except,
            IReadOnlyList<string> edges,
            bool extendEdges,
            double eps,
            out GeoPoint3 hit
        )
        {
            var ray = new DxfRay { BasePoint = origin, UnitDir = way };
            double best = double.PositiveInfinity;
            int bestOrder = int.MaxValue;
            hit = default;
            bool found = false;
            List<DxfEntity> near = Near(c, BoxOf(c, ray), except, edges, extendEdges, null, true, false);

            foreach (
                (DxfEntity edge, int order, double enters) in AlongRay(c, near, origin, way, extendEdges, eps, null)
            )
            {
                // Each block after this one is entered further along than what is met already.
                if (enters > best)
                {
                    break;
                }

                foreach (GeoPoint3 point in Meet(ray, edge, extendEdges))
                {
                    double travel = origin.GetVectorTo(point).DotProduct(way);

                    // Of two edges met as far off, the first of them in the order of the handles, as ever.
                    if (travel > eps && (travel < best || (!(travel > best) && order < bestOrder)))
                    {
                        best = travel;
                        bestOrder = order;
                        hit = point;
                        found = true;
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// Drops one moved origin's associativity reference, keeping any other tied origins: returns
        /// <c>"Dimension extension disassociated."</c> if at least one tie stays, <c>"Dimension disassociated."</c> if
        /// the last tie was dropped, or <c>null</c> if that origin was not tied (matching AutoCAD 2021).
        /// </summary>
        private static string UntieMovedOrigin(DxfDimension dimension, int movedIndex)
        {
            DxfDimAssoc assoc = dimension.DimAssoc;

            if (assoc == null)
            {
                return null;
            }

            var kept = new List<DxfOsnapPointRef>(assoc.PointReferences.Count);
            bool dropped = false;

            foreach (DxfOsnapPointRef reference in assoc.PointReferences)
            {
                if (reference.PointIndex == movedIndex)
                {
                    dropped = true;
                }
                else
                {
                    kept.Add(reference);
                }
            }

            if (!dropped)
            {
                return null;
            }

            int beforeCount = assoc.PointReferences.Count;

            if (kept.Count == 0)
            {
                CadDimAssociation.ReleaseAssoc(dimension);
                return CadDimAssociation.DisassociatedNotice(beforeCount, 0);
            }

            CadDimAssociation.SetAssoc(dimension, kept);
            return CadDimAssociation.DisassociatedNotice(beforeCount - kept.Count, kept.Count);
        }

        private static void DimensionChord(DxfDimension dimension, out GeoPoint3 p1, out GeoPoint3 p2)
        {
            if (dimension is DxfOrdinateDimension ordinate)
            {
                p1 = ordinate.DefiningPoint;
                p2 = ordinate.LeaderEndPoint;
                return;
            }

            LinearDimensionGeometry(dimension, out p1, out p2, out _, out _);
        }

        private static bool LinearDimensionGeometry(
            DxfDimension dimension,
            out GeoPoint3 p1,
            out GeoPoint3 p2,
            out GeoPoint2 onLine,
            out double angle
        )
        {
            if (dimension is DxfRotatedDimension rotated)
            {
                p1 = rotated.XLine1Point;
                p2 = rotated.XLine2Point;
                onLine = P2(rotated.DimLinePoint);
                angle = LineAngleOf(rotated);
                return true;
            }

            if (dimension is DxfAlignedDimension aligned)
            {
                p1 = aligned.XLine1Point;
                p2 = aligned.XLine2Point;
                onLine = P2(aligned.DimLinePoint);
                angle = LineAngleOf(aligned);
                return true;
            }

            p1 = default;
            p2 = default;
            onLine = default;
            angle = 0.0;
            return false;
        }

        private static void LinearDimensionExtended(
            DxfDimension dimension,
            bool atStart,
            GeoPoint3 to,
            out GeoPoint2 n1,
            out GeoPoint2 n2,
            out GeoPoint2 line,
            out double angle
        )
        {
            LinearDimensionGeometry(dimension, out GeoPoint3 p1, out GeoPoint3 p2, out GeoPoint2 onLine, out angle);
            n1 = atStart ? new GeoPoint2(to.X, to.Y) : P2(p1);
            n2 = atStart ? P2(p2) : new GeoPoint2(to.X, to.Y);

            if (dimension is DxfAlignedDimension)
            {
                angle = Math.Atan2(n2.Y - n1.Y, n2.X - n1.X);
            }

            line = atStart
                ? onLine
                : Foot(n2, onLine, new GeoVector2(Math.Cos(angle), Math.Sin(angle)), ObliqueOf(dimension));
        }

        private static void MoveLinearDimensionOrigin(DxfDimension dimension, bool atStart, GeoPoint3 to)
        {
            LinearDimensionExtended(
                dimension,
                atStart,
                to,
                out GeoPoint2 n1,
                out GeoPoint2 n2,
                out GeoPoint2 line,
                out _
            );

            if (dimension is DxfRotatedDimension rotated)
            {
                rotated.XLine1Point = new GeoPoint3(n1.X, n1.Y, rotated.XLine1Point.Z);
                rotated.XLine2Point = new GeoPoint3(n2.X, n2.Y, rotated.XLine2Point.Z);
                rotated.DimLinePoint = new GeoPoint3(line.X, line.Y, rotated.DimLinePoint.Z);
            }
            else
            {
                var aligned = (DxfAlignedDimension)dimension;
                aligned.XLine1Point = new GeoPoint3(n1.X, n1.Y, aligned.XLine1Point.Z);
                aligned.XLine2Point = new GeoPoint3(n2.X, n2.Y, aligned.XLine2Point.Z);
                aligned.DimLinePoint = new GeoPoint3(line.X, line.Y, aligned.DimLinePoint.Z);
            }
        }

        /// <summary>The extension/dimension lines or ordinate leader segments of a dimension, for Fence and Crossing hit-testing.</summary>
        private static IEnumerable<DxfCurve> DimensionEdges(DxfDimension dimension)
        {
            double eps = Tolerance.Default.EqualPoint;

            if (dimension is DxfOrdinateDimension ordinate)
            {
                if (ordinate.DimBlock != null)
                {
                    GeoTransform3 placing = ordinate.PicturePlacing(ordinate.DimBlock);
                    bool yielded = false;

                    foreach (DxfEntity part in ordinate.DimBlock)
                    {
                        if (!part.IsErased && part is DxfLine segment)
                        {
                            var placed = (DxfLine)segment.Clone();
                            placed.TransformBy(placing);

                            if (placed.StartPoint.DistanceTo(placed.EndPoint) > eps)
                            {
                                yielded = true;
                                yield return placed;
                            }
                        }
                    }

                    if (yielded)
                    {
                        yield break;
                    }
                }

                if (ordinate.DefiningPoint.DistanceTo(ordinate.LeaderEndPoint) > eps)
                {
                    yield return new DxfLine(ordinate.DefiningPoint, ordinate.LeaderEndPoint);
                }

                yield break;
            }

            if (
                !LinearDimensionGeometry(
                    dimension,
                    out GeoPoint3 p1,
                    out GeoPoint3 p2,
                    out GeoPoint2 onLine,
                    out double angle
                )
            )
            {
                yield break;
            }

            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            double oblique = ObliqueOf(dimension);
            GeoPoint2 a1 = P2(p1);
            GeoPoint2 a2 = P2(p2);
            GeoPoint2 q1 = Foot(a1, onLine, along, oblique);
            GeoPoint2 q2 = Foot(a2, onLine, along, oblique);

            if ((q2 - q1).Length > eps)
            {
                yield return new DxfLine(P3(q1), P3(q2));
            }

            if ((q1 - a1).Length > eps)
            {
                yield return new DxfLine(P3(a1), P3(q1));
            }

            if ((q2 - a2).Length > eps)
            {
                yield return new DxfLine(P3(a2), P3(q2));
            }
        }

        /// <summary>The handles of the xlines and rays of the space, which reach every box, in the order of the space.</summary>
        private static IReadOnlyList<string> InfiniteHandles(CadCommandContext c)
        {
            var infinite = new List<string>();

            foreach (DxfEntity entity in c.Space.Block)
            {
                if ((entity is DxfXline || entity is DxfRay) && !string.IsNullOrEmpty(entity.Handle))
                {
                    infinite.Add(entity.Handle);
                }
            }

            return infinite;
        }

        /// <summary>The objects near a box that may be edges, in ordinal order of their handles: those the pick index draws there (or every drawn object when edges may extend past their ends), and every xline and ray; or of a list given.</summary>
        private static List<DxfEntity> Near(
            CadCommandContext c,
            DisplayBox box,
            string except,
            IReadOnlyList<string> only,
            bool extendEdges = false,
            IReadOnlyList<string> infinite = null,
            bool asEdges = false,
            bool runOn = true,
            EdgeMeetCache cache = null
        )
        {
            var handles = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            if (only != null)
            {
                handles.UnionWith(only);
            }
            else
            {
                IEnumerable<DisplayItem2> items;

                // The box of a ray holds the whole drawing: what is in it is every handle drawn, kept while the drawing is,
                // and not asked of 6 million items again at each move of the cursor.
                if (cache != null && !extendEdges && box.Contains(c.Document.GetDisplay(c.Space).Bounds))
                {
                    handles.UnionWith(cache.Drawn(c, box));
                    items = Array.Empty<DisplayItem2>();
                }
                else
                {
                    items = extendEdges
                        ? (IEnumerable<DisplayItem2>)c.Document.GetDisplay(c.Space).Items
                        : c.Document.GetPickIndex(c.Space).ItemsNear(box);
                }

                // The items of a block reference follow one another under one handle: each is added once, not once an item.
                string added = null;

                foreach (DisplayItem2 item in items)
                {
                    if (!string.IsNullOrEmpty(item.Handle) && !ReferenceEquals(item.Handle, added))
                    {
                        handles.Add(item.Handle);
                        added = item.Handle;
                    }
                }

                // The xlines and rays of the space, which reach every box; a caller that asks for many boxes gives them.
                handles.UnionWith(infinite ?? InfiniteHandles(c));
            }

            if (except != null)
            {
                handles.Remove(except);
            }

            var found = new List<DxfEntity>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null || entity.IsErased)
                {
                    continue;
                }

                // Words cut by their frame; asked for what a fence or a box picks, they are themselves.
                if (!asEdges || !IsWords(entity))
                {
                    found.Add(entity);
                }
                else
                {
                    found.AddRange(EdgeFrameOfWords(c.Document, entity, false, runOn));
                }

                // The attributes a block reference shows are words too.
                if (asEdges && entity is DxfBlockReference insert)
                {
                    foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                    {
                        if (!attribute.IsErased && !attribute.Invisible)
                        {
                            found.AddRange(EdgeFrameOfWords(c.Document, attribute, false, runOn));
                        }
                    }
                }
            }

            return found;
        }

        private static bool IsWords(DxfEntity entity) =>
            entity is DxfMText || entity is DxfDBText && !(entity is DxfAttributeDefinition);

        // A TEXT or an MTEXT cuts by the frame round its words, as AutoCAD 2021: of a TEXT the box textbox gives, widened on
        // every side by a quarter of that box's height (2.5 of one 10 high, 3.333 with letters below the line); of an MTEXT
        // its width, the one it wraps at where it has one, and its height, widened by a third of the letters' height, and of an
        // MTEXT in a block the box along the drawing's axes round that frame not widened. TRIM with EDGEMODE 1 runs the four sides on past the corners, EXTEND does not, nor
        // does either run on those of an MTEXT in a block: such a frame is one closed polyline, the other four lines.
        private static IEnumerable<DxfEntity> EdgeFrameOfWords(
            CadDocument document,
            DxfEntity entity,
            bool inBlock,
            bool runOn
        )
        {
            GeoPoint2[] corners;
            double elevation;

            if (entity is DxfMText mtext)
            {
                if (!TryWordBox(document, mtext, out WordBox box))
                {
                    return Array.Empty<DxfEntity>();
                }

                double pad = inBlock ? 0.0 : box.Height / 3.0;
                // The width it wraps at, words that run past it or not; how far the words stop short of it, or run past it,
                // lies on the side its attachment leaves free.
                double wider = mtext.Width > 0.0 ? mtext.Width - box.Width : 0.0;
                int column = ((int)mtext.Attachment - 1) % 3;
                double left =
                    wider
                    * (
                        column == 0 ? 0.0
                        : column == 1 ? 0.5
                        : 1.0
                    );
                double right = wider - left;
                var wide = new GeoAabb3(
                    new GeoPoint3(box.MinX - left, box.MinY, 0.0),
                    new GeoPoint3(box.MaxX + right, box.MaxY, 0.0)
                );
                corners = new WordBox(box.Pivot, box.Angle, wide, box.Height, box.Elevation).Corners(pad, pad);
                elevation = box.Elevation;

                // Columns cut by their frame, the column height high.
                if (CadGrips.MTextColumns.TryRead(mtext, out CadGrips.MTextColumns columns))
                {
                    corners = columns.Frame(pad);
                }

                // In a block AutoCAD 2021 takes the box along the axes of the drawing round the turned frame.
                if (inBlock)
                {
                    double minX = corners.Min(p => p.X);
                    double maxX = corners.Max(p => p.X);
                    double minY = corners.Min(p => p.Y);
                    double maxY = corners.Max(p => p.Y);
                    corners = new[]
                    {
                        new GeoPoint2(minX, minY),
                        new GeoPoint2(maxX, minY),
                        new GeoPoint2(maxX, maxY),
                        new GeoPoint2(minX, maxY),
                    };
                    runOn = false;
                }
            }
            else
            {
                if (!TryTextboxFrame(document, (DxfDBText)entity, out WordBox box))
                {
                    return Array.Empty<DxfEntity>();
                }

                double pad = 0.25 * box.Tall;
                corners = box.Corners(pad, pad);
                elevation = box.Elevation;
            }

            if (!runOn)
            {
                var frame = new DxfPolyline { Elevation = elevation };

                for (int i = 0; i < corners.Length; i++)
                {
                    frame.AddVertexAt(i, corners[i], 0.0, 0.0, 0.0);
                }

                frame.Closed = true;
                return new DxfEntity[] { frame };
            }

            var sides = new DxfEntity[corners.Length];

            for (int i = 0; i < corners.Length; i++)
            {
                GeoPoint2 from = corners[i];
                GeoPoint2 to = corners[(i + 1) % corners.Length];
                sides[i] = new DxfLine(new GeoPoint3(from.X, from.Y, elevation), new GeoPoint3(to.X, to.Y, elevation));
            }

            return sides;
        }

        /// <summary>
        /// The edges a straight run from <paramref name="origin"/> along <paramref name="way"/> may meet, each with its place
        /// among <paramref name="near"/> and how far along the run it can first be met: every edge but a block reference at
        /// once, then the block references whose box the run crosses, the one entered first first, so that the search stops at
        /// the first block that begins past what it has met. A run over 200 references of a block of 30 000 lines meets the
        /// lines of one. With <paramref name="whole"/>, as with edges extended, every edge is given, in its own order.
        /// </summary>
        private static IEnumerable<(DxfEntity Edge, int Order, double Enters)> AlongRay(
            CadCommandContext c,
            IReadOnlyList<DxfEntity> near,
            GeoPoint3 origin,
            GeoVector3 way,
            bool whole,
            double slack,
            EdgeMeetCache cache
        )
        {
            var blocks = new List<(DxfEntity Edge, int Order, double Enters)>();
            double plan = way.X * way.X + way.Y * way.Y;
            double all = plan + way.Z * way.Z;
            Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)> boxes = null;

            // With one block reference there is nothing to choose among, and its box, made of every entity of its block, costs
            // as much as meeting it.
            whole = whole || near.Count(IsBlockEdge) < 2;

            for (int i = 0; i < near.Count; i++)
            {
                DxfEntity edge = near[i];

                if (!whole && plan > 0.0 && IsBlockEdge(edge) && !(edge is DxfMInsertBlock))
                {
                    boxes = boxes
                        ?? cache?.BlockBoxes(c)
                        ?? new Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)>();

                    if (PlacedBoxOf(c.Document, (DxfBlockReference)edge, boxes) is DisplayBox box)
                    {
                        if (TryEnter(box.Inflate(slack), origin, way, out double at))
                        {
                            blocks.Add((edge, i, at * all));
                        }

                        continue;
                    }
                }

                yield return (edge, i, double.NegativeInfinity);
            }

            blocks.Sort(
                (a, b) =>
                {
                    int byEntry = a.Enters.CompareTo(b.Enters);
                    return byEntry != 0 ? byEntry : a.Order.CompareTo(b.Order);
                }
            );

            foreach ((DxfEntity Edge, int Order, double Enters) block in blocks)
            {
                yield return block;
            }
        }

        /// <summary>Whether a run in plan reaches a box, and the parameter along it at which it does, nought where it begins inside.</summary>
        private static bool TryEnter(DisplayBox box, GeoPoint3 origin, GeoVector3 way, out double enters)
        {
            double from = 0.0;
            double to = double.PositiveInfinity;
            enters = 0.0;

            bool Slab(double start, double step, double low, double high)
            {
                if (step == 0.0)
                {
                    return start >= low && start <= high;
                }

                double a = (low - start) / step;
                double b = (high - start) / step;
                from = Math.Max(from, Math.Min(a, b));
                to = Math.Min(to, Math.Max(a, b));
                return from <= to;
            }

            if (!Slab(origin.X, way.X, box.MinX, box.MaxX) || !Slab(origin.Y, way.Y, box.MinY, box.MaxY))
            {
                return false;
            }

            enters = from;
            return true;
        }

        /// <summary>
        /// The box in plan that holds everything a block reference places: the box of its block's entities, words by the frame
        /// they cut by, placed by it, with its attributes; null where an uneven scale would widen that frame otherwise, or where an entity of the block has no box to give, as an XLINE or an empty text, and the
        /// reference is then met wherever it is. The box of each block is made once.
        /// </summary>
        private static DisplayBox? PlacedBoxOf(
            CadDocument document,
            DxfBlockReference reference,
            Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)> boxes
        )
        {
            DxfBlockTableRecord block = reference.BlockTableRecord;

            if (block == null)
            {
                return null;
            }

            try
            {
                if (!boxes.TryGetValue(block, out (DisplayBox? Box, bool Words) local))
                {
                    // Held as having none while it is made, for a block that holds itself.
                    boxes[block] = (null, true);
                    local = BoxOfAll(document, block, boxes);
                    boxes[block] = local;
                }

                if (local.Box == null || local.Words && !IsEvenlyScaled(reference))
                {
                    return null;
                }

                DisplayBox own = local.Box.Value;
                GeoTransform3 placing = reference.BlockTransform;
                DisplayBox placed = DisplayBox.Empty;

                // The corners in space, the block's heights left out: a reference in a tilted plane gives no box.
                if (Math.Abs(placing[0, 2]) > 0.0 || Math.Abs(placing[1, 2]) > 0.0)
                {
                    return null;
                }

                foreach (
                    (double x, double y) in new[]
                    {
                        (own.MinX, own.MinY),
                        (own.MaxX, own.MinY),
                        (own.MaxX, own.MaxY),
                        (own.MinX, own.MaxY),
                    }
                )
                {
                    GeoPoint3 corner = placing.Transform(new GeoPoint3(x, y, 0.0));
                    placed = placed.Add(corner.X, corner.Y);
                }

                foreach (DxfEntity attribute in reference.Attributes())
                {
                    placed = AddWords(document, placed, attribute);
                }

                return placed;
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is NotSupportedException
                    || exception is ArgumentException
                )
            {
                return null;
            }
        }

        private static bool IsEvenlyScaled(DxfBlockReference reference)
        {
            GeoVector3 scale = reference.ScaleFactors;
            double size = Math.Abs(scale.X);
            return Math.Abs(Math.Abs(scale.Y) - size) <= 1e-9 * size;
        }

        private static DisplayBox AddWords(CadDocument document, DisplayBox box, DxfEntity words)
        {
            GeoAabb3 ink = words.GeometricExtents;
            box = box.Add(ink.Min.X, ink.Min.Y).Add(ink.Max.X, ink.Max.Y);

            foreach (DxfEntity frame in EdgeFrameOfWords(document, words, true, false))
            {
                GeoAabb3 round = frame.GeometricExtents;
                box = box.Add(round.Min.X, round.Min.Y).Add(round.Max.X, round.Max.Y);
            }

            return box;
        }

        /// <summary>
        /// The box in plan of every entity of a block, those of its own references and the frames of words among them, and
        /// whether it holds words; no box where one of them has none.
        /// </summary>
        private static (DisplayBox? Box, bool Words) BoxOfAll(
            CadDocument document,
            DxfBlockTableRecord block,
            Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)> boxes
        )
        {
            DisplayBox box = DisplayBox.Empty;
            bool holdsWords = false;

            foreach (DxfEntity entity in block)
            {
                if (entity is DxfRay || entity is DxfXline || entity is DxfMInsertBlock)
                {
                    return (null, holdsWords);
                }

                if (IsBlockEdge(entity))
                {
                    var nested = (DxfBlockReference)entity;

                    if (!(PlacedBoxOf(document, nested, boxes) is DisplayBox placed))
                    {
                        return (null, holdsWords);
                    }

                    box = box.Add(placed.MinX, placed.MinY).Add(placed.MaxX, placed.MaxY);
                    holdsWords |= boxes[nested.BlockTableRecord].Words || nested.Attributes().Any();
                    continue;
                }

                if (IsWords(entity))
                {
                    holdsWords = true;
                    box = AddWords(document, box, entity);
                    continue;
                }

                GeoAabb3 extents = entity.GeometricExtents;
                box = box.Add(extents.Min.X, extents.Min.Y).Add(extents.Max.X, extents.Max.Y);
            }

            return (box.IsEmpty ? (DisplayBox?)null : box, holdsWords);
        }

        /// <summary>
        /// Per-command cache for TRIM and EXTEND edge checks: holds each edge's constant world Z (null if non-planar or
        /// sloped), the flattened boundary curves of MLINE and REGION edges and the side boxes of a polyline that is its own edge, so
        /// none is recomputed across edges or picks.
        /// </summary>
        private sealed class EdgeMeetCache
        {
            /// <summary>The drawing whose fonts measure the words of a block's text.</summary>
            internal CadDocument Document { get; set; }

            private readonly Dictionary<string, double?> _constantZ = new Dictionary<string, double?>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, IReadOnlyList<DxfEntity>> _exploded = new Dictionary<
                string,
                IReadOnlyList<DxfEntity>
            >(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, SideBoxes> _sides = new Dictionary<string, SideBoxes>(
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>
            /// The handles of the xlines and rays of the space while a preview cuts for one cursor, so that no cut scans the whole
            /// space for them again; null otherwise, when each asks the space.
            /// </summary>
            internal IReadOnlyList<string> Infinite { get; set; }

            private IReadOnlyList<string> _infiniteKept;
            private WeakReference<DisplayList2> _infiniteList;
            private SortedSet<string> _drawn;
            private WeakReference<DisplayList2> _drawnList;

            /// <summary>The handles of everything drawn, for a box that holds the whole drawing, gathered once for each display list the drawing has.</summary>
            internal SortedSet<string> Drawn(CadCommandContext c, DisplayBox whole)
            {
                DisplayList2 list = c.Document.GetDisplay(c.Space);

                if (_drawn == null || !_drawnList.TryGetTarget(out DisplayList2 kept) || !ReferenceEquals(list, kept))
                {
                    _drawn = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    string added = null;

                    foreach (DisplayItem2 item in c.Document.GetPickIndex(c.Space).ItemsNear(whole))
                    {
                        if (!ReferenceEquals(item.Handle, added))
                        {
                            _drawn.Add(item.Handle);
                            added = item.Handle;
                        }
                    }

                    _drawnList = new WeakReference<DisplayList2>(list);
                }

                return _drawn;
            }

            private Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)> _blockBoxes;
            private WeakReference<DisplayList2> _boxedList;

            /// <summary>The boxes of blocks made so far for the drawing as its display list has it; an edit makes another list, and they are made again.</summary>
            internal Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)> BlockBoxes(CadCommandContext c)
            {
                DisplayList2 list = c.Document.GetDisplay(c.Space);

                if (
                    _blockBoxes == null
                    || !_boxedList.TryGetTarget(out DisplayList2 kept)
                    || !ReferenceEquals(list, kept)
                )
                {
                    _blockBoxes = new Dictionary<DxfBlockTableRecord, (DisplayBox? Box, bool Words)>();
                    _boxedList = new WeakReference<DisplayList2>(list);
                }

                return _blockBoxes;
            }

            /// <summary>
            /// The handles of the xlines and rays of the space, found by a scan of it once for each display list the drawing has:
            /// an edit makes another list, and the scan is made again.
            /// </summary>
            internal IReadOnlyList<string> InfiniteFor(CadCommandContext c)
            {
                DisplayList2 list = c.Document.GetDisplay(c.Space);

                if (
                    _infiniteKept == null
                    || !_infiniteList.TryGetTarget(out DisplayList2 kept)
                    || !ReferenceEquals(list, kept)
                )
                {
                    _infiniteKept = InfiniteHandles(c);
                    _infiniteList = new WeakReference<DisplayList2>(list);
                }

                return _infiniteKept;
            }

            private readonly Dictionary<string, DxfEntity> _turned = new Dictionary<string, DxfEntity>(
                StringComparer.OrdinalIgnoreCase
            );
            private GeoVector3 _turnedAlong;

            /// <summary>A copy of an edge turned so that a projection direction is the world's Z, made once for each edge and direction.</summary>
            internal DxfEntity Turned(DxfEntity edge, GeoVector3 along, GeoTransform3 turn)
            {
                if (string.IsNullOrEmpty(edge.Handle))
                {
                    return TurnedCopy(edge, turn);
                }

                if (!along.IsEqualTo(_turnedAlong, Tolerance.Default))
                {
                    _turned.Clear();
                    _turnedAlong = along;
                }

                if (!_turned.TryGetValue(edge.Handle, out DxfEntity copy))
                {
                    copy = TurnedCopy(edge, turn);
                    _turned[edge.Handle] = copy;
                }

                return copy;
            }

            public bool TryGetZ(string handle, out double? z) => _constantZ.TryGetValue(handle, out z);

            public void SetZ(string handle, double? z) => _constantZ[handle] = z;

            public bool TryGetExploded(string handle, out IReadOnlyList<DxfEntity> parts) =>
                _exploded.TryGetValue(handle, out parts);

            public void SetExploded(string handle, IReadOnlyList<DxfEntity> parts) => _exploded[handle] = parts;

            /// <summary>The boxes of the sides of a polyline, made on first asking and kept until the polyline is edited.</summary>
            internal SideBoxes SidesOf(string handle, DxfPolyline polyline, double eps)
            {
                if (!_sides.TryGetValue(handle, out SideBoxes found))
                {
                    found = new SideBoxes(polyline, eps);
                    _sides[handle] = found;
                }

                return found;
            }

            public void Invalidate(string handle)
            {
                if (!string.IsNullOrEmpty(handle))
                {
                    _constantZ.Remove(handle);
                    _exploded.Remove(handle);
                    _sides.Remove(handle);
                    _turned.Remove(handle);
                }
            }

            public void Clear()
            {
                _constantZ.Clear();
                _exploded.Clear();
                _sides.Clear();
                _turned.Clear();
                _infiniteKept = null;
            }
        }

        private static bool IsRegion(DxfEntity entity) =>
            entity is DxfUnknownEntity unknown
            && string.Equals(unknown.DxfName, "REGION", StringComparison.OrdinalIgnoreCase);

        private static double? ConstantZOf(DxfEntity entity, EdgeMeetCache cache)
        {
            string handle = entity.Handle;

            if (cache != null && !string.IsNullOrEmpty(handle) && cache.TryGetZ(handle, out double? hit))
            {
                return hit;
            }

            double? computed = TryConstantZ(entity, out double z) ? z : (double?)null;

            if (cache != null && !string.IsNullOrEmpty(handle))
            {
                cache.SetZ(handle, computed);
            }

            return computed;
        }

        private static bool IsBlockEdge(DxfEntity entity) => entity is DxfBlockReference && !(entity is DxfTable);

        private static IReadOnlyList<DxfEntity> ExplodedEdgeParts(DxfEntity entity, EdgeMeetCache cache)
        {
            string handle = entity.Handle;

            if (
                cache != null
                && !string.IsNullOrEmpty(handle)
                && cache.TryGetExploded(handle, out IReadOnlyList<DxfEntity> hit)
            )
            {
                return hit;
            }

            var flat = new List<DxfEntity>();
            CollectExplodedEdgeParts(entity, flat);

            if (cache != null && !string.IsNullOrEmpty(handle))
            {
                cache.SetExploded(handle, flat);
            }

            return flat;
        }

        private static void CollectExplodedEdgeParts(DxfEntity entity, List<DxfEntity> flat)
        {
            try
            {
                foreach (DxfEntity part in entity.Explode())
                {
                    if (CadMlineEdit.IsMline(part) || IsRegion(part) || IsBlockEdge(part))
                    {
                        CollectExplodedEdgeParts(part, flat);
                    }
                    else
                    {
                        flat.Add(part);
                    }
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException || exception is NotSupportedException) { }
        }

        private static bool TryConstantZ(DxfEntity entity, out double z)
        {
            double eps = Tolerance.Default.EqualPoint;

            switch (entity)
            {
                case DxfLine line:
                    if (Math.Abs(line.StartPoint.Z - line.EndPoint.Z) <= eps)
                    {
                        z = 0.5 * (line.StartPoint.Z + line.EndPoint.Z);
                        return true;
                    }

                    z = 0.0;
                    return false;
                case DxfCircle circle:
                    if (circle.Normal.IsParallelTo(GeoVector3.ZAxis, Tolerance.Default))
                    {
                        z = circle.Center.Z;
                        return true;
                    }

                    z = 0.0;
                    return false;
                case DxfArc arc:
                    if (arc.Normal.IsParallelTo(GeoVector3.ZAxis, Tolerance.Default))
                    {
                        z = arc.Center.Z;
                        return true;
                    }

                    z = 0.0;
                    return false;
                case DxfEllipse ellipse:
                    if (ellipse.Normal.IsParallelTo(GeoVector3.ZAxis, Tolerance.Default))
                    {
                        z = ellipse.Center.Z;
                        return true;
                    }

                    z = 0.0;
                    return false;
                case DxfPolyline lw:
                    if (lw.Normal.IsParallelTo(GeoVector3.ZAxis, Tolerance.Default))
                    {
                        z = lw.Normal.Z < 0.0 ? -lw.Elevation : lw.Elevation;
                        return true;
                    }

                    z = 0.0;
                    return false;
                case DxfPolyline2d heavy:
                    if (heavy.Normal.IsParallelTo(GeoVector3.ZAxis, Tolerance.Default))
                    {
                        z = heavy.Normal.Z < 0.0 ? -heavy.Elevation : heavy.Elevation;
                        return true;
                    }

                    z = 0.0;
                    return false;
                // A unit direction is an angle, not a length: a ray 26 long that climbs 0.022 is not flat, or it misses the edge by 0.04.
                case DxfRay ray:
                    z = ray.BasePoint.Z;
                    return Math.Abs(ray.UnitDir.Z) <= Tolerance.Default.EqualVector;
                case DxfXline xline:
                    z = xline.BasePoint.Z;
                    return Math.Abs(xline.UnitDir.Z) <= Tolerance.Default.EqualVector;
            }

            if (IsBody(entity))
            {
                z = 0.0;
                return false;
            }

            try
            {
                GeoAabb3 box = entity.GeometricExtents;

                if (!box.IsEmpty && Math.Abs(box.Max.Z - box.Min.Z) <= eps)
                {
                    z = 0.5 * (box.Min.Z + box.Max.Z);
                    return true;
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException || exception is NotSupportedException) { }

            z = 0.0;
            return false;
        }

        /// <summary>
        /// The points where a curve meets an object, the object run on past its ends where asked; none for an object the library
        /// meets nothing of. With a projection direction the two are met as they are seen along it and the points are the
        /// curve's own.
        /// </summary>
        private static IReadOnlyList<GeoPoint3> Meet(
            DxfEntity curve,
            DxfEntity other,
            bool extendOther,
            GeoVector3? along = null,
            EdgeMeetCache cache = null,
            double? knownCurveZ = null,
            bool lengthening = false,
            bool allRun = false
        )
        {
            // A multiline or region is an edge by its exploded boundary curves (never extended even at EDGEMODE=1, as AutoCAD 2021 does).
            if (CadMlineEdit.IsMline(other) || IsRegion(other))
            {
                var points = new List<GeoPoint3>();
                IReadOnlyList<DxfEntity> parts = ExplodedEdgeParts(other, cache);

                foreach (DxfEntity part in parts)
                {
                    points.AddRange(Meet(curve, part, false, along, null, knownCurveZ));
                }

                return points;
            }

            // The words of a block reference, which the library meets nothing of, by their frames.
            if (
                cache?.Document is CadDocument drawing
                && IsBlockEdge(other)
                && ExplodedEdgeParts(other, cache).Any(IsWords)
            )
            {
                var points = new List<GeoPoint3>();

                foreach (DxfEntity part in ExplodedEdgeParts(other, cache))
                {
                    foreach (
                        DxfEntity edge in IsWords(part)
                            ? EdgeFrameOfWords(drawing, part, true, !lengthening)
                            : new[] { part }
                    )
                    {
                        points.AddRange(Meet(curve, edge, extendOther, along, null, knownCurveZ));
                    }
                }

                return points;
            }

            // Project UCS in a turned system: both are turned so that the direction is the world's Z, met, and turned back.
            if (IsTilted(along))
            {
                GeoVector3 toZ = along.Value.Normalize();
                toZ = toZ.Z < 0.0 ? toZ.Negate() : toZ;
                GeoVector3 axis = toZ.CrossProduct(GeoVector3.ZAxis);
                axis = axis.Length > Tolerance.Default.EqualVector ? axis.Normalize() : GeoVector3.XAxis;
                double angle = Math.Atan2(toZ.CrossProduct(GeoVector3.ZAxis).Length, toZ.Z);
                GeoTransform3 turn = GeoTransform3.RotationAxis(axis, angle);
                GeoTransform3 back = GeoTransform3.RotationAxis(axis, -angle);
                DxfEntity turnedCurve = TurnedCopy(curve, turn);
                DxfEntity turnedOther = cache?.Turned(other, toZ, turn) ?? TurnedCopy(other, turn);

                return turnedCurve == null || turnedOther == null
                    ? Array.Empty<GeoPoint3>()
                    : Meet(turnedCurve, turnedOther, extendOther, GeoVector3.ZAxis)
                        .Select(point => back.Transform(point))
                        .ToList();
            }

            bool project = along.HasValue;

            // A tilted polyline is met segment by segment, so that each arc is seen as the ellipse it projects to.
            if (project && IsTiltedPolyline(curve, cache))
            {
                return ExplodedEdgeParts(curve, null)
                    .SelectMany(part => Meet(part, other, extendOther, along, cache))
                    .ToList();
            }

            if (project && IsTiltedPolyline(other, cache))
            {
                return extendOther && IsRunSegmentwise(other, allRun)
                    ? MeetExtendedPolyline(curve, other, cache, along)
                    : ExplodedEdgeParts(other, cache)
                        .SelectMany(part => Meet(curve, part, extendOther, along, null, knownCurveZ))
                        .ToList();
            }

            // A block whose content is not all in one plane is met part by part, each in plan by its own.
            if (project && IsBlockEdge(other) && !ConstantZOf(other, cache).HasValue)
            {
                var points = new List<GeoPoint3>();

                foreach (DxfEntity part in ExplodedEdgeParts(other, cache))
                {
                    points.AddRange(Meet(curve, part, extendOther, along, null, knownCurveZ));
                }

                return points;
            }

            if (project)
            {
                double? curveZ = knownCurveZ ?? ConstantZOf(curve, cache);
                double? otherZ = ConstantZOf(other, cache);

                if (
                    curve is DxfCurve run
                    && (!curveZ.HasValue || !otherZ.HasValue)
                    && MeetInPlan(run, curveZ, other, extendOther) is IReadOnlyList<GeoPoint3> lifted
                )
                {
                    return lifted;
                }

                if (curveZ.HasValue)
                {
                    if (otherZ.HasValue && Math.Abs(curveZ.Value - otherZ.Value) > Tolerance.Default.EqualPoint)
                    {
                        try
                        {
                            var shifted = (DxfEntity)other.Clone();
                            shifted.TransformBy(
                                GeoTransform3.Translation(new GeoVector3(0.0, 0.0, curveZ.Value - otherZ.Value))
                            );
                            return Meet(curve, shifted, extendOther, allRun: allRun);
                        }
                        catch (Exception exception)
                            when (exception is NotSupportedException || exception is InvalidOperationException) { }
                    }
                }
            }

            // With Edge Extend an elliptical arc is its whole ellipse, as AutoCAD 2021; the library runs on an arc of a circle only.
            if (extendOther && other is DxfEllipse oval && oval.EndParam - oval.StartParam < 2.0 * Math.PI)
            {
                other = new DxfEllipse(oval.Center, oval.Normal, oval.MajorAxis, oval.RadiusRatio, 0.0, 2.0 * Math.PI);
            }

            if (extendOther && IsRunSegmentwise(other, allRun))
            {
                return MeetExtendedPolyline(curve, other, cache, along);
            }

            try
            {
                return curve.IntersectWith(
                    other,
                    extendOther ? DxfIntersect.ExtendArgument : DxfIntersect.OnBothOperands
                );
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is ArgumentException
                )
            {
                return Array.Empty<GeoPoint3>();
            }
        }

        /// <summary>
        /// The direction edges are projected along, or null for None: the Z axis of the current UCS for Project UCS, and the
        /// world's Z for View, as this app's view is never turned out of the plan.
        /// </summary>
        private static GeoVector3? ProjectionOf(CadCommandContext c)
        {
            double mode = c.Remembered(ProjectionKey, 1.0);

            if (mode == 0.0)
            {
                return null;
            }

            return mode == 1.0 ? c.Document.Ucs.Current.ZAxis : GeoVector3.ZAxis;
        }

        private static bool IsTilted(GeoVector3? along) =>
            along.HasValue && !along.Value.IsParallelTo(GeoVector3.ZAxis, Tolerance.Default);

        private static DxfEntity TurnedCopy(DxfEntity entity, GeoTransform3 turn)
        {
            try
            {
                var copy = (DxfEntity)entity.Clone();
                copy.TransformBy(turn);
                return copy;
            }
            catch (Exception exception)
                when (exception is NotSupportedException || exception is InvalidOperationException) { }

            return null;
        }

        private static bool IsTiltedPolyline(DxfEntity entity, EdgeMeetCache cache) =>
            (entity is DxfPolyline || entity is DxfPolyline2d) && !ConstantZOf(entity, cache).HasValue;

        // A polyline whose segments are run on one by one. A fitted one is so for a line TRIM cuts (allRun) and for nothing
        // else: AutoCAD 2021 gives EXTEND, and TRIM of an arc or a polyline, its two end segments only, as the library does.
        private static bool IsRunSegmentwise(DxfEntity entity, bool allRun) =>
            entity is DxfPolyline
            || (entity is DxfPolyline2d heavy && (allRun || heavy.PolyType == DxfPoly2dType.SimplePoly))
            || (entity is DxfPolyline3d three && (allRun || three.PolyType == DxfPoly3dType.SimplePoly));

        /// <summary>
        /// Where a curve meets a polyline edge with Edge Extend, as AutoCAD 2021: every segment of a 2D or 3D polyline runs on,
        /// a line both ways and an arc round its circle, and of a fitted one too where it trims a line: a line at x = -25 is
        /// trimmed by a spline-fit polyline from (0, 0) at y = -39, where its end segments carried on stand at -13. Of a lightweight polyline only the
        /// first segment runs past the start and the last past the end, none of a closed one, and none where the vertex at that
        /// end is given twice.
        /// </summary>
        private static IReadOnlyList<GeoPoint3> MeetExtendedPolyline(
            DxfEntity curve,
            DxfEntity polyline,
            EdgeMeetCache cache,
            GeoVector3? along
        )
        {
            var points = new List<GeoPoint3>();
            IReadOnlyList<DxfEntity> parts = ExplodedEdgeParts(polyline, cache);

            if (polyline is DxfPolyline light)
            {
                points.AddRange(Meet(curve, light, false, along));

                bool startRuns = !light.Closed && !EndGivenTwice(light, 0, 1);
                bool endRuns =
                    !light.Closed && !EndGivenTwice(light, light.NumberOfVertices - 2, light.NumberOfVertices - 1);

                for (int i = 0; i < parts.Count; i++)
                {
                    bool first = startRuns && i == 0;
                    bool last = endRuns && i == parts.Count - 1;

                    if (parts[i] is DxfArc arc && (first || last))
                    {
                        points.AddRange(Meet(curve, CircleOf(arc), false, along));
                    }
                    else if (parts[i] is DxfLine line && (first || last))
                    {
                        GeoVector3 side = line.EndPoint - line.StartPoint;

                        if (side.Length > Tolerance.Default.EqualPoint)
                        {
                            GeoVector3 way = side.Normalize();

                            if (first)
                            {
                                var back = new DxfRay { BasePoint = line.StartPoint, UnitDir = way.Negate() };
                                points.AddRange(Meet(curve, back, false, along));
                            }

                            if (last)
                            {
                                var on = new DxfRay { BasePoint = line.EndPoint, UnitDir = way };
                                points.AddRange(Meet(curve, on, false, along));
                            }
                        }
                    }
                }

                return points;
            }

            foreach (DxfEntity part in parts)
            {
                points.AddRange(
                    part is DxfArc arc ? Meet(curve, CircleOf(arc), false, along) : Meet(curve, part, true, along)
                );
            }

            return points;
        }

        // Whether an end of a polyline is a segment of no length, which carries nothing on.
        private static bool EndGivenTwice(DxfPolyline light, int one, int other) =>
            one >= 0
            && other < light.NumberOfVertices
            && light.GetPoint2dAt(one).IsEqualTo(light.GetPoint2dAt(other), Tolerance.Default);

        private static DxfCircle CircleOf(DxfArc arc) => new DxfCircle(arc.Center, arc.Normal, arc.Radius);

        /// <summary>
        /// Where a curve and an edge of which one leaves its plane meet in plan, each point on the curve, as AutoCAD 2021
        /// trims and extends with Project UCS: a 3D polyline from (0, 30, 0) to (10, 30, 5) meets the line x = 20 at
        /// (20, 30, 10). Null where either is neither flat nor a line, ray or 3D polyline with a length in plan.
        /// </summary>
        private static IReadOnlyList<GeoPoint3> MeetInPlan(
            DxfCurve curve,
            double? curveZ,
            DxfEntity edge,
            bool extendOther
        )
        {
            if (curve is DxfHelix helix && !curveZ.HasValue)
            {
                return HelixMeetInPlan(helix, edge, extendOther);
            }

            DxfEntity one = curveZ.HasValue ? Dropped(curve, curveZ.Value) : Shadow(curve);

            if (one == null)
            {
                return null;
            }

            DxfEntity other = TryConstantZ(edge, out double z) ? Dropped(edge, z) : Shadow(edge);

            if (other == null)
            {
                return null;
            }

            var lifted = new List<GeoPoint3>();

            foreach (GeoPoint3 point in Meet(one, other, extendOther))
            {
                lifted.Add(curveZ.HasValue ? new GeoPoint3(point.X, point.Y, curveZ.Value) : Above(curve, point));
            }

            return lifted;
        }

        // Where a raised helix is met as it is seen from above: its flat spline cut in half turns, so that no piece lies
        // over itself and each crossing keeps its own height, a cylinder's turns among them.
        private static IReadOnlyList<GeoPoint3> HelixMeetInPlan(DxfHelix helix, DxfEntity edge, bool extendOther)
        {
            DxfEntity other = TryConstantZ(edge, out double z) ? Dropped(edge, z) : Shadow(edge);

            if (other == null || CadHelix.Ends(helix).Count == 0)
            {
                return null;
            }

            DxfSpline flat = Flattened(helix);
            int parts = Math.Max(1, (int)Math.Ceiling(helix.Turns * 2.0));
            double step = (flat.EndParam - flat.StartParam) / parts;
            var cuts = Enumerable.Range(1, parts - 1).Select(i => flat.StartParam + i * step).ToList();
            IReadOnlyList<DxfCurve> pieces = parts > 1 ? flat.GetSplitCurves(cuts) : new DxfCurve[] { flat };
            var lifted = new List<GeoPoint3>();

            foreach (DxfCurve piece in pieces)
            {
                foreach (GeoPoint3 point in Meet(piece, other, extendOther))
                {
                    double at = piece.GetParameterAtPoint(piece.GetClosestPointTo(point, false));
                    lifted.Add(helix.GetPointAtParameter(at));
                }
            }

            return lifted;
        }

        // The spline of a helix laid on z = 0, its parameters as the helix's own.
        private static DxfSpline Flattened(DxfHelix helix) => Flattened(helix.Spline);

        // A spline of no one's laid on z = 0, its parameters as they were.
        private static DxfSpline Flattened(DxfSpline flat)
        {
            for (int i = 0; i < flat.NumControlPoints; i++)
            {
                flat.SetControlPointAt(i, Down(flat.GetControlPointAt(i)));
            }

            return flat;
        }

        /// <summary>A copy of a flat entity moved down to the plane z = 0.</summary>
        private static DxfEntity Dropped(DxfEntity entity, double z)
        {
            var copy = (DxfEntity)entity.Clone();
            copy.TransformBy(GeoTransform3.Translation(new GeoVector3(0.0, 0.0, -z)));
            return copy;
        }

        /// <summary>
        /// A line, ray or unsmoothed 3D polyline as it lies in plan, at z = 0; null for any other entity, and for a line or
        /// ray that stands upright.
        /// </summary>
        private static DxfCurve Shadow(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine line:
                    GeoPoint3 start = Down(line.StartPoint);
                    GeoPoint3 end = Down(line.EndPoint);
                    return start.DistanceTo(end) > Tolerance.Default.EqualPoint ? new DxfLine(start, end) : null;
                case DxfRay ray:
                    GeoVector3 way = new GeoVector3(ray.UnitDir.X, ray.UnitDir.Y, 0.0);
                    return way.Length > Tolerance.Default.EqualPoint
                        ? new DxfRay { BasePoint = Down(ray.BasePoint), UnitDir = way.Normalize() }
                        : null;
                case DxfPolyline3d polyline when polyline.PolyType == DxfPoly3dType.SimplePoly:
                    return new DxfPolyline3d(
                        DxfPoly3dType.SimplePoly,
                        polyline.Select(v => Down(v.Position)),
                        polyline.Closed
                    );
                case DxfCircle circle:
                    GeoVector3 out1 = Math.Abs(circle.Normal.X) < 0.9 ? GeoVector3.XAxis : GeoVector3.YAxis;
                    GeoVector3 first = circle.Normal.CrossProduct(out1).Normalize();
                    GeoVector3 second = circle.Normal.CrossProduct(first).Normalize();
                    return EllipseShadow(
                        circle.Center,
                        first * circle.Radius,
                        second * circle.Radius,
                        0.0,
                        2.0 * Math.PI
                    );
                case DxfArc arc:
                    GeoVector3 start1 = arc.Center.GetVectorTo(arc.StartPoint);
                    GeoVector3 next = arc.Normal.Normalize().CrossProduct(start1);
                    return EllipseShadow(arc.Center, start1, next, 0.0, arc.TotalAngle);
                case DxfEllipse whole:
                    GeoVector3 minor = whole.Normal.Normalize().CrossProduct(whole.MajorAxis) * whole.RadiusRatio;
                    return EllipseShadow(whole.Center, whole.MajorAxis, minor, whole.StartParam, whole.EndParam);
                default:
                    return null;
            }
        }

        /// <summary>
        /// The ellipse at z = 0 that the arc <c>center + cos t p + sin t q</c>, t from <paramref name="from"/> to
        /// <paramref name="to"/>, looks like from above; null for one seen edge-on.
        /// </summary>
        private static DxfEllipse EllipseShadow(GeoPoint3 center, GeoVector3 p, GeoVector3 q, double from, double to)
        {
            double px = p.X;
            double py = p.Y;
            double qx = q.X;
            double qy = q.Y;
            double turn =
                0.5 * Math.Atan2(2.0 * ((px * qx) + (py * qy)), (px * px) + (py * py) - (qx * qx) - (qy * qy));
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            var major = new GeoVector3((px * cos) + (qx * sin), (py * cos) + (qy * sin), 0.0);
            var minor = new GeoVector3((qx * cos) - (px * sin), (qy * cos) - (py * sin), 0.0);

            if (!(minor.Length > Tolerance.Default.EqualPoint))
            {
                return null;
            }

            GeoVector3 normal = major.CrossProduct(minor).Z < 0.0 ? GeoVector3.ZAxis.Negate() : GeoVector3.ZAxis;
            double ratio = Math.Min(1.0, minor.Length / major.Length);
            bool full = to - from >= (2.0 * Math.PI) - Tolerance.Default.EqualVector;

            // The constructor takes the angle seen from the centre, not the parameter: atan(ratio tan u) in the same quadrant.
            double Seen(double u) => Math.Atan2(ratio * Math.Sin(u - turn), Math.Cos(u - turn));
            return new DxfEllipse(
                Down(center),
                normal,
                major,
                ratio,
                full ? 0.0 : Seen(from),
                full ? 2.0 * Math.PI : Seen(to)
            );
        }

        private static GeoPoint3 Down(GeoPoint3 point) => new GeoPoint3(point.X, point.Y, 0.0);

        /// <summary>
        /// The point of a line, ray or 3D polyline that stands above a point of its <see cref="Shadow"/>: (20, 30, 0) of the
        /// line from (0, 30, 0) to (10, 30, 5), run on, is (20, 30, 10).
        /// </summary>
        private static GeoPoint3 Above(DxfCurve curve, GeoPoint3 point)
        {
            // A tilted arc or ellipse: the point of its plane above the point in plan.
            if (curve is DxfCircle || curve is DxfArc || curve is DxfEllipse)
            {
                (GeoPoint3 center, GeoVector3 normal) =
                    curve is DxfCircle round ? (round.Center, round.Normal)
                    : curve is DxfArc bow ? (bow.Center, bow.Normal)
                    : (((DxfEllipse)curve).Center, ((DxfEllipse)curve).Normal);
                double rise = ((normal.X * (point.X - center.X)) + (normal.Y * (point.Y - center.Y))) / normal.Z;
                return new GeoPoint3(point.X, point.Y, center.Z - rise);
            }

            if (curve is DxfPolyline3d polyline)
            {
                List<GeoPoint3> corners = polyline.Select(v => v.Position).ToList();

                if (polyline.Closed)
                {
                    corners.Add(corners[0]);
                }

                GeoPoint3 best = corners[0];
                double nearest = double.PositiveInfinity;

                for (int i = 0; i + 1 < corners.Count; i++)
                {
                    GeoVector3 side = corners[i + 1] - corners[i];
                    GeoPoint3 at =
                        corners[i] + (side * Math.Max(0.0, Math.Min(1.0, AlongInPlan(corners[i], side, point))));
                    double away = Down(at).DistanceTo(Down(point));

                    if (away < nearest)
                    {
                        nearest = away;
                        best = at;
                    }
                }

                return best;
            }

            GeoPoint3 from = curve is DxfRay ray ? ray.BasePoint : ((DxfLine)curve).StartPoint;
            GeoVector3 to = curve is DxfRay run ? run.UnitDir : ((DxfLine)curve).EndPoint - from;
            return from + (to * AlongInPlan(from, to, point));
        }

        // How far along a side, in sides, the foot of a point stands, both seen in plan; 0 for an upright side.
        private static double AlongInPlan(GeoPoint3 from, GeoVector3 side, GeoPoint3 point)
        {
            double plan = (side.X * side.X) + (side.Y * side.Y);
            return plan > 0.0 ? (((point.X - from.X) * side.X) + ((point.Y - from.Y) * side.Y)) / plan : 0.0;
        }

        /// <summary>
        /// The point of a curve nearest a point picked: for a line or 3D polyline that leaves its plane, the one nearest in
        /// plan, as the pick is seen from above; a line from (0, 0, 0) to (10, 0, -20) picked at (9, 0) is picked at
        /// (9, 0, -18), not by its start.
        /// </summary>
        private static GeoPoint3 NearestToPick(DxfCurve curve, GeoPoint3 pick)
        {
            // A helix, a tilted flat one too: the point seen nearest is the point of the flat spline's parameter.
            if (curve is DxfHelix helix && CadHelix.Ends(helix).Count > 0)
            {
                DxfSpline flat = Flattened(helix);
                return helix.GetPointAtParameter(flat.GetParameterAtPoint(flat.GetClosestPointTo(Down(pick), false)));
            }

            if ((curve is DxfLine || curve is DxfPolyline3d) && !TryConstantZ(curve, out _))
            {
                DxfCurve shadow = Shadow(curve);

                if (shadow != null)
                {
                    return Above(curve, shadow.GetClosestPointTo(Down(pick), false));
                }
            }

            return curve.GetClosestPointTo(pick, false);
        }

        /// <summary>The box a curve is drawn in, a little larger; for one without end, the box of all the space draws and its base point.</summary>
        private static DisplayBox BoxOf(CadCommandContext c, DxfCurve curve)
        {
            double eps = Slack(c);

            if (curve is DxfRay || curve is DxfXline)
            {
                GeoPoint3 start = curve is DxfRay ray ? ray.BasePoint : ((DxfXline)curve).BasePoint;
                DisplayBox all = c.Document.GetDisplay(c.Space).Bounds.Add(start.X, start.Y);
                return all.Inflate(eps + all.Width + all.Height);
            }

            GeoAabb3 box = curve.GeometricExtents;
            return new DisplayBox(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y).Inflate(eps);
        }

        /// <summary>The distance along a curve from its start to a point of it; null where the point is not on it.</summary>
        private static double? DistanceOf(DxfCurve curve, GeoPoint3 point)
        {
            try
            {
                return curve.GetDistAtPoint(point);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Runs a cut, saying so where the library does not split or run on a curve of the kind.</summary>
        private static bool Splits(CadCommandContext c, string done, Func<bool> cut)
        {
            try
            {
                return cut();
            }
            catch (Exception exception)
                when (exception is NotSupportedException || exception is InvalidOperationException)
            {
                c.Write(CannotBeCut(done));
                return false;
            }
        }

        // The refusals of CanChange and Splits, a whole sentence for each thing that was to be done.
        private static string BelongsToModel(string done, string kind)
        {
            switch (done)
            {
                case "erased":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-erased", kind);
                case "extended":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-extended", kind);
                case "trimmed":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-trimmed", kind);
                case "broken":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-broken", kind);
                case "joined":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-joined", kind);
                case "lengthened":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-lengthened", kind);
                case "edited":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-edited", kind);
                case "modified":
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-modified", kind);
                default:
                    return CadTexts.Format("cmd.modify.belongs-to-the-model-converted", kind);
            }
        }

        private static string CannotBe(string done, string kind)
        {
            switch (done)
            {
                case "broken":
                    return CadTexts.Format("cmd.modify.this-cannot-be-broken", kind);
                case "joined":
                    return CadTexts.Format("cmd.modify.this-cannot-be-joined", kind);
                case "lengthened":
                    return CadTexts.Format("cmd.modify.this-cannot-be-lengthened", kind);
                case "edited":
                    return CadTexts.Format("cmd.modify.this-cannot-be-edited", kind);
                case "modified":
                    return CadTexts.Format("cmd.modify.this-cannot-be-modified", kind);
                default:
                    return CadTexts.Format("cmd.modify.this-cannot-be-converted", kind);
            }
        }

        private static string CannotBeCut(string done)
        {
            switch (done)
            {
                case "trimmed":
                    return CadTexts.Get("cmd.modify.this-object-cannot-be-trimmed");
                case "extended":
                    return CadTexts.Get("cmd.modify.this-object-cannot-be-extended");
                case "broken":
                    return CadTexts.Get("cmd.modify.this-object-cannot-be-broken");
                default:
                    return CadTexts.Get("cmd.modify.this-object-cannot-be-lengthened");
            }
        }

        /// <summary>
        /// The distances along a curve at its start and at its end, as <see cref="DxfCurve.GetDistAtPoint"/> measures them: from
        /// nought to its length for most, on without end for a ray, and from without end for an xline, measured from its base point.
        /// </summary>
        private static void Span(DxfCurve curve, out double start, out double length)
        {
            start = curve is DxfXline ? double.NegativeInfinity : 0.0;
            length =
                curve is DxfRay || curve is DxfXline
                    ? double.PositiveInfinity
                    : curve.GetDistanceAtParameter(curve.EndParam);
        }

        /// <summary>How near two points are the same: the session's point tolerance, and never finer than the library's, which splits and meets curves.</summary>
        private static double Slack(CadCommandContext c) =>
            Math.Max(c.Session.Tolerance.EqualPoint, Tolerance.Default.EqualPoint);
    }
}
