using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>What a selection band drawn on the canvas takes.</summary>
    public enum CadSelectionBandKind
    {
        /// <summary>A window typed W: what lies wholly inside the box.</summary>
        Window,

        /// <summary>A crossing typed C: what the box touches.</summary>
        Crossing,

        /// <summary>A box typed BOX: a window drawn left to right, a crossing right to left.</summary>
        Box,

        /// <summary>A fence typed F: what its segments cross, the line not closed.</summary>
        Fence,

        /// <summary>A window polygon typed WP: what lies wholly inside the polygon.</summary>
        WindowPolygon,

        /// <summary>A crossing polygon typed CP: what the polygon touches.</summary>
        CrossingPolygon,
    }

    /// <summary>
    /// The band an option of "Select objects:" draws on the canvas while it asks its points: the corners or points given so
    /// far, the cursor the next. The canvas draws a box from the first corner to the cursor, a fence through the points to the
    /// cursor, or a polygon through them closed back by the cursor.
    /// </summary>
    public sealed class CadSelectionBand
    {
        internal CadSelectionBand(CadSelectionBandKind kind, IReadOnlyList<GeoPoint2> points)
        {
            Kind = kind;
            Points = points;
        }

        /// <summary>Gets what the band takes.</summary>
        public CadSelectionBandKind Kind { get; }

        /// <summary>Gets the corners or points given so far, the first first.</summary>
        public IReadOnlyList<GeoPoint2> Points { get; }
    }

    /// <summary>The options of "Select objects:", as AutoCAD 2021's.</summary>
    public sealed partial class CadCommandSession
    {
        private const string Expects =
            "Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle/SUbobject/Object";

        // What a plain (ssget) and most commands list, without SUbobject and Object, which they refuse (AutoCAD 2021, ss3).
        private const string ExpectsWithoutSubobject =
            "Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle";

        // The commands whose "Select objects:" takes and lists SUbobject and Object, and so asks which S means (AutoCAD 2021,
        // ss3 lk2 and s3: MIRROR, STRETCH, GROUP, TRIM and the rest do not).
        private static readonly string[] SubobjectCommands = { "ERASE", "MOVE", "COPY", "ROTATE", "SCALE", "SELECT" };

        private const string ExpectsWithoutGroup =
            "Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Add/Remove/Multiple/Previous/Undo/AUto/SIngle";

        // What (ssget ":S") takes and lists: no Add, Remove, Multiple, Undo or SIngle (AutoCAD 2021, ss1 p1 to p28, the same
        // under ":S:E", ":E:S", ":S:L" and with a filter).
        private const string ExpectsSingle = "Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Previous/AUto";

        // Matched as initget matches: any start of a word that names one option only (B for BOX, AL for ALL), and S, which
        // starts SIngle and SUbobject, asks which (AutoCAD 2021, ss3).
        private static readonly CadPrompt Options = SelectionOptions(Expects);

        // The same for (ssget ":S"), where A starts two options (ss1 r1 to r19, p10).
        private static readonly CadPrompt SingleOptions = SelectionOptions(ExpectsSingle);

        private static CadPrompt SelectionOptions(string options) =>
            CadPrompt
                .ForKeyword(CadTexts.Get("cmd.common.select-objects"), Array.Empty<string>())
                .Abbreviating(options.Split('/'), Array.Empty<string>())
                .WithInitgetKeywords();

        // The options "Select objects:" keeps for an ssget of points only ("+."), as AutoCAD 2021 lists them.
        private static readonly string[] PointOnlyOptions = { "Add", "Remove", "Undo", "SIngle" };

        private readonly List<GeoPoint2> _band = new List<GeoPoint2>();

        // The changes of the selection gathered so far, the last last, which Undo takes back one at a time.
        private readonly List<KeyValuePair<List<string>, List<string>>> _steps =
            new List<KeyValuePair<List<string>, List<string>>>();
        private IReadOnlyList<string> _previous = Array.Empty<string>();

        /// <summary>Gets the objects the last selection took, the Previous selection that <c>(ssget "P")</c> gives again.</summary>
        internal IReadOnlyList<string> PreviousSelection => _previous;

        /// <summary>Gets how the objects of <see cref="PreviousSelection"/> were taken; null where all are method 0.</summary>
        internal Dictionary<string, CadSelectionHow> PreviousHow { get; private set; }

        private static Dictionary<string, CadSelectionHow> NewHow() =>
            new Dictionary<string, CadSelectionHow>(StringComparer.OrdinalIgnoreCase);

        private static CadSelectionHow HowOf(IReadOnlyDictionary<string, CadSelectionHow> record, string handle) =>
            record != null && record.TryGetValue(handle, out CadSelectionHow how) ? how : null;

        private void RecordHow(string handle, CadSelectionHow how)
        {
            if (how == null)
            {
                _how.Remove(handle);
            }
            else
            {
                _how[handle] = how;
            }
        }

        // The record of the selection that ends, handed over whole: nothing writes to it again.
        private Dictionary<string, CadSelectionHow> TakeHow()
        {
            if (_how.Count == 0)
            {
                return null;
            }

            Dictionary<string, CadSelectionHow> taken = _how;
            _how = NewHow();
            return taken;
        }

        /// <summary>
        /// The order of the set <c>sssetfirst</c> made the selection of the document from, which <c>ssgetfirst</c> gives it back in
        /// while the selection is still those objects (the document's selection is a set and keeps no order of its own).
        /// </summary>
        internal IReadOnlyList<string> PickFirstOrder { get; set; } = Array.Empty<string>();
        private CadPrompt _asked;
        private string _option;

        /// <summary>
        /// Gets whether the prompt asks for a corner of a window, a crossing or a box of a selection: a point or Esc answers it, and
        /// Enter is refused with "Invalid window specification."
        /// </summary>
        internal bool AsksWindowCorner => _option == "Window" || _option == "Crossing" || _option == "BOX";
        private bool _removing;
        private bool _single;
        private List<GeoPoint2> _multiple;

        // AUto was taken: the next point of command that lies on nothing starts its window at once (AutoCAD 2021, ss4).
        private bool _auto;

        /// <summary>Forgets the options of a "Select objects:" a command asks anew.</summary>
        private void ResetOptions()
        {
            _band.Clear();
            _steps.Clear();
            _asked = null;
            _option = null;
            _removing = false;
            _single = false;
            _auto = false;
            _multiple = null;
            _windowWritten = false;
            EndWindowInSelection();
        }

        /// <summary>
        /// Keeps a selection a command took, for Previous to give again (AutoCAD's previous selection set), with how its
        /// objects were taken where that is known.
        /// </summary>
        internal void RememberSelection(IReadOnlyList<string> handles, Dictionary<string, CadSelectionHow> how = null)
        {
            if (handles.Count > 0)
            {
                _previous = new List<string>(handles);
                PreviousHow = how;
            }
        }

        /// <summary>
        /// The objects a window, a crossing, a fence or a polygon took, as AutoCAD hands them to the set (accoreconsole): the
        /// newest first, as ALL does, and where the session has a view and <paramref name="inView"/> is true (Window, Crossing
        /// and WPolygon; CPolygon and Fence are not held to the current view), limited to the objects the view shows. A session
        /// with no view, as a script or a test has, takes everything.
        /// </summary>
        /// <param name="found">The handles the window took.</param>
        /// <param name="inView">Whether the objects must be in the view.</param>
        internal List<string> TakenByWindow(IEnumerable<string> found, bool inView)
        {
            List<string> ordered = NewestFirst(found);

            if (!inView)
            {
                return ordered;
            }

            CadView view = WorkView;

            if (view == null || !(view.Width > 1.0) || !(view.Height > 1.0))
            {
                return ordered;
            }

            PickIndex index = Document.GetPickIndex(Document.WorkingSpace);
            var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (int i in index.IndicesIn(view.VisibleBox))
            {
                shown.Add(index.List.Items[i].Handle ?? string.Empty);
            }

            ordered.RemoveAll(h => !shown.Contains(h));
            return ordered;
        }

        /// <summary>The handles of every object of the working space, in the order the space lists them, the first viewport of a layout left out.</summary>
        internal List<string> WorkingSpaceHandles() => WorkingSpaceHandles(skipFrozen: false);

        /// <summary>
        /// The handles of every object of the working space that ALL and SELECTALL take, in the order the space lists them:
        /// the first viewport of a layout and objects on frozen layers (as AutoCAD 2021 does) and layers frozen in the active
        /// viewport (matching <see cref="CadViewportSnap.FrozenIn"/>) left out; objects on layers turned off or hidden by
        /// HIDEOBJECTS are taken, and objects on locked layers are found here so commands report and leave them out.
        /// </summary>
        internal List<string> SelectableWorkingSpaceHandles() => WorkingSpaceHandles(skipFrozen: true);

        private List<string> WorkingSpaceHandles(bool skipFrozen)
        {
            ISet<string> viewportFrozen = skipFrozen ? CadViewportSnap.FrozenIn(Document.ActiveViewport) : null;
            var all = new List<string>();

            foreach (DxfEntity entity in Document.WorkingSpace.Block)
            {
                if (
                    string.IsNullOrEmpty(entity.Handle)
                    || (entity is DxfViewport viewport && viewport.Number == 1)
                    || CadTextBorders.IsBorder(entity)
                )
                {
                    continue;
                }

                if (skipFrozen && Document.IsLayerFrozenInWorkingSpace(entity.Layer, viewportFrozen))
                {
                    continue;
                }

                all.Add(entity.Handle);
            }

            return all;
        }

        /// <summary>Gets the live handles from <see cref="PreviousSelection"/> that belong to the current working space.</summary>
        internal List<string> PreviousWorkingSpaceHandles()
        {
            var previous = new List<string>();

            foreach (string handle in _previous)
            {
                if (
                    Document.FindEntity(handle) != null
                    && ReferenceEquals(Document.FindSpace(handle), Document.WorkingSpace)
                )
                {
                    previous.Add(handle);
                }
            }

            return previous;
        }

        /// <summary>
        /// The parameters and actions that ALL takes besides the objects: those of the block open in the Block Editor, at
        /// "Select objects:", as AutoCAD's ALL takes them.
        /// </summary>
        private IEnumerable<string> ElementsInAll() =>
            Prompt.Kind == CadPromptKind.Selection
            && !Prompt.ObjectsOnly
            && ReferenceEquals(Document.BlockEditor?.Space, Document.WorkingSpace)
                ? Document.BlockEditor.Elements.Select(e => e.Handle)
                : Enumerable.Empty<string>();

        /// <summary>An option typed at "Select objects:", by its capital letters or whole.</summary>
        private bool SelectOption(string option, string echo)
        {
            Echo(echo);

            switch (option)
            {
                case "ALL":
                    // The object made last comes first in the set, as AutoCAD counts the set of ALL (runs/hhh, runs/nnn).
                    List<string> all =
                        Asking?.AllSpaces == true
                            ? LispDrawing.AllUnfrozen(Document)
                            : NewestFirst(SelectableWorkingSpaceHandles().Concat(ElementsInAll()));

                    if (!_removing)
                    {
                        EmptyOnMiss(all.Count);
                        _whole.UnionWith(all);
                        _unwindowed.UnionWith(all);

                        foreach (string handle in all)
                        {
                            if (!_gathered.Contains(handle))
                            {
                                _firstNotCrossing.Add(handle);
                            }
                        }
                    }

                    return Gather(all, _removing);
                case "Last":
                    string last = LastVisible();

                    if (!_removing)
                    {
                        EmptyOnMiss(last == null ? 0 : 1);
                    }

                    if (!_removing && last != null)
                    {
                        _unwindowed.Add(last);

                        if (!_gathered.Contains(last))
                        {
                            _firstNotCrossing.Add(last);
                        }
                    }

                    return Gather(last == null ? new List<string>() : new List<string> { last }, _removing);
                case "Previous":
                    List<string> previous = PreviousWorkingSpaceHandles();

                    if (!_removing)
                    {
                        EmptyOnMiss(previous.Count);
                        _whole.UnionWith(previous);
                        _unwindowed.UnionWith(previous);

                        foreach (string handle in previous)
                        {
                            if (!_gathered.Contains(handle))
                            {
                                _firstNotCrossing.Add(handle);
                            }
                        }
                    }

                    Dictionary<string, CadSelectionHow> earlier = PreviousHow;
                    return Gather(previous, _removing, how: h => HowOf(earlier, h));
                case "Remove":
                    _asked = _asked ?? Prompt;
                    _removing = true;
                    Ask(RemovePrompt());
                    return true;
                case "Add":
                    _removing = false;
                    Ask(_asked);
                    _asked = null;
                    return true;
                case "Undo":
                    UndoStep();
                    return true;
                case "SIngle":
                    _single = true;
                    Changed();
                    return true;
                case "Multiple":
                    _multiple = new List<GeoPoint2>();
                    Changed();
                    return true;
                case "AUto":
                    // After Multiple with no point yet, AUto ends it: the points make a window (AutoCAD 2021, c52).
                    if (_multiple != null && _multiple.Count == 0)
                    {
                        _multiple = null;
                    }

                    _auto = true;
                    Changed();
                    return true;
                case "SUbobject":
                case "Object":
                    Changed();
                    return true;
                case "Group":
                    return BeginOption(option, CadPrompt.ForString(CadTexts.Get("cmd.selecting.enter-group-name")));
                case "Window":
                case "Crossing":
                case "BOX":
                    return BeginOption(option, CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner")));
                case "Fence":
                    return BeginOption(
                        option,
                        CadPrompt.ForPoint(CadTexts.Get("cmd.selecting.specify-first-fence-point-or-pick"))
                    );
                default:
                    return BeginOption(
                        option,
                        CadPrompt.ForPoint(CadTexts.Get("cmd.selecting.first-polygon-point-or-pick-drag"))
                    );
            }
        }

        /// <summary>Starts an option that asks prompts of its own, the command's "Select objects:" kept for when it is done.</summary>
        private bool BeginOption(string option, CadPrompt first)
        {
            _asked = _asked ?? Prompt;
            _option = option;
            _band.Clear();
            Ask(first);
            return true;
        }

        /// <summary>Writes the line a prompt and its answer make, where it was not written already (null).</summary>
        private void Echo(string echo)
        {
            if (echo != null && !(Prompt != null && Prompt.Unwritten && echo == Prompt.Text))
            {
                Write(echo);
            }
        }

        /// <summary>Shows a prompt the session asks itself, in place of the command's.</summary>
        private void Ask(CadPrompt prompt)
        {
            Prompt = prompt ?? Prompt;
            Changed();
        }

        /// <summary>Builds the "Remove objects:" prompt while preserving the outer selection prompt's keywords and entity filter.</summary>
        private CadPrompt RemovePrompt()
        {
            CadPrompt prompt = CadPrompt.ForSelection(
                Asking?.RemoveMessage ?? CadTexts.Get("cmd.selecting.remove-objects")
            );

            if (_asked != null)
            {
                if (_asked.Keywords.Count > 0)
                {
                    prompt = prompt.Hiding(_asked.Keywords.ToArray());
                }

                if (_asked.EntityFilter != null)
                {
                    prompt = prompt.Filtering(_asked.EntityFilter);
                }

                if (_asked.NoGroup)
                {
                    prompt = prompt.WithoutGroup();
                }
            }

            return prompt;
        }

        /// <summary>Ends an option: back at the command's "Select objects:", or "Remove objects:" while removing.</summary>
        private void EndOption()
        {
            EndWindowInSelection();
            _option = null;
            _band.Clear();
            Prompt = _removing ? RemovePrompt() : _asked ?? Prompt;

            if (!_removing)
            {
                _asked = null;
            }
        }

        /// <summary>A point given to an option's prompt: a corner, a fence point or a polygon point.</summary>
        private bool OptionPoint(GeoPoint2 point, string echo)
        {
            if (_option == "Group")
            {
                return Invalid(CadTexts.Get("cmd.selecting.invalid-input"), echo);
            }

            if (_option == "WPolygon" || _option == "CPolygon")
            {
                string refusal = CadCommands.PolygonNextPointRefusal(_band, point);

                if (refusal != null)
                {
                    Echo(echo);
                    Write(refusal);
                    Changed();
                    return false;
                }
            }

            Echo(echo);

            _band.Add(point);

            if (_option == "Window" || _option == "Crossing" || _option == "BOX")
            {
                RememberPoint(point);

                if (_band.Count == 1)
                {
                    CadSelectionBandKind kind =
                        _option == "Window" ? CadSelectionBandKind.Window
                        : _option == "Crossing" ? CadSelectionBandKind.Crossing
                        : CadSelectionBandKind.Box;
                    Ask(Banded(CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), point), kind));
                    return true;
                }

                GeoPoint2 first = _band[0];
                var box = new DisplayBox(
                    Math.Min(first.X, point.X),
                    Math.Min(first.Y, point.Y),
                    Math.Max(first.X, point.X),
                    Math.Max(first.Y, point.Y)
                );
                _windowCorner = null;
                bool crossing = _option == "Crossing" || (_option == "BOX" && point.X < first.X);
                PickIndex index = Document.GetPickIndex(Document.WorkingSpace);
                List<string> found = TakenByWindow(crossing ? index.Crossing(box) : index.Window(box), true);
                EndOption();
                return GatherWhole(found, box, crossing);
            }

            AskNextPoint();
            return true;
        }

        /// <summary>Asks the next point of a fence or polygon, its band through the points given; the first again where none is left.</summary>
        private void AskNextPoint()
        {
            bool fence = _option == "Fence";

            if (_band.Count == 0)
            {
                Ask(
                    CadPrompt.ForPoint(
                        fence
                            ? CadTexts.Get("cmd.selecting.specify-first-fence-point-or-pick")
                            : CadTexts.Get("cmd.selecting.first-polygon-point-or-pick-drag")
                    )
                );
                return;
            }

            CadSelectionBandKind kind =
                fence ? CadSelectionBandKind.Fence
                : _option == "WPolygon" ? CadSelectionBandKind.WindowPolygon
                : CadSelectionBandKind.CrossingPolygon;
            CadPrompt next = fence
                ? CadPrompt.ForPoint(
                    CadTexts.Get("cmd.selecting.specify-next-fence-point"),
                    _band[_band.Count - 1],
                    new[] { "Undo" }
                )
                : CadPrompt.ForPoint(
                    CadTexts.Get("cmd.selecting.specify-endpoint-of-line"),
                    _band[_band.Count - 1],
                    new[] { "Undo" }
                );
            Ask(Banded(next, kind));
        }

        private CadPrompt Banded(CadPrompt prompt, CadSelectionBandKind kind)
        {
            prompt.Band = new CadSelectionBand(kind, new List<GeoPoint2>(_band));
            return prompt;
        }

        /// <summary>Text typed at an option's prompt: a point, Undo, or a group's name.</summary>
        private bool OptionText(string typed)
        {
            // Text a modifier handed on has its echo written already.
            string echo = _refeeding ? null : Prompt.Echo(typed);

            if (_option == "Group")
            {
                Echo(echo);
                List<string> members = GroupMembers(typed, out bool notSelectable);

                if (members == null)
                {
                    if (notSelectable)
                    {
                        Write(CadTexts.Get("cmd.selecting.that-group-is-not-selectable"));
                    }

                    Write(CadTexts.Get("cmd.selecting.invalid-group-name"));
                    Changed();
                    return false;
                }

                EndOption();
                var named = new CadSelectionHow(9, Array.Empty<GeoPoint2>());
                return GatherWhole(members, expandGroups: false, how: _ => named);
            }

            if (WindowOption(typed, echo))
            {
                return true;
            }

            if (Prompt.MatchKeyword(typed) == "Undo")
            {
                Echo(echo);
                _band.RemoveAt(_band.Count - 1);
                AskNextPoint();
                return true;
            }

            // A number alone is a distance from the last point (the corner "W 1" gives), as a point prompt takes it.
            if (TryPoint(typed, out GeoPoint2 point) || TryDistancePoint(typed, Prompt.BasePoint, out point))
            {
                // After an object snap override the point is the snap of the object under it, as at any prompt for a point.
                TypedSnapResult snapped = SnapTyped(ref point, echo, out string absent);

                if (snapped == TypedSnapResult.Asking)
                {
                    return true;
                }

                if (snapped == TypedSnapResult.Missing)
                {
                    Echo(echo);
                    Write(absent);
                    return _option == "Window" || _option == "Crossing" || _option == "BOX"
                        ? InvalidWindow(null)
                        : Invalid(CadTexts.Get("cmd.selecting.invalid-response"));
                }

                return OptionPoint(point, echo);
            }

            // AutoCAD 2021's words: a box says "Invalid window specification." and a fence or a polygon "Invalid response.".
            if (_option == "Window" || _option == "Crossing" || _option == "BOX")
            {
                return InvalidWindow(echo);
            }

            return Invalid(CadTexts.Get("cmd.selecting.invalid-response"), echo);
        }

        /// <summary>
        /// What a corner of a window, a crossing or a BOX is answered with when it is no point (or Enter): "Invalid window
        /// specification." and the first corner asked again, the opposite corner of the implied window asked as it was.
        /// </summary>
        private bool InvalidWindow(string echo)
        {
            Echo(echo);
            Write(CadTexts.Get("cmd.common.invalid-window"));

            if (!ReferenceEquals(Prompt, _windowFirst))
            {
                _band.Clear();
                Ask(CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner")));
                return false;
            }

            Changed();
            return false;
        }

        /// <summary>
        /// Enter at an option's prompt: a fence of two points or more, or a polygon of three or more, takes what it takes; a
        /// box or a group not finished takes nothing. Back at "Select objects:" either way.
        /// </summary>
        private void OptionEnter(bool silent = false)
        {
            if (WindowOption(null, null))
            {
                return;
            }

            if (!silent)
            {
                Write(Prompt.Text);
            }
            string option = _option;

            if (option == "Window" || option == "Crossing" || option == "BOX")
            {
                InvalidWindow(null);
                return;
            }

            var points = new List<GeoPoint2>(_band);
            EndOption();
            PickIndex index = Document.GetPickIndex(Document.WorkingSpace);

            if (option == "Group")
            {
                GatherWhole(new List<string>(), expandGroups: false);
            }
            else if (option == "Fence" && points.Count >= 2)
            {
                // The set of an ssget keeps the order along the fence; a command's selection is newest first, as a typed window's is
                // (AutoCAD 2021, L9 rows M1-a, fence and fence3). Unlike W/C/WP, Fence is not held to the current view.
                GatherWhole(
                    ProgramSelects
                        ? new List<string>(index.FenceAlong(points))
                        : TakenByWindow(index.Fence(points), false),
                    how: handle => new CadSelectionHow(4, index.FenceCrossings(handle, points))
                );
            }
            else if ((option == "WPolygon" || option == "CPolygon") && points.Count >= 3)
            {
                bool windowPolygon = option == "WPolygon";
                GatherWhole(
                    TakenByWindow(
                        windowPolygon ? index.WindowPolygon(points) : index.CrossingPolygon(points),
                        windowPolygon
                    ),
                    polygon: windowPolygon ? null : points,
                    how: Always(CadSelectionHow.Polygon(points, !windowPolygon))
                );
            }
            else
            {
                Changed();
            }
        }

        private static Func<string, CadSelectionHow> Always(CadSelectionHow how) => _ => how;

        /// <summary>Enter at "Select objects:" while Multiple gathers points: picks at each point, expands groups per pick, and reports "N selected, M found (D duplicate)".</summary>
        private void MultipleEnter(bool silent = false)
        {
            if (!silent)
            {
                Write(Prompt.Text);
            }
            List<GeoPoint2> points = _multiple;
            _multiple = null;

            if (points.Count == 0)
            {
                EndSelection(silent: true);
                return;
            }

            PickIndex index = Document.GetPickIndex(Document.WorkingSpace);
            var expanded = new List<string>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, CadSelectionHow> picked = NewHow();

            foreach (GeoPoint2 point in points)
            {
                IReadOnlyList<string> hits = index.Pick(point.X, point.Y, PickAperture);

                if (hits.Count == 0)
                {
                    continue;
                }

                string chosen = null;

                foreach (string handle in hits)
                {
                    if (taken.Add(handle))
                    {
                        chosen = handle;
                        break;
                    }
                }

                var at = CadSelectionHow.Pick(point);

                foreach (string handle in Document.WithGroups(new[] { chosen ?? hits[0] }))
                {
                    expanded.Add(handle);

                    if (!picked.ContainsKey(handle))
                    {
                        picked.Add(handle, at);
                    }
                }
            }

            GatherWhole(expanded, expandGroups: false, selectedPrefix: points.Count, how: h => HowOf(picked, h));
        }

        // With PICKADD 0, the handles cleared by ReplaceWithPickAdd0 so the next Gather step can record them for Undo.
        private List<string> _pickAdd0Replaced;

        /// <summary>With PICKADD 0, forgets the objects gathered so far while keeping them for Undo, so those an option takes next replace them.</summary>
        private void ReplaceWithPickAdd0()
        {
            if (Document.PickAdd == 0)
            {
                List<string> prior = _pickOrder.Count > 0 ? new List<string>(_pickOrder) : null;
                int picks = _gatherPicks;
                bool pointPicked = _pointPicked;
                Dictionary<string, CadSelectionHow> how = TakeHow();
                ClearGathering();

                // Kept for what Undo brings back.
                _how = how ?? _how;
                _pickAdd0Replaced = prior;

                // A pick that replaces the set still says the total (AutoCAD 2021, ss2: "1 found, 1 total").
                _gatherPicks = picks;
                _pointPicked = pointPicked;
            }
        }

        // Whether this selection has had a pick, or a window opened by a point: with PICKADD 0 an option that finds nothing then
        // empties the set.
        private bool _pointPicked;

        /// <summary>
        /// With PICKADD 0, what an option takes is added to the set, but one that finds nothing after a pick empties it: after
        /// "5,0", ALL says "4 found (1 duplicate), 4 total" and a window round nothing "0 found, 0 total" (AutoCAD 2021, ss3).
        /// </summary>
        private void EmptyOnMiss(int found)
        {
            if (found == 0 && _pointPicked)
            {
                ReplaceWithPickAdd0();
            }
        }

        /// <summary>Gathers objects an option took whole, or takes them out while removing; a window's box or crossing polygon kept with what it took.</summary>
        private bool GatherWhole(
            List<string> found,
            DisplayBox? window = null,
            bool crossing = false,
            IReadOnlyList<GeoPoint2> polygon = null,
            bool expandGroups = true,
            int selectedPrefix = 0,
            Func<string, CadSelectionHow> how = null
        )
        {
            int groupCount = 0;
            List<string> grouped = expandGroups ? new List<string>(Document.WithGroups(found, out groupCount)) : found;

            if (!_removing)
            {
                EmptyOnMiss(grouped.Count);
                _whole.UnionWith(grouped);

                if (window.HasValue)
                {
                    var windowBox = new SelectionBox(window.Value, crossing);
                    DisplayBox corners = window.Value;
                    var boxed = CadSelectionHow.Box(
                        corners.MinX,
                        corners.MinY,
                        corners.MaxX,
                        corners.MaxY,
                        crossing,
                        CornerView
                    );
                    how = _ => boxed;
                    _windows.AddRange(grouped.Select(h => new KeyValuePair<string, SelectionBox>(h, windowBox)));

                    if (!crossing)
                    {
                        foreach (string handle in grouped)
                        {
                            if (!_gathered.Contains(handle))
                            {
                                _firstNotCrossing.Add(handle);
                            }
                        }
                    }
                }
                else if (polygon != null)
                {
                    _crossingPolygons.AddRange(grouped.Select(h => Tuple.Create(h, polygon)));
                }
                else
                {
                    _unwindowed.UnionWith(grouped);

                    foreach (string handle in grouped)
                    {
                        if (!_gathered.Contains(handle))
                        {
                            _firstNotCrossing.Add(handle);
                        }
                    }
                }

                return Gather(grouped, false, groupCount, selectedPrefix, how);
            }

            return Gather(grouped, true, groupCount, selectedPrefix);
        }

        /// <summary>
        /// The selectable members of a named group in the current space (excluding globally frozen and viewport-frozen layers),
        /// in ordinal order; null where no group of that name exists or the group is not selectable (setting
        /// <paramref name="notSelectable"/>).
        /// </summary>
        private List<string> GroupMembers(string name, out bool notSelectable)
        {
            notSelectable = false;
            DxfDBDictionary dictionary = Document.Database.GroupDictionary;

            if (dictionary == null)
            {
                return null;
            }

            foreach (DxfDBDictionaryEntry entry in dictionary)
            {
                if (
                    string.Equals(entry.Key, name.Trim(), StringComparison.OrdinalIgnoreCase)
                    && entry.Value is DxfGroup group
                    && !group.IsErased
                )
                {
                    if (!group.Selectable)
                    {
                        notSelectable = true;
                        return null;
                    }

                    ISet<string> viewportFrozen = CadViewportSnap.FrozenIn(Document.ActiveViewport);
                    var members = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (DxfEntity member in group.GetAllEntityIds())
                    {
                        if (
                            member.Handle != null
                            && Document.FindEntity(member.Handle) is DxfEntity found
                            && !found.IsErased
                            && ReferenceEquals(Document.FindSpace(member.Handle), Document.WorkingSpace)
                            && !Document.IsLayerFrozenInWorkingSpace(found.Layer, viewportFrozen)
                        )
                        {
                            members.Add(member.Handle);
                        }
                    }

                    return new List<string>(members);
                }
            }

            return null;
        }

        /// <summary>
        /// The object Last takes: the last selectable object created in the current space (skipping off/frozen/VP-frozen layers
        /// and paper viewport 1, while keeping hidden objects from HIDEOBJECTS). Null for none.
        /// </summary>
        private string LastVisible() => Document.LastSelectableHandle();

        /// <summary>
        /// Drops handles from everything that remembers how the selection was made (the pick order, the clicks, the windows, the
        /// crossing polygons and the sets beside them), in one pass over each list, so taking 20 000 objects out of 50 000 does
        /// not scan the lists 20 000 times. The order of what stays is kept.
        /// </summary>
        private void ForgetGathered(List<string> handles)
        {
            if (handles.Count == 0)
            {
                return;
            }

            var gone = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            _pickOrder.RemoveAll(gone.Contains);
            _clicks.RemoveAll(p => gone.Contains(p.Key));
            _windows.RemoveAll(w => gone.Contains(w.Key));
            _crossingPolygons.RemoveAll(p => gone.Contains(p.Item1));

            foreach (string handle in handles)
            {
                _whole.Remove(handle);
                _unwindowed.Remove(handle);
                _firstNotCrossing.Remove(handle);
            }
        }

        /// <summary>
        /// Takes out of the pick order one entry of each handle given, the last of its entries, in one pass over the order, which
        /// with a tool's duplicates holds an object as often as it was taken.
        /// </summary>
        /// <returns>The handles that had an entry, in the order given.</returns>
        private List<string> TakeEntries(List<string> handles)
        {
            var wanted = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in handles)
            {
                wanted[handle] = wanted.TryGetValue(handle, out int times) ? times + 1 : 1;
            }

            var taken = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var kept = new List<string>(_pickOrder.Count);

            for (int i = _pickOrder.Count - 1; i >= 0; i--)
            {
                string handle = _pickOrder[i];

                if (wanted.TryGetValue(handle, out int times) && times > 0)
                {
                    wanted[handle] = times - 1;
                    taken[handle] = taken.TryGetValue(handle, out int had) ? had + 1 : 1;
                }
                else
                {
                    kept.Add(handle);
                }
            }

            kept.Reverse();
            _pickOrder.Clear();
            _pickOrder.AddRange(kept);
            return handles.FindAll(h =>
            {
                if (!taken.TryGetValue(h, out int left) || left == 0)
                {
                    return false;
                }

                taken[h] = left - 1;
                return true;
            });
        }

        /// <summary>Undo at "Select objects:": the last change of the selection taken back.</summary>
        private void UndoStep()
        {
            // At "Remove objects:" Undo goes back to "Select objects:" (AutoCAD 2021, c52).
            if (_removing)
            {
                _removing = false;
                Ask(_asked);
                _asked = null;
            }

            if (_steps.Count == 0)
            {
                if (_gathered.Count == 0)
                {
                    Write(CadTexts.Get("cmd.selecting.all-selections-have-been-undone"));
                }

                Changed();
                return;
            }

            KeyValuePair<List<string>, List<string>> step = _steps[_steps.Count - 1];
            _steps.RemoveAt(_steps.Count - 1);

            // With a tool's duplicates the entries the step made are taken back one each, the object unselected even where an
            // earlier entry of it stays (AutoCAD 2021); what it took out comes back entry by entry.
            bool copies = Asking?.Duplicates == true;
            List<string> gone = step.Key;

            foreach (string handle in step.Key)
            {
                _gathered.Remove(handle);
            }

            if (copies)
            {
                TakeEntries(step.Key);
                var left = new HashSet<string>(_pickOrder, StringComparer.OrdinalIgnoreCase);
                gone = step.Key.FindAll(h => !left.Contains(h));
            }

            ForgetGathered(gone);

            foreach (string handle in step.Value)
            {
                if (_gathered.Add(handle) || copies)
                {
                    _pickOrder.Add(handle);
                }

                _whole.Add(handle);
                _unwindowed.Add(handle);
                _firstNotCrossing.Add(handle);
            }

            Changed();
        }

        /// <summary>The question of a program the prompt is of: a tool's on the prompt itself, else the routine's that waits.</summary>
        private LispAsk Asking => (_asked ?? Prompt)?.Choosing ?? _lispAsk;

        /// <summary>Whether a prompt is the one a program asks, not a prompt an option or a point of it asks.</summary>
        private bool IsAsked(CadPrompt prompt) =>
            prompt != null && (prompt.Choosing != null || ReferenceEquals(prompt, _lispAskPrompt));

        /// <summary>Whether the objects are asked by a routine's <c>ssget</c> or a tool, not by a command.</summary>
        private bool ProgramSelects => Asking?.Kind == LispAskKind.Selection;

        /// <summary>Whether the <c>ssget</c> asked takes points only (<c>"+."</c>): a miss starts no window, and Add, Remove, Undo and SIngle are its only options.</summary>
        private bool PointOnlyAsk => IsAsked(Prompt) && Asking != null && Asking.PointOnly;

        /// <summary>Whether the <c>ssget</c> asked ends at one pick or window (<c>":S"</c>) and is not of points only: it has options of its own.</summary>
        private bool SingleAsk => IsAsked(Prompt) && Asking != null && Asking.Single && !Asking.PointOnly;

        /// <summary>
        /// Whether "Select objects:", or "Remove objects:" after it, offers SUbobject and Object: that of one of
        /// <see cref="SubobjectCommands"/>, not an <c>ssget</c>'s asked while it runs.
        /// </summary>
        /// <param name="asked">The prompt asked, where a point modifier's own stands in its place; null for <see cref="Prompt"/>.</param>
        private bool OffersSubobject(CadPrompt asked = null) =>
            !IsAsked(_asked ?? asked ?? Prompt) && Array.IndexOf(SubobjectCommands, Current?.Name) >= 0;

        /// <summary>
        /// A word typed at "Select objects:" of a command, or of an <c>ssget</c> without <c>:S</c>: the option taken, the question
        /// "SIngle or SUbobject?" where S starts both, or null for text that names no option there.
        /// </summary>
        private bool? TypedOption(string typed, string echo)
        {
            string option = Options.MatchKeyword(typed, out IReadOnlyList<string> several);

            // Only S starts two options. Where SUbobject is offered it asks which, but not in a routine's command, where AutoCAD
            // 2021 cancels; where the list has no SUbobject it is taken and does nothing, not even SIngle (ss3).
            if (several != null)
            {
                if (PointOnlyAsk && _single)
                {
                    return null;
                }

                if (Prompt.NoGroup || !OffersSubobject())
                {
                    Echo(echo);
                    Changed();
                    return true;
                }

                return _lispFeeding ? (bool?)null : StartClarify(several, echo);
            }

            if (!TakesOption(option))
            {
                return null;
            }

            return SelectOption(option, echo);
        }

        /// <summary>Whether the "Select objects:" asked takes the option a word named; null takes none.</summary>
        private bool TakesOption(string option) =>
            // AutoCAD 2021 (fp3 a10, a11): "+." takes no Window, Last, ALL and the like, and with :S no option at all
            // (A, R, U and SI too); those are invalid as any text is.
            option != null
            && !(Asking?.Options is IReadOnlyCollection<string> allowed && !allowed.Contains(option))
            && !(Prompt.NoGroup && option == "Group")
            && !((Prompt.NoGroup || !OffersSubobject()) && (option == "SUbobject" || option == "Object"))
            && !(PointOnlyAsk && (_single || Array.IndexOf(PointOnlyOptions, option) < 0));

        /// <summary>Whether a word names an option that <paramref name="asked"/>, a "Select objects:", takes.</summary>
        private bool IsSelectionWord(CadPrompt asked, string typed)
        {
            CadPrompt waiting = Prompt;
            Prompt = asked;
            string option = (SingleAsk ? SingleOptions : Options).MatchKeyword(
                typed,
                out IReadOnlyList<string> several
            );
            bool word = several != null || TakesOption(option);
            Prompt = waiting;
            return word;
        }

        /// <summary>Whether the <c>ssget</c> asked ends a single selection with nil at a pick on nothing (<c>":E:S"</c>), with no window started.</summary>
        private bool MissEndsAsk => IsAsked(Prompt) && Asking != null && Asking.MissEnds;

        /// <summary>Whether the <c>ssget</c> asked starts no window at a pick on nothing (<c>":E"</c>): it says "0 found" and asks again, its options all typed.</summary>
        private bool EdgeAsk => IsAsked(Prompt) && Asking != null && Asking.Edge;

        /// <summary>The invalid answer at "Select objects:", with the options AutoCAD lists.</summary>
        private bool InvalidSelection(string echo, CadPrompt asked = null)
        {
            Echo(echo);
            Write(CadTexts.Get("cmd.selecting.invalid-selection"));

            if (Asking?.Options is IReadOnlyCollection<string> allowed)
            {
                IEnumerable<string> listed = Expects.Split('/').Where(allowed.Contains);
                string words = string.Join("/", listed);
                return Invalid(
                    Asking.NoPointListed
                        ? CadTexts.Format("cmd.selecting.valid-keywords", words)
                        : CadTexts.Format("cmd.selecting.expects-a-point-or", words)
                );
            }

            if (PointOnlyAsk)
            {
                return Invalid(
                    _single
                        ? CadTexts.Get("cmd.selecting.expects-a-single-object")
                        : CadTexts.Get("cmd.selecting.expects-a-point-or-add-remove")
                );
            }

            // A point modifier's own prompt stands in place of the ssget's while it asks, so the one refused is looked at.
            if (Asking != null && Asking.Single && IsAsked(asked ?? Prompt))
            {
                return Invalid(CadTexts.Format("cmd.selecting.expects-a-point-or", ExpectsSingle));
            }

            string list =
                (asked ?? Prompt)?.NoGroup == true ? ExpectsWithoutGroup
                : OffersSubobject(asked) ? Expects
                : ExpectsWithoutSubobject;
            return Invalid(CadTexts.Format("cmd.selecting.expects-a-point-or", list));
        }

        /// <summary>
        /// The invalid answer at a prompt for one object: "*Invalid selection*" and the words that prompt has, "Expects a single
        /// object." or "Expects a point or" and the options it takes (<see cref="CadPrompt.Expected"/>).
        /// </summary>
        private bool InvalidObject(string echo)
        {
            Echo(echo);
            Write(CadTexts.Get("cmd.selecting.invalid-selection"));

            if (Prompt.Expected == null)
            {
                return Invalid(CadTexts.Get("cmd.selecting.expects-a-single-object"));
            }

            return Invalid(CadTexts.Format("cmd.selecting.expects-a-point-or", Prompt.Expected));
        }
    }
}
