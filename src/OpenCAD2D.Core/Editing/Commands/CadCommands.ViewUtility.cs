using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Batch 4 of acad.pgp, the view and utility commands with a window of their own: VPORTS and -VPORTS (the tiled
    /// viewports of model space, <see cref="CadTiledViewports"/>), FILTER (<see cref="CadSelectionFilter"/>), QUICKCALC and
    /// CAL (<see cref="CadCalculator"/>) and QUICKPROPERTIES, in the words of AutoCAD 2021 (its prompts read from
    /// accoreconsole probes).
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] VportsOptions =
        {
            "Save",
            "Restore",
            "Delete",
            "Join",
            "SIngle",
            "?",
            "2",
            "3",
            "4",
            "Toggle",
            "MOde",
        };

        internal static void AddViewUtilityTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("VPORTS", Vports));
            registry.Add(new CadCommand("-VPORTS", VportsTyped));
            registry.Add(new CadCommand("FILTER", Filter));
            registry.Add(new CadCommand("QUICKCALC", QuickCalc));
            registry.Add(new CadCommand("CAL", Calculate));
            registry.Add(new CadCommand("QUICKPROPERTIES", QuickProperties));
        }

        /// <summary>
        /// VPORTS: the Viewports dialog over the tiled viewports of model space, its changes one undo step; in a layout the
        /// dialog's one page, then "Specify first corner or [Fit] &lt;Fit&gt;:" and the viewports picked made there, one undo
        /// step, as AutoCAD 2021's. With no window it asks the prompts of -VPORTS, as the console does, in a layout MVIEW's,
        /// which a script, AutoLISP and a program get in a layout with a window too.
        /// </summary>
        private static IEnumerable<CadPrompt> Vports(CadCommandContext c)
        {
            if (!c.Document.CurrentSpace.IsModel)
            {
                foreach (CadPrompt prompt in OnThePaper(c, VportsOnPaper(c)))
                {
                    yield return prompt;
                }

                yield break;
            }

            CadTiledViewports tiles = c.Document.TiledViewports;
            string before = tiles.State();
            c.OpenUndoStep();

            if (!c.Session.Request("VPORTS", c.Document, tiles))
            {
                // No window to show the dialog: the prompts of -VPORTS, as AutoCAD 2021's console asks them.
                foreach (CadPrompt prompt in VportsTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (tiles.State() != before)
            {
                c.Write(CadTexts.Get("cmd.common.regenerating"));
            }
        }

        private static IEnumerable<CadPrompt> VportsOnPaper(CadCommandContext c)
        {
            var picked = new CadLayoutViewports(c.Document.TiledViewports);

            if (!c.Session.Request("VPORTS", c.Document, picked))
            {
                foreach (CadPrompt prompt in MViewOnPaper(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (picked.Pieces == null)
            {
                yield break;
            }

            var area = new Ref<DisplayBox> { Value = DisplayBox.Empty };

            foreach (CadPrompt prompt in AskMViewArea(c, area))
            {
                yield return prompt;
            }

            if (area.Value.IsEmpty)
            {
                yield break;
            }

            // The current one is made last, so that it is the newest viewport, as MVIEW 2, 3 and 4 make theirs.
            var specs = new List<MViewSpec>(picked.Pieces.Count);

            for (int i = 1; i <= picked.Pieces.Count; i++)
            {
                int at = i % picked.Pieces.Count;
                MViewSpec spec = SpecOf(c, area.Value, picked.Pieces[at], picked.Spacing, picked.Views[at]);

                if (
                    picked.Spacing > 0.0
                    && Math.Min(spec.Frame.Width, spec.Frame.Height) <= c.Session.Tolerance.EqualPoint
                )
                {
                    c.Write(CadTexts.Get("cmd.view-utility.invalid-the-spacing-leaves-no-room"));
                    yield break;
                }

                specs.Add(spec);
            }

            CreateMViewViewports(c, specs);
        }

        // A viewport of a share of an area, the spacing between it and its neighbours, the area's edges kept: viewports of equal
        // shares are equally wide. A named view is shown whole, with its target and twist; any other name shows the model's
        // extents, as a new viewport does.
        private static MViewSpec SpecOf(
            CadCommandContext c,
            DisplayBox area,
            DisplayBox share,
            double spacing,
            string name
        )
        {
            double width = area.Width + spacing;
            double height = area.Height + spacing;
            var frame = new DisplayBox(
                area.MinX + share.MinX * width,
                area.MinY + share.MinY * height,
                area.MinX + share.MaxX * width - spacing,
                area.MinY + share.MaxY * height - spacing
            );

            foreach (DxfViewTableRecord view in c.Database.ViewTable)
            {
                if (
                    !view.IsPaperspaceView
                    && string.Equals(view.Name, name, StringComparison.OrdinalIgnoreCase)
                    && view.Height > 0.0
                    && frame.Width > 0.0
                )
                {
                    double tall = Math.Max(view.Height, view.Width * frame.Height / frame.Width);
                    // Locked, as MVIEW NAmed makes a viewport of a named view.
                    return new MViewSpec(frame, view.CenterPoint, tall, view, true);
                }
            }

            return new MViewSpec(frame);
        }

        /// <summary>
        /// -VPORTS: "Enter an option [Save/Restore/Delete/Join/SIngle/?/2/3/4/Toggle/MOde] &lt;3&gt;:", as AutoCAD 2021 asks in
        /// model space; in a layout the prompts of MVIEW. 2, 3 and 4 split the current viewport, each change one undo step.
        /// MOde asks "Apply viewport configuration to [Display/Current viewport] &lt;Display&gt;:", which the Viewports dialog
        /// starts with, and asks the options again; 2, 3 and 4 split the current viewport in either mode, as AutoCAD 2021's do.
        /// 4Right and 4Left, which the prompt takes without showing them, make Four: Right and Four: Left of the whole drawing area as
        /// AutoCAD's ribbon does (its <c>(ai_tiledvp 4 "_R")</c>: SIngle, 2, 2, Join, 3 Horizontal), the Viewport Configuration list of
        /// the View tab starting them; AutoCAD's own -VPORTS 4 makes four equal tiles and asks nothing more.
        /// </summary>
        private static IEnumerable<CadPrompt> VportsTyped(CadCommandContext c)
        {
            if (!c.Document.CurrentSpace.IsModel)
            {
                foreach (CadPrompt prompt in MView(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            CadTiledViewports tiles = c.Document.TiledViewports;
            c.OpenUndoStep();
            string option;

            while (true)
            {
                yield return CadPrompt
                    .ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), VportsOptions, "3")
                    .Hiding("4Right", "4Left");
                option =
                    c.Input.IsNone ? "3"
                    : c.Input.Kind == CadInputKind.Keyword ? c.Input.Text
                    : null;

                if (option != "MOde")
                {
                    break;
                }

                // MOde asks where the configurations of the dialog apply, then the options again, as AutoCAD does.
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.view-utility.apply-viewport-configuration-to"),
                    new[] { "Display", "Current viewport" },
                    "Display"
                );
                tiles.AppliesToCurrentViewport = c.Input.Is("Current viewport");
            }

            switch (option)
            {
                case "Save":
                    foreach (CadPrompt prompt in VportsSave(c, tiles))
                    {
                        yield return prompt;
                    }

                    break;
                case "Restore":
                    while (true)
                    {
                        yield return CadPrompt
                            .ForKeywordOrText(
                                CadTexts.Get("cmd.view-utility.enter-name-of-viewport-configuration-to"),
                                new[] { "?" },
                                null
                            )
                            .KeepingSpacesWhenTyped();

                        if (c.Input.Is("?"))
                        {
                            foreach (CadPrompt prompt in VportsList(c, tiles))
                            {
                                yield return prompt;
                            }

                            continue;
                        }

                        string name = Typed(c);

                        if (name == null)
                        {
                            break;
                        }

                        // AutoCAD 2021 ends with nothing said and nothing changed at its own two names.
                        if (
                            string.Equals(name, CadTiledViewports.ToggledName, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(name, "*Active", StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            break;
                        }

                        if (tiles.Restore(name))
                        {
                            c.Write(CadTexts.Get("cmd.common.regenerating"));
                            break;
                        }

                        c.Write(CadTexts.Format("cmd.view-utility.cannot-find-viewport-configuration", name));
                    }

                    break;
                case "Delete":
                    yield return CadPrompt.ForString(
                        CadTexts.Get("cmd.view-utility.enter-name-s-of-viewport-configurations"),
                        "none"
                    );
                    string names = Typed(c);

                    if (names == null)
                    {
                        break;
                    }

                    int deleted = tiles.Delete(names);
                    c.Write(
                        deleted == 0 ? CadTexts.Get("cmd.view-utility.no-matching-viewport-configurations-found")
                        : deleted == 1 ? CadTexts.Get("cmd.view-utility.deleted-one-viewport-configuration")
                        : CadTexts.Plural("cmd.view-utility.deleted-viewport-configurations", deleted)
                    );
                    break;
                case "Join":
                    foreach (CadPrompt prompt in VportsJoin(c, tiles))
                    {
                        yield return prompt;
                    }

                    break;
                case "SIngle":
                    if (tiles.Single())
                    {
                        c.Write(CadTexts.Get("cmd.common.regenerating"));
                    }

                    break;
                case "?":
                    foreach (CadPrompt prompt in VportsList(c, tiles))
                    {
                        yield return prompt;
                    }

                    break;
                case "2":
                case "3":
                case "4":
                    string arrangement = null;

                    if (option == "2")
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.view-utility.enter-a-configuration-option"),
                            new[] { "Horizontal", "Vertical" },
                            "Vertical"
                        );
                        arrangement = c.Input.IsNone ? "Vertical" : c.Input.Text;
                    }
                    else if (option == "3")
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.view-utility.enter-a-configuration-option"),
                            new[] { "Horizontal", "Vertical", "Above", "Below", "Left", "Right" },
                            "Right"
                        );
                        arrangement = c.Input.IsNone ? "Right" : c.Input.Text;
                    }

                    if (c.Input.Kind == CadInputKind.Keyword || c.Input.IsNone || option == "4")
                    {
                        string refused = tiles.Split(
                            int.Parse(option, CultureInfo.InvariantCulture),
                            arrangement,
                            false
                        );
                        c.Write(refused ?? CadTexts.Get("cmd.common.regenerating"));
                    }

                    break;
                case "4Right":
                case "4Left":
                    string four = tiles.FourWithLargeTile(option == "4Right");
                    c.Write(four ?? CadTexts.Get("cmd.common.regenerating"));
                    break;
                case "Toggle":
                    int regenerations = tiles.ToggleMakesFour ? 4 : 1;

                    if (tiles.Toggle())
                    {
                        for (int i = 0; i < regenerations; i++)
                        {
                            c.Write(CadTexts.Get("cmd.common.regenerating"));
                        }
                    }

                    break;
            }
        }

        /// <summary>Save of -VPORTS: "Enter name for new viewport configuration or [?]:", a name in use asked about first.</summary>
        private static IEnumerable<CadPrompt> VportsSave(CadCommandContext c, CadTiledViewports tiles)
        {
            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(
                        CadTexts.Get("cmd.view-utility.enter-name-for-new-viewport-configuration"),
                        new[] { "?" },
                        null
                    )
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in VportsList(c, tiles))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                string name = Typed(c);

                if (name == null)
                {
                    yield break;
                }

                // Invalid symbol names (such as *Active or A|B) are refused and asked for again, matching AutoCAD 2021.
                if (!CadLayerEditor.IsLayerName(name))
                {
                    c.Write(CadTexts.Get("cmd.view-utility.invalid-viewport-configuration-name"));
                    continue;
                }

                if (tiles.Saved(name) != null && !ExpertAtLeast(c, 4))
                {
                    yield return CadPrompt
                        .ForKeyword(
                            CadTexts.Format("cmd.view-utility.viewport-configuration-already-exists-replace-it", name),
                            Array.Empty<string>(),
                            "N"
                        )
                        .Hiding("Yes", "No")
                        .WithoutColon();

                    if (!c.Input.Is("Yes"))
                    {
                        continue;
                    }
                }

                tiles.Save(name);
                yield break;
            }
        }

        /// <summary>? of -VPORTS: "Enter name(s) of viewport configuration(s) to list &lt;*&gt;:", then the current configuration and those named.</summary>
        private static IEnumerable<CadPrompt> VportsList(CadCommandContext c, CadTiledViewports tiles)
        {
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.view-utility.enter-name-s-of-viewport-configuration"),
                "*"
            );
            string pattern = Typed(c) ?? "*";

            foreach (string line in tiles.List(pattern))
            {
                c.Write(line);
            }
        }

        /// <summary>
        /// Join of -VPORTS: "Select dominant viewport &lt;current viewport&gt;:" and "Select viewport to join:". A viewport is
        /// picked by a click in it, which makes it the current one first, as in AutoCAD; so the viewport a point answers with
        /// is the current one when the point comes.
        /// </summary>
        private static IEnumerable<CadPrompt> VportsJoin(CadCommandContext c, CadTiledViewports tiles)
        {
            if (!tiles.IsTiled)
            {
                c.Write(CadTexts.Get("cmd.view-utility.only-one-viewport-is-active"));
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.view-utility.select-dominant-viewport"),
                null,
                null,
                "current viewport"
            );

            if (!c.Input.IsPoint && !c.Input.IsNone)
            {
                yield break;
            }

            int dominant = tiles.Current.Id;
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.view-utility.select-viewport-to-join"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            string refused = tiles.Join(dominant, tiles.Current.Id);
            c.Write(refused ?? CadTexts.Get("cmd.common.regenerating"));
        }

        /// <summary>The text typed at a prompt that takes one, trimmed; null for Enter or nothing.</summary>
        private static string Typed(CadCommandContext c)
        {
            string text =
                c.Input.Kind == CadInputKind.Text || c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : null;
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        /// <summary>
        /// FILTER: the Object Selection Filters dialog. Apply asks "Select objects:" after "Applying filter to selection."; what
        /// passes the filter's lines is kept as the Previous set, as AutoCAD's FILTER leaves it for the next command (and when
        /// invoked transparently as 'FILTER or 'FI at another command's "Select objects:", joins that parent selection before
        /// resuming), then "Exiting filtered selection.". Add Selected Object &lt; hides the dialog while one object is picked,
        /// and adds its lines. With no window, the command says so.
        /// </summary>
        private static IEnumerable<CadPrompt> Filter(CadCommandContext c)
        {
            CadSelectionFilter filter = c.Session.SelectionFilter;
            string unread = filter.Reload();

            if (unread != null)
            {
                c.Write(unread);
            }

            while (true)
            {
                CadUiRequestEventArgs asked = c.Session.Ask("FILTER", c.Document, filter);

                if (!asked.Handled)
                {
                    c.Write(CadTexts.Get("cmd.view-utility.object-selection-filters-is-shown-by"));
                    yield break;
                }

                if (asked.Answer == "Add Selected Object")
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object"));

                    DxfEntity picked =
                        c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0
                            ? c.Document.FindEntity(c.Input.Handles[0])
                            : null;

                    if (picked != null)
                    {
                        foreach (CadFilterLine line in CadSelectionFilter.LinesOf(picked))
                        {
                            filter.Lines.Add(line);
                        }
                    }

                    continue;
                }

                if (asked.Answer != "Apply")
                {
                    yield break;
                }

                string wrong = filter.Validate();

                if (wrong != null)
                {
                    c.Write(wrong);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.view-utility.applying-filter-to-selection"));

                // Each pick is filtered as it is made, what fails left out of the selection, and said right after "N found".
                int refused = 0;
                yield return CadPrompt
                    .ForSelection()
                    .FilteringFound(found =>
                    {
                        var passing = new HashSet<string>(
                            filter.Apply(c.Document, found),
                            StringComparer.OrdinalIgnoreCase
                        );
                        List<string> kept = found.FindAll(passing.Contains);
                        refused = found.Count - kept.Count;
                        return kept;
                    })
                    .WhenFound(_ => SayFilteredOut(c, refused));

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    // What was selected before FILTER, not picked at its prompt, is filtered here.
                    IReadOnlyList<string> passed = filter.Apply(c.Document, c.Input.Handles);
                    SayFilteredOut(c, c.Input.Handles.Count - passed.Count);

                    c.Session.RememberFiltered(passed);

                    if (c.Session.IsTransparent)
                    {
                        c.TransparentSelection = passed;
                    }
                }

                c.Write(CadTexts.Get("cmd.view-utility.exiting-filtered-selection"));
                yield break;
            }
        }

        // "1 was filtered out", "2 were filtered out"; nothing for none.
        private static void SayFilteredOut(CadCommandContext c, int count)
        {
            if (count > 0)
            {
                c.Write(CadTexts.Plural("cmd.common.filtered-out", count));
            }
        }

        /// <summary>QUICKCALC: the QuickCalc palette, which stays open while commands run. With no window, the command says so.</summary>
        private static IEnumerable<CadPrompt> QuickCalc(CadCommandContext c)
        {
            if (!c.Session.Request("QUICKCALC", c.Document))
            {
                c.Write(CadTexts.Get("cmd.view-utility.quickcalc-is-shown-by-the-window"));
            }

            yield break;
        }

        /// <summary>
        /// CAL: "&gt;&gt; Expression:" (empty Enter re-prompts; Esc cancels), evaluated by the geometry calculator
        /// (including polar/cylindrical/spherical/<c>@</c>/<c>*</c> vectors, feet-inches and angle literals, cross product
        /// <c>&amp;</c>, AutoLISP variables and top-level <c>x=expr</c> assignment, <c>getvar(name)</c>, <c>w2u</c>/<c>u2w</c>,
        /// <c>rot</c>, <c>xof</c>/<c>yof</c>/<c>zof</c>/<c>xyof</c>/<c>xzof</c>/<c>yzof</c>/<c>rxof</c>/<c>ryof</c>/<c>rzof</c>).
        /// Asks for drawing picks in expression order, preserving 3D Z / <c>ELEVATION</c> and returning UCS coordinates:
        /// <c>cur</c> "&gt;&gt; Enter a point:", snaps such as <c>end</c> (with optional leading <c>_</c>) "&gt;&gt; Select
        /// entity for END snap:", <c>mee</c>/<c>dee</c>/<c>vee</c>/<c>vee1</c>/<c>ille</c> endpoint picks (<c>vee1</c>
        /// rejects coincident endpoints), <c>rad</c> "&gt;&gt; Select circle, arc or polyline segment for RAD function:"
        /// (a straight polyline segment says "Polyline arc segment must be picked."), and <c>nor</c>/<c>nor()</c>
        /// "&gt;&gt; Select circle, arc or polyline for NOR function:" (unit normal in UCS, leaving <c>LASTPOINT</c>
        /// unchanged). The value is written as AutoCAD 2021's CAL writes it (<c>120,80,0</c>) and given to the window; a
        /// wrong expression writes "Error:" and why and asks again. Typed as 'CAL at a prompt, the prompt is
        /// "&gt;&gt;&gt;&gt; Expression:", nothing is written for the value, and the value is typed at the parent prompt
        /// once it resumes; a nested CAL command writes its result normally.
        /// </summary>
        private static IEnumerable<CadPrompt> Calculate(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.view-utility.expression")).AllowingSpaces();

                string expression = Typed(c);

                if (expression == null)
                {
                    continue;
                }

                var answers = new List<CadCalcValue>();
                IReadOnlyList<CadCalcInput> inputs = CadCalculator.Inputs(expression);

                for (int i = 0; i < inputs.Count; i++)
                {
                    CadCalcInput input = inputs[i];
                    bool answered = false;

                    while (!answered)
                    {
                        if (input.Kind == CadCalcInputKind.Point)
                        {
                            yield return CadPrompt.ForPoint(input.Prompt);

                            if (!c.Input.IsPoint)
                            {
                                yield break;
                            }

                            GeoPoint3 world = InputPoint3(c);
                            c.Session.SetLastPoint(world);
                            GeoPoint3 ucs = CadCalculator.ToUcs(c.Session.Ucs, world);
                            answers.Add(CadCalcValue.Vector(ucs.X, ucs.Y, ucs.Z));
                            answered = true;
                            continue;
                        }

                        yield return CadPrompt
                            .ForEntity(input.Prompt)
                            .MissingWith(CadTexts.Get("cmd.view-utility.no-object-picked"));

                        if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                        {
                            yield break;
                        }

                        if (input.Kind == CadCalcInputKind.Radius)
                        {
                            double? radius = CadCalcSnap.Radius(
                                c.Session,
                                c.Input.Handles[0],
                                c.Input.Point,
                                out string refusal
                            );

                            if (radius == null)
                            {
                                c.Write(refusal);
                                continue;
                            }

                            answers.Add(CadCalcValue.Real(radius.Value));
                            answered = true;
                            continue;
                        }

                        if (input.Kind == CadCalcInputKind.Normal)
                        {
                            GeoVector3? normal = CadCalcSnap.Normal(c.Session, c.Input.Handles[0]);

                            if (normal == null)
                            {
                                c.Write(CadCalcSnap.ImproperType);
                                continue;
                            }

                            answers.Add(CadCalcValue.Vector(normal.Value.X, normal.Value.Y, normal.Value.Z));
                            answered = true;
                            continue;
                        }

                        GeoPoint3? snapped = CadCalcSnap.Snap3(
                            c.Session,
                            input.Mode,
                            c.Input.Handles[0],
                            c.Input.Point
                        );

                        if (snapped == null)
                        {
                            c.Write(CadTexts.Get("cmd.view-utility.improper-type-of-object-picked"));
                            continue;
                        }

                        GeoPoint3 snapWorld = snapped.Value;
                        GeoPoint3 snapUcs = CadCalculator.ToUcs(c.Session.Ucs, snapWorld);
                        CadCalcValue picked = CadCalcValue.Vector(snapUcs.X, snapUcs.Y, snapUcs.Z);

                        if (
                            input.MustDifferFromPrevious
                            && answers.Count > 0
                            && answers[answers.Count - 1].Point.DistanceTo(picked.Point) < 1E-12
                        )
                        {
                            c.Write(CadTexts.Get("cmd.view-utility.the-two-picked-endpoints-must-be"));
                            answers.RemoveAt(answers.Count - 1);
                            i -= 2;
                            break;
                        }

                        c.Session.SetLastPoint(snapWorld);
                        answers.Add(picked);
                        answered = true;
                    }
                }

                CadCalcValue value;

                try
                {
                    value = CadCalculator.Evaluate(expression, answers, c.Session);
                }
                catch (CadCalcException e)
                {
                    c.Write(CadTexts.Get("cmd.view-utility.error"));
                    c.Write(e.Message);
                    continue;
                }

                if (c.Session.IsTransparent && !c.Session.IsNested)
                {
                    c.TransparentResult = value.ToTyped();
                }
                else
                {
                    c.Write(value.ToString());
                    c.Session.Request("CAL", c.Document, value);
                }

                yield break;
            }
        }

        /// <summary>
        /// QUICKPROPERTIES: the Quick Properties panel over the objects selected, "Select objects:" asked first where none are.
        /// With no window, the command says so.
        /// </summary>
        private static IEnumerable<CadPrompt> QuickProperties(CadCommandContext c)
        {
            var handles = c.Document.Selection.Handles.Where(h => c.Document.FindEntity(h) != null).ToList();

            if (handles.Count == 0)
            {
                yield return CadPrompt.ForSelection();

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                handles = c.Input.Handles.ToList();
                c.Document.Selection.Set(handles);
            }

            handles.Sort(StringComparer.OrdinalIgnoreCase);

            if (!c.Session.Request("QUICKPROPERTIES", c.Document, handles))
            {
                c.Write(CadTexts.Get("cmd.view-utility.quick-properties-is-shown-by-the"));
            }
        }
    }
}
