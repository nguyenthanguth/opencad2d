using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The ghost copy a transforming command draws while it waits for its second point, as AutoCAD drags the objects along:
    /// MOVE and COPY by the displacement from the base point to the cursor, ROTATE by the angle about the base point, SCALE by
    /// the distance from it as the factor, MIRROR across the line from the first point to the cursor, and a grip edit's MOVE,
    /// ROTATE, SCALE and MIRROR the same way from its base point. It follows the session's
    /// prompts to know the objects the command took (those selected before it started, or those "Select objects:" gathered),
    /// and keeps their outlines in drawing units so that a move of the mouse only transforms them. The block INSERT drags while
    /// it asks where and how to place it (<see cref="CadPrompt.Drag"/>) is outlined the same way, in the block's coordinates.
    /// A text is outlined as its words, as AutoCAD 2021 drags them: the strokes of a SHX font, the filled letters of a
    /// TrueType one (<see cref="Letters"/>), each run of an MTEXT in its own colour; "Hello" 100 high in a SHX font is 7 strokes
    /// of 78 points in all, not a box of 5 points.
    /// </summary>
    internal sealed class CadGhost
    {
        private readonly List<string> _handles = new List<string>();
        private readonly List<double[]> _paths = new List<double[]>();
        private readonly List<int> _pathColours = new List<int>();
        private readonly List<bool> _pathFills = new List<bool>();
        private readonly List<DisplayStyle> _pathStyles = new List<DisplayStyle>();
        private readonly List<DisplayRay2> _rays = new List<DisplayRay2>();
        private readonly List<KeyValuePair<DisplayViewport2, GeoPoint2>> _viewports =
            new List<KeyValuePair<DisplayViewport2, GeoPoint2>>();
        private readonly List<double[]> _dragPaths = new List<double[]>();
        private readonly List<int> _dragColours = new List<int>();
        private readonly List<bool> _dragFills = new List<bool>();
        private readonly List<DisplayStyle> _dragStyles = new List<DisplayStyle>();
        private readonly List<DisplayRay2> _dragRays = new List<DisplayRay2>();
        private IReadOnlyList<DisplayItem2> _dragItems;
        private double _dragTolerance;
        private CadCommand _command;
        private DisplayList2 _list;
        private double _tolerance;
        private bool _built;
        private readonly List<double[]> _movedPaths = new List<double[]>();
        private readonly List<int> _movedColours = new List<int>();
        private readonly List<bool> _movedFills = new List<bool>();
        private readonly List<DisplayStyle> _movedStyles = new List<DisplayStyle>();
        private readonly List<DisplayRay2> _movedRays = new List<DisplayRay2>();
        private readonly List<KeyValuePair<DisplayViewport2, GeoPoint2>> _movedViewports =
            new List<KeyValuePair<DisplayViewport2, GeoPoint2>>();
        private int _pathsStamp;
        private int _movedStamp;
        private int _dragStamp;
        private IReadOnlyList<string> _movedHandles;
        private DisplayList2 _movedList;
        private double _movedTolerance;

        /// <summary>Gets whether the ghost holds the outlines of any objects or of a block, which the end of a command lets go.</summary>
        internal bool HoldsOutlines => _paths.Count > 0 || _movedPaths.Count > 0 || _dragPaths.Count > 0;

        /// <summary>Gets the objects the command running took, in ordinal order.</summary>
        public IReadOnlyList<string> Handles => _handles;

        /// <summary>
        /// Gets or sets how the letters of a text in a TrueType font are outlined, as the closed rings the canvas fills (the
        /// canvas's renderer lays them out); null leaves such a text as its box. A text in a SHX font needs none: its strokes are
        /// in the display list.
        /// </summary>
        public Func<DisplayText2, IReadOnlyList<double[]>> Letters { get; set; }

        /// <summary>Follows the session after its prompt changed: a new command starts afresh; "Select objects:" gathers.</summary>
        public void Follow(CadCommandSession session)
        {
            if (session == null || !session.IsRunning)
            {
                _command = null;
                Reset();
                return;
            }

            if (!ReferenceEquals(session.Current, _command))
            {
                _command = session.Current;
                Reset();
            }

            if (session.Prompt != null && session.Prompt.Kind == CadPromptKind.Selection)
            {
                Take(session.Document, session.Gathering);
            }
            else if (_handles.Count == 0)
            {
                Take(session.Document, session.Document.Selection.Handles);
            }
        }

        /// <summary>Gets the transformation the ghost is drawn under with the cursor at a point, or null where the prompt waiting draws none.</summary>
        public static Affine2? Transform(CadCommandSession session, GeoPoint2 target)
        {
            CadPrompt prompt = session?.Prompt;

            // DRAGMODE 0 drags nothing.
            if (prompt?.BasePoint == null || session.Current == null || !session.DragsObjects)
            {
                return null;
            }

            GeoPoint2 b = prompt.BasePoint.Value;
            GeoVector2 way = target - b;
            string message = prompt.Message ?? string.Empty;

            // A grip edit drags the objects selected as the command of its mode does: MOVE, ROTATE, SCALE, MIRROR; STRETCH has none.
            string name = session.IsGripEditing
                ? message.StartsWith("Specify move point", StringComparison.Ordinal)
                    ? "MOVE"
                    : message.StartsWith("Specify rotation angle", StringComparison.Ordinal)
                        ? "ROTATE"
                        : message.StartsWith("Specify scale factor", StringComparison.Ordinal)
                            ? "SCALE"
                            : message.StartsWith("Specify second point", StringComparison.Ordinal)
                                ? "MIRROR"
                                : null
                : session.Current.Name;

            if (session.IsGripEditing && name != null)
            {
                message =
                    name == "MOVE" ? CadTexts.Get("ui.ghost.specify-second-point")
                    : name == "MIRROR" ? CadTexts.Get("ui.ghost.specify-second-point-of-mirror-line")
                    : message;
            }

            switch (name)
            {
                case "MOVE":
                case "COPY":
                    if (
                        prompt.Kind == CadPromptKind.Point
                        && message.StartsWith("Specify second point", StringComparison.Ordinal)
                    )
                    {
                        return Affine2.Translation(way.X, way.Y);
                    }

                    break;
                case "ROTATE":
                    if (
                        prompt.Kind == CadPromptKind.Angle
                        && message.StartsWith("Specify rotation angle", StringComparison.Ordinal)
                    )
                    {
                        // The angle the click answers with, counted from ANGBASE in the UCS, as the command turns by it.
                        double angle = session.PickedAngle(prompt, way);
                        double cos = Math.Cos(angle);
                        double sin = Math.Sin(angle);
                        return About(b, cos, sin, -sin, cos);
                    }

                    break;
                case "SCALE":
                    if (
                        prompt.Kind == CadPromptKind.Distance
                        && message.StartsWith("Specify scale factor", StringComparison.Ordinal)
                        && way.Length > 0.0
                    )
                    {
                        return About(b, way.Length, 0.0, 0.0, way.Length);
                    }

                    break;
                case "MIRROR":
                    if (
                        prompt.Kind == CadPromptKind.Point
                        && message.StartsWith("Specify second point of mirror line", StringComparison.Ordinal)
                        && way.Length > 0.0
                    )
                    {
                        double ux = way.X / way.Length;
                        double uy = way.Y / way.Length;
                        return About(b, 2.0 * ux * ux - 1.0, 2.0 * ux * uy, 2.0 * ux * uy, 2.0 * uy * uy - 1.0);
                    }

                    break;
            }

            return null;
        }

        /// <summary>
        /// Gets the outlines of the objects in drawing units, each a run of X and Y: lines, polylines, arcs flattened to the
        /// tolerance, the rings of fills, and a text's letters (its box where it is under 5 pixels high, shown as its box, in a font
        /// <see cref="Letters"/> does not outline, or past the budget of <see cref="LetterPathsLimit"/> outlines of letters,
        /// which the biggest texts spend first); none of an item a block's clip (XCLIP) leaves out entirely, as the canvas draws
        /// none of it, an item the clip cuts through being outlined whole. Kept until the objects, the display list or the zoom
        /// much change. An XLINE or a RAY has no outline here: <see cref="Rays"/> gives the part of it the view shows once it is transformed.
        /// </summary>
        public IReadOnlyList<double[]> Paths(CadDocument document, CadSpace space, double tolerance)
        {
            DisplayList2 list = document.GetShownDisplay(space);

            if (
                _built
                && ReferenceEquals(list, _list)
                && tolerance <= _tolerance * 2.0
                && tolerance >= _tolerance / 2.0
            )
            {
                return _paths;
            }

            _paths.Clear();
            _pathColours.Clear();
            _pathFills.Clear();
            _pathStyles.Clear();
            _rays.Clear();
            _viewports.Clear();
            _list = list;
            _tolerance = tolerance;
            _built = true;
            _pathsStamp++;

            if (_handles.Count == 0)
            {
                return _paths;
            }

            Gather(
                document,
                space,
                list,
                _handles,
                tolerance,
                _paths,
                _pathColours,
                _pathFills,
                _pathStyles,
                _rays,
                _viewports,
                Words(tolerance)
            );
            return _paths;
        }

        /// <summary>
        /// Gets the outlines of the objects a prompt's preview moves (<see cref="CadPreview.Handles"/>), as
        /// <see cref="Paths(CadDocument, CadSpace, double)"/> gives those of the objects the command took: kept while the
        /// objects, the display list and the zoom stay much as they were.
        /// </summary>
        public IReadOnlyList<double[]> Paths(
            CadDocument document,
            CadSpace space,
            IReadOnlyList<string> handles,
            double tolerance
        )
        {
            DisplayList2 list = document.GetShownDisplay(space);

            if (
                ReferenceEquals(handles, _movedHandles)
                && ReferenceEquals(list, _movedList)
                && tolerance <= _movedTolerance * 2.0
                && tolerance >= _movedTolerance / 2.0
            )
            {
                return _movedPaths;
            }

            _movedPaths.Clear();
            _movedColours.Clear();
            _movedFills.Clear();
            _movedStyles.Clear();
            _movedRays.Clear();
            _movedViewports.Clear();
            _movedHandles = handles;
            _movedList = list;
            _movedTolerance = tolerance;
            _movedStamp++;
            Gather(
                document,
                space,
                list,
                handles,
                tolerance,
                _movedPaths,
                _movedColours,
                _movedFills,
                _movedStyles,
                _movedRays,
                _movedViewports,
                Words(tolerance)
            );
            return _movedPaths;
        }

        /// <summary>
        /// Gets the XLINEs and RAYs of the objects the last <see cref="Paths(CadDocument, CadSpace, IReadOnlyList{string}, double)"/>
        /// outlined, transformed and cut to a view; the colour of each added to <paramref name="colours"/> where it is given.
        /// </summary>
        public IReadOnlyList<double[]> MovedRays(Affine2 moved, DisplayBox view, List<int> colours = null) =>
            Clip(_movedRays, moved, view, colours);

        /// <summary>
        /// Gets the viewports of the objects the last <see cref="Paths(CadDocument, CadSpace, double)"/> outlined as they will be
        /// once a transformation is carried out (<see cref="CadViewportPreview.After"/>): the frame where the edit puts it and
        /// the model shown through it as the edit leaves it. A viewport clipped by an entity that is not among the objects is
        /// left out, the edit leaving it where it stands.
        /// </summary>
        public IReadOnlyList<DisplayViewport2> Viewports(Affine2 moved) => After(_viewports, moved);

        /// <summary>
        /// Gets the viewports of the objects the last <see cref="Paths(CadDocument, CadSpace, IReadOnlyList{string}, double)"/>
        /// outlined, as <see cref="Viewports"/> gives those of the objects the command took.
        /// </summary>
        public IReadOnlyList<DisplayViewport2> MovedViewports(Affine2 moved) => After(_movedViewports, moved);

        private static IReadOnlyList<DisplayViewport2> After(
            List<KeyValuePair<DisplayViewport2, GeoPoint2>> viewports,
            Affine2 moved
        )
        {
            var after = new List<DisplayViewport2>(viewports.Count);

            foreach (KeyValuePair<DisplayViewport2, GeoPoint2> viewport in viewports)
            {
                after.Add(CadViewportPreview.After(viewport.Key, moved, viewport.Value));
            }

            return after;
        }

        /// <summary>
        /// Gets the colours of the outlines one of the <c>Paths</c> methods gave, one for each, as 0xRRGGBB: the colour each
        /// object is drawn in, so that a copy dragged shows in it, as AutoCAD 2021 drags objects in their own colours. Empty for
        /// a list this ghost did not give.
        /// </summary>
        public IReadOnlyList<int> ColoursOf(IReadOnlyList<double[]> paths) =>
            ReferenceEquals(paths, _paths) ? _pathColours
            : ReferenceEquals(paths, _movedPaths) ? _movedColours
            : ReferenceEquals(paths, _dragPaths) ? _dragColours
            : (IReadOnlyList<int>)Array.Empty<int>();

        /// <summary>
        /// Gets the style of each outline one of the <c>Paths</c> methods gave whose pen is more than one solid pixel, one for
        /// each: that of a line, a polyline or an arc with a linetype or a line weight, so that a copy dragged shows its dashes
        /// and its width; null for any other outline. Empty for a list this ghost did not give.
        /// </summary>
        public IReadOnlyList<DisplayStyle> StylesOf(IReadOnlyList<double[]> paths) =>
            ReferenceEquals(paths, _paths) ? _pathStyles
            : ReferenceEquals(paths, _movedPaths) ? _movedStyles
            : ReferenceEquals(paths, _dragPaths) ? _dragStyles
            : (IReadOnlyList<DisplayStyle>)Array.Empty<DisplayStyle>();

        /// <summary>
        /// Gets a number that changes each time one of the <c>Paths</c> methods makes its list anew, so that what is drawn from a
        /// list is kept while the number stays. Nought for a list this ghost did not give.
        /// </summary>
        public int StampOf(IReadOnlyList<double[]> paths) =>
            ReferenceEquals(paths, _paths) ? _pathsStamp
            : ReferenceEquals(paths, _movedPaths) ? _movedStamp
            : ReferenceEquals(paths, _dragPaths) ? _dragStamp
            : 0;

        /// <summary>
        /// Gets whether each outline one of the <c>Paths</c> methods gave is a ring to fill, one for each: the letters of a text
        /// in a TrueType font are filled as the canvas fills them, every other outline is a line. Empty for a list this ghost did
        /// not give.
        /// </summary>
        public IReadOnlyList<bool> FilledOf(IReadOnlyList<double[]> paths) =>
            ReferenceEquals(paths, _paths) ? _pathFills
            : ReferenceEquals(paths, _movedPaths) ? _movedFills
            : ReferenceEquals(paths, _dragPaths) ? _dragFills
            : (IReadOnlyList<bool>)Array.Empty<bool>();

        /// <summary>
        /// The outlines of the items of some objects of a display list, added to the paths with their colours, and the rays; the
        /// viewports that follow the edit (a clipped one only with its boundary, as the edit takes them) added to the viewports.
        /// A viewport's outline is its frame, or the outline it is clipped to.
        /// </summary>
        private static void Gather(
            CadDocument document,
            CadSpace space,
            DisplayList2 list,
            IReadOnlyList<string> handles,
            double tolerance,
            List<double[]> paths,
            List<int> colours,
            List<bool> fills,
            List<DisplayStyle> styles,
            List<DisplayRay2> rays,
            List<KeyValuePair<DisplayViewport2, GeoPoint2>> viewports,
            Lettering words
        )
        {
            if (handles.Count == 0)
            {
                return;
            }

            var wanted = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            var taken = new List<DisplayItem2>();

            foreach (DisplayItem2 item in ItemsOf(document, space, list, handles, wanted))
            {
                // The canvas draws no item a block's clip (XCLIP) leaves out, so the ghost has none of it either.
                if (item.BlockClip != null && !item.BlockClip.Meets(item.Bounds))
                {
                    continue;
                }

                if (item is DisplayViewport2 viewport)
                {
                    // A clipped viewport takes its frame from its boundary: moved alone, it stays where it is.
                    var entity = document.FindEntity(item.Handle) as DxfViewport;

                    if (entity?.NonRectClipEntity is DxfEntity boundary && !wanted.Contains(boundary.Handle))
                    {
                        continue;
                    }

                    GeoPoint3 target = entity?.ViewTarget ?? default;
                    viewports.Add(
                        new KeyValuePair<DisplayViewport2, GeoPoint2>(viewport, new GeoPoint2(target.X, target.Y))
                    );
                }

                taken.Add(item);
            }

            // The letters go to the biggest texts first, until the budget is spent.
            words?.Plan(taken);

            foreach (DisplayItem2 item in taken)
            {
                Outline(item, tolerance, paths, colours, fills, styles, rays, words);
            }
        }

        /// <summary>
        /// The display items of some objects, in the order of the list, each once: through the places the space's pick index
        /// keeps for each handle where it has them, which finds the 5 lines of a list of 2 450 000 items without looking at
        /// the rest (0.1 ms, against 55); by one walk of the list where it has not, as making them first costs 3 times
        /// that walk (they are made once, by the canvas when it first draws an object selected or under the cursor), and where the objects are more than a
        /// sixteenth of the list (<see cref="PickIndex.LookUpByHandle"/>), as that walk is then the cheaper, or the index is not of this list.
        /// </summary>
        private static IEnumerable<DisplayItem2> ItemsOf(
            CadDocument document,
            CadSpace space,
            DisplayList2 list,
            IReadOnlyList<string> handles,
            HashSet<string> wanted
        )
        {
            PickIndex index = document.PeekPickIndex(space);

            if (
                !PickIndex.LookUpByHandle(wanted.Count, list.Count)
                || index == null
                || !ReferenceEquals(index.List, list)
                || !index.HasHandlePlaces
            )
            {
                foreach (DisplayItem2 item in list.Items)
                {
                    if (item.Handle != null && wanted.Contains(item.Handle))
                    {
                        yield return item;
                    }
                }

                yield break;
            }

            foreach (int place in index.IndicesOfHandles(handles))
            {
                yield return list.Items[place];
            }
        }

        /// <summary>
        /// Gets the XLINEs and RAYs among the objects the last <see cref="Paths(CadDocument, CadSpace, double)"/> found, each
        /// transformed and cut to a view as the canvas draws them: X and Y of its two ends in drawing units, the transformation
        /// already applied; one that misses the view gives none. An XLINE level through the origin, moved by (10, 20), is the run from (-100, 20) to (100, 20) of
        /// the view from (-100, -100) to (100, 100).
        /// </summary>
        public IReadOnlyList<double[]> Rays(Affine2 moved, DisplayBox view, List<int> colours = null) =>
            Clip(_rays, moved, view, colours);

        /// <summary>
        /// Gets the outlines of the block an INSERT drags (<see cref="CadPrompt.Drag"/>), in the block's own coordinates, as
        /// <see cref="Paths(CadDocument, CadSpace, double)"/> gives those of objects: kept while the block's items stay and the
        /// tolerance changes little.
        /// </summary>
        public IReadOnlyList<double[]> Paths(CadBlockDrag drag, double tolerance) => Paths(drag, tolerance, 1.0);

        /// <summary>
        /// Gets the outlines of the block an INSERT drags as <see cref="Paths(CadBlockDrag, double)"/> does, for a block placed
        /// at a scale: the tolerance is that of the screen, so in the block's own units it is the tolerance over the scale, and
        /// a text 2.5 high in a block inserted at 100, where a pixel is a millimetre, is 250 pixels high and drawn as letters.
        /// </summary>
        /// <param name="drag">The block dragged.</param>
        /// <param name="tolerance">The tolerance of the screen, in drawing units.</param>
        /// <param name="scale">The factor the drag's transformation scales by; a factor of nought or less counts as 1.</param>
        public IReadOnlyList<double[]> Paths(CadBlockDrag drag, double tolerance, double scale)
        {
            IReadOnlyList<DisplayItem2> items = drag.Items;

            if (scale > 1E-9)
            {
                tolerance /= scale;
            }

            if (
                ReferenceEquals(items, _dragItems)
                && tolerance <= _dragTolerance * 2.0
                && tolerance >= _dragTolerance / 2.0
            )
            {
                return _dragPaths;
            }

            _dragPaths.Clear();
            _dragColours.Clear();
            _dragFills.Clear();
            _dragStyles.Clear();
            _dragRays.Clear();
            _dragItems = items;
            _dragTolerance = tolerance;
            _dragStamp++;

            Lettering words = Words(tolerance);
            words.Plan(items);

            foreach (DisplayItem2 item in items)
            {
                Outline(item, tolerance, _dragPaths, _dragColours, _dragFills, _dragStyles, _dragRays, words);
            }

            return _dragPaths;
        }

        /// <summary>Gets the XLINEs and RAYs of the block the last <see cref="Paths(CadBlockDrag, double)"/> outlined, transformed and cut to a view as <see cref="Rays"/> cuts those of objects.</summary>
        public IReadOnlyList<double[]> DragRays(Affine2 moved, DisplayBox view, List<int> colours = null) =>
            Clip(_dragRays, moved, view, colours);

        /// <summary>
        /// The outline of one display item, each a run of X and Y, added to the paths with the item's colour for each; an XLINE
        /// or a RAY added to the rays. A text is its box.
        /// </summary>
        internal static void Outline(
            DisplayItem2 item,
            double tolerance,
            List<double[]> paths,
            List<int> colours,
            List<DisplayRay2> rays
        )
        {
            Outline(item, tolerance, paths, colours, null, null, rays, null);
        }

        /// <summary>
        /// The outline of one display item as the ghost of objects dragged draws it: as <see cref="Outline(DisplayItem2, double, List{double[]}, List{int}, List{DisplayRay2})"/>,
        /// but a text is its letters, as the canvas draws them (the strokes of a SHX font, the filled rings of a TrueType one,
        /// each run of an MTEXT in its own colour), and each outline added says in <paramref name="fills"/> whether it is a ring to fill. A
        /// text too small to read stays its box, as does one in a font the ghost has no letters of.
        /// </summary>
        private static void Outline(
            DisplayItem2 item,
            double tolerance,
            List<double[]> paths,
            List<int> colours,
            List<bool> fills,
            List<DisplayStyle> styles,
            List<DisplayRay2> rays,
            Lettering words
        )
        {
            if (words != null && item is DisplayText2 text && !text.IsQuick)
            {
                if (text.Parts != null)
                {
                    foreach (DisplayItem2 part in text.Parts)
                    {
                        Outline(part, tolerance, paths, colours, fills, styles, rays, words);
                    }

                    return;
                }

                if (words.Taken.TryGetValue(text, out LetterRuns runs))
                {
                    int rgb = text.Style?.Rgb ?? 0xFFFFFF;

                    foreach (double[] run in runs.Xy)
                    {
                        paths.Add(run);
                        colours.Add(rgb);
                        fills.Add(runs.IsRing);
                        styles?.Add(null);
                    }

                    return;
                }
            }

            int count = paths.Count;
            Shape(item, tolerance, paths, rays);

            for (int i = count; i < paths.Count; i++)
            {
                colours.Add(item.Style?.Rgb ?? 0xFFFFFF);
                fills?.Add(false);
                styles?.Add(PenLook.StyleOf(item));
            }
        }

        /// <summary>The outlines of the letters of one text: the strokes of a SHX font, or the rings of a TrueType one.</summary>
        private sealed class LetterRuns
        {
            /// <summary>The runs of X and Y.</summary>
            public List<double[]> Xy { get; } = new List<double[]>();

            /// <summary>Whether they are rings to fill.</summary>
            public bool IsRing { get; set; }
        }

        /// <summary>How a ghost draws the texts it drags: their letters, from this size up, until a budget is spent.</summary>
        private sealed class Lettering
        {
            /// <summary>The text height, in drawing units, from which the letters are drawn; a smaller text is its box.</summary>
            public double LeastHeight { get; set; }

            /// <summary>The outlines of the letters of a text in a TrueType font, or null for none.</summary>
            public Func<DisplayText2, IReadOnlyList<double[]>> Letters { get; set; }

            /// <summary>The outlines of letters given so far.</summary>
            public int Paths { get; private set; }

            /// <summary>The letters of each text that has them; any other text is its box.</summary>
            public Dictionary<DisplayText2, LetterRuns> Taken { get; } = new Dictionary<DisplayText2, LetterRuns>();

            /// <summary>
            /// Gives letters to the texts among some items (an MTEXT by its runs) from the biggest down, a tie going to the one
            /// met first, until the next would take the outlines past <see cref="LetterPathsLimit"/>; that one and every smaller
            /// stay boxes. A text too small to read, shown as its box, or in a font with no letters to give has none.
            /// </summary>
            public void Plan(IReadOnlyList<DisplayItem2> items)
            {
                var texts = new List<KeyValuePair<int, DisplayText2>>();
                Collect(items, texts);
                texts.Sort(
                    (x, y) =>
                    {
                        int byHeight = y.Value.Height.CompareTo(x.Value.Height);
                        return byHeight != 0 ? byHeight : x.Key.CompareTo(y.Key);
                    }
                );

                foreach (KeyValuePair<int, DisplayText2> entry in texts)
                {
                    DisplayText2 text = entry.Value;

                    if (!(text.Height >= LeastHeight))
                    {
                        continue;
                    }

                    var runs = new LetterRuns();
                    IReadOnlyList<double[]> found = text.Strokes;

                    if (found == null)
                    {
                        found = Letters?.Invoke(text);
                        runs.IsRing = true;
                    }

                    if (found == null || (found.Count == 0 && !string.IsNullOrWhiteSpace(text.Text)))
                    {
                        continue;
                    }

                    foreach (double[] run in found)
                    {
                        if (run.Length >= 4)
                        {
                            runs.Xy.Add(run);
                        }
                    }

                    if (Paths + runs.Xy.Count > LetterPathsLimit)
                    {
                        break;
                    }

                    Paths += runs.Xy.Count;
                    Taken[text] = runs;
                }
            }

            private static void Collect(IEnumerable<DisplayItem2> items, List<KeyValuePair<int, DisplayText2>> texts)
            {
                foreach (DisplayItem2 item in items)
                {
                    if (item is DisplayText2 text && !text.IsQuick)
                    {
                        if (text.Parts != null)
                        {
                            Collect(text.Parts, texts);
                        }
                        else
                        {
                            texts.Add(new KeyValuePair<int, DisplayText2>(texts.Count, text));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// The most outlines of letters a ghost draws at every move of the cursor: 1 500, the words of about 90 texts of a dozen
        /// letters. A move of the cursor draws them in about 12 microseconds each in WPF's software renderer, whatever their
        /// points (100 texts in Arial of 113 000 points cost a little less than 100 in a SHX font of 21 000), so that more would
        /// no longer follow the cursor in a frame of 18 milliseconds. The biggest texts get letters until they are spent, the
        /// rest are drawn as their boxes.
        /// </summary>
        internal const int LetterPathsLimit = 1500;

        // A text under this many pixels high is a bar to the canvas, as it is a box here.
        private const double ReadablePixels = 5.0;

        private Lettering Words(double tolerance) =>
            new Lettering
            {
                // A tolerance is half a pixel in drawing units.
                LeastHeight = ReadablePixels * 2.0 * tolerance,
                Letters = Letters,
            };

        /// <summary>
        /// Copies a polyline's coordinates and appends its start point when <see cref="DisplayPolyline2.Closed"/> is set;
        /// returns null when empty (fewer than one point) so an empty closed polyline never injects a phantom (0, 0) vertex
        /// while one-point dots (such as dimension definition points) are preserved.
        /// </summary>
        internal static double[] PolylineCoordinates(DisplayPolyline2 chain)
        {
            IReadOnlyList<double> chainXy = chain.Xy;

            if (chainXy.Count < 2)
            {
                return null;
            }

            var xy = new double[chain.Closed ? chainXy.Count + 2 : chainXy.Count];

            for (int i = 0; i < chainXy.Count; i++)
            {
                xy[i] = chainXy[i];
            }

            if (chain.Closed)
            {
                xy[xy.Length - 2] = chainXy[0];
                xy[xy.Length - 1] = chainXy[1];
            }

            return xy;
        }

        /// <summary>The runs of X and Y of one display item added to the paths; an XLINE or a RAY added to the rays.</summary>
        private static void Shape(DisplayItem2 item, double tolerance, List<double[]> paths, List<DisplayRay2> rays)
        {
            switch (item)
            {
                case DisplayPolyline2 chain:
                    double[] xy = PolylineCoordinates(chain);

                    if (xy != null)
                    {
                        paths.Add(xy);
                    }

                    break;
                case DisplaySegments2 segments:
                    // Walked: the numbers of a large hatch are not made only to be copied into the paths.
                    segments.Walk(
                        (x0, y0, x1, y1) =>
                        {
                            paths.Add(new[] { x0, y0, x1, y1 });
                            return true;
                        }
                    );

                    break;
                case DisplayArc2 arc:
                    paths.Add(arc.Flatten(tolerance));
                    break;
                case DisplayFill2 fill:
                    foreach (double[] ring in fill.Rings)
                    {
                        if (ring.Length >= 4)
                        {
                            var closed = new double[ring.Length + 2];
                            Array.Copy(ring, closed, ring.Length);
                            closed[ring.Length] = ring[0];
                            closed[ring.Length + 1] = ring[1];
                            paths.Add(closed);
                        }
                    }

                    break;
                case DisplayText2 text:
                    DisplayBox box = text.Bounds;
                    paths.Add(
                        new[]
                        {
                            box.MinX,
                            box.MinY,
                            box.MaxX,
                            box.MinY,
                            box.MaxX,
                            box.MaxY,
                            box.MinX,
                            box.MaxY,
                            box.MinX,
                            box.MinY,
                        }
                    );
                    break;
                case DisplayRay2 ray:
                    rays.Add(ray);
                    break;
                case DisplayViewport2 viewport:
                    paths.AddRange(FrameRings(viewport, tolerance));
                    break;
            }
        }

        /// <summary>The rings of a viewport's frame as a ghost draws them, each closed: the outline it is clipped to, or the rectangle of the frame.</summary>
        internal static IReadOnlyList<double[]> FrameRings(DisplayViewport2 viewport, double tolerance)
        {
            var rings = new List<double[]>();

            if (viewport.Clip != null)
            {
                foreach (double[] ring in viewport.Clip.FlattenAll(tolerance))
                {
                    var closed = new double[ring.Length + 2];
                    Array.Copy(ring, closed, ring.Length);
                    closed[ring.Length] = ring[0];
                    closed[ring.Length + 1] = ring[1];
                    rings.Add(closed);
                }

                return rings;
            }

            DisplayBox b = viewport.Bounds;
            rings.Add(new[] { b.MinX, b.MinY, b.MaxX, b.MinY, b.MaxX, b.MaxY, b.MinX, b.MaxY, b.MinX, b.MinY });
            return rings;
        }

        /// <summary>
        /// XLINEs and RAYs transformed and cut to a view, each the X and Y of its two ends, its colour added to the colours where
        /// they are given; one that misses the view gives none.
        /// </summary>
        private static IReadOnlyList<double[]> Clip(
            IReadOnlyList<DisplayRay2> rays,
            Affine2 moved,
            DisplayBox view,
            List<int> colours
        )
        {
            var parts = new List<double[]>();

            foreach (DisplayRay2 ray in rays)
            {
                double dx = moved.A * ray.Dx + moved.C * ray.Dy;
                double dy = moved.B * ray.Dx + moved.D * ray.Dy;

                // A transformation that flattens the way (a scale of nought) leaves no line to draw.
                if (!(dx * dx + dy * dy > 0.0))
                {
                    continue;
                }

                var placed = new DisplayRay2(
                    moved.X(ray.X, ray.Y),
                    moved.Y(ray.X, ray.Y),
                    dx,
                    dy,
                    ray.IsBothWays,
                    ray.Style,
                    ray.Handle,
                    ray.Layer
                );

                if (placed.TryClip(view, out double x0, out double y0, out double x1, out double y1))
                {
                    parts.Add(new[] { x0, y0, x1, y1 });
                    colours?.Add(ray.Style?.Rgb ?? 0xFFFFFF);
                }
            }

            return parts;
        }

        /// <summary>A linear map about a point: x' = b + M (x - b), M given by its columns (a, b) and (c, d).</summary>
        private static Affine2 About(GeoPoint2 p, double a, double b, double c, double d) =>
            new Affine2(a, b, c, d, p.X - (a * p.X + c * p.Y), p.Y - (b * p.X + d * p.Y));

        // Only the objects the command will change: those on a locked layer are left out, as the command leaves them out.
        private void Take(CadDocument document, IEnumerable<string> handles)
        {
            _handles.Clear();
            _handles.AddRange(
                CadCommandContext.CouldLeaveOut(document)
                    ? CadCommandContext.OnOpenLayers(document, handles, out _)
                    : handles
            );
            _handles.Sort(StringComparer.OrdinalIgnoreCase);
            _built = false;
        }

        private void Reset()
        {
            _handles.Clear();
            _paths.Clear();
            _pathColours.Clear();
            _pathFills.Clear();
            _pathStyles.Clear();
            _rays.Clear();
            _viewports.Clear();
            _list = null;
            _built = false;

            // What a prompt's preview moved and the block an INSERT dragged are let go with the command, with the letters
            // they hold.
            _movedPaths.Clear();
            _movedColours.Clear();
            _movedFills.Clear();
            _movedStyles.Clear();
            _movedRays.Clear();
            _movedViewports.Clear();
            _movedHandles = null;
            _movedList = null;
            _dragPaths.Clear();
            _dragColours.Clear();
            _dragFills.Clear();
            _dragStyles.Clear();
            _dragRays.Clear();
            _dragItems = null;
        }
    }
}
